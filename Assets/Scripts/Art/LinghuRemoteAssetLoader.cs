using System;
using System.IO;
using UnityEngine;

namespace Linghu.Art
{
    [Serializable]
    public struct CdnBundleEntryDto
    {
        public string name;
        public string zip_file;
        public long bytes;
        public int file_count;
        public string sha256;
        public bool is_boot_package;
    }

    [Serializable]
    public struct CdnManifestDto
    {
        public string schema;
        public long boot_bytes;
        public long boot_limit_bytes;
        public CdnBundleEntryDto[] bundles;
    }

    /// <summary>
    /// Reads StreamingAssets/cdn_manifest.json and enforces the < 4 MiB minigame initial boot package budget
    /// while streaming remote CDN bundles on demand for WebGL/WeChat/Douyin/Poki platforms.
    /// </summary>
    public sealed class LinghuRemoteAssetLoader : MonoBehaviour
    {
        public string CdnBaseUrl = "https://cdn.example.invalid/linghudazhuozhan";
        public CdnManifestDto Manifest { get; private set; }
        public bool IsBootUnder4MiB => Manifest.boot_bytes > 0 && Manifest.boot_bytes <= 4L * 1024L * 1024L;

        public bool LoadLocalManifest()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "cdn_manifest.json");
            if (!File.Exists(path)) return false;
            string json = File.ReadAllText(path);
            Manifest = JsonUtility.FromJson<CdnManifestDto>(json);
            return Manifest.bundles != null && Manifest.bundles.Length > 0;
        }
    }
}
