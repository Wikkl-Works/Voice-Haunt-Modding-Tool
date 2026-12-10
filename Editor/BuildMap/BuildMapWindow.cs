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

        private MapSceneInfo info;
        private List<MapCheck> checks = new();
        private MapInfo shownMapInfo;
        private Image previewImage;
        private Label mapIdLabel;
        private bool isBuilding;
        private bool isRefreshQueued;
        private string lastBuildFolder;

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
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= QueueRefresh;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
            EditorSceneManager.sceneSaved -= OnSceneSaved;
            Undo.undoRedoPerformed -= QueueRefresh;
        }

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

            sdkVersionLabel.text = $"SDK {ModSdk.Version}";
            platformLabel.text = MapBuilder.TargetDisplayName;

            root.Q<Button>("recheckButton").clicked += Refresh;
            switchPlatformButton.clicked += SwitchPlatform;
            root.Q<Button>("browseButton").clicked += BrowseOutputFolder;
            outputField.RegisterValueChangedCallback(evt => SaveOutputFolder(evt.newValue));
            buildButton.clicked += BuildMap;
            root.Q<Button>("openFolderButton").clicked += () => EditorUtility.RevealInFinder(Path.Combine(lastBuildFolder, MapManifest.FileName));
            root.Q<Button>("copyPathButton").clicked += () => EditorGUIUtility.systemCopyBuffer = lastBuildFolder;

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

                var text = new Label("This scene has no Map Info yet. It holds the title, author and preview image players see in the map list.");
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
