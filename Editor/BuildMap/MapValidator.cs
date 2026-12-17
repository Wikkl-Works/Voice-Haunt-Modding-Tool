using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoiceHunt.Modding.EditorTools
{
    public enum CheckSeverity
    {
        Info,
        Warning,
        Error,
    }

    /// <summary>One result of <see cref="MapValidator"/>, optionally with an object to select and a fix.</summary>
    public class MapCheck
    {
        public CheckSeverity Severity;
        public string Message;
        public Object Context;
        public string FixLabel;
        public Action Fix;

        public MapCheck(CheckSeverity severity, string message, Object context = null, string fixLabel = null, Action fix = null)
        {
            Severity = severity;
            Message = message;
            Context = context;
            FixLabel = fixLabel;
            Fix = fix;
        }
    }

    /// <summary>What the validator found in the scene; the builder uses it too.</summary>
    public class MapSceneInfo
    {
        public Scene Scene;
        public MapInfo MapInfo;
        public readonly List<MapInfo> MapInfos = new();
        public readonly List<HauntableProp> Props = new();
        public readonly List<HiderSpawnPosition> HiderSpawns = new();
        public readonly List<HunterSpawnPosition> HunterSpawns = new();

        public int SpawnPointCount => HiderSpawns.Count + HunterSpawns.Count;
    }

    /// <summary>Checks a map scene against what the game needs and allows.</summary>
    public static class MapValidator
    {
        public const int RecommendedHiderSpawns = 8;
        public const int RecommendedHunterSpawns = 4;
        public const int RecommendedProps = 10;
        public const float LongClipSeconds = 10f;

        public static List<MapCheck> Run(Scene scene, out MapSceneInfo info)
        {
            info = Collect(scene);
            var checks = new List<MapCheck>();

            CheckUnityVersion(checks);
            GraphicsSettingsCheck.Run(checks);
            CheckScene(scene, checks);
            CheckMapInfo(info, checks);
            CheckSpawnPoints(info, checks);
            CheckProps(info, checks);
            CheckSpectatorBounds(scene, checks);
            CheckComponents(scene, checks);

            if (info.Props.Count > 0 || info.SpawnPointCount > 0)
                checks.Add(new MapCheck(CheckSeverity.Info, $"{Plural(info.Props.Count, "hauntable prop")}, " +
                    $"{Plural(info.HiderSpawns.Count, "hider spawn position")}, {Plural(info.HunterSpawns.Count, "hunter spawn position")}."));

            return checks.OrderByDescending(check => check.Severity).ToList();
        }

        private static MapSceneInfo Collect(Scene scene)
        {
            var info = new MapSceneInfo { Scene = scene };
            if (!scene.IsValid() || !scene.isLoaded)
                return info;

            foreach (var root in scene.GetRootGameObjects())
            {
                info.MapInfos.AddRange(root.GetComponentsInChildren<MapInfo>(true));
                info.Props.AddRange(root.GetComponentsInChildren<HauntableProp>(true));
                info.HiderSpawns.AddRange(root.GetComponentsInChildren<HiderSpawnPosition>(true));
                info.HunterSpawns.AddRange(root.GetComponentsInChildren<HunterSpawnPosition>(true));
            }
            info.MapInfo = info.MapInfos.FirstOrDefault();
            return info;
        }

        private static void CheckUnityVersion(List<MapCheck> checks)
        {
            var current = Application.unityVersion;
            var required = SdkPackage.GameUnityVersion;
            if (required == null)
            {
                checks.Add(new MapCheck(CheckSeverity.Warning,
                    "Couldn't read Voice Haunt's Unity version from the SDK's package.json, so the Unity version isn't checked."));
                return;
            }
            if (current == required)
                return;

            var sameMinor = MajorMinor(current) == MajorMinor(required);
            checks.Add(new MapCheck(sameMinor ? CheckSeverity.Warning : CheckSeverity.Error,
                $"This project uses Unity {current}, Voice Haunt uses {required}. " +
                (sameMinor ? "Use the same version to be safe." : "Maps built with another Unity version can't be loaded.")));
        }

        private static void CheckScene(Scene scene, List<MapCheck> checks)
        {
            if (string.IsNullOrEmpty(scene.path))
                checks.Add(new MapCheck(CheckSeverity.Error, "Save the scene first.", null, "Save Scene", () => EditorSceneManager.SaveScene(scene)));
        }

        private static void CheckMapInfo(MapSceneInfo info, List<MapCheck> checks)
        {
            if (info.MapInfo == null)
            {
                checks.Add(new MapCheck(CheckSeverity.Error, "The scene has no Map Info.", null, "Add Map Info", () => CreateObject<MapInfo>("Map Info")));
                return;
            }

            if (info.MapInfos.Count > 1)
                checks.Add(new MapCheck(CheckSeverity.Error, $"The scene has {info.MapInfos.Count} Map Infos; keep exactly one.", info.MapInfos[1]));

            var map = info.MapInfo;
            if (string.IsNullOrWhiteSpace(map.title))
                checks.Add(new MapCheck(CheckSeverity.Error, "Give the map a title.", map));
            if (map.previewImage == null)
                checks.Add(new MapCheck(CheckSeverity.Warning, "Add a preview image. It's shown in the map list and on the Workshop.", map));
            if (map.minPlayers > map.maxPlayers)
                checks.Add(new MapCheck(CheckSeverity.Error, "Min players is higher than max players.", map));
        }

        private static void CheckSpawnPoints(MapSceneInfo info, List<MapCheck> checks)
        {
            if (info.HiderSpawns.Count == 0)
                checks.Add(new MapCheck(CheckSeverity.Error, "Add at least one Hider Spawn Position: where hiders start, and where hunters are let loose when the search starts.",
                    null, "Add Hider Spawn", () => CreateObject<HiderSpawnPosition>("Hider Spawn Position")));
            else if (info.HiderSpawns.Count < RecommendedHiderSpawns)
                checks.Add(new MapCheck(CheckSeverity.Warning, $"Only {Plural(info.HiderSpawns.Count, "hider spawn position")}; maps play best with {RecommendedHiderSpawns} or more, so players don't spawn on top of each other."));

            if (info.HunterSpawns.Count == 0)
                checks.Add(new MapCheck(CheckSeverity.Error, "Add at least one Hunter Spawn Position: where hunters wait while the hiders hide, out of their sight.",
                    null, "Add Hunter Spawn", () => CreateObject<HunterSpawnPosition>("Hunter Spawn Position")));
            else if (info.HunterSpawns.Count < RecommendedHunterSpawns)
                checks.Add(new MapCheck(CheckSeverity.Warning, $"Only {Plural(info.HunterSpawns.Count, "hunter spawn position")}; add {RecommendedHunterSpawns} or more, so hunters don't spawn on top of each other."));
        }

        private static void CheckProps(MapSceneInfo info, List<MapCheck> checks)
        {
            if (info.Props.Count == 0)
            {
                checks.Add(new MapCheck(CheckSeverity.Error, "Add Hauntable Prop components to the objects ghosts can haunt."));
                return;
            }

            if (info.Props.Count < RecommendedProps)
                checks.Add(new MapCheck(CheckSeverity.Warning, $"Only {Plural(info.Props.Count, "hauntable prop")}; with fewer than {RecommendedProps}, ghosts are easy to find."));

            var unreadableMeshes = new List<(Mesh mesh, HauntableProp prop)>();
            foreach (var prop in info.Props)
            {
                var name = prop.DisplayName;

                if (!prop.HasSound)
                    checks.Add(new MapCheck(CheckSeverity.Error, $"'{name}' has no sounds.", prop));
                else if (prop.sounds.Any(clip => clip == null))
                    checks.Add(new MapCheck(CheckSeverity.Warning, $"'{name}' has empty sound slots.", prop));

                var longClip = prop.sounds?.FirstOrDefault(clip => clip != null && clip.length > LongClipSeconds);
                if (longClip != null)
                    checks.Add(new MapCheck(CheckSeverity.Warning, $"'{name}' has a sound longer than {LongClipSeconds:0} seconds ({longClip.name}); short sounds are easier to imitate.", prop));

                var parent = prop.transform.parent;
                if (parent != null && parent.GetComponentInParent<HauntableProp>(true) != null)
                    checks.Add(new MapCheck(CheckSeverity.Warning, $"'{name}' is inside another hauntable prop and counts as part of it.", prop));

                if (prop.GetComponentInChildren<Rigidbody>(true) != null)
                    checks.Add(new MapCheck(CheckSeverity.Warning, $"'{name}' has a Rigidbody. The game removes it; hauntable props don't move by physics.", prop));

                if (prop.GetComponentInChildren<Collider>(true) == null)
                    checks.Add(new MapCheck(CheckSeverity.Warning, $"'{name}' has no collider. The game adds a box around it; add your own for a better fit.", prop));

                foreach (var mesh in PropMeshes(prop))
                {
                    if (!mesh.isReadable && unreadableMeshes.All(entry => entry.mesh != mesh))
                        unreadableMeshes.Add((mesh, prop));
                }
            }

            if (unreadableMeshes.Count > 0)
            {
                var meshes = unreadableMeshes.Select(entry => entry.mesh).ToList();
                checks.Add(new MapCheck(CheckSeverity.Error,
                    $"{Plural(meshes.Count, "prop mesh", "prop meshes")} need Read/Write enabled (the game reads them to place the ghost's mouth): {string.Join(", ", meshes.Take(3).Select(mesh => mesh.name))}{(meshes.Count > 3 ? ", ..." : "")}.",
                    unreadableMeshes[0].prop, "Enable Read/Write", () => EnableReadWrite(meshes)));
            }
        }

        private static void CheckSpectatorBounds(Scene scene, List<MapCheck> checks)
        {
            if (!scene.IsValid() || !scene.isLoaded || SpectatorBoundsGenerator.Find(scene).Count > 0)
                return;

            checks.Add(new MapCheck(CheckSeverity.Warning, "The map has no Spectator Bounds, so spectators can fly anywhere. Generate them around the props, or open Voice Haunt → Spectator Bounds for more options.",
                null, "Generate", () =>
                {
                    if (SpectatorBoundsGenerator.Generate(scene, new SpectatorBoundsGenerator.Settings()) >= 0)
                        SpectatorBoundsGenerator.SelectRoot(scene);
                    else
                        SpectatorBoundsWindow.Open();
                }));
        }

        private static void CheckComponents(Scene scene, List<MapCheck> checks)
        {
            if (!scene.IsValid() || !scene.isLoaded)
                return;

            var missingScripts = new List<GameObject>();
            var notAllowed = new Dictionary<Type, List<Component>>();
            var cameras = new List<Component>();

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                {
                    foreach (var component in transform.GetComponents<Component>())
                    {
                        if (component == null)
                        {
                            missingScripts.Add(transform.gameObject);
                            continue;
                        }

                        var type = component.GetType();
                        if (component is Camera || component is AudioListener)
                            cameras.Add(component);
                        else if (!ModRules.IsAllowedComponent(type))
                        {
                            if (!notAllowed.TryGetValue(type, out var list))
                                notAllowed[type] = list = new List<Component>();
                            list.Add(component);
                        }
                    }
                }
            }

            if (missingScripts.Count > 0)
                checks.Add(new MapCheck(CheckSeverity.Error, $"{Plural(missingScripts.Count, "object has", "objects have")} a missing script. Remove it.", missingScripts[0]));

            foreach (var (type, components) in notAllowed)
            {
                checks.Add(new MapCheck(CheckSeverity.Error,
                    $"{type.Name} isn't allowed in maps ({Plural(components.Count, "object")}). Custom scripts aren't supported; use Unity's components and the Voice Haunt ones.",
                    components[0]));
            }

            if (cameras.Count > 0)
                checks.Add(new MapCheck(CheckSeverity.Warning, "The scene has cameras or audio listeners. They're only for editing: the game uses its own and removes these.", cameras[0]));
        }

        private static IEnumerable<Mesh> PropMeshes(HauntableProp prop)
        {
            foreach (var filter in prop.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null) yield return filter.sharedMesh;
            foreach (var skinned in prop.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skinned.sharedMesh != null) yield return skinned.sharedMesh;
            foreach (var meshCollider in prop.GetComponentsInChildren<MeshCollider>(true))
                if (meshCollider.sharedMesh != null) yield return meshCollider.sharedMesh;
        }

        private static void EnableReadWrite(IEnumerable<Mesh> meshes)
        {
            var paths = meshes.Select(AssetDatabase.GetAssetPath).Where(path => !string.IsNullOrEmpty(path)).Distinct().ToList();
            var skipped = new List<string>();

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in paths)
                {
                    if (AssetImporter.GetAtPath(path) is ModelImporter importer)
                    {
                        if (importer.isReadable)
                            continue;
                        importer.isReadable = true;
                        importer.SaveAndReimport();
                    }
                    else
                        skipped.Add(path);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (skipped.Count > 0)
                Debug.LogWarning($"[Voice Haunt] Couldn't enable Read/Write automatically for: {string.Join(", ", skipped)}. Enable it in their import settings.");
        }

        private static void CreateObject<T>(string name) where T : Component
        {
            var gameObject = new GameObject(name, typeof(T));
            if (SceneView.lastActiveSceneView != null)
                gameObject.transform.position = SceneView.lastActiveSceneView.pivot;
            Undo.RegisterCreatedObjectUndo(gameObject, $"Add {name}");
            Selection.activeGameObject = gameObject;
        }

        private static string MajorMinor(string version)
        {
            var parts = version.Split('.');
            return parts.Length >= 2 ? $"{parts[0]}.{parts[1]}" : version;
        }

        private static string Plural(int count, string singular, string plural = null)
        {
            return count == 1 ? $"1 {singular}" : $"{count} {plural ?? singular + "s"}";
        }
    }
}
