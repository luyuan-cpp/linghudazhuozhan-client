using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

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
    /// Reads StreamingAssets/cdn_manifest.json across Desktop (File I/O) and WebGL/Android (UnityWebRequest)
    /// and enforces the < 4 MiB minigame initial boot package budget.
    /// </summary>
    public sealed class LinghuRemoteAssetLoader : MonoBehaviour
    {
        [HideInInspector] public string cityCatalogJson;
        public string CdnBaseUrl = "";

        public string CityOrigin()
        {
            if (!string.IsNullOrWhiteSpace(CdnBaseUrl)) return CdnBaseUrl;
#if UNITY_WEBGL && !UNITY_EDITOR
            return Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var page)
                ? new Uri(page, "/cdn/themes").AbsoluteUri : "";
#else
            return "http://127.0.0.1:28749/cdn/themes";
#endif
        }
        public CdnManifestDto Manifest { get; private set; }
        public bool IsBootUnder4MiB => Manifest.boot_bytes > 0 && Manifest.boot_bytes <= 4L * 1024L * 1024L;

        public bool LoadLocalManifest()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "cdn_manifest.json");
            if (path.Contains("://") || !File.Exists(path)) return false;
            string json = File.ReadAllText(path);
            Manifest = JsonUtility.FromJson<CdnManifestDto>(json);
            return Manifest.bundles != null && Manifest.bundles.Length > 0;
        }

        public IEnumerator LoadLocalManifestCoroutine(Action<bool> onComplete = null)
        {
            if (LoadLocalManifest())
            {
                onComplete?.Invoke(true);
                yield break;
            }
            string url = Application.streamingAssetsPath.TrimEnd('/', '\\') + "/cdn_manifest.json";
            using var req = UnityWebRequest.Get(url);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
            {
                try
                {
                    Manifest = JsonUtility.FromJson<CdnManifestDto>(req.downloadHandler.text);
                    onComplete?.Invoke(Manifest.bundles != null && Manifest.bundles.Length > 0);
                    yield break;
                }
                catch { }
            }
            onComplete?.Invoke(false);
        }
    }
}
