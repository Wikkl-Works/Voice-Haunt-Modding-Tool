using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>Describes a custom map. Put exactly one in the map scene.</summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    [AddComponentMenu("Voice Haunt/Map Info")]
    [DisallowMultipleComponent]
    public class MapInfo : MonoBehaviour
    {
        public string title;
        public string author;
        [TextArea(2, 6)] public string description;
        [Tooltip("Shown in the map list and on the loading screen.")]
        public Texture2D previewImage;

        [Min(2)] public int minPlayers = 2;
        [Min(2)] public int maxPlayers = 10;
    }
}
