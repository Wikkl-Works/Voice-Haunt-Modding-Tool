namespace VoiceHunt.Modding
{
    /// <summary>
    /// Where the game finds a mod's files at runtime. Maps built with the SDK use <c>{VoiceHunt.Modding.ModPaths.Root}</c>
    /// as their Addressables load path; the game sets <see cref="Root"/> to the mod's folder before loading its catalog.
    /// </summary>
    /// <remarks>Shared with the map SDK: never rename or move it out of the VoiceHunt.Modding assembly.</remarks>
    public static class ModPaths
    {
        public static string Root { get; set; } = string.Empty;
    }
}
