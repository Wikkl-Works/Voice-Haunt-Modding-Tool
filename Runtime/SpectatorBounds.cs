using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>
    /// A box spectators can fly in; move, rotate and scale it like any object. The free camera stays inside all boxes
    /// together, so they can follow the shape of the map. Without any, spectators can fly anywhere.
    /// Voice Haunt → Spectator Bounds generates them around the map's props.
    /// </summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    [AddComponentMenu("Voice Haunt/Spectator Bounds")]
    [ExecuteAlways]
    public class SpectatorBounds : MonoBehaviour
    {
        private static readonly List<SpectatorBounds> active = new();

        /// <summary>All enabled spectator bounds in the loaded scenes.</summary>
        public static IReadOnlyList<SpectatorBounds> All => active;

        [Tooltip("Centre of the box, in this object's local space.")]
        public Vector3 center;
        [Tooltip("Size of the box, in this object's local space.")]
        public Vector3 size = new(10f, 10f, 10f);

        private Vector3 Extents => new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;

        private void OnEnable() => active.Add(this);
        private void OnDisable() => active.Remove(this);

        /// <summary>The point in this box closest to <paramref name="point"/> (the point itself when it's inside).</summary>
        public Vector3 ClosestPoint(Vector3 point)
        {
            var local = transform.InverseTransformPoint(point) - center;
            var extents = Extents;
            local.x = Mathf.Clamp(local.x, -extents.x, extents.x);
            local.y = Mathf.Clamp(local.y, -extents.y, extents.y);
            local.z = Mathf.Clamp(local.z, -extents.z, extents.z);
            return transform.TransformPoint(local + center);
        }

        /// <summary>True when the point is inside this box, more than <paramref name="margin"/> (in local units) from its sides.</summary>
        public bool Contains(Vector3 point, float margin = 0f)
        {
            var local = transform.InverseTransformPoint(point) - center;
            var extents = Extents;
            return Mathf.Abs(local.x) < extents.x - margin && Mathf.Abs(local.y) < extents.y - margin && Mathf.Abs(local.z) < extents.z - margin;
        }

        /// <summary>
        /// Moves a point to the closest spot inside all boxes together. False when there are none: the point can go anywhere.
        /// </summary>
        public static bool TryConfine(Vector3 point, out Vector3 confined)
        {
            confined = point;
            var closestDistance = float.MaxValue;
            foreach (var bounds in active)
            {
                var closest = bounds.ClosestPoint(point);
                var distance = (closest - point).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;

                closestDistance = distance;
                confined = closest;
                if (distance <= 1e-8f)
                    break;
            }
            return closestDistance < float.MaxValue;
        }

#if UNITY_EDITOR
        private static readonly Color GizmoColor = new(0.45f, 0.8f, 1f);
        private const float Offset = 0.05f;
        private const float FillCellSize = 2f;
        private const int MaxFillCells = 48;
        private const float LineStep = 0.5f;
        private const int MaxLineSteps = 400;

        [NonSerialized] private Mesh gizmoMesh;
        [NonSerialized] private readonly List<Vector3> gizmoLines = new();
        [NonSerialized] private int gizmoHash;

        private void OnDrawGizmos() => DrawGizmo(0.06f, 0.5f);
        private void OnDrawGizmosSelected() => DrawGizmo(0.1f, 0.9f);

        private void OnDestroy()
        {
            if (gizmoMesh != null)
                DestroyImmediate(gizmoMesh);
        }

        /// <summary>
        /// Draws this box's part of the shape all boxes in its scene make together: its faces and edges where they're not
        /// inside another box, and the lines where it meets other boxes.
        /// </summary>
        private void DrawGizmo(float fillAlpha, float lineAlpha)
        {
            var others = new List<SpectatorBounds>();
            var hash = 17;
            foreach (var bounds in active)
            {
                if (bounds.gameObject.scene != gameObject.scene)
                    continue;
                hash = HashCode.Combine(hash, bounds.transform.localToWorldMatrix, bounds.center, bounds.size);
                if (bounds != this)
                    others.Add(bounds);
            }

            if (gizmoMesh == null || hash != gizmoHash)
            {
                gizmoHash = hash;
                BuildGizmo(others);
            }

            Gizmos.matrix = Matrix4x4.identity;
            if (gizmoMesh.vertexCount > 0)
            {
                Gizmos.color = new Color(GizmoColor.r, GizmoColor.g, GizmoColor.b, fillAlpha);
                Gizmos.DrawMesh(gizmoMesh);
            }
            Gizmos.color = new Color(GizmoColor.r, GizmoColor.g, GizmoColor.b, lineAlpha);
            for (var i = 0; i + 1 < gizmoLines.Count; i += 2)
                Gizmos.DrawLine(gizmoLines[i], gizmoLines[i + 1]);
        }

        private struct Face
        {
            public Vector3 Center, Normal, U, V;
            public float HalfU, HalfV;
        }

        private Face[] GetFaces()
        {
            var faces = new Face[6];
            var extents = Extents;
            var axes = new[] { transform.right, transform.up, transform.forward };
            var scale = transform.lossyScale;
            var half = new[] { extents.x * Mathf.Abs(scale.x), extents.y * Mathf.Abs(scale.y), extents.z * Mathf.Abs(scale.z) };
            var worldCenter = transform.TransformPoint(center);
            for (var axis = 0; axis < 3; axis++)
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                for (var sign = 0; sign < 2; sign++)
                {
                    var normal = axes[axis] * (sign == 0 ? 1f : -1f);
                    faces[axis * 2 + sign] = new Face
                    {
                        Center = worldCenter + normal * half[axis],
                        Normal = normal,
                        U = axes[u], V = axes[v],
                        HalfU = half[u], HalfV = half[v],
                    };
                }
            }
            return faces;
        }

        /// <summary>
        /// Builds this box's part of the shared shape. A face is shown where just outside it isn't inside any box. A line is
        /// shown where the shape bends: of the four spots around it (off both its faces), one, three, or two opposite ones are
        /// inside a box. Lines are this box's edges and where its faces cross other boxes' faces.
        /// </summary>
        private void BuildGizmo(List<SpectatorBounds> others)
        {
            if (gizmoMesh == null)
                gizmoMesh = new Mesh { name = "Spectator Bounds Gizmo", hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            gizmoMesh.Clear();
            gizmoLines.Clear();

            bool IsFilled(Vector3 point)
            {
                if (Contains(point))
                    return true;
                foreach (var other in others)
                {
                    if (other.Contains(point))
                        return true;
                }
                return false;
            }

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var faces = GetFaces();

            foreach (var face in faces)
            {
                var countU = Mathf.Clamp(Mathf.CeilToInt(face.HalfU * 2f / FillCellSize), 1, MaxFillCells);
                var countV = Mathf.Clamp(Mathf.CeilToInt(face.HalfV * 2f / FillCellSize), 1, MaxFillCells);
                for (var iu = 0; iu < countU; iu++)
                {
                    for (var iv = 0; iv < countV; iv++)
                    {
                        float u0 = -face.HalfU + face.HalfU * 2f * iu / countU, u1 = -face.HalfU + face.HalfU * 2f * (iu + 1) / countU;
                        float v0 = -face.HalfV + face.HalfV * 2f * iv / countV, v1 = -face.HalfV + face.HalfV * 2f * (iv + 1) / countV;
                        var middle = face.Center + face.U * ((u0 + u1) * 0.5f) + face.V * ((v0 + v1) * 0.5f);
                        if (IsFilled(middle + face.Normal * Offset))
                            continue;

                        // Both sides (own vertices for their own normals), so it also shows from inside
                        for (var side = 0; side < 2; side++)
                        {
                            var start = vertices.Count;
                            vertices.Add(face.Center + face.U * u0 + face.V * v0);
                            vertices.Add(face.Center + face.U * u1 + face.V * v0);
                            vertices.Add(face.Center + face.U * u1 + face.V * v1);
                            vertices.Add(face.Center + face.U * u0 + face.V * v1);
                            if (side == 0)
                                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                            else
                                triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
                        }
                    }
                }
            }

            // The 12 edges: each face draws the two edges at the ends of its U axis, with the neighbouring face's normal
            foreach (var face in faces)
            {
                foreach (var sign in new[] { 1f, -1f })
                {
                    var edgeCenter = face.Center + face.U * (face.HalfU * sign);
                    AddBends(edgeCenter - face.V * face.HalfV, edgeCenter + face.V * face.HalfV, face.Normal, face.U * sign, IsFilled);
                }
            }

            // Where this box's faces cross other boxes' faces
            foreach (var other in others)
            {
                var otherFaces = other.GetFaces();
                foreach (var face in faces)
                {
                    foreach (var otherFace in otherFaces)
                    {
                        if (TryIntersect(face, otherFace, out var from, out var to))
                            AddBends(from, to, face.Normal, otherFace.Normal, IsFilled);
                    }
                }
            }

            gizmoMesh.SetVertices(vertices);
            gizmoMesh.SetTriangles(triangles, 0);
            gizmoMesh.RecalculateNormals();
        }

        /// <summary>Adds the parts of a segment between two faces (with these normals) where the shape bends.</summary>
        private void AddBends(Vector3 from, Vector3 to, Vector3 normalA, Vector3 normalB, Func<Vector3, bool> isFilled)
        {
            var steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, to) / LineStep), 1, MaxLineSteps);
            var runStart = -1;
            for (var i = 0; i <= steps; i++)
            {
                var bends = false;
                if (i < steps)
                {
                    var point = Vector3.Lerp(from, to, (i + 0.5f) / steps);
                    var filled = 0;
                    var pattern = 0;
                    for (var corner = 0; corner < 4; corner++)
                    {
                        var a = (corner & 1) == 0 ? 1f : -1f;
                        var b = (corner & 2) == 0 ? 1f : -1f;
                        if (isFilled(point + (normalA * a + normalB * b) * Offset))
                        {
                            filled++;
                            pattern |= 1 << corner;
                        }
                    }
                    // Two opposite spots (++ and --, or +- and -+) is a bend too; two side by side is flat
                    bends = filled == 1 || filled == 3 || pattern == 0b1001 || pattern == 0b0110;
                }

                if (bends && runStart < 0)
                    runStart = i;
                else if (!bends && runStart >= 0)
                {
                    gizmoLines.Add(Vector3.Lerp(from, to, (float)runStart / steps));
                    gizmoLines.Add(Vector3.Lerp(from, to, (float)i / steps));
                    runStart = -1;
                }
            }
        }

        /// <summary>The segment where two faces cross, if they do.</summary>
        private static bool TryIntersect(Face a, Face b, out Vector3 from, out Vector3 to)
        {
            from = to = default;
            var direction = Vector3.Cross(a.Normal, b.Normal);
            var lengthSquared = direction.sqrMagnitude;
            if (lengthSquared < 1e-6f)
                return false;

            // A point on both planes
            var da = Vector3.Dot(a.Normal, a.Center);
            var db = Vector3.Dot(b.Normal, b.Center);
            var point = (da * Vector3.Cross(b.Normal, direction) + db * Vector3.Cross(direction, a.Normal)) / lengthSquared;

            float min = float.NegativeInfinity, max = float.PositiveInfinity;
            if (!Clip(a.U, a.HalfU, a.Center) || !Clip(a.V, a.HalfV, a.Center) || !Clip(b.U, b.HalfU, b.Center) || !Clip(b.V, b.HalfV, b.Center))
                return false;
            if (max - min < 1e-4f)
                return false;

            from = point + direction * min;
            to = point + direction * max;
            return true;

            // Keeps the part of the line within half of the face's centre along an axis
            bool Clip(Vector3 axis, float half, Vector3 faceCenter)
            {
                var offset = Vector3.Dot(point - faceCenter, axis);
                var rate = Vector3.Dot(direction, axis);
                if (Mathf.Abs(rate) < 1e-6f)
                    return Mathf.Abs(offset) <= half;
                var t0 = (-half - offset) / rate;
                var t1 = (half - offset) / rate;
                if (t0 > t1)
                    (t0, t1) = (t1, t0);
                min = Mathf.Max(min, t0);
                max = Mathf.Min(max, t1);
                return min < max;
            }
        }
#endif
    }
}
