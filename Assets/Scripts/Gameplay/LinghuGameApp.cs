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
        public Button btnTrialOneHour;
        public Button btnChoiceBox;
        public Button btnOotdCopy;
        public Button btnSwitchPass;
        public Button btnFirework;
        public Button btnClarityToggle;
        public Button btnCoopRevive;

        private IPlatformService _platform;
        private UserProfileDto _profile;
        private CatalogDto _catalog;
        private string _activeRoomId = "";
        private string _selectedHero = "guan_yu";
        private string _selectedAffix = "standard";
        private string _selectedChapter = "ch1_dragon_lantern";
        private string _lastOutfitCode = "";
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
            if (btnTrialOneHour != null) btnTrialOneHour.onClick.AddListener(() => OnClickStartFreeTrial("companion_jade_panda"));
            if (btnChoiceBox != null) btnChoiceBox.onClick.AddListener(() => OnClickBuyChoiceBox("choice_spring_treasure_box", "mount_golden_pumpkin_cart"));
            if (btnOotdCopy != null) btnOotdCopy.onClick.AddListener(OnClickShareOrCopyOutfit);
            if (btnSwitchPass != null) btnSwitchPass.onClick.AddListener(OnClickSwitchTravelPass);
            if (btnFirework != null) btnFirework.onClick.AddListener(OnClickCastFirework);
            if (btnClarityToggle != null) btnClarityToggle.onClick.AddListener(OnClickToggleCompetitiveClarity);
            if (btnCoopRevive != null) btnCoopRevive.onClick.AddListener(OnClickCoopRevive);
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
            OnClickCreatePartyRoom(mode, affix, "", mode == "coop_expedition" ? _selectedChapter : "", false, "");
        }

        public void OnClickCreatePartyRoom(string mode, string affix, string secondaryAffix, string chapter, bool useGoldenScroll, string duelTitle)
        {
            _selectedAffix = affix;
            var createReq = new RoomCreateReqDto
            {
                mode = mode,
                map_id = "spring_town_01",
                affix = affix,
                secondary_affix = secondaryAffix,
                expedition_chapter = chapter,
                use_golden_scroll = useGoldenScroll,
                public_duel_title = duelTitle
            };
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
                        string affixText = string.IsNullOrEmpty(sresp.secondary_affix) ? _selectedAffix : $"{_selectedAffix}+{sresp.secondary_affix}";
                        string duelTag = sresp.golden_duel_active ? " | 朱金公开擂台" : "";
                        string dlcTag = sresp.host_shared_dlc ? " | 房主共享DLC免票" : "";
                        SetStatus($"房间 {_activeRoomId} 开战！词缀:{affixText} | 共鸣:{sresp.team_resonance_skin}{dlcTag}{duelTag}");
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
            if (!LinghuFairPlayGuard.ValidateAdSlot("voluntary_rewarded", "cosmetic_coins", _lastSnapshot.mode, out string reason))
            {
                SetStatus(reason);
                return;
            }
            _platform.RequestVoluntaryRewardedAd(_profile.ad_free_card_owned, out bool skipped, out string adStatus);
            var req = new AdRewardReqDto { ad_type = "voluntary_rewarded", ad_slot = "cosmetic_coins", mode = _lastSnapshot.mode };
            StartCoroutine(networkClient.PostJson<AdRewardReqDto, AdRewardRespDto>("/api/v1/ads/reward", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("领奖失败：" + err); return; }
                _profile = resp.profile;
                SetStatus($"{adStatus} | 跳过广告:{resp.ad_skipped || skipped} | 外观币+{resp.coins_granted}（本周 {resp.weekly_used}/{resp.weekly_cap}）");
            }));
        }

        public void OnClickCoopRevive()
        {
            string mode = string.IsNullOrEmpty(_lastSnapshot.mode) ? "classic_pvp" : _lastSnapshot.mode;
            if (!LinghuFairPlayGuard.ValidateAdSlot("voluntary_rewarded", "coop_revive_once", mode, out string reason))
            {
                SetStatus(reason);
                return;
            }
            _platform.RequestVoluntaryRewardedAd(_profile.ad_free_card_owned, out _, out string adStatus);
            var req = new AdRewardReqDto { ad_type = "voluntary_rewarded", ad_slot = "coop_revive_once", mode = mode };
            StartCoroutine(networkClient.PostJson<AdRewardReqDto, AdRewardRespDto>("/api/v1/ads/reward", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok || !resp.revive_granted) { SetStatus("探险续命提示：" + err); return; }
                _profile = resp.profile;
                networkClient?.SendBattleCommand("coop_revive");
                SetStatus($"{adStatus} | 合作探险单局唯一自愿续命已触发（仅限PVE）");
            }));
        }

        public void OnClickClaimPass()
        {
            var req = new PassActionReqDto { pass_id = _profile.active_pass_id };
            StartCoroutine(networkClient.PostJson<PassActionReqDto, PassClaimRespDto>("/api/v1/pass/claim", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("通行证领取提示：" + err); return; }
                _profile = resp.profile;
                int itemCnt = resp.granted_items != null ? resp.granted_items.Length : 0;
                SetStatus($"已领取【{resp.pass_id}】永不过期奖励：外观币+{resp.granted_coins}，外观+{itemCnt}件");
            }));
        }

        public void OnClickSwitchTravelPass()
        {
            string nextPass = _profile.active_pass_id == "pass_lantern_vol2" ? "pass_spring_vol1" : "pass_lantern_vol2";
            var req = new PassActionReqDto { pass_id = nextPass };
            StartCoroutine(networkClient.PostJson<PassActionReqDto, PassSelectRespDto>("/api/v1/pass/select", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("切换手记失败：" + err); return; }
                _profile = resp.profile;
                SetStatus($"已零消耗切换在研手记书架至【{resp.active_pass_id}】（永不绝版，进度独立保留）");
            }));
        }

        public void OnClickStartFreeTrial(string itemId)
        {
            var req = new WardrobeTrialReqDto { item_id = itemId };
            StartCoroutine(networkClient.PostJson<WardrobeTrialReqDto, WardrobeTrialRespDto>("/api/v1/wardrobe/trial", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("1小时试穿提示：" + err); return; }
                _profile = resp.profile;
                string quotaTag = resp.used_party_quota ? "（消耗派对卡本周随心试穿）" : "（免费体验）";
                SetStatus($"已开启【{resp.trial_item_id}】1小时试穿{quotaTag}，到期自动还原，0数值加成");
            }));
        }

        public void OnClickBuyChoiceBox(string boxId, string chosenItemId)
        {
            var box = new ChoiceBoxDefDto
            {
                box_id = boxId,
                name = "新春秘宝四选一自选匣",
                candidate_ids = new[] { "bubble_1189", "bubble_1445", "companion_jade_panda", "mount_golden_pumpkin_cart" },
                price_jade = 120,
                combat_bonus = 0,
                is_gacha = false
            };
            if (!LinghuFairPlayGuard.ValidateChoiceBox(box, chosenItemId, out string reason))
            {
                SetStatus(reason);
                return;
            }
            if (!_platform.RequestFairPurchase(boxId, box.price_jade, box.combat_bonus, box.is_gacha, out string receipt, out string perr))
            {
                SetStatus(perr);
                return;
            }
            var req = new ShopPurchaseReqDto { receipt_id = receipt, choice_box_id = boxId, chosen_item_id = chosenItemId };
            StartCoroutine(networkClient.PostJson<ShopPurchaseReqDto, ShopPurchaseRespDto>("/api/v1/shop/purchase", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("自选匣提示：" + err); return; }
                _profile = resp.profile;
                SetStatus($"已通过明码自选匣直购【{chosenItemId}】（绝不抽卡），剩余玉璧:{_profile.jade_balance}");
            }));
        }

        public void OnClickShareOrCopyOutfit()
        {
            if (string.IsNullOrEmpty(_lastOutfitCode))
            {
                StartCoroutine(networkClient.PostJson<RoomStartReqDto, OutfitCodeRespDto>("/api/v1/wardrobe/outfit_code", new RoomStartReqDto(), (ok, resp, err) =>
                {
                    if (!ok || !resp.ok) { SetStatus("导出穿搭码失败：" + err); return; }
                    _lastOutfitCode = resp.outfit_code;
                    GUIUtility.systemCopyBuffer = _lastOutfitCode;
                    SetStatus($"已复制自由穿搭码 {_lastOutfitCode}（好友可一键85折缺件抄作业）");
                }));
                return;
            }
            var req = new CopyOutfitReqDto { outfit_code = _lastOutfitCode, confirm_purchase = false };
            StartCoroutine(networkClient.PostJson<CopyOutfitReqDto, CopyOutfitRespDto>("/api/v1/wardrobe/copy_outfit", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("穿搭校验提示：" + err); return; }
                int miss = resp.missing_items != null ? resp.missing_items.Length : 0;
                SetStatus($"穿搭码核对完成：缺 {miss} 件外观，85折补齐仅需 {resp.discount_jade} 玉璧（原价 {resp.original_jade}）");
            }));
        }

        public void OnClickBindSwornPact(string partnerUserId)
        {
            var req = new SwornPactReqDto { partner_user_id = partnerUserId };
            StartCoroutine(networkClient.PostJson<SwornPactReqDto, SwornPactRespDto>("/api/v1/social/pact", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok) { SetStatus("搭子契约提示：" + err); return; }
                _profile = resp.profile;
                SetStatus($"已与 {resp.partner_user_id} 结成同心搭子（同局互救触发合体特效，0战斗数值）");
            }));
        }

        public void OnClickCastFirework()
        {
            if (networkClient != null && networkClient.IsBattleConnected)
            {
                networkClient.SendBattleCommand("cast_firework");
                SetStatus("已燃放局内庆功烟花（全房同乐，单局上限5次防遮挡）");
                return;
            }
            if (string.IsNullOrEmpty(_activeRoomId))
            {
                SetStatus("请先创建或加入房间后再燃放全房同乐烟花");
                return;
            }
            StartCoroutine(networkClient.PostJson<FireworkReqDto, FireworkRespDto>("/api/v1/rooms/firework",
                new FireworkReqDto { room_id = _activeRoomId }, (ok, resp, err) =>
                {
                    if (!ok || !resp.ok) { SetStatus("庆功烟花提示：" + err); return; }
                    _profile = resp.profile;
                    SetStatus($"全房庆功烟花已绽放（第 {resp.firework_count} 发），{resp.gifted_members} 位队友共沾喜气（周上限 {resp.weekly_cap} 铜钱）");
                }));
        }

        public void OnClickToggleCompetitiveClarity()
        {
            bool nextClarity = !_profile.competitive_clarity_mode;
            var req = new ProfileSaveReqDto
            {
                expected_version = _profile.save_version,
                selected_hero_id = string.IsNullOrEmpty(_profile.selected_hero_id) ? _selectedHero : _profile.selected_hero_id,
                equipped_bubble = _profile.equipped_bubble,
                equipped_outfit = _profile.equipped_outfit,
                equipped_resonance = _profile.equipped_resonance,
                equipped_frame = _profile.equipped_frame,
                equipped_companion = _profile.equipped_companion,
                equipped_mount_skin = _profile.equipped_mount_skin,
                equipped_dye = _profile.equipped_dye,
                competitive_clarity_mode = nextClarity
            };
            StartCoroutine(networkClient.PostJson<ProfileSaveReqDto, ProfileRespDto>("/api/v1/profile/save", req, (ok, resp, err) =>
            {
                if (!ok || !resp.ok)
                {
                    _profile.competitive_clarity_mode = nextClarity;
                    SetStatus($"本地已切换【竞技清晰模式：{(nextClarity ? "开" : "关")}】（保护15×13格走位与爆泡视野）");
                    return;
                }
                _profile = resp.profile;
                SetStatus($"已云同步【竞技清晰模式：{(_profile.competitive_clarity_mode ? "开" : "关")}】（大型特效半透明，脚底判定绝对清晰）");
            }));
        }

        private void HandleBattleSnapshot(BattleSnapshotDto snap)
        {
            _lastSnapshot = snap;
            int pCount = snap.players != null ? snap.players.Length : 0;
            int bCount = snap.bubbles != null ? snap.bubbles.Length : 0;
            int tCount = snap.triggers != null ? snap.triggers.Length : 0;
            string affixText = string.IsNullOrEmpty(snap.secondary_affix) ? snap.affix : $"{snap.affix}+{snap.secondary_affix}";
            string bossLine = snap.boss.active ? $" | 首领:{snap.boss.name} HP {snap.boss.hp}/{snap.boss.max_hp}({snap.boss.phase})" : "";
            string duelLine = snap.golden_duel_active ? $" | 朱金擂台:{snap.public_duel_title}" : "";
            string clarityTag = _profile.competitive_clarity_mode ? " | 清晰视野:开" : "";
            string extraSelf = "";
            if (snap.players != null)
            {
                for (int i = 0; i < snap.players.Length; i++)
                {
                    var pl = snap.players[i];
                    if (pl.user_id == _profile.user_id)
                    {
                        if (!string.IsNullOrEmpty(pl.companion_id))
                            extraSelf += $" | 灵伴:{pl.companion_id}({(pl.companion_stage >= 2 ? "成年" : "幼体")})";
                        if (pl.mount_visual_active)
                            extraSelf += $" | 座驾:{pl.mount_skin_id}";
                        if (pl.bond_rescues > 0)
                            extraSelf += $" | 搭子合体救:{pl.bond_rescues}";
                        break;
                    }
                }
            }
            if (battleHudText != null)
            {
                battleHudText.text = $"模式:{snap.mode} 词缀:{affixText} 剩余:{snap.remaining_sec:F1}s | 玩家:{pCount} 泡泡:{bCount} 机关:{tCount} 波次:{snap.wave}{bossLine}{duelLine}{extraSelf}{clarityTag}";
            }
            if (snap.events != null && snap.events.Length > 0)
            {
                var lastEv = snap.events[snap.events.Length - 1];
                if (lastEv.kind == "bond_rescue")
                    SetStatus($"同心搭子合体救援！{lastEv.actor_id} 救出了 {lastEv.detail}（0数值纯特效）");
                else if (lastEv.kind == "mount_transform")
                    SetStatus($"道具触发专属座驾换肤：{lastEv.detail}（移速全员一致）");
                else if (lastEv.kind == "celebration_firework")
                    SetStatus($"全房庆功烟花绽放（{lastEv.detail}）");
            }
            if (snap.phase == "finished")
            {
                SetStatus($"对局结束！胜方队伍: Team {snap.winner_team}（结算与灵伴陪伴成长已自动回传平台服）");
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
