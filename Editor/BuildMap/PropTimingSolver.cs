using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Random = System.Random;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>
    /// Works out the <see cref="HauntableProp.timing"/> of every prop with Automatic Timing, so props that can be heard
    /// together (close by, with few walls in between) play as far apart as possible in the map's sound cycle. Props with a
    /// timing set by hand keep it, and the others are planned around them. Runs before every map build.
    /// </summary>
    /// <remarks>
    /// The same approach as Voice Haunt's own stagger tool for its built-in maps. The hearing range and pitch below match
    /// the game's prop sounds; <see cref="ModSdk.SoundCycleSeconds"/> is the cycle the game plays the timings in.
    /// </remarks>
    public static class PropTimingSolver
    {
        // How the game plays a prop's sound (its AudioSource): custom rolloff over this range, randomly pitched
        private const float HearingRange = 9f;
        private const float LowestPitch = 0.8f;
        private static readonly AnimationCurve Rolloff = new(
            new Keyframe(0f, 1f, 0f, 0f),
            new Keyframe(0.12659582f, 0.9f, -3.0011995f, -3.0011995f),
            new Keyframe(0.41967118f, 0.25869912f, -1.4177225f, -1.4177225f),
            new Keyframe(1f, 0f, -0.13715f, -0.13715f));

        // Planning
        private const float GapAfterSound = 0.5f;      // quiet time wanted between one sound ending and a nearby one starting (s)
        private const float FallbackSoundLength = 1.5f; // for props without sounds (s)
        private const float OcclusionPerWall = 0.3f;   // each wall in between multiplies how much two props matter for each other
        private const float MinWallSize = 1.5f;        // smaller colliders are clutter, not walls (m)
        private const float SpreadWeight = 0.25f;      // how strongly props also spread out over the whole cycle
        private const int Slots = 120;                 // resolution: slots per cycle
        private const int RefineRounds = 15;
        private const int Seed = 1;

        private struct Edge
        {
            public int A, B;
            public float Weight; // 0-1: how bad it is when these two start together
            public float Window; // seconds the two should start apart: the longer sound + gap
        }

        /// <summary>
        /// Sets the timing of every prop in <paramref name="props"/> that has Automatic Timing. Returns how many it set.
        /// The scene is marked dirty when anything changed, so save it afterwards.
        /// </summary>
        public static int ApplyAutomaticTimings(IReadOnlyList<HauntableProp> props)
        {
            var ordered = props.Where(prop => prop != null && prop.HasSound)
                // Stable order, so the same scene always gives the same result
                .OrderBy(prop => Mathf.Round(prop.transform.position.x * 100f))
                .ThenBy(prop => Mathf.Round(prop.transform.position.z * 100f))
                .ThenBy(prop => Mathf.Round(prop.transform.position.y * 100f))
                .ThenBy(prop => prop.name, StringComparer.Ordinal)
                .ToList();

            var automatic = ordered.Where(prop => prop.automaticTiming).ToList();
            if (automatic.Count == 0)
                return 0;

            float[] phases;
            try
            {
                EditorUtility.DisplayProgressBar("Build Map", $"Timing the sounds of {ordered.Count} props...", 0.5f);
                phases = Solve(ordered);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            var changed = new List<HauntableProp>();
            for (var i = 0; i < ordered.Count; i++)
            {
                var prop = ordered[i];
                if (prop.automaticTiming && !Mathf.Approximately(prop.timing, phases[i]))
                    changed.Add(prop);
            }

            if (changed.Count > 0)
            {
                Undo.RecordObjects(changed.Cast<UnityEngine.Object>().ToArray(), "Automatic Prop Timing");
                for (var i = 0; i < ordered.Count; i++)
                {
                    var prop = ordered[i];
                    if (!changed.Contains(prop))
                        continue;
                    prop.timing = phases[i];
                    PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
                    EditorUtility.SetDirty(prop);
                }
                foreach (var scene in changed.Select(prop => prop.gameObject.scene).Distinct())
                    EditorSceneManager.MarkSceneDirty(scene);
            }

            return automatic.Count;
        }

        private static float[] Solve(List<HauntableProp> props)
        {
            Physics.SyncTransforms();

            var n = props.Count;
            var positions = props.Select(GetCenter).ToList();
            var lengths = props.Select(GetSoundLength).ToList();
            var isFixed = props.Select(prop => !prop.automaticTiming).ToArray();

            // Which props can be heard together, and how much
            var edges = new List<Edge>();
            for (var i = 0; i < n; i++)
            {
                for (var j = i + 1; j < n; j++)
                {
                    var distance = Vector3.Distance(positions[i], positions[j]);
                    if (distance >= HearingRange * 2f)
                        continue;

                    var weight = HeardTogether(distance);
                    if (weight < 0.01f)
                        continue;
                    weight *= Mathf.Pow(OcclusionPerWall, CountWalls(positions[i], positions[j]));
                    if (weight < 0.005f)
                        continue;

                    edges.Add(new Edge { A = i, B = j, Weight = weight, Window = Mathf.Max(lengths[i], lengths[j]) + GapAfterSound });
                }
            }

            var rng = new Random(Seed);
            const float halfSlots = Slots * 0.5f;

            // Cost of two linked props being 'd' slots apart: steep while their sounds overlap, plus a soft push to spread out
            float Kernel(int d, float windowSlots)
            {
                var overlap = Mathf.Max(0f, 1f - d / windowSlots);
                var spread = 1f - d / halfSlots;
                return 4f * overlap * overlap + SpreadWeight * spread * spread;
            }

            var neighbours = new List<(int other, float weight, float windowSlots)>[n];
            for (var i = 0; i < n; i++)
                neighbours[i] = new();
            var edgeWindows = new float[edges.Count];
            for (var e = 0; e < edges.Count; e++)
            {
                var edge = edges[e];
                edgeWindows[e] = Mathf.Max(1f, edge.Window / ModSdk.SoundCycleSeconds * Slots);
                neighbours[edge.A].Add((edge.B, edge.Weight, edgeWindows[e]));
                neighbours[edge.B].Add((edge.A, edge.Weight, edgeWindows[e]));
            }

            float NodeCost(int i, int slot, int[] assignment, bool[] onlyPlaced)
            {
                var cost = 0f;
                foreach (var (other, weight, windowSlots) in neighbours[i])
                {
                    if (onlyPlaced != null && !onlyPlaced[other])
                        continue;
                    var d = Math.Abs(slot - assignment[other]);
                    cost += weight * Kernel(Math.Min(d, Slots - d), windowSlots);
                }
                return cost;
            }

            int BestSlot(int i, int[] assignment, bool[] onlyPlaced)
            {
                var best = float.MaxValue;
                var bestSlot = assignment[i];
                var ties = 0;
                for (var s = 0; s < Slots; s++)
                {
                    var c = NodeCost(i, s, assignment, onlyPlaced);
                    if (c < best - 1e-6f)
                    {
                        best = c;
                        bestSlot = s;
                        ties = 1;
                    }
                    else if (Mathf.Abs(c - best) <= 1e-6f && rng.Next(++ties) == 0)
                        bestSlot = s; // pick evenly between equally good slots
                }
                return bestSlot;
            }

            float TotalCost(int[] assignment)
            {
                var total = 0f;
                for (var e = 0; e < edges.Count; e++)
                {
                    var d = Math.Abs(assignment[edges[e].A] - assignment[edges[e].B]);
                    total += edges[e].Weight * Kernel(Math.Min(d, Slots - d), edgeWindows[e]);
                }
                return total;
            }

            void LocalSearch(int[] assignment, IList<int> order)
            {
                for (var pass = 0; pass < 50; pass++)
                {
                    var improved = false;
                    foreach (var i in order)
                    {
                        if (isFixed[i] || neighbours[i].Count == 0)
                            continue;
                        var current = NodeCost(i, assignment[i], assignment, null);
                        var best = BestSlot(i, assignment, null);
                        if (best != assignment[i] && NodeCost(i, best, assignment, null) < current - 1e-5f)
                        {
                            assignment[i] = best;
                            improved = true;
                        }
                    }
                    if (!improved)
                        break;
                }
            }

            // 1. Props with a timing set by hand are where the modder put them
            var slotOf = new int[n];
            var placed = new bool[n];
            for (var i = 0; i < n; i++)
            {
                if (!isFixed[i])
                    continue;
                slotOf[i] = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(props[i].timing) * Slots), 0, Slots - 1);
                placed[i] = true;
            }

            // 2. Greedy: busiest props first, each at the best slot given the props already placed
            var order = Enumerable.Range(0, n)
                .Where(i => !isFixed[i])
                .OrderByDescending(i => neighbours[i].Sum(x => x.weight))
                .ToList();
            foreach (var i in order)
            {
                slotOf[i] = rng.Next(Slots);
                slotOf[i] = BestSlot(i, slotOf, placed);
                placed[i] = true;
            }

            // 3. Move single props to better slots until nothing improves
            LocalSearch(slotOf, order);
            var bestCost = TotalCost(slotOf);
            var bestSlots = (int[])slotOf.Clone();

            // 4. Shake up a few props and search again, keep it when it's better
            var candidate = new int[n];
            for (var round = 0; round < RefineRounds && order.Count > 0; round++)
            {
                Array.Copy(bestSlots, candidate, n);
                var kicks = Math.Max(1, order.Count / 8);
                for (var k = 0; k < kicks; k++)
                    candidate[order[rng.Next(order.Count)]] = rng.Next(Slots);

                LocalSearch(candidate, order.OrderBy(_ => rng.Next()).ToList());
                var cost = TotalCost(candidate);
                if (cost < bestCost - 1e-5f)
                {
                    bestCost = cost;
                    Array.Copy(candidate, bestSlots, n);
                }
            }

            var phases = new float[n];
            for (var i = 0; i < n; i++)
                phases[i] = isFixed[i] ? Mathf.Clamp01(props[i].timing) : (bestSlots[i] + 0.5f) / Slots;
            return phases;
        }

        /// <summary>
        /// How loud both props can be at once for someone standing on the line between them (the quieter of the two, at the
        /// best spot). 1 = both at full volume, 0 = never heard together.
        /// </summary>
        private static float HeardTogether(float distance)
        {
            const int samples = 8;
            var best = 0f;
            for (var s = 0; s <= samples; s++)
            {
                var t = s / (float)samples;
                best = Mathf.Max(best, Mathf.Min(Volume(distance * t), Volume(distance * (1f - t))));
            }
            return best;
        }

        private static float Volume(float distance) => Mathf.Clamp01(Rolloff.Evaluate(distance / HearingRange));

        /// <summary>Average length of the prop's sounds at the lowest random pitch (slowest = longest).</summary>
        private static float GetSoundLength(HauntableProp prop)
        {
            var lengths = prop.sounds.Where(clip => clip != null).Select(clip => clip.length).ToList();
            return lengths.Count > 0 ? lengths.Average() / LowestPitch : FallbackSoundLength;
        }

        private static Vector3 GetCenter(HauntableProp prop)
        {
            var renderers = prop.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return prop.transform.position;
            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds.center;
        }

        private static readonly RaycastHit[] HitBuffer = new RaycastHit[32];

        /// <summary>
        /// Number of walls on the line between two points. Counted both ways (one-sided walls only face one way) and the
        /// highest count is used; every surface the ray enters counts, so one merged level collider still counts each wall.
        /// </summary>
        private static int CountWalls(Vector3 from, Vector3 to) => Mathf.Max(CountSurfaces(from, to), CountSurfaces(to, from));

        private static int CountSurfaces(Vector3 from, Vector3 to)
        {
            var direction = to - from;
            var length = direction.magnitude;
            if (length < 0.01f)
                return 0;
            direction /= length;

            var count = 0;
            var hitCount = Physics.RaycastNonAlloc(from, direction, HitBuffer, length, ~0, QueryTriggerInteraction.Ignore);
            var marched = new HashSet<Collider>();
            foreach (var hit in HitBuffer.Take(hitCount).OrderBy(h => h.distance))
            {
                if (!IsWall(hit.collider))
                    continue;
                count++;
                // RaycastNonAlloc reports every collider once; for merged colliders, march on to find further walls
                if (hit.collider is MeshCollider && marched.Add(hit.collider))
                    count += CountExtraHits(hit.collider, hit.point, direction, length - hit.distance);
            }
            return count;
        }

        private static int CountExtraHits(Collider collider, Vector3 start, Vector3 direction, float remaining)
        {
            const float step = 0.3f; // skip past the wall just hit
            var extra = 0;
            var origin = start + direction * step;
            remaining -= step;
            for (var guard = 0; guard < 16 && remaining > 0f; guard++)
            {
                if (!collider.Raycast(new Ray(origin, direction), out var hit, remaining))
                    break;
                extra++;
                origin = hit.point + direction * step;
                remaining -= hit.distance + step;
            }
            return extra;
        }

        private static bool IsWall(Collider collider)
        {
            if (collider == null || collider.isTrigger)
                return false;
            // Props don't block each other's sound
            if (collider.GetComponentInParent<HauntableProp>() != null)
                return false;
            var size = collider.bounds.size;
            return Mathf.Max(size.x, Mathf.Max(size.y, size.z)) >= MinWallSize;
        }
    }
}
