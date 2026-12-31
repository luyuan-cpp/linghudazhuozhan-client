using System;
using System.Collections;
using Linghu.Art;
using TMPro;
using UnityEngine;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
        private ICityPackageGate _cityGate;
        private Sprite _explorerSlime, _explorerBoss;
        private bool _cityModal;

        // Both public entry paths (including external callers) must pass the same gate before creating a room.
        private bool AwaitCity(string mode, Action enter)
        {
            if (mode != "coop_expedition" || (_explorerSlime != null && _explorerBoss != null)) return false;
            if (_cityGate != null) return true;
            try
            {
                var city = CityCatalog.Find(remoteLoader.cityCatalogJson, "exploration");
                StartCoroutine(PrepareCity(city, false, enter));
            }
            catch (Exception e)
            {
                Debug.LogWarning("City catalog: " + e.GetType().Name);
                SetStatus("探险秘境资源清单不可用，请更新客户端后重试");
            }
            return true;
        }

        private void ResetCityRequest()
        {
            _cityGate?.Dispose();
            _cityGate = null;
            if (!_cityModal) return;
            _cityModal = false;
            btnFeatureModalConfirm.interactable = true;
            var label = btnFeatureModalCancel.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "返回大厅";
        }

        private void CityDialog(CityPackage city, Action enter, bool busy, bool failed)
        {
            if (featureModalPanel == null || btnFeatureModalConfirm == null || btnFeatureModalCancel == null)
            {
                SetStatus("下载窗口暂不可用，已取消进入");
                return;
            }
            string size = $"{city.bytes / 1048576.0:F2} MiB";
            OpenFeatureModal(city.city_name, $"合作探险 · 资源包 {size}", "秘境地图",
                failed ? "下载或资源校验失败。\n请检查网络和存储空间后重试。"
                : busy ? "正在连接下载服务…" : $"首次进入需下载 {size} 地图资源。\n完成校验后自动进入，之后可离线使用。",
                "ui/spring-mode-badges-v1/classic.png",
                busy ? "准备中" : failed ? "重新下载" : "立即下载并进入",
                busy ? null : () => StartCoroutine(PrepareCity(city, true, enter)));
            _cityModal = true;
            var label = btnFeatureModalCancel.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = busy ? "取消下载" : "暂不进入";
            btnFeatureModalConfirm.interactable = !busy;
            if (busy && focusNavigator != null) focusNavigator.SetInitialFocus(btnFeatureModalCancel);
        }

#if UNITY_EDITOR
        public void PreviewCityDialog(CityPhase phase)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Use the actual city entry in Play Mode");
            var city = CityCatalog.Find(remoteLoader.cityCatalogJson, "exploration");
            CityDialog(city, null, phase == CityPhase.Downloading, phase == CityPhase.Failed);
        }
#endif

        private IEnumerator PrepareCity(CityPackage city, bool download, Action enter)
        {
            if (download)
            {
                CityDialog(city, enter, true, false);
                if (!_cityModal) yield break;
            }
            var gate = new LinghuCityPackageGate(city, remoteLoader.CityOrigin(), Application.persistentDataPath);
            _cityGate = gate;
            var task = gate.Prepare(download);
            bool failed = false;
            using (task as IDisposable)
            {
                while (_cityGate == gate)
                {
                    try { if (!task.MoveNext()) break; }
                    catch (Exception e)
                    {
                        Debug.LogWarning("City preparation: " + e.GetType().Name);
                        failed = true;
                        break;
                    }
                    if (download && featureModalBodyText != null)
                        featureModalBodyText.text = gate.Phase == CityPhase.Verifying
                            ? $"下载完成\n正在校验资源  {gate.Progress:P0}"
                            : $"正在下载  {gate.Progress:P0}\n{gate.Progress * city.bytes / 1048576f:F2} / {city.bytes / 1048576f:F2} MiB   {gate.KiBPerSecond:F0} KiB/s";
                    yield return null;
                }
            }
            if (_cityGate != gate) yield break;
            if (!failed && gate.Phase == CityPhase.Ready)
            {
                try
                {
                    _explorerSlime = gate.ReadSprite(LinghuBattleArenaView.SlimeKey);
                    _explorerBoss = gate.ReadSprite(LinghuBattleArenaView.BossKey);
                    arenaView.BindExpedition(_explorerSlime, _explorerBoss);
                }
                catch (Exception e)
                {
                    ReleaseExpedition();
                    Debug.LogWarning("City sprites: " + e.GetType().Name);
                    failed = true;
                }
            }
            var phase = gate.Phase;
            if (_cityModal) CloseFeatureModal();
            else ResetCityRequest();
            if (!failed && phase == CityPhase.Ready) enter();
            else CityDialog(city, enter, false, failed || phase != CityPhase.Consent);
        }

        private void OnDestroy()
        {
            _cityGate?.Dispose();
            ReleaseExpedition();
        }

        private void ReleaseExpedition()
        {
            ReleaseSprite(_explorerSlime);
            ReleaseSprite(_explorerBoss);
            _explorerSlime = _explorerBoss = null;
        }

        private static void ReleaseSprite(Sprite sprite)
        {
            if (sprite == null) return;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
    }
}
