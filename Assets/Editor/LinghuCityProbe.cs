using System;
using System.Collections;
using System.IO;
using Linghu.Art;
using Linghu.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Linghu.Editor
{
    /// Run via tools/probe_city_gate.py. UnityWebRequest needs editor updates, so do not use -quit.
    public static class LinghuCityProbe
    {
        private static IEnumerator _steps;
        private static double _deadline;

        public static void Run()
        {
            _steps = Exercise();
            _deadline = EditorApplication.timeSinceStartup + 120;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            int code = 0;
            try
            {
                Check(EditorApplication.timeSinceStartup < _deadline, "probe timeout");
                if (_steps.MoveNext()) return;
                Debug.Log("CITY_PROBE_PASS");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.update -= Tick;
            (_steps as IDisposable)?.Dispose();
            EditorApplication.Exit(code);
        }

        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static IEnumerator Exercise()
        {
            string origin = Environment.GetEnvironmentVariable("LH_CITY_PROBE");
            string cache = Environment.GetEnvironmentVariable("LH_CITY_PROBE_CACHE");
            string json = File.ReadAllText(Environment.GetEnvironmentVariable("LH_CITY_CATALOG"));
            var entry = CityCatalog.Find(json, "exploration");
            Check(new Uri(origin).IsLoopback && Directory.Exists(cache) && Directory.GetFileSystemEntries(cache).Length == 0,
                "Requires isolated loopback fixture and empty cache");
            Check(!LinghuCityPackageGate.ValidOrigin("http://example.invalid") &&
                !LinghuCityPackageGate.ValidOrigin("file:///example") &&
                LinghuCityPackageGate.ValidOrigin("https://example.invalid/packs"), "CDN origin policy");
            bool rejected = false;
            try { CityCatalog.Find(json.Replace(entry.url, "../outside.zip"), "exploration"); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Unsafe path accepted");

            using var gate = new LinghuCityPackageGate(entry, origin, cache);
            var first = gate.Prepare(false);
            while (first.MoveNext()) yield return null;
            Check(gate.Phase == CityPhase.Consent, "Cold request did not wait for consent");
            var canceled = gate.Prepare(true);
            Check(canceled.MoveNext() && gate.Phase == CityPhase.Downloading, "Expected in-flight download");
            gate.Cancel();
            Check(!canceled.MoveNext() && gate.Phase == CityPhase.Canceled, "Canceled request resumed");

            foreach (string fault in new[] { "missing", "truncated", "damaged" })
            {
                using var bad = new LinghuCityPackageGate(entry, origin + "/" + fault, cache);
                var attempt = bad.Prepare(true);
                bool verifying = false;
                while (attempt.MoveNext())
                {
                    verifying |= bad.Phase == CityPhase.Verifying;
                    yield return null;
                }
                Check(bad.Phase == CityPhase.Failed && (fault != "damaged" || verifying),
                    "Bad archive accepted or SHA check did not run: " + fault);
                Check(Directory.GetFiles(cache, "*", SearchOption.AllDirectories).Length == 0, "Failed download cached");
            }

            var retry = gate.Prepare(true);
            bool sawDownload = false, sawHash = false;
            while (retry.MoveNext())
            {
                Check(gate.Progress >= 0 && gate.Progress <= 1, "Bad progress");
                sawDownload |= gate.Phase == CityPhase.Downloading;
                sawHash |= gate.Phase == CityPhase.Verifying;
                yield return null;
            }
            Check(gate.Phase == CityPhase.Ready && sawDownload && sawHash, "Retry failed");
            foreach (var key in new[] { LinghuBattleArenaView.SlimeKey, LinghuBattleArenaView.BossKey })
            {
                Sprite sprite = gate.ReadSprite(key);
                Check(sprite != null && sprite.texture.width > 0 && sprite.texture.height > 0, "Sprite decode");
                Debug.Log($"CITY_SPRITE {key} {sprite.texture.width}x{sprite.texture.height}");
                var tex = sprite.texture;
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(tex);
            }
            // No usable endpoint. A second instance has to recover the exact archive from disk.
            using var offline = new LinghuCityPackageGate(entry, "", cache);
            var hit = offline.Prepare(false);
            while (hit.MoveNext()) yield return null;
            Check(offline.Phase == CityPhase.Ready, "Offline cache miss");
            var v2 = CityCatalog.Find(json, "exploration");
            v2.version += "-new";
            using var newer = new LinghuCityPackageGate(v2, "", cache);
            var miss = newer.Prepare(false);
            while (miss.MoveNext()) yield return null;
            Check(newer.Phase == CityPhase.Consent, "Expired cache bypassed prompt");
            var files = Directory.GetFiles(cache, "*", SearchOption.AllDirectories);
            Check(files.Length == 1 && files[0].EndsWith(".zip"), "Unexpected partial file");
            byte[] altered = File.ReadAllBytes(files[0]);
            altered[0] ^= 1;
            File.WriteAllBytes(files[0], altered);
            var corrupt = offline.Prepare(false);
            while (corrupt.MoveNext()) yield return null;
            Check(offline.Phase == CityPhase.Consent, "Modified cache accepted");
            foreach (string id in new[] { "desert", "pig" })
            {
                var record = CityCatalog.Find(json, id);
                using var other = new LinghuCityPackageGate(record, origin, cache);
                for (int step = 0; step < 3; step++)
                {
                    var fetch = other.Prepare(step == 1);
                    while (fetch.MoveNext()) yield return null;
                    if (step == 0)
                    {
                        Check(other.Phase == CityPhase.Consent, "Cold gate bypassed " + id);
                        continue;
                    }
                    Check(other.Phase == CityPhase.Ready, "City gate failed " + id);
                    var sprite = other.ReadSprite(id == "desert" ? LinghuBattleArenaView.DesertKey : LinghuBattleArenaView.PigKey);
                    var texture = sprite.texture;
                    UnityEngine.Object.DestroyImmediate(sprite);
                    UnityEngine.Object.DestroyImmediate(texture);
                }
                Check(other.Phase == CityPhase.Ready, "Did not cache " + id);
            }
            Debug.Log("CITY_CHECKS consent cancel 404 truncated sha256 retry progress decode offline stale tamper desert pig");
        }
    }
}
