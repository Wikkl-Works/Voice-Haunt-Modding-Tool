using System;
using System.IO;
using UnityEditor;
using UnityEngine;
#if VOICEHAUNT_STEAMWORKS
using Steamworks;
#endif

namespace VoiceHunt.Modding.EditorTools
{
    public enum WorkshopVisibility
    {
        [InspectorName("Keep current")] KeepCurrent,
        Public,
        [InspectorName("Friends only")] FriendsOnly,
        Unlisted,
        Private,
    }

    public class WorkshopUploadRequest
    {
        /// <summary>The map's build folder, with map.json.</summary>
        public string BuildFolder;
        public MapManifest Manifest;
        /// <summary>0 to create a new Workshop item.</summary>
        public ulong WorkshopId;
        public WorkshopVisibility Visibility;
        public string ChangeNote;
    }

    public class WorkshopUploadResult
    {
        public bool Success;
        public string Error;
        public ulong WorkshopId;
        public bool NeedsLegalAgreement;
        /// <summary>The item doesn't exist anymore, or belongs to someone else: uploading as a new item fixes it.</summary>
        public bool ItemUnavailable;
    }

    /// <summary>
    /// Uploads a built map to the Steam Workshop: creates the item the first time, then updates it. Needs Steamworks.NET
    /// in the project and Steam running; the upload runs on the editor update loop, so the editor stays usable.
    /// </summary>
    public class WorkshopUploader
    {
        public const string SteamworksPackage = "com.rlabrecque.steamworks.net";
        public const string SteamworksGitUrl = "https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net";
        /// <summary>
        /// The item's page in the Steam client, where the modder is logged in: private items only show there, and it's where
        /// Valve sends authors to accept the Workshop agreement.
        /// </summary>
        public static string ItemUrl(ulong workshopId) => $"steam://url/CommunityFilePage/{workshopId}";

#if VOICEHAUNT_STEAMWORKS
        public static bool IsAvailable => true;
#else
        public static bool IsAvailable => false;
#endif

#pragma warning disable CS0067 // Unused without Steamworks.NET
        /// <summary>Status text and progress (0-1, or -1 when unknown) while uploading.</summary>
        public event Action<string, float> StatusChanged;
        /// <summary>A new Workshop item was created; save its id right away, so a failed upload updates it next time.</summary>
        public event Action<ulong> ItemCreated;
        public event Action<WorkshopUploadResult> Finished;
#pragma warning restore CS0067

        public bool IsUploading { get; private set; }

        private static string StagingRoot => Path.Combine(MapBuilder.ProjectRoot, "Temp", "VoiceHauntWorkshop");

        public void Start(WorkshopUploadRequest request)
        {
            if (IsUploading)
                return;

#if VOICEHAUNT_STEAMWORKS
            IsUploading = true;
            this.request = request;
            result = new WorkshopUploadResult { WorkshopId = request.WorkshopId };

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Fail("Exit Play Mode to upload.");
                return;
            }

            try
            {
                stagingFolder = StageContent(request);
            }
            catch (Exception e)
            {
                Fail($"Couldn't prepare the files: {e.Message}");
                return;
            }

            EnsureAppIdFile();
            if (!SteamAPI.IsSteamRunning())
            {
                Fail("Steam isn't running. Start Steam, log in, and try again.");
                return;
            }

            var init = SteamAPI.InitEx(out var initError);
            if (init != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                Fail($"Couldn't connect to Steam: {initError} Make sure Voice Haunt is in your Steam library.");
                return;
            }
            isSteamInitialized = true;
            EditorApplication.update += Pump;

            if (request.WorkshopId == 0)
            {
                Report("Creating the Workshop item...", -1);
                createResult = CallResult<CreateItemResult_t>.Create(OnItemCreated);
                createResult.Set(SteamUGC.CreateItem(new AppId_t(ModSdk.SteamAppId), EWorkshopFileType.k_EWorkshopFileTypeCommunity));
            }
            else
                SubmitUpdate(new PublishedFileId_t(request.WorkshopId));
#else
            Finished?.Invoke(new WorkshopUploadResult { Error = "Install Steamworks.NET to upload to the Workshop." });
#endif
        }

#if VOICEHAUNT_STEAMWORKS
        private WorkshopUploadRequest request;
        private WorkshopUploadResult result;
        private string stagingFolder;
        private bool isSteamInitialized;
        private bool isSubmitting;
        /// <summary>True while Steam runs its callbacks: finishing then would shut Steam down from inside its own callback and crash.</summary>
        private bool isRunningCallbacks;
        private bool isFinishRequested;
        private UGCUpdateHandle_t updateHandle;
        private CallResult<CreateItemResult_t> createResult;
        private CallResult<SubmitItemUpdateResult_t> submitResult;

        private void OnItemCreated(CreateItemResult_t created, bool ioFailure)
        {
            if (ioFailure || created.m_eResult != EResult.k_EResultOK)
            {
                Fail(ioFailure ? "Lost the connection to Steam while creating the item." : $"Couldn't create the Workshop item: {Describe(created.m_eResult)}");
                return;
            }

            result.WorkshopId = created.m_nPublishedFileId.m_PublishedFileId;
            result.NeedsLegalAgreement |= created.m_bUserNeedsToAcceptWorkshopLegalAgreement;
            ItemCreated?.Invoke(result.WorkshopId);

            SubmitUpdate(created.m_nPublishedFileId);
        }

        private void SubmitUpdate(PublishedFileId_t workshopId)
        {
            var manifest = request.Manifest;
            updateHandle = SteamUGC.StartItemUpdate(new AppId_t(ModSdk.SteamAppId), workshopId);

            SteamUGC.SetItemTitle(updateHandle, Truncate(manifest.title, 128));
            SteamUGC.SetItemDescription(updateHandle, Truncate(string.IsNullOrWhiteSpace(manifest.description) ? "A map for Voice Haunt." : manifest.description, 8000));
            SteamUGC.SetItemTags(updateHandle, new[] { ModSdk.WorkshopMapTag });
            SteamUGC.SetItemContent(updateHandle, stagingFolder);

            var visibility = request.Visibility == WorkshopVisibility.KeepCurrent && request.WorkshopId == 0 ? WorkshopVisibility.Private : request.Visibility;
            if (visibility != WorkshopVisibility.KeepCurrent)
                SteamUGC.SetItemVisibility(updateHandle, ToSteam(visibility));

            var preview = string.IsNullOrEmpty(manifest.previewImage) ? null : Path.Combine(request.BuildFolder, manifest.previewImage);
            if (preview != null && File.Exists(preview))
                SteamUGC.SetItemPreview(updateHandle, Path.GetFullPath(preview));

            // Readable without downloading the map: the lobby compares these
            SetKeyValueTag("mapId", manifest.id);
            SetKeyValueTag("sdkVersion", manifest.sdkVersion);
            if (manifest.builds.Count > 0)
                SetKeyValueTag("contentHash", manifest.builds[0].contentHash);

            Report("Uploading...", 0);
            isSubmitting = true;
            submitResult = CallResult<SubmitItemUpdateResult_t>.Create(OnUpdateSubmitted);
            submitResult.Set(SteamUGC.SubmitItemUpdate(updateHandle, string.IsNullOrWhiteSpace(request.ChangeNote) ? null : request.ChangeNote));
        }

        private void OnUpdateSubmitted(SubmitItemUpdateResult_t submitted, bool ioFailure)
        {
            isSubmitting = false;
            result.NeedsLegalAgreement |= submitted.m_bUserNeedsToAcceptWorkshopLegalAgreement;

            if (ioFailure || submitted.m_eResult != EResult.k_EResultOK)
            {
                Fail(ioFailure ? "Lost the connection to Steam while uploading." : $"The upload failed: {Describe(submitted.m_eResult)}");
                return;
            }

            result.Success = true;
            Finish();
        }

        private void Pump()
        {
            if (!isSteamInitialized)
                return;

            isRunningCallbacks = true;
            try
            {
                SteamAPI.RunCallbacks();
            }
            finally
            {
                isRunningCallbacks = false;
            }

            // Finish (dispose call results, shut Steam down) only now that Steam's callback loop has returned
            if (isFinishRequested)
            {
                isFinishRequested = false;
                Finish();
                return;
            }

            if (!isSubmitting)
                return;

            var status = SteamUGC.GetItemUpdateProgress(updateHandle, out var processed, out var total);
            var progress = total > 0 ? (float)processed / total : -1;
            switch (status)
            {
                case EItemUpdateStatus.k_EItemUpdateStatusPreparingConfig:
                    Report("Preparing...", -1);
                    break;
                case EItemUpdateStatus.k_EItemUpdateStatusPreparingContent:
                    Report("Preparing the files...", progress);
                    break;
                case EItemUpdateStatus.k_EItemUpdateStatusUploadingContent:
                    Report(total > 0 ? $"Uploading {FormatSize(processed)} / {FormatSize(total)}" : "Uploading...", progress);
                    break;
                case EItemUpdateStatus.k_EItemUpdateStatusUploadingPreviewFile:
                    Report("Uploading the preview image...", -1);
                    break;
                case EItemUpdateStatus.k_EItemUpdateStatusCommittingChanges:
                    Report("Finishing up...", 1);
                    break;
            }
        }

        private void SetKeyValueTag(string key, string value)
        {
            if (string.IsNullOrEmpty(value))
                return;
            SteamUGC.RemoveItemKeyValueTags(updateHandle, key);
            SteamUGC.AddItemKeyValueTag(updateHandle, key, value);
        }

        private void Fail(string error)
        {
            result.Error = error;
            Finish();
        }

        private void Finish()
        {
            if (isRunningCallbacks)
            {
                isFinishRequested = true;
                return;
            }

            EditorApplication.update -= Pump;
            isSubmitting = false;
            createResult?.Dispose();
            submitResult?.Dispose();
            createResult = null;
            submitResult = null;

            if (isSteamInitialized)
            {
                SteamAPI.Shutdown();
                isSteamInitialized = false;
            }

            try
            {
                if (stagingFolder != null && Directory.Exists(stagingFolder))
                    Directory.Delete(stagingFolder, true);
            }
            catch (Exception)
            {
                // Temp is cleared when Unity closes anyway
            }

            IsUploading = false;
            Finished?.Invoke(result);
        }

        private void Report(string message, float progress) => StatusChanged?.Invoke(message, progress);

        /// <summary>Copies only what players need (map.json, the preview and the platform builds), so logs never end up on the Workshop.</summary>
        private static string StageContent(WorkshopUploadRequest request)
        {
            var folder = Path.Combine(StagingRoot, request.Manifest.id);
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            File.Copy(Path.Combine(request.BuildFolder, MapManifest.FileName), Path.Combine(folder, MapManifest.FileName));
            if (!string.IsNullOrEmpty(request.Manifest.previewImage))
            {
                var preview = Path.Combine(request.BuildFolder, request.Manifest.previewImage);
                if (File.Exists(preview))
                    File.Copy(preview, Path.Combine(folder, request.Manifest.previewImage));
            }

            foreach (var build in request.Manifest.builds)
                CopyFolder(Path.Combine(request.BuildFolder, build.buildTarget), Path.Combine(folder, build.buildTarget));

            return Path.GetFullPath(folder);
        }

        private static void CopyFolder(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            foreach (var directory in Directory.GetDirectories(source))
                CopyFolder(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        /// <summary>Steam reads the app id from steam_appid.txt in the project folder when it starts inside the editor.</summary>
        private static void EnsureAppIdFile()
        {
            var path = Path.Combine(MapBuilder.ProjectRoot, "steam_appid.txt");
            var appId = ModSdk.SteamAppId.ToString();
            if (!File.Exists(path) || File.ReadAllText(path).Trim() != appId)
                File.WriteAllText(path, appId);
        }

        private static ERemoteStoragePublishedFileVisibility ToSteam(WorkshopVisibility visibility) => visibility switch
        {
            WorkshopVisibility.FriendsOnly => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly,
            WorkshopVisibility.Unlisted => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted,
            WorkshopVisibility.Private => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate,
            _ => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic,
        };

        private string Describe(EResult steamResult)
        {
            switch (steamResult)
            {
                case EResult.k_EResultNotLoggedOn:
                    return "you're not logged in to Steam.";
                case EResult.k_EResultTimeout:
                    return "Steam timed out. Try again.";
                case EResult.k_EResultServiceUnavailable:
                case EResult.k_EResultBusy:
                    return "the Workshop is unavailable right now. Try again later.";
                case EResult.k_EResultInsufficientPrivilege:
                case EResult.k_EResultBanned:
                    return "your Steam account isn't allowed to upload to the Workshop right now.";
                case EResult.k_EResultAccessDenied:
                    result.ItemUnavailable = request.WorkshopId != 0;
                    return request.WorkshopId != 0
                        ? "this Workshop item belongs to another Steam account. Upload it as a new item instead."
                        : "Steam denied access. Make sure Voice Haunt is in your Steam library.";
                case EResult.k_EResultFileNotFound:
                    result.ItemUnavailable = request.WorkshopId != 0;
                    return request.WorkshopId != 0
                        ? "this Workshop item doesn't exist anymore. Upload it as a new item instead."
                        : "Steam couldn't find the map's files.";
                case EResult.k_EResultLimitExceeded:
                    return "you're over your Steam Cloud storage limit, or the preview image is larger than 1 MB.";
                case EResult.k_EResultInvalidParam:
                    return "Steam rejected the item's title, description or files.";
                case EResult.k_EResultLockingFailed:
                    return "Steam couldn't lock the item. Try again.";
                default:
                    return $"Steam returned {steamResult}.";
            }
        }

        private static string Truncate(string text, int length) => string.IsNullOrEmpty(text) || text.Length <= length ? text ?? string.Empty : text.Substring(0, length);

        private static string FormatSize(ulong bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024f * 1024):0.0} MB" : $"{bytes / 1024f:0} KB";
#endif
    }
}
