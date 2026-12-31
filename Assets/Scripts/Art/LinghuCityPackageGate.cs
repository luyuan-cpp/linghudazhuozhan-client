using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;

namespace Linghu.Art
{
    [Serializable]
    public sealed class CityPackage
    {
        public string theme, city_id, city_name, version, pack, url, sha256;
        public long bytes;
        public int file_count;
        public bool startup;
    }

    [Serializable]
    public sealed class CityCatalog
    {
        public int schema;
        public CityPackage[] cities;

        // Only the build-pinned catalog is authoritative. A downloaded ZIP cannot supply its own digest.
        public static CityPackage Find(string json, string city)
        {
            CityCatalog catalog = JsonUtility.FromJson<CityCatalog>(json);
            if (catalog?.schema != 1 || catalog.cities == null) throw new InvalidDataException("Missing city catalog");
            CityPackage main = null;
            foreach (var entry in catalog.cities)
            {
                if (!entry.startup) continue;
                if (main != null || entry.city_id != "main") throw new InvalidDataException("Ambiguous startup");
                main = entry;
            }
            CityPackage result = null;
            foreach (var entry in catalog.cities)
            {
                if (main == null || entry.theme != main.theme || entry.city_id != city) continue;
                if (result != null || !SafeId(entry.theme) || !SafeId(city) || !SafeId(entry.version)
                    || string.IsNullOrWhiteSpace(entry.city_name) || entry.sha256?.Length != 64
                    || !Array.TrueForAll(entry.sha256.ToCharArray(), c => "0123456789abcdef".IndexOf(c) >= 0)
                    || entry.pack != $"pack_{entry.theme}_city_{city}"
                    || entry.url != $"{entry.sha256}/{entry.pack}.zip"
                    || entry.bytes <= 0 || entry.bytes > 16 * 1024 * 1024 || entry.file_count <= 0)
                    throw new InvalidDataException("Invalid city record");
                result = entry;
            }
            return result ?? throw new InvalidDataException("City not in startup theme");
        }

        private static bool SafeId(string value) => !string.IsNullOrEmpty(value) && value.Length <= 64 &&
            Array.TrueForAll(value.ToCharArray(), c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-');
    }

    public enum CityPhase { Checking, Consent, Downloading, Verifying, Ready, Failed, Canceled }

    public interface ICityPackageGate : IDisposable
    {
        CityPackage Package { get; }
        CityPhase Phase { get; }
        float Progress { get; }
        float KiBPerSecond { get; }
        IEnumerator Prepare(bool allowDownload);
        void Cancel();
        Sprite ReadSprite(string key);
    }

    /// One serial operation per gate. Never extracts file names from the archive onto disk.
    public sealed class LinghuCityPackageGate : ICityPackageGate
    {
        public CityPackage Package { get; }
        public CityPhase Phase { get; private set; }
        public float Progress { get; private set; }
        public float KiBPerSecond { get; private set; }
        private readonly string _cache, _baseUrl;
        private UnityWebRequest _request;
        private byte[] _verified;
        private int _generation;

        public LinghuCityPackageGate(CityPackage package, string baseUrl, string cacheRoot)
        {
            Package = package;
            _baseUrl = baseUrl?.TrimEnd('/');
            _cache = string.IsNullOrEmpty(cacheRoot) ? null : Path.Combine(cacheRoot, "linghu-cities",
                $"{package.pack}-{package.version}-{package.sha256}.zip");
        }

        public static bool ValidOrigin(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && string.IsNullOrEmpty(u.UserInfo)
            && string.IsNullOrEmpty(u.Query) && string.IsNullOrEmpty(u.Fragment)
            && (u.Scheme == "https" || (u.Scheme == "http" && u.IsLoopback));

        public void Cancel()
        {
            _generation++;
            if (_request != null)
            {
                _request.Abort();
                _request.Dispose();
                _request = null;
            }
            _verified = null;
            Phase = CityPhase.Canceled;
        }

        public void Dispose() => Cancel();

        private byte[] ReadCache()
        {
            try
            {
                if (_cache != null && File.Exists(_cache) && new FileInfo(_cache).Length == Package.bytes)
                    return File.ReadAllBytes(_cache);
            }
            catch (Exception e) { Debug.LogWarning("City cache read: " + e.GetType().Name); }
            return null;
        }

        private void WriteCache(byte[] data)
        {
            if (_cache == null) return;
            string temp = _cache + ".part";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_cache));
                File.WriteAllBytes(temp, data);
                if (File.Exists(_cache)) File.Delete(_cache);
                File.Move(temp, _cache);
#if UNITY_WEBGL && !UNITY_EDITOR
                LinghuSyncCityCache();
#endif
            }
            catch (Exception e) { Debug.LogWarning("City cache write: " + e.GetType().Name); }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void LinghuSyncCityCache();
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LinghuCityCacheBegin(string key, byte[] source, int size);
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LinghuCityCachePoll(int id, [System.Runtime.InteropServices.Out] byte[] dest, int size);

        // Use CacheStorage first so moving between / and /full/ never requires another
        // download on supported browsers. Keep the Unity cache as a fallback for older builds.
        private IEnumerator BrowserCache(byte[] source, byte[] dest, Action<bool> done)
        {
            int size = (int)Package.bytes;
            int id = LinghuCityCacheBegin("/cdn/themes/" + Package.url + "?version=" + Package.version, source, size);
            float deadline = Time.realtimeSinceStartup + 4f;
            try
            {
                while (Time.realtimeSinceStartup < deadline)
                {
                    int status = LinghuCityCachePoll(id, dest, size);
                    if (status != 0) { done(status == 1); yield break; }
                    yield return null;
                }
            }
            finally { LinghuCityCachePoll(id, null, 0); }
        }
#endif

        // Keep the browser responsive during managed SHA-256. Cancellation also invalidates suspended enumerators.
        public IEnumerator Prepare(bool allowDownload)
        {
            Cancel();
            int generation = _generation;
            Progress = KiBPerSecond = 0;
            Phase = CityPhase.Checking;
            byte[] data = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            bool shared = false;
            if (!allowDownload)
            {
                byte[] buffer = new byte[(int)Package.bytes];
                var read = BrowserCache(null, buffer, ok => shared = ok);
                using (read as IDisposable)
                    while (read.MoveNext()) { yield return null; if (generation != _generation) yield break; }
                if (shared) data = buffer;
            }
#endif
            if (!allowDownload && data == null) data = ReadCache();
            if (!allowDownload && data == null) { Phase = CityPhase.Consent; yield break; }
            if (allowDownload)
            {
                if (!ValidOrigin(_baseUrl)) { Phase = CityPhase.Failed; yield break; }
                Phase = CityPhase.Downloading;
                float started = Time.realtimeSinceStartup;
                UnityWebRequestAsyncOperation op = null;
                try
                {
                    _request = UnityWebRequest.Get(_baseUrl + "/" + Package.url);
                    _request.timeout = 45;
                    _request.redirectLimit = 0;
                    op = _request.SendWebRequest();
                }
                catch (Exception e) { Debug.LogWarning("City request: " + e.GetType().Name); }
                while (op != null && !op.isDone)
                {
                    if (_request.downloadedBytes > (ulong)Package.bytes) { _request.Abort(); break; }
                    Progress = (float)_request.downloadedBytes / Package.bytes;
                    KiBPerSecond = _request.downloadedBytes / 1024f / Mathf.Max(.01f, Time.realtimeSinceStartup - started);
                    yield return null;
                    if (generation != _generation) yield break;
                }
                if (op != null && _request.result == UnityWebRequest.Result.Success &&
                    _request.responseCode == 200 && _request.downloadedBytes == (ulong)Package.bytes)
                    data = _request.downloadHandler.data;
                _request?.Dispose();
                _request = null;
                if (data == null || data.LongLength != Package.bytes) { Phase = CityPhase.Failed; yield break; }
                Phase = CityPhase.Verifying;
            }

            using var hash = SHA256.Create();
            for (int offset = 0; offset < data.Length;)
            {
                int count = Math.Min(256 * 1024, data.Length - offset);
                hash.TransformBlock(data, offset, count, data, offset);
                offset += count;
                Progress = (float)offset / data.Length;
                yield return null;
                if (generation != _generation) yield break;
            }
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            string actual = BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
            if (actual != Package.sha256)
            {
                Phase = allowDownload ? CityPhase.Failed : CityPhase.Consent;
                yield break;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!shared)
            {
                var write = BrowserCache(data, null, ok => shared = ok);
                using (write as IDisposable)
                    while (write.MoveNext()) { yield return null; if (generation != _generation) yield break; }
                if (allowDownload && !shared) WriteCache(data);
            }
#else
            if (allowDownload) WriteCache(data);
#endif
            _verified = data;
            Phase = CityPhase.Ready;
            Debug.Log($"CITY_READY {Package.pack} source={(allowDownload ? "cdn" : "cache")} bytes={data.Length}");
        }

        // Only an exact application-owned logical key is decoded. No arbitrary filesystem extraction.
        public Sprite ReadSprite(string key)
        {
            if (_verified == null || Phase != CityPhase.Ready) throw new InvalidOperationException("Unverified city");
            using var zip = new ZipArchive(new MemoryStream(_verified, false), ZipArchiveMode.Read);
            var entry = zip.GetEntry(key);
            if (zip.Entries.Count != Package.file_count || entry == null || entry.Length < 24 || entry.Length > 8388608)
                throw new InvalidDataException("Invalid city sprite");
            using var input = entry.Open();
            using var reader = new BinaryReader(input);
            byte[] png = reader.ReadBytes((int)entry.Length);
            if (png.Length != entry.Length || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
                png[16] != 0 || png[17] != 0 || png[20] != 0 || png[21] != 0 ||
                png[18] * 256 + png[19] > 2048 || png[22] * 256 + png[23] > 2048)
                throw new InvalidDataException("Invalid city PNG");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                { name = key, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            try
            {
                if (!texture.LoadImage(png, true)) throw new InvalidDataException("City PNG decode failed");
                var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                sprite.name = key;
                return sprite;
            }
            catch { UnityEngine.Object.Destroy(texture); throw; }
        }
    }
}
