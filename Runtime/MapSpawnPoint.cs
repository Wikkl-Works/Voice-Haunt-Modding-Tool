using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>A place where players spawn. Faces along the blue arrow (forward).</summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    [AddComponentMenu("Voice Haunt/Map Spawn Point")]
    public class MapSpawnPoint : MonoBehaviour
    {
        private void OnDrawGizmos()
        {
            var position = transform.position;
            var forward = transform.forward;

            Gizmos.color = new Color(0.4f, 1f, 0.5f);
            Gizmos.DrawWireSphere(position + Vector3.up * 0.5f, 0.4f);
            Gizmos.DrawLine(position + Vector3.up * 0.5f, position + Vector3.up * 0.5f + forward);
        }
    }
}
