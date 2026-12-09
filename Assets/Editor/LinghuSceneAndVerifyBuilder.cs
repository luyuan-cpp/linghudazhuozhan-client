using System;
using System.Collections.Generic;
using System.IO;
using Linghu.Art;
using Linghu.Gameplay;
using Linghu.Input;
using Linghu.Network;
using Linghu.Platform;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Linghu.Editor
{
    public static class LinghuSceneAndVerifyBuilder
    {
        private const string RegistryAssetPath = "Assets/Resources/LinghuArtRegistry.asset";
        private const string MainScenePath = "Assets/Scenes/LinghuMain.unity";
        private const string ReportRelPath = "IntegrationReports/unity_batch_verification.json";

        [Serializable]
        private struct VerificationReport
        {
            public bool ok;
            public int total_sprites_bound;
            public int total_audio_bound;
            public int nine_slice_expected;
            public int nine_slice_verified;
            public int d48dead2_frames_verified;
            public int classic_heroes_verified;
            public int bubble_skins_verified;
            public int platform_adapters_verified;
            public bool fairplay_p2w_guard_blocked;
            public bool fairplay_gacha_guard_blocked;
            public bool fairplay_interstitial_blocked;
            public bool fairplay_choicebox_gacha_blocked;
            public bool fairplay_pvp_revive_ad_blocked;
            public bool fairplay_dual_affix_asymmetric_blocked;
            public bool json_roundtrip_ok;
            public bool extended_dto_roundtrip_ok;
            public bool event_system_present;
            public long cdn_boot_bytes;
            public bool cdn_boot_under_4mib;
            public string error;
        }

        [MenuItem("灵葫大作战/1. 扫描 Assets/Art 并生成联机主场景与自检")]
        public static void BuildAndVerifyMenu()
        {
            var report = RunBuildAndVerify();
            Debug.Log("[LinghuVerify] " + JsonUtility.ToJson(report, true));
        }

        public static void BuildAndVerifyBatch()
        {
            var report = RunBuildAndVerify();
            string json = JsonUtility.ToJson(report, true);
            Debug.Log("[LinghuVerifyBatch] " + json);
            if (!report.ok)
            {
                EditorApplication.Exit(1);
            }
        }

        private static VerificationReport RunBuildAndVerify()
        {
            var report = new VerificationReport();
            try
            {
                EnsureFolders();
                // 1) Reimport 9-slice UI controls to guarantee borders match nine_slice_borders.json
                var expectedBorders = LinghuArtAssetPostprocessor.LoadNineSliceBorders();
                report.nine_slice_expected = expectedBorders.Count;
                foreach (var kv in expectedBorders)
                {
                    string ap = "Assets/Art/" + kv.Key;
                    if (AssetImporter.GetAtPath(ap) is TextureImporter ti)
                    {
                        if (ti.textureType != TextureImporterType.Sprite || ti.spriteBorder != kv.Value)
                        {
                            ti.textureType = TextureImporterType.Sprite;
                            ti.spriteImportMode = SpriteImportMode.Single;
                            ti.spriteBorder = kv.Value;
                            ti.SaveAndReimport();
                        }
                    }
                }

                // 2) Scan all Sprites & AudioClips under Assets/Art
                var spriteEntries = new List<NamedSpriteEntry>();
                var audioEntries = new List<NamedAudioEntry>();

                string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art" });
                foreach (string guid in texGuids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid).Replace("\\", "/");
                    string rel = path.Substring("Assets/Art/".Length);
                    var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (sp == null && AssetImporter.GetAtPath(path) is TextureImporter ti)
                    {
                        ti.textureType = TextureImporterType.Sprite;
                        ti.spriteImportMode = SpriteImportMode.Single;
                        ti.SaveAndReimport();
                        sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    }
                    if (sp != null)
                    {
                        spriteEntries.Add(new NamedSpriteEntry { key = rel, sprite = sp });
                    }
                }

                string[] audioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Art" });
                foreach (string guid in audioGuids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid).Replace("\\", "/");
                    string rel = path.Substring("Assets/Art/".Length);
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null)
                    {
                        audioEntries.Add(new NamedAudioEntry { key = rel, clip = clip });
                    }
                }

                var registry = ScriptableObject.CreateInstance<LinghuArtRegistry>();
                registry.sprites = spriteEntries.ToArray();
                registry.audioClips = audioEntries.ToArray();
                if (File.Exists(RegistryAssetPath)) AssetDatabase.DeleteAsset(RegistryAssetPath);
                AssetDatabase.CreateAsset(registry, RegistryAssetPath);
                AssetDatabase.SaveAssets();

                report.total_sprites_bound = spriteEntries.Count;
                report.total_audio_bound = audioEntries.Count;

                // Verify 9-slice borders on actual imported Sprites
                int verifiedNS = 0;
                foreach (var kv in expectedBorders)
                {
                    var sp = registry.GetSprite(kv.Key);
                    if (sp != null && sp.border.x > 0 && sp.border.y > 0 && sp.border.z > 0 && sp.border.w > 0)
                        verifiedNS++;
                }
                report.nine_slice_verified = verifiedNS;

                // Verify all 49 final-wave d48dead2 runtime frames
                int d48Count = 0;
                foreach (var e in spriteEntries)
                {
                    if (e.key.StartsWith("native-final-d48dead2/", StringComparison.OrdinalIgnoreCase) &&
                        !e.key.EndsWith("native-contact.png", StringComparison.OrdinalIgnoreCase))
                    {
                        d48Count++;
                    }
                }
                report.d48dead2_frames_verified = d48Count;

                // Verify 4 classic heroes & 2 Spring bubble skins (1189 & 1445)
                string[] heroKeys =
                {
                    "ui/spring-festival-v6/portrait_role_1_spring.png",
                    "ui/spring-festival-v6/portrait_role_2_spring.png",
                    "ui/spring-festival-v6/portrait_role_3_spring.png",
                    "ui/spring-festival-v6/portrait_role_4_spring.png"
                };
                foreach (var k in heroKeys)
                    if (registry.GetSprite(k) != null) report.classic_heroes_verified++;

                if (registry.GetSprite("effects/bubbles/skins/1189/00.png") != null) report.bubble_skins_verified++;
                if (registry.GetSprite("effects/bubbles/skins/1445/00.png") != null) report.bubble_skins_verified++;

                // 3) Build interactive main scene with UGUI Canvas, EventSystem, SafeArea, FocusNav, and wired buttons
                BuildMainScene(registry, out bool hasEventSystem);
                report.event_system_present = hasEventSystem;

                // 4) Verify all 4 IPlatformService adapters
                var adapters = PlatformServiceFactory.CreateAllForVerification();
                int okAdapters = 0;
                foreach (var a in adapters)
                {
                    var tk = a.AcquireLoginTicket("verify_u", "验证道友");
                    bool blockedP2W = !a.RequestFairPurchase("bad_p2w", 100, 10, false, out _, out _);
                    if (!string.IsNullOrEmpty(tk.token) && a.Capabilities.usesWebSocketOnly && blockedP2W)
                        okAdapters++;
                }
                report.platform_adapters_verified = okAdapters;

                // 5) Verify FairPlay Guard redlines
                report.fairplay_p2w_guard_blocked = !LinghuFairPlayGuard.ValidateShopItem(
                    new ShopItemDto { item_id = "bad_atk", price_jade = 50, combat_bonus = 5, is_gacha = false }, out _);
                report.fairplay_gacha_guard_blocked = !LinghuFairPlayGuard.ValidateShopItem(
                    new ShopItemDto { item_id = "bad_box", price_jade = 50, combat_bonus = 0, is_gacha = true }, out _);
                report.fairplay_interstitial_blocked = !LinghuFairPlayGuard.ValidateAdRequest("forced_interstitial", out _);
                report.fairplay_choicebox_gacha_blocked = !LinghuFairPlayGuard.ValidateChoiceBox(
                    new ChoiceBoxDefDto { box_id = "bad_cb", price_jade = 120, is_gacha = true, candidate_ids = new[] { "a", "b" } }, "a", out _);
                report.fairplay_pvp_revive_ad_blocked = !LinghuFairPlayGuard.ValidateAdSlot("voluntary_rewarded", "coop_revive_once", "classic_pvp", out _);
                report.fairplay_dual_affix_asymmetric_blocked = !LinghuFairPlayGuard.ValidateDualAffix(
                    new AffixDefDto { affix_id = "speed_festival", symmetric = true },
                    new AffixDefDto { affix_id = "bad_pay_boost", symmetric = false }, out _);

                // 6) Verify JsonUtility roundtrip for flat DTOs (core + extended fair-play models)
                var sampleSnap = new BattleSnapshotDto
                {
                    type = "snapshot",
                    tick = 42,
                    room_id = "lhroom_verify",
                    mode = "coop_expedition",
                    affix = "chain_fire",
                    secondary_affix = "speed_festival",
                    expedition_chapter = "ch2_clockwork_kiln",
                    team_resonance_skin = "resonance_spring_wealth_hall",
                    golden_duel_active = true,
                    public_duel_title = "武林公开赛",
                    fireworks_cast = 2,
                    players = new[]
                    {
                        new BattlePlayerDto
                        {
                            user_id = "u1",
                            hero_id = "guan_yu",
                            bubble_skin_id = "1189",
                            companion_id = "companion_jade_panda",
                            companion_stage = 2,
                            mount_skin_id = "mount_golden_pumpkin_cart",
                            mount_visual_active = true,
                            dye_id = "dye_vermilion_gold",
                            sworn_partner_id = "u2",
                            bond_rescues = 1
                        }
                    },
                    triggers = new[] { new BattleTriggerDto { element_id = 17021, frame = 2, active = true } },
                    minions = new[] { new BattleMinionDto { id = 1, kind = "dew_jade_slime", has_secondary_coat = true, hp = 2 } },
                    events = new[] { new BattleEventDto { tick = 42, kind = "bond_rescue", actor_id = "u1", detail = "u2" } }
                };
                string serialized = JsonUtility.ToJson(sampleSnap);
                var back = JsonUtility.FromJson<BattleSnapshotDto>(serialized);
                report.json_roundtrip_ok = back.room_id == "lhroom_verify"
                    && back.players != null && back.players.Length == 1 && back.players[0].bubble_skin_id == "1189"
                    && back.triggers != null && back.triggers.Length == 1 && back.triggers[0].element_id == 17021
                    && back.minions != null && back.minions.Length == 1 && back.minions[0].has_secondary_coat;

                var sampleProfile = new UserProfileDto
                {
                    user_id = "u1",
                    active_pass_id = "pass_lantern_vol2",
                    competitive_clarity_mode = true,
                    pass_progresses = new[] { new PassProgressDto { pass_id = "pass_lantern_vol2", xp = 250, unlocked = true } },
                    companion_progresses = new[] { new CompanionProgressDto { companion_id = "companion_jade_panda", matches = 3, stage = 2 } }
                };
                var backProf = JsonUtility.FromJson<UserProfileDto>(JsonUtility.ToJson(sampleProfile));
                report.extended_dto_roundtrip_ok = back.secondary_affix == "speed_festival"
                    && back.expedition_chapter == "ch2_clockwork_kiln"
                    && back.golden_duel_active
                    && back.players[0].companion_stage == 2
                    && back.players[0].mount_visual_active
                    && back.players[0].bond_rescues == 1
                    && back.events != null && back.events.Length == 1 && back.events[0].kind == "bond_rescue"
                    && backProf.active_pass_id == "pass_lantern_vol2"
                    && backProf.competitive_clarity_mode
                    && backProf.pass_progresses != null && backProf.pass_progresses.Length == 1
                    && backProf.companion_progresses != null && backProf.companion_progresses[0].stage == 2;

                // 7) Verify CDN manifest & < 4 MiB minigame first package
                string cdnPath = Path.Combine(Application.streamingAssetsPath, "cdn_manifest.json");
                if (File.Exists(cdnPath))
                {
                    var manifest = JsonUtility.FromJson<CdnManifestDto>(File.ReadAllText(cdnPath));
                    report.cdn_boot_bytes = manifest.boot_bytes;
                    report.cdn_boot_under_4mib = manifest.boot_bytes > 0 && manifest.boot_bytes <= 4L * 1024L * 1024L;
                }

                report.ok = report.total_sprites_bound >= 650
                    && report.total_audio_bound >= 21
                    && report.nine_slice_expected >= 15
                    && report.nine_slice_verified == report.nine_slice_expected
                    && report.d48dead2_frames_verified == 49
                    && report.classic_heroes_verified == 4
                    && report.bubble_skins_verified == 2
                    && report.platform_adapters_verified == 4
                    && report.fairplay_p2w_guard_blocked
                    && report.fairplay_gacha_guard_blocked
                    && report.fairplay_interstitial_blocked
                    && report.fairplay_choicebox_gacha_blocked
                    && report.fairplay_pvp_revive_ad_blocked
                    && report.fairplay_dual_affix_asymmetric_blocked
                    && report.json_roundtrip_ok
                    && report.extended_dto_roundtrip_ok
                    && report.event_system_present
                    && report.cdn_boot_under_4mib;
            }
            catch (Exception ex)
            {
                report.ok = false;
                report.error = ex.ToString();
            }

            string outFile = Path.Combine(Path.GetDirectoryName(Application.dataPath), ReportRelPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllText(outFile, JsonUtility.ToJson(report, true) + "\n");
            return report;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        private static void BuildMainScene(LinghuArtRegistry registry, out bool hasEventSystem)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Ensure UGUI EventSystem + StandaloneInputModule for PC/Mobile/WebGL/Console focus navigation
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
            hasEventSystem = esGo.GetComponent<EventSystem>() != null;

            var canvasGo = new GameObject("LinghuCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            canvasGo.AddComponent<GraphicRaycaster>();

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            var safeRt = safeGo.GetComponent<RectTransform>();
            safeRt.anchorMin = Vector2.zero;
            safeRt.anchorMax = Vector2.one;
            safeRt.offsetMin = Vector2.zero;
            safeRt.offsetMax = Vector2.zero;
            var safeFitter = safeGo.AddComponent<LinghuSafeAreaFitter>();

            var bgImg = CreateImage("Background", safeGo.transform, registry.GetSprite("ui/spring-festival-v6/login_bg_spring.png"), Vector2.zero, Vector2.one, false);
            var frameImg = CreateImage("WindowFrame", safeGo.transform, registry.GetSprite("ui/spring-festival-v6/window_frame_spring.png"), new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), true);
            var logoImg = CreateImage("SpringLogo", frameImg.transform, registry.GetSprite("ui/spring-festival-v6/logo_spring.png"), new Vector2(0.32f, 0.72f), new Vector2(0.68f, 0.96f), false);

            var redlineText = CreateText("RedlineBanner", frameImg.transform, "不肝·不氪·不像上班·随时玩 | 0数值外观直购 | 通行证永不过期", new Vector2(0.08f, 0.64f), new Vector2(0.92f, 0.71f), 18);
            var statusText = CreateText("StatusText", frameImg.transform, "灵葫大作战就绪", new Vector2(0.08f, 0.56f), new Vector2(0.92f, 0.63f), 18);
            var hudText = CreateText("BattleHudText", frameImg.transform, "等待开局（1-4人随时开黑）", new Vector2(0.08f, 0.48f), new Vector2(0.92f, 0.55f), 16);

            // 4 Classic Daoist Hero Portraits
            var heroImages = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.08f + i * 0.14f;
                heroImages[i] = CreateImage($"HeroPortrait_{i + 1}", frameImg.transform,
                    registry.GetSprite($"ui/spring-festival-v6/portrait_role_{i + 1}_spring.png"),
                    new Vector2(x0, 0.29f), new Vector2(x0 + 0.12f, 0.47f), false);
            }

            // 2 Pure-Cosmetic Spring Bubble Skin Previews (1189 & 1445)
            var skinImages = new Image[2];
            skinImages[0] = CreateImage("BubbleSkin_1189", frameImg.transform, registry.GetSprite("effects/bubbles/skins/1189/00.png"), new Vector2(0.68f, 0.30f), new Vector2(0.79f, 0.45f), false);
            skinImages[1] = CreateImage("BubbleSkin_1445", frameImg.transform, registry.GetSprite("effects/bubbles/skins/1445/00.png"), new Vector2(0.81f, 0.30f), new Vector2(0.92f, 0.45f), false);

            // Interactive 9-slice buttons — Row 1 (Core play & monetization)
            var primarySp = registry.GetSprite("ui/spring-festival-v6/primary_btn_spring.png") ?? registry.GetSprite("ui/primary-normal.png");
            var secondarySp = registry.GetSprite("ui/controls/secondary-normal.png");
            var btnLogin = CreateButton("BtnLogin", frameImg.transform, primarySp, "登录灵葫堂", new Vector2(0.06f, 0.06f), new Vector2(0.18f, 0.16f));
            var btnQuick = CreateButton("BtnQuickMatch", frameImg.transform, primarySp, "1-4人竞技", new Vector2(0.19f, 0.06f), new Vector2(0.31f, 0.16f));
            var btnCoop = CreateButton("BtnCoop", frameImg.transform, primarySp, "合作探险", new Vector2(0.32f, 0.06f), new Vector2(0.44f, 0.16f));
            var btnShop = CreateButton("BtnFairShop", frameImg.transform, secondarySp, "0数值外观", new Vector2(0.45f, 0.06f), new Vector2(0.57f, 0.16f));
            var btnAd = CreateButton("BtnVoluntaryAd", frameImg.transform, secondarySp, "自愿激励/免广", new Vector2(0.58f, 0.06f), new Vector2(0.70f, 0.16f));
            var btnPass = CreateButton("BtnEternalPass", frameImg.transform, secondarySp, "永不过期通行证", new Vector2(0.71f, 0.06f), new Vector2(0.83f, 0.16f));
            var btnBubble = CreateButton("BtnPlaceBubble", frameImg.transform, primarySp, "放泡", new Vector2(0.84f, 0.12f), new Vector2(0.94f, 0.18f));
            var btnNeedle = CreateButton("BtnUseNeedle", frameImg.transform, secondarySp, "铜针自救", new Vector2(0.84f, 0.05f), new Vector2(0.94f, 0.11f));

            // Interactive 9-slice buttons — Row 2 (Extended fair-play & social features)
            var btnTrial = CreateButton("BtnTrial1H", frameImg.transform, secondarySp, "1h试穿灵伴", new Vector2(0.06f, 0.19f), new Vector2(0.18f, 0.27f));
            var btnChoice = CreateButton("BtnChoiceBox", frameImg.transform, secondarySp, "四选一自选匣", new Vector2(0.19f, 0.19f), new Vector2(0.31f, 0.27f));
            var btnOotd = CreateButton("BtnOotdCopy", frameImg.transform, secondarySp, "穿搭码/85折", new Vector2(0.32f, 0.19f), new Vector2(0.44f, 0.27f));
            var btnSwitchPass = CreateButton("BtnSwitchPass", frameImg.transform, secondarySp, "切换手记卷", new Vector2(0.45f, 0.19f), new Vector2(0.57f, 0.27f));
            var btnFirework = CreateButton("BtnFirework", frameImg.transform, secondarySp, "全房庆功烟花", new Vector2(0.58f, 0.19f), new Vector2(0.70f, 0.27f));
            var btnClarity = CreateButton("BtnClarityMode", frameImg.transform, secondarySp, "竞技清晰视野", new Vector2(0.71f, 0.19f), new Vector2(0.83f, 0.27f));
            var btnRevive = CreateButton("BtnCoopRevive", frameImg.transform, secondarySp, "探险自愿续命", new Vector2(0.84f, 0.19f), new Vector2(0.94f, 0.27f));

            var appGo = new GameObject("LinghuGameApp");
            var net = appGo.AddComponent<LinghuNetworkClient>();
            var inp = appGo.AddComponent<LinghuUnifiedInputController>();
            var focus = appGo.AddComponent<LinghuUiFocusNavigator>();
            var loader = appGo.AddComponent<LinghuRemoteAssetLoader>();
            var app = appGo.AddComponent<LinghuGameApp>();

            app.artRegistry = registry;
            app.networkClient = net;
            app.inputController = inp;
            app.safeAreaFitter = safeFitter;
            app.focusNavigator = focus;
            app.remoteLoader = loader;
            app.backgroundImage = bgImg;
            app.logoImage = logoImg;
            app.heroPortraitImages = heroImages;
            app.bubbleSkinPreviewImages = skinImages;
            app.redlineBannerText = redlineText;
            app.statusText = statusText;
            app.battleHudText = hudText;
            app.btnLogin = btnLogin;
            app.btnQuickMatch = btnQuick;
            app.btnCoopExpedition = btnCoop;
            app.btnShopFairBuy = btnShop;
            app.btnAdFreeOrReward = btnAd;
            app.btnPassClaim = btnPass;
            app.btnPlaceBubble = btnBubble;
            app.btnUseNeedle = btnNeedle;
            app.btnTrialOneHour = btnTrial;
            app.btnChoiceBox = btnChoice;
            app.btnOotdCopy = btnOotd;
            app.btnSwitchPass = btnSwitchPass;
            app.btnFirework = btnFirework;
            app.btnClarityToggle = btnClarity;
            app.btnCoopRevive = btnRevive;
            focus.SetInitialFocus(btnLogin);

            EditorSceneManager.SaveScene(scene, MainScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScenePath, true) };
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax, bool sliced)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = sliced && sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = !sliced;
            return img;
        }

        private static Text CreateText(string name, Transform parent, string content, Vector2 anchorMin, Vector2 anchorMax, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var txt = go.GetComponent<Text>();
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.98f, 0.94f, 0.82f, 1f);
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return txt;
        }

        private static Button CreateButton(string name, Transform parent, Sprite bg, string label, Vector2 anchorMin, Vector2 anchorMax)
        {
            var img = CreateImage(name, parent, bg, anchorMin, anchorMax, true);
            var btn = img.gameObject.AddComponent<Button>();
            CreateText("Label", img.transform, label, Vector2.zero, Vector2.one, 15);
            return btn;
        }
    }
}
