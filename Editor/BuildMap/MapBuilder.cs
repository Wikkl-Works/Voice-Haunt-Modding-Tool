using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace VoiceHunt.Modding.EditorTools
{
    public class MapBuildResult
    {
        public bool Success;
        public string Error;
        public string OutputFolder;
        public MapManifest Manifest;
        public long SizeBytes;
        public int FileCount;
        public TimeSpan Duration;

        public static MapBuildResult Failed(string error) => new() { Error = error };
    }

    /// <summary>
    /// Builds a map scene into a folder the game (and later the Workshop) can use:
    /// <c>map.json</c>, <c>preview.jpg</c> and a folder per platform with the Addressables catalog and bundles.
    /// </summary>
    public static class MapBuilder
    {
        public const BuildTarget Target = BuildTarget.StandaloneWindows64;
        public const string TargetDisplayName = "Windows (64-bit)";

        private const string BuildPathVariable = "VoiceHaunt.MapBuildPath";
        private const string LoadPathVariable = "VoiceHaunt.MapLoadPath";
        /// <summary>Evaluated by Addressables when the game loads the map: the game sets ModPaths.Root to the map's folder.</summary>
        private const string RuntimeLoadPath = "{VoiceHunt.Modding.ModPaths.Root}/[BuildTarget]";
        private const string CatalogName = "map";
        private const int PreviewMaxWidth = 1024;
        public const string BuildLogFileName = "build-log.txt";

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        public static string DefaultOutputFolder(MapInfo mapInfo) => Path.Combine(ProjectRoot, "MapBuilds", mapInfo.id);

        public static string GroupName(MapInfo mapInfo) => $"Voice Haunt Map {mapInfo.id}";

        public static string SceneAddress(MapInfo mapInfo) => $"{mapInfo.id}/scene";

        public static MapBuildResult Build(MapSceneInfo info, string outputFolder)
        {
            // Everything logged during the build goes to build-log.txt in the output folder, and the first error into the result
            var log = new StringBuilder();
            string firstError = null;
            void OnLog(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Log)
                    return;
                lock (log)
                {
                    log.AppendLine($"[{type}] {message}");
                    if (!string.IsNullOrWhiteSpace(stackTrace))
                        log.AppendLine(stackTrace.TrimEnd());
                    log.AppendLine();
                }
                if (firstError == null && type is LogType.Error or LogType.Exception or LogType.Assert)
                    firstError = message;
            }

            // Addressables catches its own exceptions and only logs their message: record where each one was thrown
            var thrown = 0;
            void OnFirstChanceException(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args)
            {
                if (args.Exception is not (NullReferenceException or ArgumentException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException))
                    return;
                var stack = new StackTrace(1, true).ToString().TrimEnd();
                lock (log)
                {
                    if (thrown++ > 20)
                        return;
                    log.AppendLine($"[Thrown] {args.Exception.GetType().Name}: {args.Exception.Message}");
                    log.AppendLine(stack);
                    log.AppendLine();
                }
            }

            MapBuildResult result;
            Application.logMessageReceived += OnLog;
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
            try
            {
                result = BuildInternal(info, outputFolder);
            }
            catch (Exception e)
            {
                OnLog(e.Message, e.StackTrace, LogType.Exception);
                result = MapBuildResult.Failed($"Build failed: {e.Message}");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                AppDomain.CurrentDomain.FirstChanceException -= OnFirstChanceException;
            }

            if (!result.Success && firstError != null && !result.Error.Contains(firstError))
                result.Error += $"\nFirst error: {firstError}";

            try
            {
                if (!string.IsNullOrWhiteSpace(outputFolder) && Directory.Exists(outputFolder))
                {
                    var logPath = Path.Combine(outputFolder, BuildLogFileName);
                    if (log.Length > 0)
                        File.WriteAllText(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {(result.Success ? "Succeeded" : "Failed: " + result.Error)}\n\n{log}");
                    else
                        File.Delete(logPath);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Voice Haunt] Couldn't write the build log: {e.Message}");
            }

            return result;
        }

        private static MapBuildResult BuildInternal(MapSceneInfo info, string outputFolder)
        {
            var stopwatch = Stopwatch.StartNew();
            var mapInfo = info.MapInfo;

            if (mapInfo == null)
                return MapBuildResult.Failed("The scene has no Map Info.");
            if (EditorUserBuildSettings.activeBuildTarget != Target)
                return MapBuildResult.Failed($"Switch the platform to {TargetDisplayName} first.");
            if (string.IsNullOrWhiteSpace(outputFolder))
                return MapBuildResult.Failed("Choose an output folder.");

            // Props with Automatic Timing get their place in the sound cycle; saved with the scene below
            PropTimingSolver.ApplyAutomaticTimings(info.Props);

            if (info.Scene.isDirty && !EditorSceneManager.SaveScene(info.Scene))
                return MapBuildResult.Failed("Couldn't save the scene.");

            outputFolder = Path.GetFullPath(outputFolder);
            var platformFolder = Path.Combine(outputFolder, Target.ToString());
            try
            {
                Directory.CreateDirectory(outputFolder);
                if (Directory.Exists(platformFolder))
                    Directory.Delete(platformFolder, true);
                File.Delete(Path.Combine(outputFolder, MapManifest.FileName));
                File.Delete(Path.Combine(outputFolder, MapManifest.PreviewFileName));
            }
            catch (Exception e)
            {
                return MapBuildResult.Failed($"Couldn't clear the output folder: {e.Message}");
            }

            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var restoreContentState = SnapshotContentState(settings);
            var restoreSettings = SnapshotSettings(settings);
            var restoreGroups = ExcludeOtherGroups(settings, GroupName(mapInfo));
            try
            {
                ConfigureSettings(settings, mapInfo, outputFolder);
                var group = ConfigureGroup(settings, info);

                // The shared shader and script bundles go to the default group's build path, so make that this map's group
                settings.DefaultGroup = group;

                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();

                AddressableAssetSettings.BuildPlayerContent(out var buildResult);
                if (!string.IsNullOrEmpty(buildResult.Error))
                    return MapBuildResult.Failed($"Addressables build failed: {buildResult.Error}");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return MapBuildResult.Failed($"Build failed: {e.Message}");
            }
            finally
            {
                // Put the project's Addressables settings back and remove the map's group, so building a map never changes
                // the project (nothing to commit) or how it builds. The map's scene and Map Info hold everything needed.
                restoreGroups();
                restoreSettings();
                RemoveTemporaryAssets(settings, GroupName(mapInfo));
                restoreContentState();
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }

            var catalog = Directory.Exists(platformFolder)
                ? Directory.GetFiles(platformFolder, $"catalog_{CatalogName}.*").FirstOrDefault(path => path.EndsWith(".bin") || path.EndsWith(".json"))
                : null;
            if (catalog == null)
                return MapBuildResult.Failed($"The build finished, but no catalog was written to {platformFolder}. Check the Console for Addressables errors.");

            var files = Directory.GetFiles(platformFolder, "*", SearchOption.AllDirectories);
            var sizeBytes = files.Sum(file => new FileInfo(file).Length);

            var manifest = new MapManifest
            {
                id = mapInfo.id,
                title = mapInfo.title,
                description = mapInfo.description,
                minPlayers = mapInfo.minPlayers,
                maxPlayers = mapInfo.maxPlayers,
                propCount = info.Props.Count,
                spawnPointCount = info.SpawnPointCount,
                sceneAddress = SceneAddress(mapInfo),
                sdkVersion = SdkPackage.Version,
                unityVersion = Application.unityVersion,
                builtAt = DateTime.UtcNow.ToString("o"),
                builds =
                {
                    new MapManifestBuild
                    {
                        buildTarget = Target.ToString(),
                        catalog = RelativePath(outputFolder, catalog),
                        contentHash = ContentHash(platformFolder, files),
                        sizeBytes = sizeBytes,
                    },
                },
            };

            if (mapInfo.previewImage != null)
            {
                try
                {
                    WritePreview(mapInfo.previewImage, Path.Combine(outputFolder, MapManifest.PreviewFileName));
                    manifest.previewImage = MapManifest.PreviewFileName;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Voice Haunt] Couldn't write the preview image: {e.Message}");
                }
            }

            File.WriteAllText(Path.Combine(outputFolder, MapManifest.FileName), manifest.ToJson());

            return new MapBuildResult
            {
                Success = true,
                OutputFolder = outputFolder,
                Manifest = manifest,
                SizeBytes = sizeBytes,
                FileCount = files.Length,
                Duration = stopwatch.Elapsed,
            };
        }

        private static void ConfigureSettings(AddressableAssetSettings settings, MapInfo mapInfo, string outputFolder)
        {
            var profiles = settings.profileSettings;
            var variables = profiles.GetVariableNames();
            if (!variables.Contains(BuildPathVariable))
                profiles.CreateValue(BuildPathVariable, string.Empty);
            if (!variables.Contains(LoadPathVariable))
                profiles.CreateValue(LoadPathVariable, string.Empty);

            profiles.SetValue(settings.activeProfileId, BuildPathVariable, outputFolder.Replace('\\', '/') + "/[BuildTarget]");
            profiles.SetValue(settings.activeProfileId, LoadPathVariable, RuntimeLoadPath);

            // The catalog goes next to the bundles, so the whole map is one folder
            settings.BuildRemoteCatalog = true;
            settings.RemoteCatalogBuildPath.SetVariableByName(settings, BuildPathVariable);
            settings.RemoteCatalogLoadPath.SetVariableByName(settings, LoadPathVariable);
            settings.OverridePlayerVersion = CatalogName;

            // Unique names per map, so two maps (or a map and the game) never ship bundles with the same name
            var prefix = $"vh-{mapInfo.id}";
            settings.BuiltInBundleNaming = BuiltInBundleNaming.Custom;
            settings.BuiltInBundleCustomNaming = prefix;
            settings.MonoScriptBundleNaming = MonoScriptBundleNaming.Custom;
            settings.MonoScriptBundleCustomNaming = prefix;
        }

        private static AddressableAssetGroup ConfigureGroup(AddressableAssetSettings settings, MapSceneInfo info)
        {
            var mapInfo = info.MapInfo;
            var groupName = GroupName(mapInfo);
            var group = settings.FindGroup(groupName)
                ?? settings.CreateGroup(groupName, false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));

            var schema = group.GetSchema<BundledAssetGroupSchema>() ?? group.AddSchema<BundledAssetGroupSchema>();
            schema.IncludeInBuild = true;
            schema.BuildPath.SetVariableByName(settings, BuildPathVariable);
            schema.LoadPath.SetVariableByName(settings, LoadPathVariable);
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
            schema.Compression = BundledAssetGroupSchema.BundleCompressionMode.LZ4;
            schema.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.AppendHash;
            schema.UseAssetBundleCrc = true;

            // Only the map scene; everything it uses comes along as a dependency
            var sceneGuid = AssetDatabase.AssetPathToGUID(info.Scene.path);
            foreach (var entry in group.entries.Where(entry => entry.guid != sceneGuid).ToList())
                group.RemoveAssetEntry(entry);

            var sceneEntry = settings.CreateOrMoveEntry(sceneGuid, group);
            sceneEntry.SetAddress(SceneAddress(mapInfo));
            return group;
        }

        private static void RemoveTemporaryAssets(AddressableAssetSettings settings, string groupName)
        {
            var group = settings.FindGroup(groupName);
            if (group != null)
                settings.RemoveGroup(group);

            foreach (var variable in new[] { BuildPathVariable, LoadPathVariable })
            {
                var data = settings.profileSettings.GetProfileDataByName(variable);
                if (data != null)
                    settings.profileSettings.RemoveValue(data.Id);
            }
        }

        /// <summary>
        /// Addressables rewrites the project's content state file on every build; returns how to put back the project's own
        /// (or remove it when the project had none).
        /// </summary>
        private static Action SnapshotContentState(AddressableAssetSettings settings)
        {
            string path;
            try
            {
                path = ContentUpdateScript.GetContentStateDataPath(false, settings);
            }
            catch (Exception)
            {
                return () => { };
            }
            if (string.IsNullOrEmpty(path))
                return () => { };

            var fullPath = Path.GetFullPath(path);
            var folder = Path.GetDirectoryName(fullPath);
            var folderExisted = Directory.Exists(folder);
            var backup = File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null;

            return () =>
            {
                try
                {
                    if (backup != null)
                    {
                        File.WriteAllBytes(fullPath, backup);
                        return;
                    }

                    var assetPath = ToAssetPath(fullPath);
                    if (assetPath != null)
                        AssetDatabase.DeleteAsset(assetPath);
                    else
                        File.Delete(fullPath);

                    if (!folderExisted && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                    {
                        var folderAssetPath = ToAssetPath(folder);
                        if (folderAssetPath != null)
                            AssetDatabase.DeleteAsset(folderAssetPath);
                        else
                            Directory.Delete(folder);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Voice Haunt] Couldn't restore {fullPath}: {e.Message}");
                }
            };
        }

        /// <summary>The project-relative asset path for a file under Assets/, or null.</summary>
        private static string ToAssetPath(string fullPath)
        {
            var relative = RelativePath(ProjectRoot, fullPath);
            return relative.StartsWith("Assets/", StringComparison.Ordinal) ? relative : null;
        }

        /// <summary>Remembers every project-wide setting <see cref="ConfigureSettings"/> and the build change; returns how to restore them.</summary>
        private static Action SnapshotSettings(AddressableAssetSettings settings)
        {
            var defaultGroup = settings.DefaultGroup;
            var buildRemoteCatalog = settings.BuildRemoteCatalog;
            var remoteCatalogBuildPath = settings.RemoteCatalogBuildPath.Id;
            var remoteCatalogLoadPath = settings.RemoteCatalogLoadPath.Id;
            var overridePlayerVersion = settings.OverridePlayerVersion;
            var builtInBundleNaming = settings.BuiltInBundleNaming;
            var builtInBundleCustomNaming = settings.BuiltInBundleCustomNaming;
            var monoScriptBundleNaming = settings.MonoScriptBundleNaming;
            var monoScriptBundleCustomNaming = settings.MonoScriptBundleCustomNaming;

            return () =>
            {
                if (defaultGroup != null)
                    settings.DefaultGroup = defaultGroup;
                settings.BuildRemoteCatalog = buildRemoteCatalog;
                RestoreProfileReference(settings, settings.RemoteCatalogBuildPath, "m_RemoteCatalogBuildPath", remoteCatalogBuildPath);
                RestoreProfileReference(settings, settings.RemoteCatalogLoadPath, "m_RemoteCatalogLoadPath", remoteCatalogLoadPath);
                settings.OverridePlayerVersion = overridePlayerVersion;
                settings.BuiltInBundleNaming = builtInBundleNaming;
                settings.BuiltInBundleCustomNaming = builtInBundleCustomNaming;
                settings.MonoScriptBundleNaming = monoScriptBundleNaming;
                settings.MonoScriptBundleCustomNaming = monoScriptBundleCustomNaming;
            };
        }

        /// <summary>Leaves only this map's group in the build; returns how to put the other groups back.</summary>
        private static Action ExcludeOtherGroups(AddressableAssetSettings settings, string groupName)
        {
            var bundled = new List<(BundledAssetGroupSchema schema, bool include)>();
            var playerData = new List<(PlayerDataGroupSchema schema, bool resources, bool scenes)>();

            foreach (var group in settings.groups)
            {
                if (group == null || group.Name == groupName)
                    continue;

                var bundledSchema = group.GetSchema<BundledAssetGroupSchema>();
                if (bundledSchema != null)
                {
                    bundled.Add((bundledSchema, bundledSchema.IncludeInBuild));
                    bundledSchema.IncludeInBuild = false;
                }

                var playerDataSchema = group.GetSchema<PlayerDataGroupSchema>();
                if (playerDataSchema != null)
                {
                    playerData.Add((playerDataSchema, playerDataSchema.IncludeResourcesFolders, playerDataSchema.IncludeBuildSettingsScenes));
                    playerDataSchema.IncludeResourcesFolders = false;
                    playerDataSchema.IncludeBuildSettingsScenes = false;
                }
            }

            return () =>
            {
                foreach (var (schema, include) in bundled)
                    schema.IncludeInBuild = include;
                foreach (var (schema, resources, scenes) in playerData)
                {
                    schema.IncludeResourcesFolders = resources;
                    schema.IncludeBuildSettingsScenes = scenes;
                }
            };
        }

        private static void RestoreProfileReference(AddressableAssetSettings settings, ProfileValueReference reference, string propertyName, string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                reference.SetVariableById(settings, id);
                return;
            }

            // It wasn't set before; SetVariableById can't clear it, so clear the serialized id
            var serializedSettings = new SerializedObject(settings);
            var property = serializedSettings.FindProperty($"{propertyName}.m_Id");
            if (property == null)
                return;
            property.stringValue = string.Empty;
            serializedSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static string ContentHash(string folder, IEnumerable<string> files)
        {
            using var sha = SHA256.Create();
            foreach (var file in files.Select(file => RelativePath(folder, file)).OrderBy(path => path, StringComparer.Ordinal))
            {
                var nameBytes = Encoding.UTF8.GetBytes(file);
                sha.TransformBlock(nameBytes, 0, nameBytes.Length, null, 0);
                var bytes = File.ReadAllBytes(Path.Combine(folder, file));
                sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", string.Empty).ToLowerInvariant();
        }

        /// <summary>Writes the preview as a JPG of at most <see cref="PreviewMaxWidth"/> wide (the Workshop wants previews under 1 MB).</summary>
        private static void WritePreview(Texture2D source, string path)
        {
            var width = Mathf.Min(PreviewMaxWidth, source.width);
            var height = Mathf.Max(1, Mathf.RoundToInt(source.height * (width / (float)source.width)));

            var renderTexture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var copy = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(source, renderTexture);
                RenderTexture.active = renderTexture;
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                copy.Apply();
                File.WriteAllBytes(path, copy.EncodeToJPG(90));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(renderTexture);
                Object.DestroyImmediate(copy);
            }
        }

        private static string RelativePath(string folder, string path)
        {
            return Path.GetRelativePath(folder, path).Replace('\\', '/');
        }
    }
}
