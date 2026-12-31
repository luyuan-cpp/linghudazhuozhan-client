using System;
using System.Collections;
using System.Collections.Generic;
using Linghu.Art;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    [Serializable]
    public sealed class WebFeature
    {
        public CityPackage package;
        public string[] keys;
    }

    [Serializable]
    public sealed class WebPlan
    {
        public string[] local;
        public WebFeature[] features;
    }

    [Serializable]
    public struct WebImageBinding
    {
        public Image image;
        public string key;
    }

    public sealed partial class LinghuGameApp
    {
        [HideInInspector] public WebFeature[] webFeatures;
        [HideInInspector] public WebImageBinding[] webImages;
        private bool SplitWeb => webFeatures != null && webFeatures.Length != 0;
        private readonly HashSet<string> _mounted = new HashSet<string>();
        private bool _boardReady;

        // The staged WebGL player omits inactive panels and the arena from its scene dependencies.
        private bool RequireBattle(string mode, Action enter)
        {
            if (!SplitWeb) return false;
            var packs = new List<WebFeature>();
            foreach (var pack in webFeatures)
            {
                string id = pack.package.city_id;
                if (id == "journal" || (id == "monsters" && mode != "coop_expedition")) continue;
                if (!_mounted.Contains(id)) packs.Add(pack);
            }
            if (packs.Count != 0) return BeginPacks(packs, enter);
            if (!_boardReady)
            {
                arenaView.Initialize(artRegistry, Camera.main);
                _boardReady = true;
            }
            return false;
        }

        private bool RequireIcon(string key, Action show)
        {
            if (!SplitWeb) return false;
            foreach (var pack in webFeatures)
                if (!_mounted.Contains(pack.package.city_id) && Array.IndexOf(pack.keys, key) >= 0)
                    return BeginPacks(new List<WebFeature> { pack }, show);
            return false;
        }

        private bool BeginPacks(List<WebFeature> packs, Action enter)
        {
            if (_cityGate == null) StartCoroutine(PreparePacks(packs, enter, false));
            return true;
        }

        private void PackDialog(List<WebFeature> pending, Action enter, bool busy, bool failed)
        {
            long bytes = 0;
            foreach (var pack in pending) bytes += pack.package.bytes;
            string title = pending.Count == 1 ? pending[0].package.city_name : "对战资源";
            OpenFeatureModal(title, $"{pending.Count} 个分包 · {bytes / 1048576f:F2} MiB", title,
                failed ? "资源下载或校验失败。\n已完成的分包会保留，可重试剩余部分。"
                    : busy ? "正在检查本地缓存…" : "首次使用需要下载所选功能的资源。\n校验通过后自动继续，可随时取消。",
                "ui/spring-mode-badges-v1/classic.png", busy ? "准备中" : failed ? "重新下载" : "下载并继续",
                busy ? null : () => StartCoroutine(PreparePacks(pending, enter, true)));
            _cityModal = true;
            btnFeatureModalConfirm.interactable = !busy;
            btnFeatureModalCancel.GetComponentInChildren<TMP_Text>(true).text = busy ? "取消下载" : "暂不下载";
            if (busy) focusNavigator?.SetInitialFocus(btnFeatureModalCancel);
        }

        private IEnumerator PreparePacks(List<WebFeature> packs, Action enter, bool download)
        {
            PackDialog(packs, enter, true, false);
            var missing = new List<WebFeature>();
            for (int i = 0; i < packs.Count; i++)
            {
                WebFeature pack = packs[i];
                var gate = new LinghuCityPackageGate(pack.package, remoteLoader.CityOrigin(), Application.persistentDataPath);
                _cityGate = gate;
                var task = gate.Prepare(download);
                bool failed = false;
                using (task as IDisposable)
                {
                    while (_cityGate == gate)
                    {
                        try { if (!task.MoveNext()) break; }
                        catch (Exception e) { Debug.LogWarning("Pack: " + e.GetType().Name); failed = true; break; }
                        if (download)
                        {
                            string phase = gate.Phase == CityPhase.Verifying ? "校验" : "下载";
                            featureModalBodyText.text = $"{i+1}/{packs.Count}  {pack.package.city_name}\n{phase} {gate.Progress:P0}   {gate.KiBPerSecond:F0} KiB/s";
                        }
                        yield return null;
                    }
                }
                if (_cityGate != gate) yield break;
                if (!failed && gate.Phase == CityPhase.Ready)
                {
                    // Stage the entire group before exposing any of its sprites to gameplay.
                    var sprites = new Dictionary<string, Sprite>();
                    try
                    {
                        featureModalBodyText.text = $"{i+1}/{packs.Count}  {pack.package.city_name}\n正在载入资源…";
                        float start = Time.realtimeSinceStartup;
                        foreach (string key in pack.keys)
                        {
                            try { sprites.Add(key, gate.ReadSprite(key)); }
                            catch (Exception e) { Debug.LogWarning("Pack sprite: " + e.GetType().Name); failed = true; break; }
                            if (Time.realtimeSinceStartup - start > .008f)
                            {
                                yield return null;
                                if (_cityGate != gate) yield break;
                                start = Time.realtimeSinceStartup;
                            }
                        }
                        if (!failed)
                        {
                            foreach (var binding in webImages)
                                if (sprites.TryGetValue(binding.key, out var image)) binding.image.sprite = image;
                            artRegistry.Mount(sprites);
                            _mounted.Add(pack.package.city_id);
                            sprites.Clear();
                        }
                    }
                    finally { foreach (var sprite in sprites.Values) ReleaseSprite(sprite); }
                }
                else if (!download && !failed && gate.Phase == CityPhase.Consent) missing.Add(pack);
                else failed = true;
                gate.Dispose();
                _cityGate = null;
                if (failed)
                {
                    missing.AddRange(packs.GetRange(i, packs.Count-i));
                    PackDialog(missing, enter, false, true);
                    yield break;
                }
            }
            if (missing.Count != 0) { PackDialog(missing, enter, false, false); yield break; }
            if (_cityModal) CloseFeatureModal();
            enter();
        }
    }
}
