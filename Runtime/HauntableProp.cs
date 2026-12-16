using System.Collections.Generic;
using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>
    /// Marks an object in a map as hauntable. At runtime Voice Haunt puts this object inside a real AudioProp,
    /// so it gets the outline, ghost mouth, health, haunt effects and networking of every official prop.
    /// </summary>
    /// <remarks>
    /// Shared with the map SDK: AssetBundles find this script by assembly, namespace and class name,
    /// so never rename or move it out of the VoiceHunt.Modding assembly. This assembly must not reference game code.
    /// </remarks>
    [AddComponentMenu("Voice Haunt/Hauntable Prop")]
    [DisallowMultipleComponent]
    public class HauntableProp : MonoBehaviour
    {
        [Tooltip("Name shown in-game. Leave empty to use the GameObject's name.")]
        public string displayName;

        [Tooltip("The sounds this prop makes. One is picked at random each round, and a ghost haunting it has to imitate that one.")]
        public List<AudioClip> sounds = new();

        [Tooltip("Volume of this prop's sounds.")]
        [Range(0f, 1f)] public float volume = 1f;

        [Tooltip("Let Build Map pick when in the map's sound cycle this prop plays: props that can be heard together (close " +
                 "by, few walls in between) are kept apart. Turn off to set the timing yourself.")]
        public bool automaticTiming = true;

        [Tooltip("When in the map's sound cycle this prop plays (0-1). Every prop plays once per cycle at its own timing, so " +
                 "give props that can be heard together timings far apart, so they don't play over each other.")]
        [Range(0f, 1f)] public float timing;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;

        public bool HasSound => sounds != null && sounds.Exists(clip => clip != null);

        private void OnDrawGizmosSelected()
        {
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return;

            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);

            Gizmos.color = HasSound ? new Color(0.4f, 0.9f, 1f) : Color.red;
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
