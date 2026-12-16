using System;
using System.IO;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>
    /// Versions read from this SDK's package.json, so a release only has to bump that file.
    /// </summary>
    public static class SdkPackage
    {
        [Serializable]
        private class PackageManifest
        {
            public string version;
            public string unity;
            public string unityRelease;
        }

        private static PackageManifest manifest;

        /// <summary>This SDK's version ("version"), e.g. "1.2.0". Written into every map it builds. Null if package.json can't be read.</summary>
        public static string Version => Manifest?.version;

        /// <summary>
        /// The Unity version Voice Haunt is built with ("unity" + "unityRelease"), e.g. "6000.7.0f1".
        /// Maps must be built with exactly this version. Null if package.json can't be read.
        /// </summary>
        public static string GameUnityVersion
        {
            get
            {
                var m = Manifest;
                if (string.IsNullOrEmpty(m?.unity) || string.IsNullOrEmpty(m.unityRelease))
                    return null;
                return $"{m.unity}.{m.unityRelease}";
            }
        }

        private static PackageManifest Manifest => manifest ??= Read();

        private static PackageManifest Read()
        {
            try
            {
                var package = PackageInfo.FindForAssembly(typeof(ModSdk).Assembly);
                if (package == null)
                    return null;

                var path = Path.Combine(package.resolvedPath, "package.json");
                return JsonUtility.FromJson<PackageManifest>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Voice Haunt SDK] Couldn't read package.json: {e.Message}");
                return null;
            }
        }
    }
}
