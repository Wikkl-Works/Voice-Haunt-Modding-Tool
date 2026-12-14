using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>
    /// Where hiders spawn at the start of the round, and where the hunters are let loose when the search phase starts
    /// (and where players respawn later in the round). Faces along the blue arrow (forward).
    /// </summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    [AddComponentMenu("Voice Haunt/Hider Spawn Position")]
    public class HiderSpawnPosition : MonoBehaviour
    {
        private void OnDrawGizmos() => SpawnPositionGizmo.Draw(transform, SpawnPositionGizmo.HiderColor, solid: true);
    }
}
