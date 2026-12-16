namespace VoiceHunt.Modding
{
    /// <summary>Versions and ids the SDK and the game agree on. Bump <see cref="Version"/> together with package.json.</summary>
    public static class ModSdk
    {
        /// <summary>This SDK's version, written into every map it builds.</summary>
        public const string Version = "1.1.0";

        /// <summary>The Unity version the game is built with. Maps must be built with it too.</summary>
        public const string UnityVersion = "6000.3.10f1";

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
