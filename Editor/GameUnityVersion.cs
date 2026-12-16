using System;
using System.IO;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>
    /// The Unity version Voice Haunt is built with, read from this SDK's package.json ("unity" + "unityRelease").
    /// Maps must be built with exactly this version.
    /// </summary>
    public static class GameUnityVersion
    {
        private static string value;

        /// <summary>E.g. "6000.7.0f1", or null if package.json can't be read.</summary>
        public static string Value => value ??= Read();

        [Serializable]
        private class PackageManifest
        {
            public string unity;
            public string unityRelease;
        }

        private static string Read()
        {
            try
            {
                var package = PackageInfo.FindForAssembly(typeof(ModSdk).Assembly);
                if (package == null)
                    return null;

                var path = Path.Combine(package.resolvedPath, "package.json");
                var manifest = JsonUtility.FromJson<PackageManifest>(File.ReadAllText(path));
                if (string.IsNullOrEmpty(manifest?.unity) || string.IsNullOrEmpty(manifest.unityRelease))
                    return null;

                return $"{manifest.unity}.{manifest.unityRelease}";
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Voice Haunt SDK] Couldn't read the Unity version from package.json: {e.Message}");
                return null;
            }
        }
    }
}
