using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>Voice Haunt → Build Map: map details, checks and the Addressables build, in three steps.</summary>
    public class BuildMapWindow : EditorWindow
    {
        private const string LayoutPath = "Packages/com.wikkl.voicehaunt.modding/Editor/BuildMap/BuildMapWindow.uxml";
        private const string OutputPrefsKey = "VoiceHaunt.BuildMap.Output.";
        private const string VisibilityPrefsKey = "VoiceHaunt.BuildMap.Visibility.";
        private const string AgreementPrefsKey = "VoiceHaunt.BuildMap.NeedsAgreement.";
        private const string HiddenClass = "bm-hidden";

        private Label sceneLabel;
        private Label sdkVersionLabel;
        private VisualElement detailsBody;
        private VisualElement checksSummary;
        private VisualElement checksList;
        private Label platformLabel;
        private Button switchPlatformButton;
        private TextField outputField;
        private Button buildButton;
        private Label buildStatus;
        private VisualElement resultPanel;
        private Label resultSummary;
        private Label resultPath;

        private VisualElement steamworksMissing;
        private Button installSteamworksButton;
        private VisualElement workshopPanel;
        private Label workshopItemLabel;
        private Button openItemButton;
        private Button newItemButton;
        private Label uploadBuildLabel;
        private EnumField visibilityField;
        private TextField changeNotesField;
        private Button uploadButton;
        private VisualElement uploadProgress;
        private VisualElement uploadProgressFill;
        private Label uploadStatus;
        private VisualElement uploadResult;
        private Button openWorkshopButton;
        private Button legalAgreementButton;
        private Button uploadAsNewButton;

        private MapSceneInfo info;
        private List<MapCheck> checks = new();
        private MapInfo shownMapInfo;
        private Image previewImage;
        private Label mapIdLabel;
        private bool isBuilding;
        private bool isRefreshQueued;
        private string lastBuildFolder;

        private readonly WorkshopUploader uploader = new();
        private MapManifest builtManifest;
        private string visibilityMapId;
        private string uploadingMapId;
        private ulong uploadedWorkshopId;

        [MenuItem("Voice Haunt/Build Map", priority = 0)]
        public static void Open()
        {
            var window = GetWindow<BuildMapWindow>();
            window.titleContent = new GUIContent("Build Map");
            window.minSize = new Vector2(420, 520);
        }

        private void OnEnable()
        {
            EditorApplication.hierarchyChanged += QueueRefresh;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            EditorSceneManager.sceneSaved += OnSceneSaved;
            Undo.undoRedoPerformed += QueueRefresh;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            uploader.StatusChanged += OnUploadStatus;
            uploader.ItemCreated += OnWorkshopItemCreated;
            uploader.Finished += OnUploadFinished;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= QueueRefresh;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
            EditorSceneManager.sceneSaved -= OnSceneSaved;
            Undo.undoRedoPerformed -= QueueRefresh;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            uploader.StatusChanged -= OnUploadStatus;
            uploader.ItemCreated -= OnWorkshopItemCreated;
            uploader.Finished -= OnUploadFinished;
        }

        private void OnPlayModeChanged(PlayModeStateChange change) => QueueRefresh();

        private void OnFocus() => QueueRefresh();

        private void OnActiveSceneChanged(Scene previous, Scene current) => QueueRefresh();

        private void OnSceneSaved(Scene scene) => QueueRefresh();

        public void CreateGUI()
        {
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(LayoutPath);
            if (layout == null)
            {
                rootVisualElement.Add(new HelpBox($"Couldn't load {LayoutPath}. Reimport the Voice Haunt Map SDK package.", HelpBoxMessageType.Error));
                return;
            }
            layout.CloneTree(rootVisualElement);

            var root = rootVisualElement;
            sceneLabel = root.Q<Label>("sceneLabel");
            sdkVersionLabel = root.Q<Label>("sdkVersionLabel");
            detailsBody = root.Q("detailsBody");
            checksSummary = root.Q("checksSummary");
            checksList = root.Q("checksList");
            platformLabel = root.Q<Label>("platformLabel");
            switchPlatformButton = root.Q<Button>("switchPlatformButton");
            outputField = root.Q<TextField>("outputField");
            buildButton = root.Q<Button>("buildButton");
            buildStatus = root.Q<Label>("buildStatus");
            resultPanel = root.Q("resultPanel");
            resultSummary = root.Q<Label>("resultSummary");
            resultPath = root.Q<Label>("resultPath");

            sdkVersionLabel.text = $"SDK {SdkPackage.Version ?? "?"}";
            platformLabel.text = MapBuilder.TargetDisplayName;

            root.Q<Button>("recheckButton").clicked += Refresh;
            switchPlatformButton.clicked += SwitchPlatform;
            root.Q<Button>("browseButton").clicked += BrowseOutputFolder;
            outputField.RegisterValueChangedCallback(evt => SaveOutputFolder(evt.newValue));
            buildButton.clicked += BuildMap;
            root.Q<Button>("openFolderButton").clicked += () => EditorUtility.RevealInFinder(Path.Combine(lastBuildFolder, MapManifest.FileName));
            root.Q<Button>("copyPathButton").clicked += () => EditorGUIUtility.systemCopyBuffer = lastBuildFolder;

            steamworksMissing = root.Q("steamworksMissing");
            installSteamworksButton = root.Q<Button>("installSteamworksButton");
            workshopPanel = root.Q("workshopPanel");
            workshopItemLabel = root.Q<Label>("workshopItemLabel");
            openItemButton = root.Q<Button>("openItemButton");
            newItemButton = root.Q<Button>("newItemButton");
            uploadBuildLabel = root.Q<Label>("uploadBuildLabel");
            changeNotesField = root.Q<TextField>("changeNotesField");
            uploadButton = root.Q<Button>("uploadButton");
            uploadProgress = root.Q("uploadProgress");
            uploadProgressFill = root.Q("uploadProgressFill");
            uploadStatus = root.Q<Label>("uploadStatus");
            uploadResult = root.Q("uploadResult");
            openWorkshopButton = root.Q<Button>("openWorkshopButton");
            legalAgreementButton = root.Q<Button>("legalAgreementButton");
            uploadAsNewButton = root.Q<Button>("uploadAsNewButton");

            visibilityField = new EnumField(WorkshopVisibility.KeepCurrent);
            visibilityField.AddToClassList("bm-row__value");
            visibilityField.tooltip = "Who can see the map on the Workshop. Upload as Private first to test it.";
            visibilityField.RegisterValueChangedCallback(evt => SaveVisibility((WorkshopVisibility)evt.newValue));
            root.Q("visibilityRow").Add(visibilityField);

            installSteamworksButton.clicked += InstallSteamworks;
            openItemButton.clicked += () => Application.OpenURL(WorkshopUploader.ItemUrl(info.MapInfo.workshopId));
            newItemButton.clicked += UploadAsNewItem;
            uploadAsNewButton.clicked += UploadAsNewItem;
            uploadButton.clicked += UploadToWorkshop;
            openWorkshopButton.clicked += () => Application.OpenURL(WorkshopUploader.ItemUrl(uploadedWorkshopId));
            legalAgreementButton.clicked += () => Application.OpenURL(WorkshopUploader.ItemUrl(uploadedWorkshopId));

            Refresh();
        }

        private void QueueRefresh()
        {
            if (isRefreshQueued || sceneLabel == null)
                return;

            isRefreshQueued = true;
            rootVisualElement.schedule.Execute(() =>
            {
                isRefreshQueued = false;
                Refresh();
            }).ExecuteLater(250);
        }

        private void Refresh()
        {
            if (sceneLabel == null || isBuilding)
                return;

            var scene = SceneManager.GetActiveScene();
            checks = MapValidator.Run(scene, out info);

            sceneLabel.text = string.IsNullOrEmpty(scene.path) ? "Untitled scene" : scene.path;
            RefreshDetails();
            RefreshChecks();
            RefreshBuild();
            RefreshUpload();
        }

        // ---------- 1. Map details ----------

        private void RefreshDetails()
        {
            var mapInfo = info.MapInfo;
            if (mapInfo != null && mapInfo == shownMapInfo)
            {
                UpdateMapDetails();
                return;
            }

            // Only rebuilt when the Map Info itself changes, so editing a field never loses focus
            shownMapInfo = mapInfo;
            detailsBody.Clear();
            previewImage = null;
            mapIdLabel = null;

            if (mapInfo == null)
            {
                var empty = new VisualElement();
                empty.AddToClassList("bm-empty");

                var text = new Label("This scene has no Map Info yet. It holds the title, description and preview image players see in the map list.");
                text.AddToClassList("bm-empty__text");
                empty.Add(text);
                empty.Add(new Button(AddMapInfo) { text = "Add Map Info" });

                detailsBody.Add(empty);
                return;
            }

            detailsBody.Add(new InspectorElement(mapInfo));

            var idRow = new VisualElement();
            idRow.AddToClassList("bm-row");
            var idLabel = new Label("Map ID");
            idLabel.AddToClassList("bm-row__label");
            mapIdLabel = new Label();
            mapIdLabel.AddToClassList("bm-row__value");
            mapIdLabel.selection.isSelectable = true;
            var newIdButton = new Button(GiveNewId) { text = "New ID", tooltip = "Use this when you copied another map's scene: two maps must never share an ID." };
            newIdButton.AddToClassList("bm-row__button");
            idRow.Add(idLabel);
            idRow.Add(mapIdLabel);
            idRow.Add(newIdButton);
            detailsBody.Add(idRow);

            previewImage = new Image { scaleMode = ScaleMode.ScaleToFit };
            previewImage.AddToClassList("bm-preview");
            detailsBody.Add(previewImage);

            // Tracked on a child, so the tracker goes away with it when the details are rebuilt
            idRow.TrackSerializedObjectValue(new SerializedObject(mapInfo), _ =>
            {
                UpdateMapDetails();
                QueueRefresh();
            });

            UpdateMapDetails();
        }

        private void UpdateMapDetails()
        {
            if (shownMapInfo == null)
                return;

            if (mapIdLabel != null)
                mapIdLabel.text = shownMapInfo.id;

            if (previewImage != null)
            {
                previewImage.image = shownMapInfo.previewImage;
                previewImage.EnableInClassList(HiddenClass, shownMapInfo.previewImage == null);
            }
        }

        private void AddMapInfo()
        {
            var gameObject = new GameObject("Map Info", typeof(MapInfo));
            Undo.RegisterCreatedObjectUndo(gameObject, "Add Map Info");
            Selection.activeGameObject = gameObject;
            Refresh();
        }

        private void GiveNewId()
        {
            if (shownMapInfo == null)
                return;

            if (!EditorUtility.DisplayDialog("New map ID",
                    "Give this map a new ID?\n\nOnly do this for a copy of another map. Its next upload becomes a new Workshop item instead of an update of the old one.",
                    "New ID", "Cancel"))
                return;

            Undo.RecordObject(shownMapInfo, "New map ID");
            shownMapInfo.id = Guid.NewGuid().ToString("N");
            EditorUtility.SetDirty(shownMapInfo);
            EditorSceneManager.MarkSceneDirty(shownMapInfo.gameObject.scene);
            Refresh();
        }

        // ---------- 2. Checks ----------

        private void RefreshChecks()
        {
            checksSummary.Clear();
            checksList.Clear();

            var errors = checks.Count(check => check.Severity == CheckSeverity.Error);
            var warnings = checks.Count(check => check.Severity == CheckSeverity.Warning);

            if (errors > 0)
                checksSummary.Add(SummaryChip(errors == 1 ? "1 error" : $"{errors} errors", "bm-summary-chip--error"));
            if (warnings > 0)
                checksSummary.Add(SummaryChip(warnings == 1 ? "1 warning" : $"{warnings} warnings", "bm-summary-chip--warning"));
            if (errors == 0 && warnings == 0)
                checksSummary.Add(SummaryChip("Ready", "bm-summary-chip--ok"));

            if (errors == 0 && warnings == 0)
                checksList.Add(CheckRow(new MapCheck(CheckSeverity.Info, "Everything looks good."), "bm-check--ok"));

            foreach (var check in checks)
            {
                var modifier = check.Severity switch
                {
                    CheckSeverity.Error => "bm-check--error",
                    CheckSeverity.Warning => "bm-check--warning",
                    _ => null,
                };
                checksList.Add(CheckRow(check, modifier));
            }
        }

        private static Label SummaryChip(string text, string modifier)
        {
            var chip = new Label(text);
            chip.AddToClassList("bm-summary-chip");
            chip.AddToClassList(modifier);
            return chip;
        }

        private VisualElement CheckRow(MapCheck check, string modifier)
        {
            var row = new VisualElement();
            row.AddToClassList("bm-check");
            if (modifier != null)
                row.AddToClassList(modifier);

            var dot = new VisualElement();
            dot.AddToClassList("bm-check__dot");
            row.Add(dot);

            var message = new Label(check.Message);
            message.AddToClassList("bm-check__message");
            row.Add(message);

            if (check.Context != null)
            {
                var context = check.Context;
                var select = new Button(() =>
                {
                    Selection.activeObject = context;
                    EditorGUIUtility.PingObject(context);
                }) { text = "Select" };
                select.AddToClassList("bm-check__button");
                row.Add(select);
            }

            if (check.Fix != null)
            {
                var fix = check.Fix;
                var fixButton = new Button(() =>
                {
                    fix();
                    Refresh();
                }) { text = check.FixLabel ?? "Fix" };
                fixButton.AddToClassList("bm-check__button");
                row.Add(fixButton);
            }

            return row;
        }

        // ---------- 3. Build ----------

        private void RefreshBuild()
        {
            var isRightPlatform = EditorUserBuildSettings.activeBuildTarget == MapBuilder.Target;
            switchPlatformButton.EnableInClassList(HiddenClass, isRightPlatform);
            platformLabel.text = isRightPlatform
                ? MapBuilder.TargetDisplayName
                : $"{MapBuilder.TargetDisplayName} (currently {EditorUserBuildSettings.activeBuildTarget})";

            var mapInfo = info.MapInfo;
            if (mapInfo != null && !string.IsNullOrEmpty(mapInfo.id))
            {
                var saved = EditorPrefs.GetString(OutputPrefsKey + mapInfo.id, string.Empty);
                var folder = string.IsNullOrEmpty(saved) ? MapBuilder.DefaultOutputFolder(mapInfo) : saved;
                if (outputField.value != folder && outputField.focusController?.focusedElement != outputField)
                    outputField.SetValueWithoutNotify(folder);
            }

            var errors = checks.Count(check => check.Severity == CheckSeverity.Error);
            buildButton.SetEnabled(!isBuilding && errors == 0 && isRightPlatform && mapInfo != null);
            buildButton.text = isBuilding ? "Building..."
                : errors > 0 ? (errors == 1 ? "Fix 1 error to build" : $"Fix {errors} errors to build")
                : !isRightPlatform ? $"Switch to {MapBuilder.TargetDisplayName} to build"
                : "Build Map";
        }

        // ---------- 4. Upload to Workshop ----------

        private void RefreshUpload()
        {
            var isAvailable = WorkshopUploader.IsAvailable;
            steamworksMissing.EnableInClassList(HiddenClass, isAvailable);
            workshopPanel.EnableInClassList(HiddenClass, !isAvailable);
            if (!isAvailable)
                return;

            var mapInfo = info.MapInfo;
            var workshopId = mapInfo != null ? mapInfo.workshopId : 0;
            workshopItemLabel.text = workshopId == 0 ? "Not uploaded yet" : workshopId.ToString();
            openItemButton.EnableInClassList(HiddenClass, workshopId == 0);
            newItemButton.EnableInClassList(HiddenClass, workshopId == 0);

            if (workshopId != 0 && !uploader.IsUploading && EditorPrefs.GetBool(AgreementPrefsKey + workshopId, false))
            {
                workshopItemLabel.text += "  (hidden until you accept the Workshop agreement)";
                uploadedWorkshopId = workshopId;
                uploadResult.RemoveFromClassList(HiddenClass);
                legalAgreementButton.RemoveFromClassList(HiddenClass);
                openWorkshopButton.AddToClassList(HiddenClass);
            }

            builtManifest = LoadManifest(outputField.value);
            if (builtManifest == null)
                uploadBuildLabel.text = "Build the map first (step 3).";
            else if (mapInfo != null && builtManifest.id != mapInfo.id)
            {
                uploadBuildLabel.text = "The output folder holds another map's build. Build this map first.";
                builtManifest = null;
            }
            else
            {
                var builtAt = DateTime.TryParse(builtManifest.builtAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var time)
                    ? time.ToLocalTime().ToString("g")
                    : "unknown time";
                var size = builtManifest.builds.Sum(build => build.sizeBytes);
                uploadBuildLabel.text = $"'{builtManifest.title}', built {builtAt}  ·  {FormatSize(size)}"
                    + (info.Scene.isDirty ? "\nThe scene has unsaved changes that aren't in this build." : string.Empty);
            }

            if (mapInfo != null && mapInfo.id != visibilityMapId)
            {
                visibilityMapId = mapInfo.id;
                var fallback = workshopId == 0 ? WorkshopVisibility.Private : WorkshopVisibility.KeepCurrent;
                var saved = EditorPrefs.GetInt(VisibilityPrefsKey + mapInfo.id, (int)fallback);
                visibilityField.SetValueWithoutNotify((WorkshopVisibility)saved);
            }

            var isPlaying = EditorApplication.isPlayingOrWillChangePlaymode;
            uploadButton.SetEnabled(!uploader.IsUploading && !isBuilding && !isPlaying && builtManifest != null && mapInfo != null);
            uploadButton.text = uploader.IsUploading ? "Uploading..."
                : isPlaying ? "Exit Play Mode to upload"
                : workshopId == 0 ? "Upload to Workshop"
                : "Upload Update";
        }

        private static MapManifest LoadManifest(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return null;

            var path = Path.Combine(folder, MapManifest.FileName);
            if (!File.Exists(path))
                return null;

            try
            {
                var manifest = MapManifest.FromJson(File.ReadAllText(path));
                return manifest != null && manifest.builds.Count > 0 ? manifest : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void SaveVisibility(WorkshopVisibility visibility)
        {
            if (info?.MapInfo != null)
                EditorPrefs.SetInt(VisibilityPrefsKey + info.MapInfo.id, (int)visibility);
        }

        private void UploadToWorkshop()
        {
            var mapInfo = info.MapInfo;
            if (uploader.IsUploading || mapInfo == null || builtManifest == null)
                return;

            var visibility = (WorkshopVisibility)visibilityField.value;
            if (mapInfo.workshopId == 0)
            {
                var shownVisibility = visibility == WorkshopVisibility.KeepCurrent ? WorkshopVisibility.Private : visibility;
                if (!EditorUtility.DisplayDialog("Upload to the Workshop",
                        $"Upload '{builtManifest.title}' to the Steam Workshop as a new item ({ObjectNames.NicifyVariableName(shownVisibility.ToString()).ToLowerInvariant()})?\n\nIt's uploaded with your Steam account. Steam must be running.",
                        "Upload", "Cancel"))
                    return;
            }

            uploadingMapId = mapInfo.id;
            uploadedWorkshopId = mapInfo.workshopId;
            uploadResult.AddToClassList(HiddenClass);
            OnUploadStatus("Connecting to Steam...", -1);

            uploader.Start(new WorkshopUploadRequest
            {
                BuildFolder = outputField.value,
                Manifest = builtManifest,
                WorkshopId = mapInfo.workshopId,
                Visibility = visibility,
                ChangeNote = changeNotesField.value,
            });
            RefreshUpload();
        }

        private void OnUploadStatus(string message, float progress)
        {
            ShowUploadStatus(message, null);
            uploadProgress.RemoveFromClassList(HiddenClass);
            uploadProgressFill.style.width = Length.Percent(progress < 0 ? 100 : Mathf.Clamp01(progress) * 100);
        }

        private void OnWorkshopItemCreated(ulong workshopId)
        {
            uploadedWorkshopId = workshopId;

            // Called from inside Steam's callbacks: save the scene afterwards, not in the middle of them
            var mapId = uploadingMapId;
            EditorApplication.delayCall += () => SetWorkshopId(mapId, workshopId);
        }

        private void OnUploadFinished(WorkshopUploadResult result)
        {
            uploadProgress.AddToClassList(HiddenClass);
            if (result.WorkshopId != 0)
                uploadedWorkshopId = result.WorkshopId;

            // Steam only reports the agreement when uploading, so remember it until an upload says it's accepted
            if (uploadedWorkshopId != 0)
            {
                if (result.NeedsLegalAgreement)
                    EditorPrefs.SetBool(AgreementPrefsKey + uploadedWorkshopId, true);
                else if (result.Success)
                    EditorPrefs.DeleteKey(AgreementPrefsKey + uploadedWorkshopId);
            }

            uploadResult.RemoveFromClassList(HiddenClass);
            openWorkshopButton.EnableInClassList(HiddenClass, uploadedWorkshopId == 0);
            legalAgreementButton.EnableInClassList(HiddenClass, !result.NeedsLegalAgreement);
            uploadAsNewButton.EnableInClassList(HiddenClass, !result.ItemUnavailable);

            if (!result.Success)
                ShowUploadStatus(result.Error, "bm-status--error");
            else if (result.NeedsLegalAgreement)
                ShowUploadStatus("Uploaded, but Steam keeps the map hidden until you accept the Steam Workshop agreement. Open the item in Steam and accept it there.", "bm-status--warning");
            else
            {
                ShowUploadStatus("Uploaded. It can take a few minutes before Steam shows the new version.", "bm-status--success");
                changeNotesField.value = string.Empty;
            }

            Refresh();
        }

        private void ShowUploadStatus(string text, string modifier)
        {
            uploadStatus.text = text;
            uploadStatus.RemoveFromClassList(HiddenClass);
            uploadStatus.EnableInClassList("bm-status--error", modifier == "bm-status--error");
            uploadStatus.EnableInClassList("bm-status--warning", modifier == "bm-status--warning");
            uploadStatus.EnableInClassList("bm-status--success", modifier == "bm-status--success");
        }

        private void UploadAsNewItem()
        {
            var mapInfo = info.MapInfo;
            if (mapInfo == null || uploader.IsUploading)
                return;

            if (!EditorUtility.DisplayDialog("Upload as a new item",
                    "Forget this map's Workshop item, so the next upload creates a new one?\n\nThe old item stays on the Workshop; delete it there if you don't need it anymore.",
                    "Forget Item", "Cancel"))
                return;

            SetWorkshopId(mapInfo.id, 0);
            uploadResult.AddToClassList(HiddenClass);
            Refresh();
        }

        /// <summary>Stores the Workshop id on the map's Map Info and saves the scene, so it survives even if the editor closes.</summary>
        private static void SetWorkshopId(string mapId, ulong workshopId)
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;

                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var mapInfo in root.GetComponentsInChildren<MapInfo>(true))
                    {
                        if (mapInfo.id != mapId)
                            continue;

                        Undo.RecordObject(mapInfo, "Set Workshop item");
                        mapInfo.workshopId = workshopId;
                        EditorUtility.SetDirty(mapInfo);
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!string.IsNullOrEmpty(scene.path))
                            EditorSceneManager.SaveScene(scene);
                        return;
                    }
                }
            }

            if (workshopId != 0)
                Debug.LogWarning($"[Voice Haunt] Couldn't find the map's scene to save its Workshop item ({workshopId}). Set it again or the next upload creates a new item.");
        }

        private void InstallSteamworks()
        {
            installSteamworksButton.SetEnabled(false);
            installSteamworksButton.text = "Installing...";
            UnityEditor.PackageManager.Client.Add(WorkshopUploader.SteamworksGitUrl);
        }

        private void SwitchPlatform()
        {
            if (!EditorUtility.DisplayDialog("Switch platform",
                    $"Voice Haunt maps are built for {MapBuilder.TargetDisplayName}. Switching can take a while in a big project.",
                    "Switch", "Cancel"))
                return;

            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, MapBuilder.Target))
                ShowStatus($"Couldn't switch to {MapBuilder.TargetDisplayName}. Add \"Windows Build Support\" to this Unity version in Unity Hub.", isError: true);

            Refresh();
        }

        private void BrowseOutputFolder()
        {
            var folder = EditorUtility.SaveFolderPanel("Map output folder", outputField.value, string.Empty);
            if (string.IsNullOrEmpty(folder))
                return;

            outputField.value = folder;
        }

        private void SaveOutputFolder(string folder)
        {
            var mapInfo = info?.MapInfo;
            if (mapInfo == null || string.IsNullOrEmpty(mapInfo.id))
                return;

            if (string.IsNullOrWhiteSpace(folder) || folder == MapBuilder.DefaultOutputFolder(mapInfo))
                EditorPrefs.DeleteKey(OutputPrefsKey + mapInfo.id);
            else
                EditorPrefs.SetString(OutputPrefsKey + mapInfo.id, folder);
        }

        private void BuildMap()
        {
            if (isBuilding)
                return;

            Refresh();
            if (checks.Any(check => check.Severity == CheckSeverity.Error))
                return;

            var buildInfo = info;
            var outputFolder = outputField.value;
            if (Directory.Exists(outputFolder) && Directory.EnumerateFileSystemEntries(outputFolder).Any()
                && !File.Exists(Path.Combine(outputFolder, MapManifest.FileName))
                && !EditorUtility.DisplayDialog("Output folder isn't empty",
                    $"{outputFolder} already has files that aren't from a map build. Building may overwrite some of them.", "Build Anyway", "Cancel"))
                return;

            isBuilding = true;
            resultPanel.AddToClassList(HiddenClass);
            ShowStatus("Building... this can take a minute the first time.", isError: false);
            RefreshBuild();

            // Next frame, so the window shows "Building..." before the editor is busy
            rootVisualElement.schedule.Execute(() =>
            {
                MapBuildResult result;
                try
                {
                    result = MapBuilder.Build(buildInfo, outputFolder);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    result = MapBuildResult.Failed(e.Message);
                }
                finally
                {
                    isBuilding = false;
                }

                ShowResult(result);
                Refresh();
            });
        }

        private void ShowResult(MapBuildResult result)
        {
            if (!result.Success)
            {
                resultPanel.AddToClassList(HiddenClass);
                ShowStatus(result.Error, isError: true);
                return;
            }

            lastBuildFolder = result.OutputFolder;
            ShowStatus($"'{result.Manifest.title}' is built.", isError: false, isSuccess: true);
            resultSummary.text = $"{result.Duration.TotalSeconds:0.0} s  ·  {FormatSize(result.SizeBytes)}  ·  {result.FileCount} files";
            resultPath.text = result.OutputFolder;
            resultPanel.RemoveFromClassList(HiddenClass);
        }

        private void ShowStatus(string text, bool isError, bool isSuccess = false)
        {
            buildStatus.text = text;
            buildStatus.RemoveFromClassList(HiddenClass);
            buildStatus.EnableInClassList("bm-status--error", isError);
            buildStatus.EnableInClassList("bm-status--success", isSuccess);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
                return $"{bytes / (1024f * 1024 * 1024):0.0} GB";
            if (bytes >= 1024L * 1024)
                return $"{bytes / (1024f * 1024):0.0} MB";
            return $"{bytes / 1024f:0} KB";
        }
    }
}
