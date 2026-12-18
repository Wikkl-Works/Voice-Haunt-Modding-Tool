using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>Describes a custom map. Put exactly one in the map scene.</summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    [AddComponentMenu("Voice Haunt/Map Info")]
    [DisallowMultipleComponent]
    public class MapInfo : MonoBehaviour
    {
        [Tooltip("Identifies this map, also on the Workshop. Generated automatically; keep it the same between updates of the map.")]
        [HideInInspector] public string id;

        [Tooltip("The map's Steam Workshop item, set by its first upload. 0 when it isn't uploaded yet.")]
        [HideInInspector] public ulong workshopId;

        public string title;
        [TextArea(2, 6)] public string description;
        [Tooltip("Shown in the map list and on the loading screen.")]
        public Texture2D previewImage;

        [Min(2)] public int minPlayers = 2;
        [Min(2)] public int maxPlayers = 10;

        [Header("Rules")]
        [Tooltip("During the hiding phase, hunters can only see a few metres around them, so they can't watch where the hiders go. Turn it off to let hunters see the whole map while they wait.")]
        public bool hunterBlindnessWhileHiding = true;

#if UNITY_EDITOR
        private void Reset() => EnsureId();
        private void OnValidate() => EnsureId();

        private void EnsureId()
        {
            if (!string.IsNullOrEmpty(id))
                return;

            id = System.Guid.NewGuid().ToString("N");
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif
    }
}
