namespace VoiceHunt.Modding
{
    /// <summary>Ids and values the SDK and the game agree on. The SDK and Unity versions are in package.json.</summary>
    public static class ModSdk
    {
        /// <summary>Voice Haunt's Steam app id; Workshop items are created for this app.</summary>
        public const uint SteamAppId = 5573870;

        /// <summary>Workshop tag of every map.</summary>
        public const string WorkshopMapTag = "Map";

        /// <summary>
        /// Length of a map's sound cycle (s): every prop plays once per cycle, at its <see cref="HauntableProp.timing"/>.
        /// Build Map plans the automatic timings for this length, and the game plays them with it.
        /// </summary>
        public const float SoundCycleSeconds = 10f;
    }
}
