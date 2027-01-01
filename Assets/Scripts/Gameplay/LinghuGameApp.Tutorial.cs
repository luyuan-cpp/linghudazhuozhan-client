using System;
using Linghu.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
#pragma warning disable 0649
        [Serializable] private struct GuideProfile { public bool tutorial_done; }
        [Serializable] private struct GuideResult { public GuideProfile profile; public bool ok; }
#pragma warning restore 0649
        private bool _guideReplay, _guideActive, _guideMoved, _guidePlaced;
        private float _guideStart;
        private Vector2 _guideOrigin;
        private Button _guideSkip;
        private TMP_Text _guideArrow;
        private string GuideKey => "linghu.guide.v1." + (string.IsNullOrEmpty(_profile.user_id) ? "local" : _profile.user_id);

        private void OpenSettings()
        {
            OpenFeatureModal("操作设置", "新手引导 · 45 秒", "离线演武",
                "在实战中学习移动、放泡、反制与连锁。\n引导过程中随时可以跳过。\n纯净模式会减弱震屏。",
                PartyIcon, "重温引导", () => ReplayGuide());
            Alternate(_clarityMode ? "关闭纯净" : "开启纯净", () => { CloseFeatureModal(); OnClickToggleClarity(); });
        }

        private void ReplayGuide()
        {
            if (AwaitCity("classic_pvp", ReplayGuide)) return;
            _guideReplay = true;
            StartOfflineSandbox("classic_pvp");
        }

        private void SyncGuide()
        {
            string key = GuideKey;
            StartCoroutine(networkClient.GetJson<GuideResult>("/api/v1/profile", (ok, data, _) =>
            {
                if (!ok || !data.ok || key != GuideKey) return;
                if (data.profile.tutorial_done)
                {
                    PlayerPrefs.SetInt(key, 1);
                    PlayerPrefs.Save();
                    if (!_guideReplay) HideGuide();
                }
                else if (PlayerPrefs.GetInt(key) == 1 || PlayerPrefs.GetInt("linghu.guide.v1.local") == 1)
                    CompleteGuide();
            }));
        }

        private void CompleteGuide()
        {
            HideGuide();
            PlayerPrefs.SetInt(GuideKey, 1);
            PlayerPrefs.Save();
            if (!string.IsNullOrEmpty(networkClient.AuthToken))
                StartCoroutine(networkClient.PostJson<RoomStartReqDto, GuideResult>("/api/v1/tutorial/complete", default, null));
        }

        private void HideGuide()
        {
            if (_guideActive && calloutBanner != null && _calloutTimer <= 0) calloutBanner.SetActive(false);
            _guideActive = _guideReplay = false;
            if (_guideSkip != null) _guideSkip.gameObject.SetActive(false);
            if (_guideArrow != null) _guideArrow.gameObject.SetActive(false);
        }

        private void BeginGuide()
        {
            if (!_guideReplay && PlayerPrefs.GetInt(GuideKey) == 1) return;
            if (btnBackToLobby == null || calloutText == null) return;
            if (_guideSkip == null)
            {
                _guideSkip = Instantiate(btnBackToLobby, btnBackToLobby.transform.parent);
                _guideSkip.name = "SkipTutorial";
                var rect = (RectTransform)_guideSkip.transform;
                rect.anchoredPosition += new Vector2(0, -102);
                _guideSkip.GetComponentInChildren<TMP_Text>(true).text = "跳过引导";
                _guideSkip.onClick = new Button.ButtonClickedEvent();
                _guideSkip.onClick.AddListener(CompleteGuide);
                _guideArrow = Instantiate(calloutText, battleHudPanel.transform);
                _guideArrow.raycastTarget = false;
                _guideArrow.text = "▼";
                _guideArrow.color = new Color(1f, .83f, .15f);
                _guideArrow.rectTransform.anchorMin = _guideArrow.rectTransform.anchorMax = new Vector2(.5f, .5f);
                _guideArrow.rectTransform.sizeDelta = new Vector2(80, 62);
            }
            _guideStart = -1;
            _guideActive = true;
            _guideMoved = _guidePlaced = false;
            _guideSkip.gameObject.SetActive(true);
        }

        private void GuideStep(BattleSnapshotDto snap)
        {
            if (!_guideActive || snap.players == null) return;
            if (snap.phase == "finished") { HideGuide(); return; }
            string user = _sandbox.IsActive ? "local_player" : _profile.user_id;
            foreach (var me in snap.players)
            {
                if (me.user_id != user) continue;
                if (_guideStart < 0)
                {
                    _guideStart = Time.unscaledTime;
                    _guideOrigin = new Vector2(me.x, me.y);
                }
                float elapsed = Time.unscaledTime - _guideStart;
                if (elapsed >= 45) { CompleteGuide(); return; }
                _guideMoved |= (new Vector2(me.x, me.y) - _guideOrigin).sqrMagnitude > 0.2f;
                if (snap.bubbles != null) foreach (var b in snap.bubbles) if (b.owner_id == user) _guidePlaced = true;
                string hint;
                Button target;
                if (me.state == "trapped")
                {
                    target = btnUseNeedle;
                    hint = me.needles > 0 ? "被困了！点针自救" : "针已用完，等待队友救援";
                }
                else if (_squadHint != null)
                {
                    hint = _squadHint;
                    target = _squadButton;
                }
                else if (elapsed < 9 && !_guideMoved && !_guidePlaced)
                {
                    hint = "1/4  按方向键，走出起点";
                    target = btnTouchUp;
                }
                else if (elapsed < 21)
                {
                    hint = _guidePlaced ? "2/4  放泡成功！绕到墙角，避开十字水波" : "2/4  靠近木箱放泡，马上拐弯躲开";
                    target = _guidePlaced ? btnTouchUp : btnPlaceBubble;
                }
                else if (elapsed < 33)
                {
                    hint = "3/4  面朝糖泡踢开它，被困时点针自救";
                    target = btnKickBubble;
                }
                else
                {
                    hint = snap.mode == "coop_expedition" ? "4/4  靠近被困队友救援，一起围攻首领" : "4/4  沿直线接上第二颗泡，触发连锁";
                    target = btnPlaceBubble;
                }
                if (target != null)
                {
                    var rt = (RectTransform)target.transform;
                    _guideArrow.gameObject.SetActive(true);
                    _guideArrow.rectTransform.position = rt.TransformPoint(rt.rect.center + Vector2.up *
                        (rt.rect.height / 2 + 30 + 7 * Mathf.Sin(elapsed * 6)));
                }
                if (_calloutTimer <= 0 || me.state == "trapped")
                {
                    calloutText.text = hint;
                    calloutBanner.SetActive(true);
                }
                return;
            }
        }
    }
}
