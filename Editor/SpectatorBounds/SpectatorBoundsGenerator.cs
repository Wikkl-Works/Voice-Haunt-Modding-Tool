using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>
    /// Generates <see cref="SpectatorBounds"/> around the part of a map that's played, seen from above: the props and hider
    /// spawn positions (or all ground) plus a margin are covered with as few boxes as possible, all sharing one floor and
    /// ceiling. Each group of props gets the grid angle that covers it most tightly, so boxes can be diagonal. The camera can
    /// still go through the ground; the boxes only keep it from flying away from the map.
    /// </summary>
    public static class SpectatorBoundsGenerator
    {
        public const string RootName = "Spectator Bounds";

        public enum Follow
        {
            [Tooltip("Where the props and hider spawn positions are: the part of the map that's played.")]
            Props,
            [Tooltip("All of the map's ground.")]
            Ground,
        }

        /// <summary>
        /// Adds more places the bounds cover with <see cref="Follow.Props"/>, for maps that mark props or spawn positions with
        /// other components than the SDK's. Hauntable Props and Hider Spawn Positions are always collected.
        /// </summary>
        public static event Action<Scene, List<Bounds>> CollectPlayedPlaces;

        [Serializable]
        public class Settings
        {
            [Tooltip("What the bounds follow.")]
            public Follow follow = Follow.Props;
            [Tooltip("How far beyond the props (or ground) spectators can fly, in metres. Groups of props further apart than twice this get their own boxes.")]
            [Min(0f)] public float edgeMargin = 5f;
            [Tooltip("Grid size in metres. Larger makes fewer, coarser boxes.")]
            [Min(1f)] public float cellSize = 8f;
            [Tooltip("Lets boxes turn to fit the map better. Off keeps them lined up with the world axes.")]
            public bool allowRotation = true;
            [Tooltip("How far below the lowest ground (or prop) the floor is.")]
            [Min(0f)] public float depth = 0f;
            [Tooltip("How far above the highest ground (or prop) the ceiling is.")]
            [Min(0f)] public float headroom = 10f;
            [Tooltip("Colliders that are the map's ground, for the floor and ceiling (and the outline with Follow: Ground).")]
            public LayerMask groundLayers = ~0;
            [Tooltip("Ignores colliders without a renderer (terrains always count), like invisible walls and water colliders.")]
            public bool visibleGroundOnly = true;
        }

        private const int SamplesPerSide = 3;
        private const float AngleStep = 15f;

        /// <summary>A grid turned around the vertical axis: frame coordinates (x, z) map to world space.</summary>
        private readonly struct Frame
        {
            public readonly Quaternion Rotation;
            public readonly Vector2 Origin;
            public readonly float Cell;

            public Frame(float angle, Vector2 origin, float cell)
            {
                Rotation = Quaternion.Euler(0f, angle, 0f);
                Origin = origin;
                Cell = cell;
            }

            public static Vector2 ToFrame(Quaternion rotation, Vector3 world)
            {
                var local = Quaternion.Inverse(rotation) * world;
                return new Vector2(local.x, local.z);
            }

            /// <summary>World position of a point in grid units.</summary>
            public Vector3 ToWorld(float x, float z, float y = 0f) => Rotation * new Vector3(Origin.x + x * Cell, 0f, Origin.y + z * Cell) + Vector3.up * y;
        }

        private class Region
        {
            public Frame Frame;
            public bool[,] Occupied;
            public List<RectInt> Rectangles;
            public float Score;
        }

        /// <summary>
        /// Replaces the boxes under the scene's root object called <see cref="RootName"/> with new ones. Returns how many it
        /// made, or -1 when there's nothing to generate from.
        /// </summary>
        public static int Generate(Scene scene, Settings settings)
        {
            var hasGround = TryGetGroundArea(scene, settings, out var groundArea);
            var groups = new List<List<Bounds>>();
            if (settings.follow == Follow.Props)
            {
                var played = CollectPlayed(scene);
                if (played.Count == 0)
                    return -1;
                groups = Group(played, settings.edgeMargin * 2f);
            }
            else if (hasGround)
                groups.Add(new List<Bounds> { groundArea });
            else
                return -1;

            Physics.SyncTransforms();

            var regions = new List<Region>();
            float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
            foreach (var group in groups)
            {
                Region best = null;
                for (var angle = 0f; angle < 90f; angle += settings.allowRotation ? AngleStep : 90f)
                {
                    var region = BuildRegion(scene, settings, group, angle, hasGround ? groundArea : (Bounds?)null);
                    if (best == null || region.Score < best.Score)
                        best = region;
                }
                regions.Add(best);

                foreach (var place in group)
                {
                    if (settings.follow != Follow.Props)
                        break;
                    lowest = Mathf.Min(lowest, place.min.y);
                    highest = Mathf.Max(highest, place.max.y);
                }
                if (hasGround)
                    MeasureGround(scene, settings, groundArea, best, ref lowest, ref highest);
            }

            if (float.IsInfinity(lowest))
                return -1;
            var floor = lowest - settings.depth;
            var ceiling = highest + settings.headroom;

            var root = GetOrCreateRoot(scene);
            Undo.RecordObject(root.transform, "Generate Spectator Bounds");
            root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            foreach (var old in root.GetComponentsInChildren<SpectatorBounds>(true))
            {
                if (old.gameObject != root)
                    Undo.DestroyObjectImmediate(old.gameObject);
            }
            foreach (var old in root.GetComponents<SpectatorBounds>())
                Undo.DestroyObjectImmediate(old);

            var count = 0;
            foreach (var region in regions)
            {
                foreach (var rect in region.Rectangles)
                {
                    var gameObject = new GameObject($"Box {++count}");
                    Undo.RegisterCreatedObjectUndo(gameObject, "Generate Spectator Bounds");
                    gameObject.transform.SetParent(root.transform, false);
                    gameObject.transform.SetPositionAndRotation(region.Frame.ToWorld(rect.center.x, rect.center.y, (floor + ceiling) * 0.5f), region.Frame.Rotation);
                    var bounds = gameObject.AddComponent<SpectatorBounds>();
                    bounds.size = new Vector3(rect.width * region.Frame.Cell, ceiling - floor, rect.height * region.Frame.Cell);
                }
            }
            return count;
        }

        /// <summary>Lays a grid at this angle over the group, marks what's covered, and covers it with rectangles.</summary>
        private static Region BuildRegion(Scene scene, Settings settings, List<Bounds> group, float angle, Bounds? groundArea)
        {
            var rotation = Quaternion.Euler(0f, angle, 0f);
            var cell = settings.cellSize;

            // The group's corners in the turned frame
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var rects = new List<Rect>();
            foreach (var place in group)
            {
                var placeMin = new Vector2(float.MaxValue, float.MaxValue);
                var placeMax = new Vector2(float.MinValue, float.MinValue);
                foreach (var corner in new[] { new Vector3(place.min.x, 0f, place.min.z), new Vector3(place.min.x, 0f, place.max.z), new Vector3(place.max.x, 0f, place.min.z), new Vector3(place.max.x, 0f, place.max.z) })
                {
                    var local = Frame.ToFrame(rotation, corner);
                    placeMin = Vector2.Min(placeMin, local);
                    placeMax = Vector2.Max(placeMax, local);
                }
                rects.Add(Rect.MinMaxRect(placeMin.x, placeMin.y, placeMax.x, placeMax.y));
                min = Vector2.Min(min, placeMin);
                max = Vector2.Max(max, placeMax);
            }

            var margin = Mathf.CeilToInt(settings.edgeMargin / cell);
            var countX = Mathf.Max(1, Mathf.CeilToInt((max.x - min.x) / cell)) + margin * 2;
            var countZ = Mathf.Max(1, Mathf.CeilToInt((max.y - min.y) / cell)) + margin * 2;
            var frame = new Frame(angle, min - Vector2.one * (margin * cell), cell);
            var occupied = new bool[countX, countZ];

            if (settings.follow == Follow.Props)
            {
                foreach (var rect in rects)
                {
                    var from = Vector2Int.FloorToInt((rect.min - frame.Origin) / cell);
                    var to = Vector2Int.FloorToInt((rect.max - frame.Origin) / cell);
                    for (var x = Mathf.Max(0, from.x); x <= Mathf.Min(countX - 1, to.x); x++)
                        for (var z = Mathf.Max(0, from.y); z <= Mathf.Min(countZ - 1, to.y); z++)
                            occupied[x, z] = true;
                }
            }
            else if (groundArea.HasValue)
            {
                for (var x = 0; x < countX; x++)
                    for (var z = 0; z < countZ; z++)
                        occupied[x, z] = SampleColumn(scene, settings, groundArea.Value, frame, x, z, out _, out _);
            }

            Grow(occupied, margin);
            var rectangles = CoverWithRectangles(occupied);

            // Fewer, tighter boxes are better: count the covered area (overlaps too) plus a cost per box
            var area = 0;
            foreach (var rect in rectangles)
                area += rect.width * rect.height;
            return new Region { Frame = frame, Occupied = occupied, Rectangles = rectangles, Score = area + rectangles.Count * 4f };
        }

        /// <summary>The lowest and highest ground under a region's covered columns.</summary>
        private static void MeasureGround(Scene scene, Settings settings, Bounds groundArea, Region region, ref float lowest, ref float highest)
        {
            var occupied = region.Occupied;
            for (var x = 0; x < occupied.GetLength(0); x++)
            {
                for (var z = 0; z < occupied.GetLength(1); z++)
                {
                    if (!occupied[x, z] || !SampleColumn(scene, settings, groundArea, region.Frame, x, z, out var min, out var max))
                        continue;
                    lowest = Mathf.Min(lowest, min);
                    highest = Mathf.Max(highest, max);
                }
            }
        }

        /// <summary>Whether a grid column has ground, and its lowest and highest ground.</summary>
        private static bool SampleColumn(Scene scene, Settings settings, Bounds groundArea, Frame frame, int x, int z, out float min, out float max)
        {
            min = float.PositiveInfinity;
            max = float.NegativeInfinity;
            var top = groundArea.max.y + 1f;
            var distance = groundArea.size.y + 2f;
            for (var sx = 0; sx < SamplesPerSide; sx++)
            {
                for (var sz = 0; sz < SamplesPerSide; sz++)
                {
                    var start = frame.ToWorld(x + (sx + 0.5f) / SamplesPerSide, z + (sz + 0.5f) / SamplesPerSide, top);
                    var count = Physics.RaycastNonAlloc(start, Vector3.down, Hits, distance, settings.groundLayers, QueryTriggerInteraction.Ignore);
                    for (var i = 0; i < count; i++)
                    {
                        if (!IsGround(Hits[i].collider, scene, settings))
                            continue;
                        min = Mathf.Min(min, Hits[i].point.y);
                        max = Mathf.Max(max, Hits[i].point.y);
                    }
                }
            }
            return !float.IsInfinity(min);
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[128];

        /// <summary>The area covered by the scene's ground colliders.</summary>
        private static bool TryGetGroundArea(Scene scene, Settings settings, out Bounds area)
        {
            area = default;
            var hasArea = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var collider in root.GetComponentsInChildren<Collider>())
                {
                    if (!IsGround(collider, scene, settings))
                        continue;

                    if (hasArea)
                        area.Encapsulate(collider.bounds);
                    else
                        area = collider.bounds;
                    hasArea = true;
                }
            }
            return hasArea;
        }

        private static bool IsGround(Collider collider, Scene scene, Settings settings) =>
            collider.enabled && !collider.isTrigger && collider.gameObject.scene == scene &&
            (settings.groundLayers.value & (1 << collider.gameObject.layer)) != 0 &&
            (!settings.visibleGroundOnly || collider is TerrainCollider || (collider.TryGetComponent<Renderer>(out var renderer) && renderer.enabled));

        /// <summary>The bounds of the props and hider spawn positions (hunters wait apart from the played map).</summary>
        private static List<Bounds> CollectPlayed(Scene scene)
        {
            var played = new List<Bounds>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var prop in root.GetComponentsInChildren<HauntableProp>())
                    played.Add(RendererBounds(prop.gameObject));
                foreach (var spawn in root.GetComponentsInChildren<HiderSpawnPosition>())
                    played.Add(new Bounds(spawn.transform.position, Vector3.one * 2f));
            }
            CollectPlayedPlaces?.Invoke(scene, played);
            return played;
        }

        private static Bounds RendererBounds(GameObject gameObject)
        {
            var bounds = new Bounds(gameObject.transform.position, Vector3.zero);
            foreach (var renderer in gameObject.GetComponentsInChildren<Renderer>())
            {
                if (renderer.enabled && renderer is not ParticleSystemRenderer)
                    bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        /// <summary>Groups places that are within <paramref name="distance"/> of each other (seen from above).</summary>
        private static List<List<Bounds>> Group(List<Bounds> places, float distance)
        {
            var parents = new int[places.Count];
            for (var i = 0; i < parents.Length; i++)
                parents[i] = i;

            int Find(int i) => parents[i] == i ? i : parents[i] = Find(parents[i]);

            for (var i = 0; i < places.Count; i++)
            {
                for (var j = i + 1; j < places.Count; j++)
                {
                    var gapX = Mathf.Max(0f, Mathf.Max(places[i].min.x - places[j].max.x, places[j].min.x - places[i].max.x));
                    var gapZ = Mathf.Max(0f, Mathf.Max(places[i].min.z - places[j].max.z, places[j].min.z - places[i].max.z));
                    if (gapX * gapX + gapZ * gapZ <= distance * distance)
                        parents[Find(i)] = Find(j);
                }
            }

            var groups = new Dictionary<int, List<Bounds>>();
            for (var i = 0; i < places.Count; i++)
            {
                var key = Find(i);
                if (!groups.TryGetValue(key, out var group))
                    groups[key] = group = new List<Bounds>();
                group.Add(places[i]);
            }
            return new List<List<Bounds>>(groups.Values);
        }

        /// <summary>Adds the columns within <paramref name="margin"/> columns of the occupied ones (square, for straight edges).</summary>
        private static void Grow(bool[,] occupied, int margin)
        {
            if (margin <= 0)
                return;

            var countX = occupied.GetLength(0);
            var countZ = occupied.GetLength(1);
            var source = (bool[,])occupied.Clone();
            for (var x = 0; x < countX; x++)
            {
                for (var z = 0; z < countZ; z++)
                {
                    if (!source[x, z])
                        continue;
                    for (var nx = Mathf.Max(0, x - margin); nx <= Mathf.Min(countX - 1, x + margin); nx++)
                        for (var nz = Mathf.Max(0, z - margin); nz <= Mathf.Min(countZ - 1, z + margin); nz++)
                            occupied[nx, nz] = true;
                }
            }
        }

        /// <summary>
        /// Covers the occupied columns with few rectangles: repeatedly takes the largest rectangle of uncovered columns, then
        /// grows it over already covered ones where it can. Rectangles may overlap.
        /// </summary>
        private static List<RectInt> CoverWithRectangles(bool[,] occupied)
        {
            var countX = occupied.GetLength(0);
            var countZ = occupied.GetLength(1);
            var covered = new bool[countX, countZ];
            var rectangles = new List<RectInt>();

            while (true)
            {
                var rect = LargestRectangle(countX, countZ, (x, z) => occupied[x, z] && !covered[x, z]);
                if (rect.width == 0)
                    break;

                rect = GrowRectangle(rect, countX, countZ, (x, z) => occupied[x, z]);
                for (var x = rect.xMin; x < rect.xMax; x++)
                    for (var z = rect.yMin; z < rect.yMax; z++)
                        covered[x, z] = true;
                rectangles.Add(rect);
            }
            return rectangles;
        }

        /// <summary>The largest rectangle of columns that pass <paramref name="isFree"/> (histogram method).</summary>
        private static RectInt LargestRectangle(int countX, int countZ, Func<int, int, bool> isFree)
        {
            var heights = new int[countX];
            var best = new RectInt();
            var stack = new Stack<int>();

            for (var z = 0; z < countZ; z++)
            {
                for (var x = 0; x < countX; x++)
                    heights[x] = isFree(x, z) ? heights[x] + 1 : 0;

                stack.Clear();
                for (var x = 0; x <= countX; x++)
                {
                    var height = x < countX ? heights[x] : 0;
                    while (stack.Count > 0 && heights[stack.Peek()] >= height)
                    {
                        var top = heights[stack.Pop()];
                        var left = stack.Count > 0 ? stack.Peek() + 1 : 0;
                        var width = x - left;
                        if (top * width > best.width * best.height)
                            best = new RectInt(left, z - top + 1, width, top);
                    }
                    stack.Push(x);
                }
            }
            return best;
        }

        /// <summary>Grows a rectangle one row or column at a time while the new cells pass <paramref name="isInside"/>.</summary>
        private static RectInt GrowRectangle(RectInt rect, int countX, int countZ, Func<int, int, bool> isInside)
        {
            bool grew;
            do
            {
                grew = false;
                if (rect.xMin > 0 && Column(rect.xMin - 1)) { rect.xMin--; grew = true; }
                if (rect.xMax < countX && Column(rect.xMax)) { rect.xMax++; grew = true; }
                if (rect.yMin > 0 && Row(rect.yMin - 1)) { rect.yMin--; grew = true; }
                if (rect.yMax < countZ && Row(rect.yMax)) { rect.yMax++; grew = true; }
            } while (grew);
            return rect;

            bool Column(int x)
            {
                for (var z = rect.yMin; z < rect.yMax; z++)
                    if (!isInside(x, z)) return false;
                return true;
            }

            bool Row(int z)
            {
                for (var x = rect.xMin; x < rect.xMax; x++)
                    if (!isInside(x, z)) return false;
                return true;
            }
        }

        private static GameObject GetOrCreateRoot(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == RootName)
                    return root;
            }

            var gameObject = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(gameObject, "Generate Spectator Bounds");
            if (gameObject.scene != scene)
                UnityEditor.SceneManagement.EditorSceneManager.MoveGameObjectToScene(gameObject, scene);
            return gameObject;
        }

        /// <summary>The spectator bounds in a scene.</summary>
        public static List<SpectatorBounds> Find(Scene scene)
        {
            var bounds = new List<SpectatorBounds>();
            if (!scene.IsValid() || !scene.isLoaded)
                return bounds;
            foreach (var root in scene.GetRootGameObjects())
                bounds.AddRange(root.GetComponentsInChildren<SpectatorBounds>(true));
            return bounds;
        }

        public static void SelectRoot(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != RootName)
                    continue;
                Selection.activeGameObject = root;
                EditorGUIUtility.PingObject(root);
                return;
            }
        }
    }
}
