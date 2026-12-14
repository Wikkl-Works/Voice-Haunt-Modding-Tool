using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>
    /// Where hunters wait during the hiding phase, out of sight of the hiders (e.g. a closed-off room). When the search
    /// phase starts they move to the <see cref="HiderSpawnPosition"/>s. Faces along the blue arrow (forward).
    /// </summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    [AddComponentMenu("Voice Haunt/Hunter Spawn Position")]
    public class HunterSpawnPosition : MonoBehaviour
    {
        private void OnDrawGizmos() => SpawnPositionGizmo.Draw(transform, SpawnPositionGizmo.HunterColor, solid: false);
    }
}
