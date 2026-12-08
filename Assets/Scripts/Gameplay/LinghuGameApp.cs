using System.Collections.Generic;
using Linghu.Art;
using Linghu.Input;
using Linghu.Network;
using Linghu.Platform;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    /// <summary>
    /// Main cross-platform controller for 《灵葫大作战》: wires login, fair shop, never-expiring travel pass,
    /// elastic 1-4 player room creation, WebSocket 20Hz battle snapshots (plus offline sandbox), and 9-slice Spring UI.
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

        [Header("UI Wiring")]
        public Text statusText;
        public Text redlineBannerText;
        public Text battleHudText;
        public Image backgroundImage;
        public Image logoImage;
        public Image[] heroPortraitImages;
        public Image[] bubbleSkinPreviewImages;
        public Button btnLogin;
        public Button btnQuickMatch;
        public Button btnCoopExpedition;
        public Button btnShopFairBuy;
        public Button btnAdFreeOrReward;
        public Button btnPassClaim;
        public Button btnPlaceBubble;
        public Button btnUseNeedle;

        private IPlatformService _platform;
        private UserProfileDto _profile;
        private CatalogDto _catalog;
        private string _activeRoomId = "";
        private string _selectedHero = "guan_yu";
        private string _selectedAffix = "standard";
        private BattleSnapshotDto _lastSnapshot;

        private void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            _platform = PlatformServiceFactory.CreateActive();
            if (safeAreaFitter != null) safeAreaFitter.BindPlatform(_platform);
            if (artRegistry == null) artRegistry = Resources.Load<LinghuArtRegistry>("LinghuArtRegistry");
        }

        private void Start()
        {
            WireButtons();
            WireInput();
            if (remoteLoader != null) remoteLoader.LoadLocalManifest();
            if (networkClient != null)
            {
                networkClient.OnBattleSnapshot += HandleBattleSnapshot;
                networkClient.OnStatusLog += SetStatus;
            }
            ApplyInitialSprites();
            SetRedlineBanner("不肝·不氪·不像上班·随时玩 | 0数值外观直购 | 通行证永不过期 | 1-4人随时开黑");
            SetStatus($"当前底座：{_platform.Capabilities.channelName}（点击登录连接平台服）");
        }

        private void WireButtons()
        {
            if (btnLogin != null) btnLogin.onClick.AddListener(OnClickLogin);
            if (btnQuickMatch != null) btnQuickMatch.onClick.AddListener(() => OnClickCreateAndStart("classic_pvp", "chain_fire"));
            if (btnCoopExpedition != null) btnCoopExpedition.onClick.AddListener(() => OnClickCreateAndStart("coop_expedition", "treasure_drop"));
            if (btnShopFairBuy != null) btnShopFairBuy.onClick.AddListener(OnClickBuyCosmeticBubble);
            if (btnAdFreeOrReward != null) btnAdFreeOrReward.onClick.AddListener(OnClickVoluntaryAdReward);
            if (btnPassClaim != null) btnPassClaim.onClick.AddListener(OnClickClaimPass);
            if (btnPlaceBubble != null) btnPlaceBubble.onClick.AddListener(() => networkClient?.SendBattleCommand("place_bubble"));
            if (btnUseNeedle != null) btnUseNeedle.onClick.AddListener(() => networkClient?.SendBattleCommand("use_needle"));
        }

        private void WireInput()
        {
            if (inputController == null) return;
            inputController.OnMoveDirectionChanged += dir =>
            {
                if (string.IsNullOrEmpty(dir)) networkClient?.SendBattleCommand("stop");
                else networkClient?.SendBattleCommand("move", dir);
            };
            inputController.OnPlaceBubblePressed += () => networkClient?.SendBattleCommand("place_bubble");
            inputController.OnUseNeedlePressed += () => networkClient?.SendBattleCommand("use_needle");
            inputController.OnKickBubblePressed += () => networkClient?.SendBattleCommand("kick_bubble");
            inputController.OnPushBoxPressed += () => networkClient?.SendBattleCommand("push_box");
            inputController.OnEmotePressed += em => networkClient?.SendBattleCommand("emote", "", em);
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
            var ticket = _platform.AcquireLoginTicket("linghu_player_01", "青云道童");
            var req = new LoginReqDto { user_id = ticket.userId, nickname = ticket.nickname, platform = ticket.platformId };
            StartCoroutine(networkClient.PostJson<LoginReqDto, LoginRespDto>("/api/v1/auth/login", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok)
                {
                    SetStatus("登录失败（请确认本地双服已启动）：" + err);
                    return;
                }
                networkClient.AuthToken = resp.token;
                _profile = resp.profile;
                _platform.SyncCloudSaveMetadata(_profile.save_version, _profile.selected_hero_id);
                SetStatus($"已登录 {_profile.nickname} | 玉璧:{_profile.jade_balance} | 外观币:{_profile.cosmetic_coins} | 蓄水池:{_profile.reservoir_coins}");
                StartCoroutine(networkClient.GetJson<CatalogDto>("/api/v1/catalog", (cok, cat, cerr) =>
                {
                    if (cok) _catalog = cat;
                }));
            }));
        }

        public void OnClickCreateAndStart(string mode, string affix)
        {
            _selectedAffix = affix;
            var createReq = new RoomCreateReqDto { mode = mode, map_id = "spring_town_01", affix = affix };
            StartCoroutine(networkClient.PostJson<RoomCreateReqDto, RoomRespDto>("/api/v1/rooms/create", createReq, (ok, resp, err) =>
            {
                if (!ok || !resp.ok)
                {
                    SetStatus("建房失败：" + err);
                    return;
                }
                _activeRoomId = resp.room.room_id;
                _platform.ShareFriendRoomInvite(_activeRoomId, mode);
                StartCoroutine(networkClient.PostJson<RoomStartReqDto, RoomStartRespDto>("/api/v1/rooms/start",
                    new RoomStartReqDto { room_id = _activeRoomId }, (sok, sresp, serr) =>
                    {
                        if (!sok || !sresp.ok)
                        {
                            SetStatus("开局失败：" + serr);
                            return;
                        }
                        SetStatus($"房间 {_activeRoomId} 开战！词缀:{_selectedAffix} | 共鸣皮肤:{sresp.team_resonance_skin}");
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
            if (!LinghuFairPlayGuard.ValidateShopItem(sample, out string reason))
            {
                SetStatus(reason);
                return;
            }
            if (!_platform.RequestFairPurchase(sample.item_id, sample.price_jade, sample.combat_bonus, sample.is_gacha, out string receipt, out string perr))
            {
                SetStatus(perr);
                return;
            }
            var req = new ShopPurchaseReqDto { receipt_id = receipt, item_id = sample.item_id };
            StartCoroutine(networkClient.PostJson<ShopPurchaseReqDto, ShopPurchaseRespDto>("/api/v1/shop/purchase", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("购买提示：" + err); return; }
                _profile = resp.profile;
                SetStatus($"已直购 0 数值外观【{sample.name}】，剩余玉璧:{_profile.jade_balance}");
            }));
        }

        public void OnClickVoluntaryAdReward()
        {
            if (!LinghuFairPlayGuard.ValidateAdRequest("voluntary_rewarded", out string reason))
            {
                SetStatus(reason);
                return;
            }
            _platform.RequestVoluntaryRewardedAd(_profile.ad_free_card_owned, out bool skipped, out string adStatus);
            var req = new AdRewardReqDto { ad_type = "voluntary_rewarded" };
            StartCoroutine(networkClient.PostJson<AdRewardReqDto, AdRewardRespDto>("/api/v1/ads/reward", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("领奖失败：" + err); return; }
                _profile = resp.profile;
                SetStatus($"{adStatus} | 跳过广告:{resp.ad_skipped || skipped} | 外观币+{resp.coins_granted}");
            }));
        }

        public void OnClickClaimPass()
        {
            var req = new RoomStartReqDto { room_id = "" };
            StartCoroutine(networkClient.PostJson<RoomStartReqDto, LoginRespDto>("/api/v1/pass/claim", req, (ok, resp, err) =>
            {
                SetStatus(ok ? "已领取永不过期游历通行证可领奖励（绝不赛季清零）" : "通行证领取提示：" + err);
            }));
        }

        private void HandleBattleSnapshot(BattleSnapshotDto snap)
        {
            _lastSnapshot = snap;
            int pCount = snap.players != null ? snap.players.Length : 0;
            int bCount = snap.bubbles != null ? snap.bubbles.Length : 0;
            int tCount = snap.triggers != null ? snap.triggers.Length : 0;
            string bossLine = snap.boss.active ? $" | 首领:{snap.boss.name} HP {snap.boss.hp}/{snap.boss.max_hp}({snap.boss.phase})" : "";
            if (battleHudText != null)
            {
                battleHudText.text = $"模式:{snap.mode} 词缀:{snap.affix} 剩余:{snap.remaining_sec:F1}s | 玩家:{pCount} 泡泡:{bCount} 机关:{tCount} 波次:{snap.wave}{bossLine}";
            }
            if (snap.phase == "finished")
            {
                SetStatus($"对局结束！胜方队伍: Team {snap.winner_team}（结算已自动签名回传平台服）");
            }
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
