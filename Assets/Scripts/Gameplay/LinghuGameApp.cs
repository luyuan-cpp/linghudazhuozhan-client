using System.Collections;
using System.Collections.Generic;
using Linghu.Art;
using Linghu.Input;
using Linghu.Network;
using Linghu.Platform;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    /// <summary>
    /// Main cross-platform controller for 《灵葫大作战》:
    /// wires Lobby / Fair Shop / Never-Expiring Travel Pass / 1-4 Player Online Rooms / Instant Offline Sandbox /
    /// Smooth 60Hz BattleArenaView + Layered Audio Bus + Event-Driven VFX/SFX + Touch & Modal Gamepad Focus.
    /// </summary>
    public sealed class LinghuGameApp : MonoBehaviour
    {
        [Header("Scene Wiring")]
        public LinghuArtRegistry artRegistry;
        public LinghuNetworkClient networkClient;
        public LinghuUnifiedInputController inputController;
        public LinghuSafeAreaFitter safeAreaFitter;
        public LinghuUiFocusNavigator focusNavigator;
        public LinghuRemoteAssetLoader remoteLoader;
        public LinghuBattleArenaView arenaView;
        public LinghuAudioController audioController;

        [Header("Panels")]
        public GameObject lobbyPanel;
        public GameObject battleHudPanel;
        public CanvasGroup hudCanvasGroup;
        public GameObject settlementPanel;

        [Header("UI Wiring")]
        public Text statusText;
        public Text redlineBannerText;
        public Text battleHudText;
        public Text settlementText;
        public GameObject calloutBanner;
        public Text calloutText;
        public Image backgroundImage;
        public Image logoImage;
        public Image settlementCrestImage;
        public Image muteIconImage;
        public Image netStateImage;
        public Image[] heroPortraitImages;
        public Image[] bubbleSkinPreviewImages;
        public Button btnLogin;
        public Button btnOfflinePractice;
        public Button btnQuickMatch;
        public Button btnCoopExpedition;
        public Button btnSwitchHero;
        public Button btnSwitchBubbleSkin;
        public Button btnShopFairBuy;
        public Button btnAdFreeOrReward;
        public Button btnPassClaim;
        public Button btnSeasonRetro;
        public Button btnWeekendCup;
        public Button btnWorkshop;
        public Button btnToggleMute;
        public Button btnClarityMode;
        public Button btnPlaceBubble;
        public Button btnUseNeedle;
        public Button btnKickBubble;
        public Button btnPushBox;
        public Button btnTouchUp;
        public Button btnTouchDown;
        public Button btnTouchLeft;
        public Button btnTouchRight;
        public Button btnBackToLobby;
        public Button btnSettlementClose;

        private readonly string[] _heroes = { "guan_yu", "lin_chong", "sun_wukong", "zhao_yun" };
        private readonly string[] _heroNames = { "关羽", "林冲", "孙悟空", "赵云" };
        private readonly string[] _skins = { "", "1189", "1445" };
        private readonly string[] _skinNames = { "默认灵葫泡", "春雷灯笼(1189)", "金龙贺岁(1445)" };
        private readonly string[] _botDifficulties = { "casual", "normal", "master" };
        private readonly string[] _botDifficultyNames = { "陪练", "常规", "宗师" };

        private readonly LinghuLocalSandbox _sandbox = new LinghuLocalSandbox();
        private readonly HashSet<string> _audioSeenEvents = new HashSet<string>();
        private int _audioLastTick = -1;
        private IPlatformService _platform;
        private UserProfileDto _profile;
        private CatalogDto _catalog;
        private string _activeRoomId = "";
        private int _heroIndex;
        private int _skinIndex = 1; // Showcase 0-P2W Spring lantern bubble skin by default in offline preview
        private int _botDifficultyIndex = 1; // Default "normal" human-like PvE profile
        private string _selectedAffix = "standard";
        private bool _inBattle;
        private bool _matchFinished;
        private bool _clarityMode;
        private float _sandboxAccum;
        private float _calloutTimer;
        private int _prevBubbleCount;
        private Coroutine _reconnectRoutine;

        private void Awake()
        {
            Application.runInBackground = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            Application.targetFrameRate = -1;
#else
            Application.targetFrameRate = 60;
#endif
            _platform = PlatformServiceFactory.CreateActive();
            if (safeAreaFitter != null) safeAreaFitter.BindPlatform(_platform);
            if (artRegistry == null) artRegistry = Resources.Load<LinghuArtRegistry>("LinghuArtRegistry");
        }

        private void Start()
        {
            if (arenaView != null) arenaView.Initialize(artRegistry, Camera.main);
            if (audioController != null)
            {
                audioController.artRegistry = artRegistry;
                audioController.PlayLobbyBgm();
            }

            WireButtons();
            WireInput();
            if (remoteLoader != null) StartCoroutine(remoteLoader.LoadLocalManifestCoroutine());
            if (networkClient != null)
            {
                networkClient.OnBattleSnapshot += HandleBattleSnapshot;
                networkClient.OnStatusLog += SetStatus;
                networkClient.OnBattleConnected += HandleBattleConnected;
                networkClient.OnBattleDisconnected += HandleBattleDisconnected;
            }
            ApplyInitialSprites();
            UpdateSelectionHighlights();
            UpdateMuteIcon();
            UpdateClarityButtonLabel();
            SetNetStateBadge("online");
            ShowLobby();
            SetRedlineBanner("不肝·不氪·不像上班·随时玩 | 0数值外观直购 | 通行证永不过期 | 1-4人随时开黑");
            SetStatus($"当前底座：{_platform.Capabilities.channelName} | 角色：{_heroNames[_heroIndex]} | 糖泡：{_skinNames[_skinIndex]}（可直接点「离线演武」或「登录灵葫堂」）");
        }

        private void Update()
        {
            if (_calloutTimer > 0f)
            {
                _calloutTimer -= Time.unscaledDeltaTime;
                if (_calloutTimer <= 0f && calloutBanner != null) calloutBanner.SetActive(false);
            }
            if (!_inBattle || !_sandbox.IsActive) return;
            _sandboxAccum += Mathf.Min(Time.deltaTime, 0.1f);
            while (_sandboxAccum >= 0.05f)
            {
                _sandboxAccum -= 0.05f;
                var snap = _sandbox.Step(0.05f);
                if (!string.IsNullOrEmpty(_sandbox.LastSfxEvent))
                    audioController?.PlaySfx(_sandbox.LastSfxEvent);
                HandleBattleSnapshot(snap);
            }
        }

        private void WireButtons()
        {
            if (btnLogin != null) btnLogin.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickLogin(); });
            if (btnOfflinePractice != null) btnOfflinePractice.onClick.AddListener(() => { audioController?.PlayUiClick(); StartOfflineSandbox("classic_pvp"); });
            if (btnQuickMatch != null) btnQuickMatch.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickCreateAndStart("classic_pvp", "chain_fire"); });
            if (btnCoopExpedition != null) btnCoopExpedition.onClick.AddListener(() =>
            {
                audioController?.PlayUiClick();
                if (string.IsNullOrEmpty(networkClient?.AuthToken)) StartOfflineSandbox("coop_expedition");
                else OnClickCreateAndStart("coop_expedition", "treasure_drop");
            });
            if (btnSwitchHero != null) btnSwitchHero.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickSwitchHero(); });
            if (btnSwitchBubbleSkin != null) btnSwitchBubbleSkin.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickSwitchBubbleSkin(); });
            if (btnShopFairBuy != null) btnShopFairBuy.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickBuyCosmeticBubble(); });
            if (btnAdFreeOrReward != null) btnAdFreeOrReward.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickVoluntaryAdReward(); });
            if (btnPassClaim != null) btnPassClaim.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickClaimPass(); });
            if (btnSeasonRetro != null) btnSeasonRetro.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickSeasonState(); });
            if (btnWeekendCup != null) btnWeekendCup.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickWeekendCupAndShowcase(); });
            if (btnWorkshop != null) btnWorkshop.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickWorkshopPlay(); });
            if (btnToggleMute != null) btnToggleMute.onClick.AddListener(() => { audioController?.ToggleMute(); UpdateMuteIcon(); SetStatus(audioController != null && audioController.IsMuted ? "已静音" : "声音已开启"); });
            if (btnClarityMode != null) btnClarityMode.onClick.AddListener(() => { audioController?.PlayUiClick(); OnClickToggleClarity(); });
            if (btnPlaceBubble != null) btnPlaceBubble.onClick.AddListener(TriggerPlaceBubble);
            if (btnUseNeedle != null) btnUseNeedle.onClick.AddListener(TriggerUseNeedle);
            if (btnKickBubble != null) btnKickBubble.onClick.AddListener(() => inputController?.TriggerVirtualKick());
            if (btnPushBox != null) btnPushBox.onClick.AddListener(() => inputController?.TriggerVirtualPush());
            if (btnBackToLobby != null) btnBackToLobby.onClick.AddListener(() => { audioController?.PlayUiClick(); ReturnToLobby(); });
            if (btnSettlementClose != null) btnSettlementClose.onClick.AddListener(() => { audioController?.PlayUiClick(); ReturnToLobby(); });

            WireTouchHold(btnTouchUp, "N");
            WireTouchHold(btnTouchDown, "S");
            WireTouchHold(btnTouchLeft, "W");
            WireTouchHold(btnTouchRight, "E");
        }

        private void WireTouchHold(Button btn, string dir)
        {
            if (btn == null) return;
            var trigger = btn.gameObject.GetComponent<EventTrigger>() ?? btn.gameObject.AddComponent<EventTrigger>();
            var downEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            downEntry.callback.AddListener(_ => inputController?.SetVirtualDirection(dir));
            trigger.triggers.Add(downEntry);

            var upEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            upEntry.callback.AddListener(_ => inputController?.SetVirtualDirection(""));
            trigger.triggers.Add(upEntry);

            var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exitEntry.callback.AddListener(_ =>
            {
                if (inputController != null && inputController.CurrentDirection == dir)
                    inputController.SetVirtualDirection("");
            });
            trigger.triggers.Add(exitEntry);
        }

        private void WireInput()
        {
            if (inputController == null) return;
            inputController.OnMoveDirectionChanged += dir =>
            {
                if (_sandbox.IsActive) _sandbox.SetMove(dir);
                else
                {
                    arenaView?.SetLocalControl(_profile.user_id, dir, true);
                    if (string.IsNullOrEmpty(dir)) networkClient?.SendBattleCommand("stop");
                    else networkClient?.SendBattleCommand("move", dir);
                }
            };
            inputController.OnPlaceBubblePressed += TriggerPlaceBubble;
            inputController.OnUseNeedlePressed += TriggerUseNeedle;
            inputController.OnKickBubblePressed += () =>
            {
                if (_sandbox.IsActive) _sandbox.KickBubble();
                else networkClient?.SendBattleCommand("kick_bubble");
            };
            inputController.OnPushBoxPressed += () =>
            {
                if (_sandbox.IsActive) _sandbox.PushBox();
                else networkClient?.SendBattleCommand("push_box");
            };
            inputController.OnEmotePressed += em => networkClient?.SendBattleCommand("emote", "", em);
        }

        private void TriggerPlaceBubble()
        {
            if (_sandbox.IsActive) _sandbox.PlaceBubble();
            else networkClient?.SendBattleCommand("place_bubble");
        }

        private void TriggerUseNeedle()
        {
            if (_sandbox.IsActive) _sandbox.UseNeedle();
            else networkClient?.SendBattleCommand("use_needle");
        }

        private void ShowLobby()
        {
            StopAutoReconnect();
            _inBattle = false;
            _matchFinished = false;
            _sandbox.Stop();
            inputController?.ClearAll();
            if (calloutBanner != null) calloutBanner.SetActive(false);
            _calloutTimer = 0f;
            if (lobbyPanel != null) lobbyPanel.SetActive(true);
            if (battleHudPanel != null) battleHudPanel.SetActive(false);
            if (settlementPanel != null) settlementPanel.SetActive(false);
            if (hudCanvasGroup != null)
            {
                hudCanvasGroup.interactable = true;
                hudCanvasGroup.blocksRaycasts = true;
            }
            if (arenaView != null)
            {
                arenaView.SetLocalControl("", "", false);
                arenaView.SetArenaVisible(false);
            }
            audioController?.PlayLobbyBgm();
            if (focusNavigator != null && btnOfflinePractice != null) focusNavigator.SetInitialFocus(btnOfflinePractice);
        }

        private void EnterBattleUi()
        {
            StopAutoReconnect();
            _inBattle = true;
            _matchFinished = false;
            _prevBubbleCount = 0;
            _audioSeenEvents.Clear();
            _audioLastTick = -1;
            if (calloutBanner != null) calloutBanner.SetActive(false);
            _calloutTimer = 0f;
            if (arenaView != null)
            {
                arenaView.competitiveClarityMode = _clarityMode;
                arenaView.SetLocalControl(_sandbox.IsActive ? "local_player" : _profile.user_id, "", !_sandbox.IsActive);
            }
            SetNetStateBadge("online");
            if (lobbyPanel != null) lobbyPanel.SetActive(false);
            if (battleHudPanel != null) battleHudPanel.SetActive(true);
            if (settlementPanel != null) settlementPanel.SetActive(false);
            if (hudCanvasGroup != null)
            {
                hudCanvasGroup.interactable = true;
                hudCanvasGroup.blocksRaycasts = true;
            }
            audioController?.PlayBattleBgm();
            if (focusNavigator != null && btnPlaceBubble != null) focusNavigator.SetInitialFocus(btnPlaceBubble);
        }

        public void ReturnToLobby()
        {
            StopAutoReconnect();
            _activeRoomId = "";
            networkClient?.DisconnectBattle();
            ShowLobby();
            SetStatus("已返回灵葫堂大厅");
        }

        private void OnClickToggleClarity()
        {
            _clarityMode = !_clarityMode;
            _profile.competitive_clarity_mode = _clarityMode;
            if (arenaView != null) arenaView.competitiveClarityMode = _clarityMode;
            UpdateClarityButtonLabel();
            SyncProfileLoadoutIfLoggedIn();
            ShowCallout(_clarityMode ? "竞技纯净模式已开启：统一标准糖泡轮廓并减弱震屏" : "竞技纯净模式已关闭：完整呈现外观皮肤与动态特效");
            SetStatus(_clarityMode ? "竞技纯净模式：开启（0-P2W 高可读轮廓）" : "竞技纯净模式：关闭");
        }

        private void UpdateClarityButtonLabel()
        {
            if (btnClarityMode == null) return;
            var txt = btnClarityMode.GetComponentInChildren<Text>();
            if (txt != null) txt.text = _clarityMode ? "纯净模式:开" : "纯净模式:关";
        }

        private void UpdateMuteIcon()
        {
            if (muteIconImage == null || artRegistry == null) return;
            bool muted = audioController != null && audioController.IsMuted;
            var sp = artRegistry.GetSprite(muted ? "ui/spring-sound-toggle-v1/muted.png" : "ui/spring-sound-toggle-v1/sound-on.png");
            if (sp != null) muteIconImage.sprite = sp;
        }

        private void SetNetStateBadge(string state)
        {
            if (netStateImage == null || artRegistry == null) return;
            string key = state == "reconnecting" ? "ui/spring-network-states-v1/reconnecting.png"
                : (state == "lost" ? "ui/spring-network-states-v1/connection-lost.png" : "ui/spring-network-states-v1/online.png");
            var sp = artRegistry.GetSprite(key);
            if (sp != null) netStateImage.sprite = sp;
        }

        private void ShowCallout(string text)
        {
            if (string.IsNullOrEmpty(text) || calloutText == null) return;
            calloutText.text = text;
            if (calloutBanner != null) calloutBanner.SetActive(true);
            _calloutTimer = 3.5f;
        }

        private void HandleBattleConnected()
        {
            StopAutoReconnect();
            SetNetStateBadge("online");
        }

        private void HandleBattleDisconnected()
        {
            if (!_inBattle || _matchFinished || _sandbox.IsActive || string.IsNullOrEmpty(_activeRoomId)) return;
            SetNetStateBadge("reconnecting");
            if (_reconnectRoutine == null)
                _reconnectRoutine = StartCoroutine(AutoReconnectCoroutine());
        }

        private void StopAutoReconnect()
        {
            if (_reconnectRoutine != null)
            {
                StopCoroutine(_reconnectRoutine);
                _reconnectRoutine = null;
            }
        }

        private IEnumerator AutoReconnectCoroutine()
        {
            float[] backoffs = { 1.0f, 2.0f, 4.0f };
            for (int i = 0; i < backoffs.Length; i++)
            {
                if (!_inBattle || _matchFinished || string.IsNullOrEmpty(_activeRoomId)) { _reconnectRoutine = null; yield break; }
                ShowCallout($"网络波动，正在自动重连 ({i + 1}/{backoffs.Length})...");
                yield return new WaitForSecondsRealtime(backoffs[i]);
                if (!_inBattle || _matchFinished || networkClient == null) { _reconnectRoutine = null; yield break; }

                bool done = false;
                bool ok = false;
                RoomStartRespDto resp = default;
                yield return networkClient.PostJson<RoomStartReqDto, RoomStartRespDto>(
                    "/api/v1/rooms/reconnect",
                    new RoomStartReqDto { room_id = _activeRoomId },
                    (rOk, rData, _) => { ok = rOk && rData.ok; resp = rData; done = true; });
                if (done && ok)
                {
                    networkClient.ConnectBattle(resp.battle_ws_url, resp.room_id, resp.ticket);
                    _reconnectRoutine = null;
                    yield break;
                }
            }
            SetNetStateBadge("lost");
            ShowCallout("重连失败，请检查网络或返回灵葫堂重新开局");
            _reconnectRoutine = null;
        }

        public void StartOfflineSandbox(string mode)
        {
            _sandbox.Start(_heroes[_heroIndex], _skins[_skinIndex], mode, "resonance_spring_wealth_hall", _botDifficulties[_botDifficultyIndex]);
            EnterBattleUi();
            var initial = _sandbox.Step(0.0f);
            HandleBattleSnapshot(initial);
        }

        public void OnClickCycleBotDifficulty()
        {
            _botDifficultyIndex = (_botDifficultyIndex + 1) % _botDifficulties.Length;
            SetStatus($"已切换拟人演武AI档位：【{_botDifficultyNames[_botDifficultyIndex]}】（0数值差异，仅调反应节奏与连环预判深度）");
        }

        private void OnClickSwitchHero()
        {
            _heroIndex = (_heroIndex + 1) % _heroes.Length;
            UpdateSelectionHighlights();
            SyncProfileLoadoutIfLoggedIn();
            SetStatus($"已切换经典主角：{_heroNames[_heroIndex]}（全员基础战斗数值完全一致，0-P2W）");
        }

        private void OnClickSwitchBubbleSkin()
        {
            _skinIndex = (_skinIndex + 1) % _skins.Length;
            UpdateSelectionHighlights();
            SyncProfileLoadoutIfLoggedIn();
            SetStatus($"已切换纯外观糖泡皮肤：{_skinNames[_skinIndex]}（0数值加成）");
        }

        private void UpdateSelectionHighlights()
        {
            if (heroPortraitImages != null)
            {
                for (int i = 0; i < heroPortraitImages.Length; i++)
                {
                    if (heroPortraitImages[i] == null) continue;
                    bool sel = i == _heroIndex;
                    heroPortraitImages[i].color = sel ? Color.white : new Color(0.65f, 0.65f, 0.65f, 0.85f);
                    heroPortraitImages[i].transform.localScale = sel ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
                }
            }
            if (bubbleSkinPreviewImages != null)
            {
                for (int i = 0; i < bubbleSkinPreviewImages.Length; i++)
                {
                    if (bubbleSkinPreviewImages[i] == null) continue;
                    bool sel = (_skinIndex == i + 1);
                    bubbleSkinPreviewImages[i].color = sel ? Color.white : new Color(0.70f, 0.70f, 0.70f, 0.88f);
                    bubbleSkinPreviewImages[i].transform.localScale = sel ? new Vector3(1.08f, 1.08f, 1f) : Vector3.one;
                }
            }
        }

        private void SyncProfileLoadoutIfLoggedIn()
        {
            if (string.IsNullOrEmpty(networkClient?.AuthToken) || _profile.save_version <= 0) return;
            var saveReq = new ProfileSaveReqDto
            {
                expected_version = _profile.save_version,
                selected_hero_id = _heroes[_heroIndex],
                equipped_bubble = string.IsNullOrEmpty(_skins[_skinIndex]) ? "" : "bubble_" + _skins[_skinIndex],
                equipped_outfit = _profile.equipped_outfit,
                equipped_resonance = _profile.equipped_resonance,
                equipped_frame = _profile.equipped_frame,
                equipped_companion = _profile.equipped_companion,
                equipped_mount_skin = _profile.equipped_mount_skin,
                equipped_dye = _profile.equipped_dye,
                competitive_clarity_mode = _profile.competitive_clarity_mode
            };
            StartCoroutine(networkClient.PostJson<ProfileSaveReqDto, ProfileRespDto>("/api/v1/profile/save", saveReq, (ok, resp, _) =>
            {
                if (ok && resp.ok) _profile = resp.profile;
            }));
        }

        private void ApplyInitialSprites()
        {
            if (artRegistry == null) return;
            if (backgroundImage != null)
            {
                var bg = artRegistry.GetSprite("ui/spring-festival-v6/login_bg_spring.png");
                if (bg != null) backgroundImage.sprite = bg;
            }
            if (logoImage != null)
            {
                var lg = artRegistry.GetSprite("ui/spring-festival-v6/logo_spring.png")
                         ?? artRegistry.GetSprite("branding/linghu-wordmark-login-1024.png");
                if (lg != null) logoImage.sprite = lg;
            }
            string[] heroKeys =
            {
                "ui/spring-festival-v6/portrait_role_1_spring.png",
                "ui/spring-festival-v6/portrait_role_2_spring.png",
                "ui/spring-festival-v6/portrait_role_3_spring.png",
                "ui/spring-festival-v6/portrait_role_4_spring.png"
            };
            if (heroPortraitImages != null)
            {
                for (int i = 0; i < heroPortraitImages.Length && i < heroKeys.Length; i++)
                {
                    if (heroPortraitImages[i] != null)
                    {
                        var sp = artRegistry.GetSprite(heroKeys[i]);
                        if (sp != null) heroPortraitImages[i].sprite = sp;
                    }
                }
            }
            string[] skinKeys =
            {
                "effects/bubbles/skins/1189/00.png",
                "effects/bubbles/skins/1445/00.png"
            };
            if (bubbleSkinPreviewImages != null)
            {
                for (int i = 0; i < bubbleSkinPreviewImages.Length && i < skinKeys.Length; i++)
                {
                    if (bubbleSkinPreviewImages[i] != null)
                    {
                        var sp = artRegistry.GetSprite(skinKeys[i]);
                        if (sp != null) bubbleSkinPreviewImages[i].sprite = sp;
                    }
                }
            }
        }

        public void OnClickLogin()
        {
            var ticket = _platform.AcquireLoginTicket("linghu_player_01", _heroNames[_heroIndex]);
            var req = new LoginReqDto { user_id = ticket.userId, nickname = ticket.nickname, platform = ticket.platformId };
            StartCoroutine(networkClient.PostJson<LoginReqDto, LoginRespDto>("/api/v1/auth/login", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok)
                {
                    SetStatus("联机服未启动（可点「离线演武」单机试玩，或先运行 tools/dev_stack.ps1）：" + err);
                    return;
                }
                networkClient.AuthToken = resp.token;
                _profile = resp.profile;
                _clarityMode = _profile.competitive_clarity_mode;
                if (arenaView != null) arenaView.competitiveClarityMode = _clarityMode;
                UpdateClarityButtonLabel();
                _platform.SyncCloudSaveMetadata(_profile.save_version, _profile.selected_hero_id);
                SyncProfileLoadoutIfLoggedIn();
                SetStatus($"已登录 {_profile.nickname} | 玉璧:{_profile.jade_balance} | 外观币:{_profile.cosmetic_coins} | 蓄水池:{_profile.reservoir_coins}");
                StartCoroutine(networkClient.GetJson<CatalogDto>("/api/v1/catalog", (cok, cat, cerr) =>
                {
                    if (cok) _catalog = cat;
                }));
            }));
        }

        public void OnClickCreateAndStart(string mode, string affix)
        {
            if (string.IsNullOrEmpty(networkClient?.AuthToken))
            {
                StartOfflineSandbox(mode);
                return;
            }
            _selectedAffix = affix;
            var createReq = new RoomCreateReqDto
            {
                mode = mode,
                map_id = "spring_town_01",
                affix = affix,
                bot_difficulty = _botDifficulties[_botDifficultyIndex]
            };
            StartCoroutine(networkClient.PostJson<RoomCreateReqDto, RoomRespDto>("/api/v1/rooms/create", createReq, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("建房失败：" + err); return; }
                _activeRoomId = resp.room.room_id;
                _platform.ShareFriendRoomInvite(_activeRoomId, mode);
                StartCoroutine(networkClient.PostJson<RoomStartReqDto, RoomStartRespDto>("/api/v1/rooms/start",
                    new RoomStartReqDto { room_id = _activeRoomId }, (sok, sresp, serr) =>
                    {
                        if (!sok || !sresp.ok) { SetStatus("开局失败：" + serr); return; }
                        EnterBattleUi();
                        SetStatus($"联机房间 {_activeRoomId} 开战！词缀:{_selectedAffix}");
                        networkClient.ConnectBattle(sresp.battle_ws_url, sresp.room_id, sresp.ticket);
                    }));
            }));
        }

        public void OnClickBuyCosmeticBubble()
        {
            var sample = new ShopItemDto
            {
                item_id = "bubble_1189",
                name = "春雷灯笼糖泡",
                price_jade = 120,
                combat_bonus = 0,
                is_gacha = false
            };
            if (!LinghuFairPlayGuard.ValidateShopItem(sample, out string reason)) { SetStatus(reason); return; }
            if (!_platform.RequestFairPurchase(sample.item_id, sample.price_jade, sample.combat_bonus, sample.is_gacha, out string receipt, out string perr))
            {
                SetStatus(perr);
                return;
            }
            var req = new ShopPurchaseReqDto { receipt_id = receipt, item_id = sample.item_id };
            StartCoroutine(networkClient.PostJson<ShopPurchaseReqDto, ShopPurchaseRespDto>("/api/v1/shop/purchase", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("购买提示（需先登录联机服）：" + err); return; }
                _profile = resp.profile;
                SetStatus($"已直购 0 数值外观【{sample.name}】，剩余玉璧:{_profile.jade_balance}");
            }));
        }

        public void OnClickVoluntaryAdReward()
        {
            if (!LinghuFairPlayGuard.ValidateAdRequest("voluntary_rewarded", out string reason)) { SetStatus(reason); return; }
            _platform.RequestVoluntaryRewardedAd(_profile.ad_free_card_owned, out bool skipped, out string adStatus);
            var req = new AdRewardReqDto { ad_type = "voluntary_rewarded" };
            StartCoroutine(networkClient.PostJson<AdRewardReqDto, AdRewardRespDto>("/api/v1/ads/reward", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("领奖提示（需先登录联机服）：" + err); return; }
                _profile = resp.profile;
                SetStatus($"{adStatus} | 跳过广告:{resp.ad_skipped || skipped} | 外观币+{resp.coins_granted}");
            }));
        }

        public void OnClickClaimPass()
        {
            var req = new RoomStartReqDto { room_id = "" };
            StartCoroutine(networkClient.PostJson<RoomStartReqDto, LoginRespDto>("/api/v1/pass/claim", req, (ok, resp, err) =>
            {
                SetStatus(ok ? "已领取永不过期游历通行证可领奖励（绝不赛季清零）" : "通行证提示（需先登录联机服）：" + err);
            }));
        }

        public void OnClickSeasonState()
        {
            StartCoroutine(networkClient.GetJson<SeasonStateRespDto>("/api/v1/season/state", (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("赛季查询提示（需联机服运行）：" + err); return; }
                if (!LinghuFairPlayGuard.ValidateSeasonCycle(resp.active_season, out string reason)) { SetStatus(reason); return; }
                int badges = resp.unlocked_badges != null ? resp.unlocked_badges.Length : 0;
                SetStatus($"第{resp.active_season.season_term}期【{resp.active_season.name}】积分:{resp.season_points}/{resp.active_season.max_points} | 永久徽章:{badges}枚 | 溢出积分自动回溯往期徽章");
            }));
        }

        public void OnClickWeekendCupAndShowcase()
        {
            StartCoroutine(networkClient.GetJson<CupStateRespDto>("/api/v1/cup/state", (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("周末杯提示（需联机服运行）：" + err); return; }
                if (!LinghuFairPlayGuard.ValidateCupPrediction(0, !resp.zero_gambling, out string reason)) { SetStatus(reason); return; }
                string champHint = (resp.champions != null && resp.champions.Length > 0)
                    ? $" | 冠军橱窗：{resp.champions[0].nickname}（可1h试穿或85折抄穿搭）"
                    : "";
                if (!string.IsNullOrEmpty(networkClient?.AuthToken) && resp.matches != null && resp.matches.Length > 0)
                {
                    var m = resp.matches[0];
                    StartCoroutine(networkClient.PostJson<CupPredictReqDto, CupPredictRespDto>("/api/v1/cup/predict",
                        new CupPredictReqDto { match_id = m.match_id, picked_team = m.team_a }, (pok, presp, _) =>
                        {
                            if (pok && presp.ok && LinghuFairPlayGuard.ValidateCupPrediction(presp.stake_cost, presp.gambling, out string _))
                                SetStatus($"周末杯零押注助威成功：【{presp.picked_team}】（押注:0/非对赌）{champHint}");
                            else
                                SetStatus($"周末杯赛程就绪（0押注非对赌）{champHint}");
                        }));
                    return;
                }
                SetStatus($"周末杯赛程就绪（0押注非对赌，登录后可免费助威）{champHint}");
            }));
        }

        public void OnClickWorkshopPlay()
        {
            if (string.IsNullOrEmpty(networkClient?.AuthToken))
            {
                SetStatus("残局工坊需先点击「登录灵葫堂」联机挑战（或点「离线演武」直接单机开打）");
                return;
            }
            StartCoroutine(networkClient.GetJson<WorkshopListRespDto>("/api/v1/workshop/list", (ok, resp, err) =>
            {
                if (!ok || !resp.ok || resp.puzzles == null || resp.puzzles.Length == 0)
                {
                    SetStatus("残局工坊暂无已自证发布关卡：" + err);
                    return;
                }
                var top = resp.puzzles[0];
                StartCoroutine(networkClient.PostJson<WorkshopPlayReqDto, WorkshopPlayRespDto>("/api/v1/workshop/play",
                    new WorkshopPlayReqDto { puzzle_id = top.puzzle_id, is_author_verify = false }, (pok, presp, perr) =>
                    {
                        if (!pok || !presp.ok) { SetStatus("残局开局失败：" + perr); return; }
                        _activeRoomId = presp.room_id;
                        EnterBattleUi();
                        SetStatus($"残局工坊【{top.title}】开战！（限泡:{top.bubble_limit}，零数值解谜）");
                        networkClient.ConnectBattle(presp.battle_ws_url, presp.room_id, presp.ticket);
                    }));
            }));
        }

        private void HandleBattleSnapshot(BattleSnapshotDto snap)
        {
            if (arenaView != null) arenaView.RenderSnapshot(snap);

            int bCount = snap.bubbles != null ? snap.bubbles.Length : 0;
            DispatchSnapshotEventsUiAndAudio(snap, !_sandbox.IsActive);
            if (!_sandbox.IsActive && (snap.events == null || snap.events.Length == 0) && bCount > _prevBubbleCount)
                audioController?.PlaySfx("bubble-place");
            _prevBubbleCount = bCount;

            int pCount = snap.players != null ? snap.players.Length : 0;
            int tCount = snap.triggers != null ? snap.triggers.Length : 0;
            string bossAlert = snap.boss.telegraph_sec > 0.05f ? " [蓄力预警!]" : (snap.boss.enraged ? " [狂暴]" : "");
            string bossLine = snap.boss.active ? $" | 首领:{snap.boss.name} HP {snap.boss.hp}/{snap.boss.max_hp}({snap.boss.phase}){bossAlert}" : "";
            string diffTag = string.IsNullOrEmpty(snap.bot_difficulty) ? "" : $" AI:{snap.bot_difficulty}";
            string extraTag = string.IsNullOrEmpty(snap.secondary_affix) ? "" : $"+{snap.secondary_affix}";
            string duelTag = snap.golden_duel_active ? " [朱金战帖]" : "";
            string puzzleTag = snap.mode == "workshop_puzzle" ? $" 剩余泡泡:{snap.bubbles_remaining}" : "";
            if (battleHudText != null)
            {
                battleHudText.text = $"模式:{snap.mode} 词缀:{snap.affix}{extraTag}{duelTag}{diffTag}{puzzleTag} 剩余:{snap.remaining_sec:F1}s | 角色:{pCount} 泡泡:{bCount} 机关:{tCount} 波次:{snap.wave}{bossLine} | WASD走位 Space放泡 E铜针 F踢泡 G推箱";
            }
            if (snap.phase == "finished" && settlementPanel != null && !settlementPanel.activeSelf)
            {
                _matchFinished = true;
                StopAutoReconnect();
                settlementPanel.SetActive(true);
                inputController?.ClearAll();
                focusNavigator?.SetModalOverlay(hudCanvasGroup, btnSettlementClose);
                audioController?.DuckBgm(1.6f, 0.30f);

                string crestKey = snap.winner_team == 1 ? "ui/results/victory.png"
                    : (snap.winner_team == 2 ? "ui/results/defeat.png" : "ui/results/draw.png");
                if (settlementCrestImage != null && artRegistry != null)
                {
                    var crest = artRegistry.GetSprite(crestKey);
                    if (crest != null) settlementCrestImage.sprite = crest;
                }
                if (settlementText != null)
                {
                    settlementText.text = snap.winner_team == 1
                        ? "大获全胜！奖励已记入永不过期游历通行证"
                        : (snap.winner_team == 2 ? "再接再厉！随时再来一局无体力限制" : "势均力敌！双方握手言和");
                }
                if (!_sandbox.IsActive)
                    audioController?.PlaySfx(snap.winner_team == 1 ? "victory" : (snap.winner_team == 2 ? "defeat" : "draw"), 0f, 0.5f);
            }
        }

        private void DispatchSnapshotEventsUiAndAudio(BattleSnapshotDto snap, bool playAudio)
        {
            if (snap.events == null) return;
            if (snap.tick < _audioLastTick)
            {
                _audioSeenEvents.Clear();
                _audioLastTick = -1;
            }
            foreach (var ev in snap.events)
            {
                if (ev.tick < _audioLastTick) continue;
                string key = $"{ev.tick}|{ev.kind}|{ev.actor_id}|{ev.detail}";
                if (!_audioSeenEvents.Add(key)) continue;
                _audioLastTick = Mathf.Max(_audioLastTick, ev.tick);

                switch (ev.kind)
                {
                    case "ai_callout": ShowCallout($"【道友喊话】{ev.detail}"); break;
                    case "wave_start": ShowCallout(ev.detail); break;
                    case "boss_arrival": ShowCallout($"首领降临：{ev.detail}"); break;
                    case "boss_telegraph": ShowCallout("首领蓄力施法！速走位或踩地图机关破招"); break;
                    case "boss_enrage": ShowCallout("首领狂暴！注意脚下预警光圈"); break;
                    case "boss_trigger_stun": ShowCallout("机关命中！首领陷入眩晕"); break;
                    case "bond_rescue": ShowCallout("金兰同心救援成功！"); break;
                    case "celebration_firework": ShowCallout("全房同乐庆功烟花绽放！"); break;
                }

                if (!playAudio || audioController == null) continue;
                switch (ev.kind)
                {
                    case "bubble_place": audioController.PlaySfx("bubble-place"); break;
                    case "bubble_burst": audioController.PlaySfx("bubble-burst"); break;
                    case "bubble_kick": audioController.PlaySfx("bubble-kick"); break;
                    case "box_push": audioController.PlaySfx("wood-push"); break;
                    case "player_trapped":
                    case "minion_trap": audioController.PlaySfx("trapped"); break;
                    case "needle_escape": audioController.PlaySfx("needle"); break;
                    case "rescued":
                    case "bond_rescue": audioController.PlaySfx("rescued"); break;
                    case "respawn":
                    case "coop_revive": audioController.PlaySfx("respawn"); break;
                    case "pickup": audioController.PlaySfx("pickup"); break;
                    case "bun_delivery": audioController.PlaySfx("bun-delivery"); break;
                    case "eliminated":
                    case "popped": audioController.PlaySfx("eliminated"); break;
                    case "boss_hit":
                    case "boss_trigger_stun": audioController.PlaySfx("damage"); break;
                    case "wave_start":
                    case "boss_arrival":
                    case "boss_enrage":
                        audioController.DuckBgm(1.0f, 0.40f);
                        audioController.PlaySfx("wave");
                        break;
                }
            }
            if (_audioSeenEvents.Count > 128) _audioSeenEvents.Clear();
        }

        private void SetStatus(string msg)
        {
            if (statusText != null) statusText.text = msg;
        }

        private void SetRedlineBanner(string msg)
        {
            if (redlineBannerText != null) redlineBannerText.text = msg;
        }
    }
}
