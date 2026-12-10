using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoiceHunt.Modding
{
    /// <summary>
    /// The map.json next to a built map. The game reads it to list the map without loading anything else.
    /// </summary>
    [Serializable]
    public class MapManifest
    {
        public const string FileName = "map.json";
        public const string PreviewFileName = "preview.jpg";
        public const int CurrentFormat = 1;

        public int format = CurrentFormat;
        public string id;
        public string title;
        public string author;
        public string description;
        /// <summary>File name of the preview image next to map.json, empty when there is none.</summary>
        public string previewImage;
        public int minPlayers;
        public int maxPlayers;

        public int propCount;
        public int spawnPointCount;

        /// <summary>Addressables address of the map scene.</summary>
        public string sceneAddress;
        public string sdkVersion;
        public string unityVersion;
        /// <summary>UTC time of the build, ISO 8601.</summary>
        public string builtAt;

        public List<MapManifestBuild> builds = new();

        public string ToJson() => JsonUtility.ToJson(this, true);

        public static MapManifest FromJson(string json) => JsonUtility.FromJson<MapManifest>(json);
    }

    /// <summary>The map built for one platform.</summary>
    [Serializable]
    public class MapManifestBuild
    {
        /// <summary>Unity build target name, e.g. StandaloneWindows64. Also the folder the build is in.</summary>
        public string buildTarget;
        /// <summary>Path of the Addressables catalog, relative to map.json.</summary>
        public string catalog;
        /// <summary>SHA-256 of every file of this build. Players with the same hash have the same map.</summary>
        public string contentHash;
        public long sizeBytes;
    }
}
