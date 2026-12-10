using System;

namespace VoiceHunt.Modding
{
    /// <summary>
    /// Which components a map may contain. The SDK checks this before building a map, and the game uses the same rules when
    /// loading one, so a map that passes in the SDK also loads in the game.
    /// </summary>
    public static class ModRules
    {
        public const string ModdingAssembly = "VoiceHunt.Modding";

        private static readonly string[] AllowedAssemblyPrefixes =
        {
            "UnityEngine",            // Built-in components (rendering, physics, audio, animation, UI, ...)
            "Unity.RenderPipelines.", // URP (camera/light data, decals, volumes)
            "Unity.TextMeshPro",
        };

        /// <summary>True when a component of this type is allowed in a map.</summary>
        public static bool IsAllowedComponent(Type type)
        {
            if (type == null)
                return false;

            var assembly = type.Assembly.GetName().Name;
            if (assembly == ModdingAssembly)
                return true;

            foreach (var prefix in AllowedAssemblyPrefixes)
            {
                if (assembly.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
