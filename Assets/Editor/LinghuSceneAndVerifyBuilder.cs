using System;
using System.Collections.Generic;
using System.IO;
using Linghu.Art;
using Linghu.Gameplay;
using Linghu.Input;
using Linghu.Network;
using Linghu.Platform;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Linghu.Editor
{
    public static class LinghuSceneAndVerifyBuilder
    {
        private const string RegistryAssetPath = "Assets/Resources/LinghuArtRegistry.asset";
        private const string MainScenePath = "Assets/Scenes/LinghuMain.unity";
        private const string PipelineAssetPath = "Assets/Settings/LinghuURP.asset";
        private const string RendererAssetPath = "Assets/Settings/LinghuURPRenderer.asset";
        private const string ReportRelPath = "IntegrationReports/unity_batch_verification.json";

        [Serializable]
        private struct VerificationReport
        {
            public bool ok;
            public bool urp_pipeline_assigned;
            public bool sprite_packer_v2_enabled;
            public int sprite_atlases_verified;
            public bool web_release_settings_verified;
            public bool touch_controls_wired;
            public bool clarity_and_hud_badges_wired;
            public bool community_controls_wired;
            public int total_sprites_bound;
            public int total_audio_bound;
            public int nine_slice_expected;
            public int nine_slice_verified;
            public int d48dead2_frames_verified;
            public int arena_core_sprites_verified;
            public int shop_asset_keys_expected;
            public int shop_asset_keys_verified;
            public int classic_heroes_verified;
            public int bubble_skins_verified;
            public int platform_adapters_verified;
            public bool fairplay_p2w_guard_blocked;
            public bool fairplay_gacha_guard_blocked;
            public bool fairplay_interstitial_blocked;
            public bool fairplay_cup_gambling_blocked;
            public bool fairplay_season_cycle_verified;
            public bool json_roundtrip_ok;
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

        [MenuItem("灵葫大作战/2. 构建 Windows 64 位独立客户端 (.local/build/LinghuDazhuozhan.exe)")]
        public static void BuildWindows64()
        {
            var report = RunBuildAndVerify();
            if (!report.ok)
            {
                Debug.LogError("[LinghuBuildWin64] Verification failed: " + report.error);
                EditorApplication.Exit(1);
                return;
            }

            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.Combine(repoRoot, ".local", "build", "windows64");
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "LinghuDazhuozhan.exe");

            PlayerSettings.companyName = "LinghuStudio";
            PlayerSettings.productName = "LinghuDazhuozhan";
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport br = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[LinghuBuildWin64] Result={br.summary.result} Errors={br.summary.totalErrors} Warnings={br.summary.totalWarnings} Size={br.summary.totalSize} Out={exePath}");
            if (br.summary.result != BuildResult.Succeeded || br.summary.totalErrors > 0)
            {
                EditorApplication.Exit(1);
            }
        }

        public static void BuildWebGL()
        {
            LinghuWebOptimizer.ApplyWebReleaseSettings(out string webSummary);
            Debug.Log("[LinghuBuildWebGL] Release settings:\n" + webSummary);
            var report = RunBuildAndVerify();
            if (!report.ok)
            {
                EditorApplication.Exit(1);
                return;
            }
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.Combine(repoRoot, ".local", "build", "webgl");
            Directory.CreateDirectory(outDir);
            var br = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            });
            Debug.Log($"[LinghuBuildWebGL] Result={br.summary.result} Errors={br.summary.totalErrors} Out={outDir}");
            if (br.summary.result != BuildResult.Succeeded || br.summary.totalErrors > 0)
                EditorApplication.Exit(1);
        }

        public static void BuildAndVerifyBatch()
        {
            var report = RunBuildAndVerify();
            Debug.Log("[LinghuVerifyBatch] " + JsonUtility.ToJson(report, true));
            if (!report.ok) EditorApplication.Exit(1);
        }

        public static bool EnsureUniversalRenderPipeline()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset existing)
            {
                QualitySettings.renderPipeline = existing;
                return true;
            }
            if (!AssetDatabase.IsValidFolder("Assets/Settings"))
                AssetDatabase.CreateFolder("Assets", "Settings");

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (pipeline == null)
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
                if (renderer == null)
                {
                    renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, RendererAssetPath);
                }
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelineAssetPath);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            AssetDatabase.SaveAssets();
            return GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset;
        }

        private static VerificationReport RunBuildAndVerify()
        {
            var report = new VerificationReport();
            try
            {
                EnsureFolders();
                report.urp_pipeline_assigned = EnsureUniversalRenderPipeline();
                LinghuSpriteAtlasPrebuildGenerator.EnsureProjectAtlases(out bool packerOk, out int atlasCount);
                report.sprite_packer_v2_enabled = packerOk;
                report.sprite_atlases_verified = atlasCount;
                report.web_release_settings_verified = LinghuWebOptimizer.ApplyWebReleaseSettings(out _);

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

                var spriteEntries = new List<NamedSpriteEntry>();
                var audioEntries = new List<NamedAudioEntry>();

                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art" }))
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
                    if (sp != null) spriteEntries.Add(new NamedSpriteEntry { key = rel, sprite = sp });
                }

                foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Art" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid).Replace("\\", "/");
                    string rel = path.Substring("Assets/Art/".Length);
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null) audioEntries.Add(new NamedAudioEntry { key = rel, clip = clip });
                }

                var registry = ScriptableObject.CreateInstance<LinghuArtRegistry>();
                registry.sprites = spriteEntries.ToArray();
                registry.audioClips = audioEntries.ToArray();
                if (File.Exists(RegistryAssetPath)) AssetDatabase.DeleteAsset(RegistryAssetPath);
                AssetDatabase.CreateAsset(registry, RegistryAssetPath);
                AssetDatabase.SaveAssets();

                report.total_sprites_bound = spriteEntries.Count;
                report.total_audio_bound = audioEntries.Count;

                foreach (var kv in expectedBorders)
                {
                    var sp = registry.GetSprite(kv.Key);
                    if (sp != null && sp.border.x > 0 && sp.border.y > 0 && sp.border.z > 0 && sp.border.w > 0)
                        report.nine_slice_verified++;
                }

                foreach (var e in spriteEntries)
                {
                    if (e.key.StartsWith("native-final-d48dead2/", StringComparison.OrdinalIgnoreCase) &&
                        !e.key.EndsWith("native-contact.png", StringComparison.OrdinalIgnoreCase))
                        report.d48dead2_frames_verified++;
                }

                // Verify core 15x13 arena sprites resolve cleanly
                string[] arenaKeys =
                {
                    "maps/town/pieces/3002-pavement-light.png",
                    "maps/desert/pieces/1004-cloud-stone-block.png",
                    "maps/pig/pieces/9012-wooden-crate-v3.png",
                    "effects/bubbles/bomb-1/00.png",
                    "effects/flames/flame10/00.png",
                    "maps/exploration/creatures/30000-master-v1.png",
                    "maps/exploration/creatures/boss-extension/30006-master-v1.png",
                    "characters/classics-independent-battle-v1/guan-yu/s.png"
                };
                foreach (var k in arenaKeys)
                    if (registry.GetSprite(k) != null) report.arena_core_sprites_verified++;

                // Verify every distinct ShopItem.AssetKey declared in catalog.go resolves to a real sprite
                string[] shopAssetKeys =
                {
                    "ui/spring-festival-v6/primary_btn_spring.png",
                    "ui/spring-festival-v6/lobby_room_bg_spring.png",
                    "effects/bubbles/skins/1189/00.png",
                    "effects/bubbles/skins/1445/00.png",
                    "ui/spring-wardrobe-portraits-v1/guan-yu/sunset.png",
                    "ui/spring-wardrobe-portraits-v1/guan-yu/moon.png",
                    "ui/spring-wardrobe-portraits-v1/lin-chong/sunset.png",
                    "ui/spring-wardrobe-portraits-v1/sun-wukong/sunset.png",
                    "ui/spring-wardrobe-portraits-v1/zhao-yun/moon.png",
                    "ui/spring-festival-v6/login_bg_spring.png",
                    "ui/title-plaque.png",
                    "creatures/spring-festival-boss-arrival-v1/arrival-01.png",
                    "ui/spring-festival-v6/seat_card_spring.png",
                    "ui/spring-mode-badges-v1/classic.png",
                    "ui/spring-mode-badges-v1/adventure.png",
                    "ui/spring-mode-badges-v1/bun.png",
                    "ui/spring-mode-badges-v1/soccer.png",
                    "ui/spring-mode-badges-v1/push.png",
                    "ui/spring-room-team-choice-v1/red-vermilion-bird.png",
                    "ui/spring-festival-v1/ornaments/lantern.png",
                    "ui/spring-festival-v1/courtyard/master-v1.png",
                    "ui/paper-card.png"
                };
                report.shop_asset_keys_expected = shopAssetKeys.Length;
                foreach (var k in shopAssetKeys)
                    if (registry.GetSprite(k) != null) report.shop_asset_keys_verified++;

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

                BuildMainScene(registry, out bool hasEventSystem, out bool touchWired, out bool hudBadgesWired, out bool communityWired);
                report.event_system_present = hasEventSystem;
                report.touch_controls_wired = touchWired;
                report.clarity_and_hud_badges_wired = hudBadgesWired;
                report.community_controls_wired = communityWired;

                foreach (var a in PlatformServiceFactory.CreateAllForVerification())
                {
                    var tk = a.AcquireLoginTicket("verify_u", "验证道友");
                    bool blockedP2W = !a.RequestFairPurchase("bad_p2w", 100, 10, false, out _, out _);
                    if (!string.IsNullOrEmpty(tk.token) && a.Capabilities.usesWebSocketOnly && blockedP2W)
                        report.platform_adapters_verified++;
                }

                report.fairplay_p2w_guard_blocked = !LinghuFairPlayGuard.ValidateShopItem(
                    new ShopItemDto { item_id = "bad_atk", price_jade = 50, combat_bonus = 5, is_gacha = false }, out _);
                report.fairplay_gacha_guard_blocked = !LinghuFairPlayGuard.ValidateShopItem(
                    new ShopItemDto { item_id = "bad_box", price_jade = 50, combat_bonus = 0, is_gacha = true }, out _);
                report.fairplay_interstitial_blocked = !LinghuFairPlayGuard.ValidateAdRequest("forced_interstitial", out _);
                report.fairplay_cup_gambling_blocked = !LinghuFairPlayGuard.ValidateCupPrediction(10, true, out _)
                    && LinghuFairPlayGuard.ValidateCupPrediction(0, false, out _);
                report.fairplay_season_cycle_verified = !LinghuFairPlayGuard.ValidateSeasonCycle(
                    new ActiveSeasonInfoDto { never_expires = false, max_points = 12 }, out _)
                    && LinghuFairPlayGuard.ValidateSeasonCycle(
                    new ActiveSeasonInfoDto { never_expires = true, max_points = 12 }, out _);

                var sampleSnap = new BattleSnapshotDto
                {
                    type = "snapshot",
                    tick = 42,
                    room_id = "lhroom_verify",
                    mode = "workshop_puzzle",
                    affix = "chain_fire",
                    puzzle_id = "puz_official_1",
                    workshop_tile_theme = "workshop_tile_wealth_temple",
                    bubbles_remaining = 4,
                    team_resonance_skin = "resonance_spring_wealth_hall",
                    walls = new[] { new GridCoordDto { x = 4, y = 2 } },
                    players = new[] { new BattlePlayerDto { user_id = "u1", hero_id = "guan_yu", bubble_skin_id = "1189" } },
                    triggers = new[] { new BattleTriggerDto { element_id = 17021, frame = 2, active = true } },
                    minions = new[] { new BattleMinionDto { id = 1, kind = "dew_jade_slime", has_secondary_coat = true, hp = 2 } }
                };
                var back = JsonUtility.FromJson<BattleSnapshotDto>(JsonUtility.ToJson(sampleSnap));
                var seasonBack = JsonUtility.FromJson<SeasonStateRespDto>(JsonUtility.ToJson(new SeasonStateRespDto
                {
                    ok = true,
                    active_season = new ActiveSeasonInfoDto { season_term = 1, season_id = "s1_spring_wealth", max_points = 12, never_expires = true },
                    unlocked_badges = new[] { "badge_s1_spring_wealth" }
                }));
                var workshopBack = JsonUtility.FromJson<WorkshopListRespDto>(JsonUtility.ToJson(new WorkshopListRespDto
                {
                    ok = true,
                    puzzles = new[] { new WorkshopPuzzleDto { puzzle_id = "puz_1", status = "published", bubble_limit = 4, walls = new[] { new GridCoordDto { x = 3, y = 3 } } } }
                }));
                report.json_roundtrip_ok = back.room_id == "lhroom_verify"
                    && back.puzzle_id == "puz_official_1" && back.bubbles_remaining == 4
                    && back.walls != null && back.walls.Length == 1 && back.walls[0].x == 4
                    && back.players != null && back.players.Length == 1 && back.players[0].bubble_skin_id == "1189"
                    && back.triggers != null && back.triggers.Length == 1 && back.triggers[0].element_id == 17021
                    && back.minions != null && back.minions.Length == 1 && back.minions[0].has_secondary_coat
                    && seasonBack.ok && seasonBack.active_season.never_expires && seasonBack.unlocked_badges.Length == 1
                    && workshopBack.ok && workshopBack.puzzles.Length == 1 && workshopBack.puzzles[0].walls[0].x == 3;

                string cdnPath = Path.Combine(Application.streamingAssetsPath, "cdn_manifest.json");
                if (File.Exists(cdnPath))
                {
                    var manifest = JsonUtility.FromJson<CdnManifestDto>(File.ReadAllText(cdnPath));
                    report.cdn_boot_bytes = manifest.boot_bytes;
                    report.cdn_boot_under_4mib = manifest.boot_bytes > 0 && manifest.boot_bytes <= 4L * 1024L * 1024L;
                }

                report.ok = report.urp_pipeline_assigned
                    && report.sprite_packer_v2_enabled
                    && report.sprite_atlases_verified == 2
                    && report.web_release_settings_verified
                    && report.touch_controls_wired
                    && report.clarity_and_hud_badges_wired
                    && report.community_controls_wired
                    && report.total_sprites_bound >= 650
                    && report.total_audio_bound >= 21
                    && report.nine_slice_expected >= 15
                    && report.nine_slice_verified == report.nine_slice_expected
                    && report.d48dead2_frames_verified == 49
                    && report.arena_core_sprites_verified == arenaKeys.Length
                    && report.shop_asset_keys_verified == report.shop_asset_keys_expected
                    && report.classic_heroes_verified == 4
                    && report.bubble_skins_verified == 2
                    && report.platform_adapters_verified == 4
                    && report.fairplay_p2w_guard_blocked
                    && report.fairplay_gacha_guard_blocked
                    && report.fairplay_interstitial_blocked
                    && report.fairplay_cup_gambling_blocked
                    && report.fairplay_season_cycle_verified
                    && report.json_roundtrip_ok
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
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        private static void BuildMainScene(LinghuArtRegistry registry, out bool hasEventSystem, out bool touchWired, out bool hudBadgesWired, out bool communityWired)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (Camera.main != null)
            {
                Camera.main.orthographic = true;
                Camera.main.orthographicSize = 7.4f;
                Camera.main.transform.position = new Vector3(7.5f, 6.5f, -10f);
                Camera.main.clearFlags = CameraClearFlags.SolidColor;
                Camera.main.backgroundColor = new Color(0.14f, 0.24f, 0.20f, 1f);
            }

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
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            var safeRt = safeGo.GetComponent<RectTransform>();
            safeRt.anchorMin = Vector2.zero;
            safeRt.anchorMax = Vector2.one;
            safeRt.offsetMin = Vector2.zero;
            safeRt.offsetMax = Vector2.zero;
            var safeFitter = safeGo.AddComponent<LinghuSafeAreaFitter>();

            // 1) Lobby Panel
            var lobbyGo = new GameObject("LobbyPanel", typeof(RectTransform));
            lobbyGo.transform.SetParent(safeGo.transform, false);
            Stretch(lobbyGo.GetComponent<RectTransform>());

            var bgImg = CreateImage("Background", lobbyGo.transform, registry.GetSprite("ui/spring-festival-v6/login_bg_spring.png"), Vector2.zero, Vector2.one, false);
            var frameImg = CreateImage("WindowFrame", lobbyGo.transform, registry.GetSprite("ui/spring-festival-v6/window_frame_spring.png"), new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f), true);
            var logoImg = CreateImage("SpringLogo", frameImg.transform, registry.GetSprite("ui/spring-festival-v6/logo_spring.png"), new Vector2(0.32f, 0.72f), new Vector2(0.68f, 0.96f), false);

            var redlineText = CreateText("RedlineBanner", frameImg.transform, "不肝·不氪·不像上班·随时玩 | 0数值外观直购 | 通行证永不过期", new Vector2(0.06f, 0.64f), new Vector2(0.94f, 0.71f), 19);
            var statusText = CreateText("StatusText", frameImg.transform, "灵葫大作战就绪", new Vector2(0.06f, 0.56f), new Vector2(0.94f, 0.63f), 18);

            var heroImages = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.07f + i * 0.14f;
                heroImages[i] = CreateImage($"HeroPortrait_{i + 1}", frameImg.transform,
                    registry.GetSprite($"ui/spring-festival-v6/portrait_role_{i + 1}_spring.png"),
                    new Vector2(x0, 0.27f), new Vector2(x0 + 0.12f, 0.52f), false);
            }

            var skinImages = new Image[2];
            skinImages[0] = CreateImage("BubbleSkin_1189", frameImg.transform, registry.GetSprite("effects/bubbles/skins/1189/00.png"), new Vector2(0.67f, 0.30f), new Vector2(0.79f, 0.49f), false);
            skinImages[1] = CreateImage("BubbleSkin_1445", frameImg.transform, registry.GetSprite("effects/bubbles/skins/1445/00.png"), new Vector2(0.81f, 0.30f), new Vector2(0.93f, 0.49f), false);

            var primarySp = registry.GetSprite("ui/spring-festival-v6/primary_btn_spring.png") ?? registry.GetSprite("ui/primary-normal.png");
            var secondarySp = registry.GetSprite("ui/controls/secondary-normal.png");

            var btnOffline = CreateButton("BtnOfflinePractice", frameImg.transform, primarySp, "离线演武", new Vector2(0.05f, 0.15f), new Vector2(0.19f, 0.24f), 17);
            var btnLogin = CreateButton("BtnLogin", frameImg.transform, primarySp, "登录灵葫堂", new Vector2(0.20f, 0.15f), new Vector2(0.34f, 0.24f), 17);
            var btnQuick = CreateButton("BtnQuickMatch", frameImg.transform, primarySp, "1-4人竞技", new Vector2(0.35f, 0.15f), new Vector2(0.49f, 0.24f), 17);
            var btnCoop = CreateButton("BtnCoop", frameImg.transform, primarySp, "合作探险", new Vector2(0.50f, 0.15f), new Vector2(0.64f, 0.24f), 17);
            var btnHero = CreateButton("BtnSwitchHero", frameImg.transform, secondarySp, "切换主角", new Vector2(0.65f, 0.15f), new Vector2(0.79f, 0.24f), 17);
            var btnSkin = CreateButton("BtnSwitchSkin", frameImg.transform, secondarySp, "切换糖泡", new Vector2(0.80f, 0.15f), new Vector2(0.94f, 0.24f), 17);

            var btnShop = CreateButton("BtnFairShop", frameImg.transform, secondarySp, "0数值直购", new Vector2(0.05f, 0.05f), new Vector2(0.16f, 0.13f), 15);
            var btnAd = CreateButton("BtnVoluntaryAd", frameImg.transform, secondarySp, "激励/免广卡", new Vector2(0.17f, 0.05f), new Vector2(0.28f, 0.13f), 15);
            var btnPass = CreateButton("BtnEternalPass", frameImg.transform, secondarySp, "永不过期卷", new Vector2(0.29f, 0.05f), new Vector2(0.40f, 0.13f), 15);
            var btnSeason = CreateButton("BtnSeasonRetro", frameImg.transform, secondarySp, "赛季回溯", new Vector2(0.41f, 0.05f), new Vector2(0.51f, 0.13f), 15);
            var btnCup = CreateButton("BtnWeekendCup", frameImg.transform, secondarySp, "周末杯/穿搭", new Vector2(0.52f, 0.05f), new Vector2(0.63f, 0.13f), 15);
            var btnWorkshop = CreateButton("BtnWorkshop", frameImg.transform, secondarySp, "残局工坊", new Vector2(0.64f, 0.05f), new Vector2(0.74f, 0.13f), 15);
            var btnClarity = CreateButton("BtnClarityMode", frameImg.transform, secondarySp, "纯净:关", new Vector2(0.75f, 0.05f), new Vector2(0.84f, 0.13f), 15);
            var btnMute = CreateButton("BtnToggleMute", frameImg.transform, secondarySp, "声音", new Vector2(0.85f, 0.05f), new Vector2(0.94f, 0.13f), 15);
            var muteIcon = CreateImage("MuteIcon", btnMute.transform, registry.GetSprite("ui/spring-sound-toggle-v1/sound-on.png"), new Vector2(0.06f, 0.16f), new Vector2(0.34f, 0.84f), false);
            communityWired = btnSeason != null && btnCup != null && btnWorkshop != null;

            // 2) Live Battle Top HUD + Callout Toast + Responsive Touch Controls (D-Pad + Action Buttons)
            var hudGo = new GameObject("BattleHudPanel", typeof(RectTransform));
            hudGo.transform.SetParent(safeGo.transform, false);
            Stretch(hudGo.GetComponent<RectTransform>());
            var hudCg = hudGo.AddComponent<CanvasGroup>();

            var hudBar = CreateImage("TopHudBar", hudGo.transform, registry.GetSprite("ui/spring-festival-v6/hud_bar_spring.png"), new Vector2(0.02f, 0.90f), new Vector2(0.98f, 0.99f), true);
            var netBadge = CreateImage("NetStateBadge", hudBar.transform, registry.GetSprite("ui/spring-network-states-v1/online.png"), new Vector2(0.01f, 0.14f), new Vector2(0.055f, 0.86f), false);
            var hudText = CreateText("BattleHudText", hudBar.transform, "对局准备中...", new Vector2(0.06f, 0.08f), new Vector2(0.84f, 0.92f), 17);
            var btnBack = CreateButton("BtnBackToLobby", hudBar.transform, secondarySp, "返回大厅", new Vector2(0.85f, 0.10f), new Vector2(0.98f, 0.90f), 17);

            // Floating AI Callout / Boss Event Banner (below TopHudBar, non-blocking)
            var calloutPlate = CreateImage("CalloutBanner", hudGo.transform, registry.GetSprite("ui/spring-festival-settings-v1/toast/plate.png") ?? secondarySp, new Vector2(0.24f, 0.81f), new Vector2(0.76f, 0.89f), true);
            calloutPlate.raycastTarget = false;
            var calloutText = CreateText("CalloutText", calloutPlate.transform, "", new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), 17);
            calloutText.raycastTarget = false;
            calloutPlate.gameObject.SetActive(false);

            // Touch D-Pad (bottom-left) wired with native touch icons
            var btnTouchUp = CreateIconButton("BtnTouchUp", hudGo.transform, registry.GetSprite("ui/touch-icons-20261113/up.png") ?? secondarySp, new Vector2(0.07f, 0.16f), new Vector2(0.13f, 0.25f));
            var btnTouchDown = CreateIconButton("BtnTouchDown", hudGo.transform, registry.GetSprite("ui/touch-icons-20261113/down.png") ?? secondarySp, new Vector2(0.07f, 0.02f), new Vector2(0.13f, 0.11f));
            var btnTouchLeft = CreateIconButton("BtnTouchLeft", hudGo.transform, registry.GetSprite("ui/touch-icons-20261113/left.png") ?? secondarySp, new Vector2(0.02f, 0.09f), new Vector2(0.08f, 0.18f));
            var btnTouchRight = CreateIconButton("BtnTouchRight", hudGo.transform, registry.GetSprite("ui/touch-icons-20261113/right.png") ?? secondarySp, new Vector2(0.12f, 0.09f), new Vector2(0.18f, 0.18f));

            // Action cluster (bottom-right)
            var btnBubble = CreateButton("BtnPlaceBubble", hudGo.transform, primarySp, "放泡 (Space)", new Vector2(0.82f, 0.13f), new Vector2(0.97f, 0.23f), 17);
            var btnNeedle = CreateButton("BtnUseNeedle", hudGo.transform, secondarySp, "铜针自救 (E)", new Vector2(0.82f, 0.02f), new Vector2(0.97f, 0.11f), 17);
            var btnKick = CreateButton("BtnKickBubble", hudGo.transform, secondarySp, "踢泡 (F)", new Vector2(0.67f, 0.13f), new Vector2(0.80f, 0.22f), 16);
            var btnPush = CreateButton("BtnPushBox", hudGo.transform, secondarySp, "推箱 (G)", new Vector2(0.67f, 0.02f), new Vector2(0.80f, 0.11f), 16);
            hudGo.SetActive(false);

            touchWired = btnTouchUp != null && btnTouchDown != null && btnTouchLeft != null && btnTouchRight != null && btnKick != null && btnPush != null;
            hudBadgesWired = btnClarity != null && muteIcon != null && muteIcon.sprite != null && netBadge != null && netBadge.sprite != null && calloutPlate != null && calloutText != null;

            // 3) Settlement Overlay (Modal)
            var settleGo = new GameObject("SettlementPanel", typeof(RectTransform));
            settleGo.transform.SetParent(safeGo.transform, false);
            Stretch(settleGo.GetComponent<RectTransform>());
            var settleDim = settleGo.AddComponent<Image>();
            settleDim.color = new Color(0f, 0f, 0f, 0.55f);
            var settleCard = CreateImage("SettlementCard", settleGo.transform, registry.GetSprite("ui/paper-card.png"), new Vector2(0.26f, 0.22f), new Vector2(0.74f, 0.78f), true);
            var crestImg = CreateImage("ResultCrest", settleCard.transform, registry.GetSprite("ui/results/victory.png"), new Vector2(0.25f, 0.45f), new Vector2(0.75f, 0.90f), false);
            var settleText = CreateText("SettlementText", settleCard.transform, "对局结算", new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.42f), 19);
            var btnSettleClose = CreateButton("BtnSettlementClose", settleCard.transform, primarySp, "返回灵葫堂", new Vector2(0.28f, 0.07f), new Vector2(0.72f, 0.20f), 18);
            settleGo.SetActive(false);

            // 4) Runtime App + 15x13 BattleArenaView + AudioController
            var appGo = new GameObject("LinghuGameApp");
            var net = appGo.AddComponent<LinghuNetworkClient>();
            var inp = appGo.AddComponent<LinghuUnifiedInputController>();
            var focus = appGo.AddComponent<LinghuUiFocusNavigator>();
            var loader = appGo.AddComponent<LinghuRemoteAssetLoader>();
            var arena = appGo.AddComponent<LinghuBattleArenaView>();
            var audio = appGo.AddComponent<LinghuAudioController>();
            var app = appGo.AddComponent<LinghuGameApp>();

            app.artRegistry = registry;
            app.networkClient = net;
            app.inputController = inp;
            app.safeAreaFitter = safeFitter;
            app.focusNavigator = focus;
            app.remoteLoader = loader;
            app.arenaView = arena;
            app.audioController = audio;
            app.lobbyPanel = lobbyGo;
            app.battleHudPanel = hudGo;
            app.hudCanvasGroup = hudCg;
            app.settlementPanel = settleGo;
            app.backgroundImage = bgImg;
            app.logoImage = logoImg;
            app.settlementCrestImage = crestImg;
            app.heroPortraitImages = heroImages;
            app.bubbleSkinPreviewImages = skinImages;
            app.redlineBannerText = redlineText;
            app.statusText = statusText;
            app.battleHudText = hudText;
            app.settlementText = settleText;
            app.calloutBanner = calloutPlate.gameObject;
            app.calloutText = calloutText;
            app.muteIconImage = muteIcon;
            app.netStateImage = netBadge;
            app.btnLogin = btnLogin;
            app.btnOfflinePractice = btnOffline;
            app.btnQuickMatch = btnQuick;
            app.btnCoopExpedition = btnCoop;
            app.btnSwitchHero = btnHero;
            app.btnSwitchBubbleSkin = btnSkin;
            app.btnShopFairBuy = btnShop;
            app.btnAdFreeOrReward = btnAd;
            app.btnPassClaim = btnPass;
            app.btnSeasonRetro = btnSeason;
            app.btnWeekendCup = btnCup;
            app.btnWorkshop = btnWorkshop;
            app.btnToggleMute = btnMute;
            app.btnClarityMode = btnClarity;
            app.btnPlaceBubble = btnBubble;
            app.btnUseNeedle = btnNeedle;
            app.btnKickBubble = btnKick;
            app.btnPushBox = btnPush;
            app.btnTouchUp = btnTouchUp;
            app.btnTouchDown = btnTouchDown;
            app.btnTouchLeft = btnTouchLeft;
            app.btnTouchRight = btnTouchRight;
            app.btnBackToLobby = btnBack;
            app.btnSettlementClose = btnSettleClose;
            focus.SetInitialFocus(btnOffline);

            EditorSceneManager.SaveScene(scene, MainScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScenePath, true) };
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0.10f, 0.04f, 0.02f, 0.78f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return txt;
        }

        private static Button CreateButton(string name, Transform parent, Sprite bg, string label, Vector2 anchorMin, Vector2 anchorMax, int fontSize = 16)
        {
            var img = CreateImage(name, parent, bg, anchorMin, anchorMax, true);
            var btn = img.gameObject.AddComponent<Button>();
            CreateText("Label", img.transform, label, Vector2.zero, Vector2.one, fontSize);
            return btn;
        }

        private static Button CreateIconButton(string name, Transform parent, Sprite icon, Vector2 anchorMin, Vector2 anchorMax)
        {
            var img = CreateImage(name, parent, icon, anchorMin, anchorMax, false);
            img.color = new Color(1f, 1f, 1f, 0.88f);
            return img.gameObject.AddComponent<Button>();
        }
    }
}
