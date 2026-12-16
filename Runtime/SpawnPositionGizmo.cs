using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>Draws the spawn position gizmos: a sphere where the player stands and a line in the direction they face.</summary>
    internal static class SpawnPositionGizmo
    {
        public static readonly Color HiderColor = new(0.4f, 1f, 0.5f);
        public static readonly Color HunterColor = new(1f, 0.35f, 0.3f);

        public static void Draw(Transform transform, Color color, bool solid)
        {
            var position = transform.position + Vector3.up * 0.5f;
            Gizmos.color = color;
            if (solid)
                Gizmos.DrawSphere(position, 0.4f);
            else
                Gizmos.DrawWireSphere(position, 0.4f);
            Gizmos.DrawLine(position, position + transform.forward);
        }
    }
}
