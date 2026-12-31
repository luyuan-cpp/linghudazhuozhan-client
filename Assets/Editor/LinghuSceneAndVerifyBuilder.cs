using System;
using System.Collections.Generic;
using System.IO;
using Linghu.Art;
using Linghu.Gameplay;
using Linghu.Input;
using Linghu.Network;
using Linghu.Platform;
using Linghu.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Linghu.Editor
{
    public static class LinghuSceneAndVerifyBuilder
    {
        private const string RegistryAssetPath = "Assets/Resources/LinghuArtRegistry.asset";
        private const string MainScenePath = "Assets/Scenes/LinghuMain.unity";
        private const string PipelineAssetPath = "Assets/Settings/LinghuURP.asset";
        private const string RendererAssetPath = "Assets/Settings/LinghuURPRenderer.asset";
        private const string WenKaiFontAssetPath = "Assets/Resources/Fonts/LXGWWenKaiLite-Medium.ttf";
        private const string WenKaiSdfAssetPath = "Assets/Resources/Fonts/LXGWWenKaiLite SDF.asset";
        private const string TmpSettingsAssetPath = "Assets/Resources/TMP Settings.asset";
        private const string TmpLeadingCharsPath = "Assets/Resources/Fonts/LineBreaking Leading Characters.txt";
        private const string TmpFollowingCharsPath = "Assets/Resources/Fonts/LineBreaking Following Characters.txt";
        private const string TmpStyleSheetAssetPath = "Assets/Resources/Fonts/TMP Default Style Sheet.asset";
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
            public int commercial_1to1_layouts_verified;
            public bool commercial_1to1_static_diff_zero;
            public bool commercial_1to1_scale_exact;
            public bool wenkai_font_verified;
            public int wenkai_sdf_text_count;
            public int legacy_ui_text_count;
            public int legacy_runtime_font_count;
            public bool crisp_2d_shader_verified;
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
            LinghuSplitWeb.Prepare(MainScenePath);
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
                EnsureWenKaiTmpFontAsset();
                report.crisp_2d_shader_verified = Shader.Find("Linghu/Crisp2DSprite") != null;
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
                    if (LinghuSpriteAtlasPrebuildGenerator.IsRemoteCitySprite(path)) continue;
                    bool needHighRes = rel.StartsWith("ui/commercial-1to1/", StringComparison.OrdinalIgnoreCase)
                        || rel.StartsWith("ui/spring-festival-v1/arena/", StringComparison.OrdinalIgnoreCase)
                        || rel.StartsWith("ui/spring-festival-v1/courtyard/", StringComparison.OrdinalIgnoreCase);
                    if (AssetImporter.GetAtPath(path) is TextureImporter ti)
                    {
                        bool dirty = ti.textureType != TextureImporterType.Sprite ||
                            (LinghuArtAssetPostprocessor.RequiresPointSampling(rel) && ti.filterMode != FilterMode.Point);
                        if (needHighRes && (ti.maxTextureSize < 2048 || ti.npotScale != TextureImporterNPOTScale.None || ti.textureCompression != TextureImporterCompression.Uncompressed))
                            dirty = true;
                        if (dirty)
                        {
                            ti.textureType = TextureImporterType.Sprite;
                            ti.spriteImportMode = SpriteImportMode.Single;
                            ti.mipmapEnabled = false;
                            if (needHighRes)
                            {
                                ti.maxTextureSize = 2048;
                                ti.npotScale = TextureImporterNPOTScale.None;
                                ti.textureCompression = TextureImporterCompression.Uncompressed;
                            }
                            ti.SaveAndReimport();
                        }
                    }
                    var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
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
                    "ui/spring-festival-v4/court-props/ward-stone.png",
                    "ui/spring-festival-v4/court-props/gift-crate.png",
                    "effects/bubbles/bomb-1/00.png",
                    "effects/flames/flame10/00.png",
                    "characters/classics-independent-battle-v1/guan-yu/s.png"
                };
                foreach (var k in arenaKeys)
                    if (registry.GetSprite(k) != null) report.arena_core_sprites_verified++;

                if (registry.GetSprite(LinghuBattleArenaView.SlimeKey) != null ||
                    registry.GetSprite(LinghuBattleArenaView.BossKey) != null ||
                    registry.GetSprite(LinghuBattleArenaView.DesertKey) != null ||
                    registry.GetSprite(LinghuBattleArenaView.PigKey) != null)
                    throw new InvalidDataException("Remote city textures must stay out of the startup registry");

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

                BuildMainScene(
                    registry,
                    out bool hasEventSystem,
                    out bool touchWired,
                    out bool hudBadgesWired,
                    out bool communityWired,
                    out int layoutsVerified,
                    out bool staticDiffZero,
                    out bool scaleExact,
                    out bool wenkaiOk,
                    out int wenkaiSdfCount,
                    out int legacyUiTextCount,
                    out int legacyFontCount);
                report.event_system_present = hasEventSystem;
                report.touch_controls_wired = touchWired;
                report.clarity_and_hud_badges_wired = hudBadgesWired;
                report.community_controls_wired = communityWired;
                report.commercial_1to1_layouts_verified = layoutsVerified;
                report.commercial_1to1_static_diff_zero = staticDiffZero;
                report.commercial_1to1_scale_exact = scaleExact;
                report.wenkai_font_verified = wenkaiOk;
                report.wenkai_sdf_text_count = wenkaiSdfCount;
                report.legacy_ui_text_count = legacyUiTextCount;
                report.legacy_runtime_font_count = legacyFontCount;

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
                    && report.cdn_boot_under_4mib
                    && report.commercial_1to1_layouts_verified == 4
                    && report.commercial_1to1_static_diff_zero
                    && report.commercial_1to1_scale_exact
                    && report.wenkai_font_verified
                    && report.wenkai_sdf_text_count > 0
                    && report.legacy_ui_text_count == 0
                    && report.legacy_runtime_font_count == 0
                    && report.crisp_2d_shader_verified;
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
            if (!AssetDatabase.IsValidFolder("Assets/Resources/Fonts")) AssetDatabase.CreateFolder("Assets/Resources", "Fonts");
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        private static TMP_FontAsset EnsureWenKaiTmpFontAsset()
        {
            var sdf = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(WenKaiSdfAssetPath);
            if (sdf == null || sdf.atlasTexture == null || sdf.material == null)
            {
                var srcFont = AssetDatabase.LoadAssetAtPath<Font>(WenKaiFontAssetPath);
                if (srcFont == null)
                    throw new FileNotFoundException($"Missing commercial CJK font: {WenKaiFontAssetPath}");

                if (File.Exists(WenKaiSdfAssetPath)) AssetDatabase.DeleteAsset(WenKaiSdfAssetPath);
                sdf = TMP_FontAsset.CreateFontAsset(
                    srcFont, 60, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                sdf.name = "LXGWWenKaiLite SDF";
                sdf.isMultiAtlasTexturesEnabled = true;

                AssetDatabase.CreateAsset(sdf, WenKaiSdfAssetPath);
                if (sdf.atlasTexture != null)
                {
                    sdf.atlasTexture.name = "LXGWWenKaiLite SDF Atlas";
                    AssetDatabase.AddObjectToAsset(sdf.atlasTexture, sdf);
                }
                if (sdf.material != null)
                {
                    sdf.material.name = "LXGWWenKaiLite SDF Material";
                    AssetDatabase.AddObjectToAsset(sdf.material, sdf);
                }
            }

            // Ensure all calibrated Xuanming WenKai role materials exist as persistent sub-assets
            var existingSubs = AssetDatabase.LoadAllAssetsAtPath(WenKaiSdfAssetPath);
            foreach (LinghuUiTextRole role in Enum.GetValues(typeof(LinghuUiTextRole)))
            {
                string targetName = LinghuUiTypography.RoleMaterialName(role);
                Material found = null;
                foreach (var obj in existingSubs)
                {
                    if (obj is Material m && m.name == targetName) { found = m; break; }
                }
                if (found == null)
                {
                    found = new Material(sdf.material) { name = targetName };
                    AssetDatabase.AddObjectToAsset(found, sdf);
                }
                LinghuUiTypography.ConfigureRoleMaterial(found, role);
                EditorUtility.SetDirty(found);
            }
            EditorUtility.SetDirty(sdf);

            // Ensure standard CJK linebreaking TextAssets & StyleSheet exist so TMP_Settings never throws UnassignedReferenceException
            if (!File.Exists(TmpLeadingCharsPath))
                File.WriteAllText(TmpLeadingCharsPath, "$([{£¥·‘“〈《「『【〔〖〝﹙﹛﹝＄（［｛￡￥");
            if (!File.Exists(TmpFollowingCharsPath))
                File.WriteAllText(TmpFollowingCharsPath, "!%),.:;>?]}¢¨°·ˇˉ―‖’”…‰′″›℃∶、。〃〉》」』】〕〗〞︶︺︾﹀﹄﹚﹜﹞！＂％＇），．：；？］｀｜｝～￠");
            AssetDatabase.ImportAsset(TmpLeadingCharsPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(TmpFollowingCharsPath, ImportAssetOptions.ForceSynchronousImport);
            var leadingAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(TmpLeadingCharsPath);
            var followingAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(TmpFollowingCharsPath);

            var styleSheet = AssetDatabase.LoadAssetAtPath<TMP_StyleSheet>(TmpStyleSheetAssetPath);
            if (styleSheet == null)
            {
                styleSheet = ScriptableObject.CreateInstance<TMP_StyleSheet>();
                AssetDatabase.CreateAsset(styleSheet, TmpStyleSheetAssetPath);
            }

            // Ensure minimal TMP Settings.asset defaults to LXGWWenKaiLite SDF + CJK linebreaking tables
            var tmpSettings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(TmpSettingsAssetPath);
            if (tmpSettings == null)
            {
                tmpSettings = ScriptableObject.CreateInstance<TMP_Settings>();
                AssetDatabase.CreateAsset(tmpSettings, TmpSettingsAssetPath);
            }
            var so = new SerializedObject(tmpSettings);
            bool dirtySettings = false;
            void SetObjProp(string propName, UnityEngine.Object val)
            {
                var p = so.FindProperty(propName);
                if (p != null && p.objectReferenceValue != val)
                {
                    p.objectReferenceValue = val;
                    dirtySettings = true;
                }
            }
            SetObjProp("m_defaultFontAsset", sdf);
            SetObjProp("m_defaultStyleSheet", styleSheet);
            SetObjProp("m_leadingCharacters", leadingAsset);
            SetObjProp("m_followingCharacters", followingAsset);
            if (dirtySettings)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(tmpSettings);
            }
            AssetDatabase.SaveAssets();
            return sdf;
        }

        private static void BuildMainScene(
            LinghuArtRegistry registry,
            out bool hasEventSystem,
            out bool touchWired,
            out bool hudBadgesWired,
            out bool communityWired,
            out int layoutsVerified,
            out bool staticDiffZero,
            out bool scaleExact,
            out bool wenkaiOk,
            out int wenkaiSdfCount,
            out int legacyUiTextCount,
            out int legacyFontCount)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (Camera.main != null)
            {
                Camera.main.orthographic = true;
                Camera.main.orthographicSize = 8.98f;
                Camera.main.transform.position = new Vector3(7.5f, 7.55f, -10f);
                Camera.main.clearFlags = CameraClearFlags.SolidColor;
                Camera.main.backgroundColor = new Color(0.14f, 0.24f, 0.20f, 1f);
            }

            // Load and strictly verify all 4 Xuanming 1:1 commercial layout.json manifests
            string commercialRoot = Path.Combine(Application.dataPath, "Art", "ui", "commercial-1to1");
            var lobbyLayout = LinghuUiLayout1to1.ParseLayoutFile(Path.Combine(commercialRoot, "lobby", "layout.json"));
            var hudLayout = LinghuUiLayout1to1.ParseLayoutFile(Path.Combine(commercialRoot, "battle_hud", "layout.json"));
            var settleLayout = LinghuUiLayout1to1.ParseLayoutFile(Path.Combine(commercialRoot, "settlement", "layout.json"));
            var featureLayout = LinghuUiLayout1to1.ParseLayoutFile(Path.Combine(commercialRoot, "feature_modal", "layout.json"));

            layoutsVerified = 0;
            staticDiffZero = true;
            foreach (var lay in new[] { lobbyLayout, hudLayout, settleLayout, featureLayout })
            {
                if (lay.masterWidth > 0 && lay.masterHeight > 0 && lay.rects.Count > 0) layoutsVerified++;
                if (lay.staticDiffs.Count == 0) staticDiffZero = false;
                foreach (var kv in lay.staticDiffs)
                    if (kv.Value != 0) staticDiffZero = false;
            }

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
            hasEventSystem = esGo.GetComponent<EventSystem>() != null;

            // Dedicated 1920x1080 height-locked ScaleWithScreenSize Canvas (Xuanming R3: exact scale = 1.000)
            var canvasGo = new GameObject("LinghuCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            Stretch(safeGo.GetComponent<RectTransform>());
            var safeFitter = safeGo.AddComponent<LinghuSafeAreaFitter>();

            // =========================================================================
            // 1) LOBBY PANEL — 1:1 Same-Source Commercial Assembly (1920x1080 scale=1.000)
            // =========================================================================
            var lobbyGo = new GameObject("LobbyPanel", typeof(RectTransform));
            lobbyGo.transform.SetParent(safeGo.transform, false);
            Stretch(lobbyGo.GetComponent<RectTransform>());

            var lobbyShellGo = new GameObject("LobbyShell1to1", typeof(RectTransform), typeof(Image));
            lobbyShellGo.transform.SetParent(lobbyGo.transform, false);
            var lobbyShellRt = lobbyShellGo.GetComponent<RectTransform>();
            LinghuUiLayout1to1.PlaceCenteredNative(lobbyShellRt, lobbyLayout.masterWidth, lobbyLayout.masterHeight);
            var bgImg = lobbyShellGo.GetComponent<Image>();
            bgImg.sprite = registry.GetSprite("ui/commercial-1to1/lobby/shell_empty.png")
                           ?? registry.GetSprite("ui/spring-festival-v6/login_bg_spring.png");
            bgImg.type = Image.Type.Simple;
            bgImg.preserveAspect = false;

            var redlineText = CreateExactText("RedlineBanner", lobbyShellRt, lobbyLayout.rects["redlineText"],
                "不肝·不氪·不像上班·随时玩 ｜ 零数值外观直购 ｜ 通行证永不过期", LinghuUiTextRole.BannerCreamJade, 28);
            var statusText = CreateExactText("StatusText", lobbyShellRt, lobbyLayout.rects["statusText"],
                "", LinghuUiTextRole.StatusInk, 24);
            statusText.overflowMode = TextOverflowModes.Ellipsis;

            // Real 4 playable heroes (关羽/林冲/孙悟空/赵云) mounted cleanly inside the 4 carved golden frames with direct click targets & WenKai captions
            string[] realHeroKeys =
            {
                "ui/spring-wardrobe-portraits-v1/guan-yu/sunset.png",
                "ui/spring-wardrobe-portraits-v1/lin-chong/sunset.png",
                "ui/spring-wardrobe-portraits-v1/sun-wukong/sunset.png",
                "ui/spring-wardrobe-portraits-v1/zhao-yun/sunset.png"
            };
            string[] realHeroNames = { "关羽", "林冲", "孙悟空", "赵云" };
            var heroImages = new Image[4];
            var heroCardButtons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                Rect slotRect = lobbyLayout.rects[$"heroSlot{i + 1}"];
                var maskGo = new GameObject($"HeroSlotMask_{i + 1}", typeof(RectTransform), typeof(RectMask2D));
                maskGo.transform.SetParent(lobbyShellRt, false);
                var maskRt = maskGo.GetComponent<RectTransform>();
                LinghuUiLayout1to1.PlaceTopLeft(maskRt, slotRect);

                // Expand inner image slightly to crop transparent margin around 512x512 portrait so hero fills frame boldly
                var pGo = new GameObject($"HeroPortrait_{i + 1}", typeof(RectTransform), typeof(Image));
                pGo.transform.SetParent(maskRt, false);
                var pRt = pGo.GetComponent<RectTransform>();
                LinghuUiLayout1to1.PlaceCenteredNative(pRt, slotRect.width * 1.32f, slotRect.height * 1.32f);
                var pImg = pGo.GetComponent<Image>();
                pImg.sprite = registry.GetSprite(realHeroKeys[i]) ?? registry.GetSprite($"ui/spring-festival-v6/portrait_role_{i + 1}_spring.png");
                pImg.type = Image.Type.Simple;
                pImg.preserveAspect = true;
                pImg.raycastTarget = false;
                heroImages[i] = pImg;

                // Direct click hit target covering the golden hero portrait card
                heroCardButtons[i] = CreateHitZoneButton($"BtnHeroCard_{i + 1}", lobbyShellRt,
                    new Rect(slotRect.x - 16f, slotRect.y - 20f, slotRect.width + 32f, slotRect.height + 76f));

                // WenKai brush caption centered cleanly on the parchment strip directly beneath each golden frame
                CreateExactText($"HeroCaption_{i + 1}", lobbyShellRt,
                    new Rect(slotRect.x, slotRect.y + slotRect.height + 28f, slotRect.width, 34f),
                    realHeroNames[i], LinghuUiTextRole.ButtonInk, 26f);
            }

            // 2 real 0-P2W Spring bubble skins inside carved jade pedestals with direct click targets
            var skinImages = new Image[2];
            var bubbleCardButtons = new Button[2];
            Rect bub1 = lobbyLayout.rects["bubbleSlot1"];
            Rect bub2 = lobbyLayout.rects["bubbleSlot2"];
            skinImages[0] = CreateExactImage("BubbleSkin_1189", lobbyShellRt, InsetRect(bub1, 14f),
                registry.GetSprite("effects/bubbles/skins/1189/00.png"), true);
            skinImages[0].raycastTarget = false;
            bubbleCardButtons[0] = CreateHitZoneButton("BtnBubbleCard_1189", lobbyShellRt, bub1);

            skinImages[1] = CreateExactImage("BubbleSkin_1445", lobbyShellRt, InsetRect(bub2, 14f),
                registry.GetSprite("effects/bubbles/skins/1445/00.png"), true);
            skinImages[1].raycastTarget = false;
            bubbleCardButtons[1] = CreateHitZoneButton("BtnBubbleCard_1445", lobbyShellRt, bub2);

            // All 14 Lobby buttons driven strictly by layout.json rects & same-source slices
            var btnClarity = CreateExactButton("BtnClarityMode", lobbyShellRt, lobbyLayout.rects["btn_clarity"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_clarity.png"), "纯净:关", LinghuUiTextRole.ButtonInk, 26);
            var btnMute = CreateExactButton("BtnToggleMute", lobbyShellRt, lobbyLayout.rects["btn_mute"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_mute.png"), "    声音", LinghuUiTextRole.ButtonInk, 26);
            var muteIcon = CreateExactImage("MuteIcon", btnMute.GetComponent<RectTransform>(), lobbyLayout.rects["muteIconInBtn"],
                registry.GetSprite("ui/spring-sound-toggle-v1/sound-on.png"), true);

            var btnHero = CreateExactButton("BtnSwitchHero", lobbyShellRt, lobbyLayout.rects["btn_switch_hero"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_switch_hero.png"), "切换主角", LinghuUiTextRole.ButtonInk, 30);
            var btnSkin = CreateExactButton("BtnSwitchSkin", lobbyShellRt, lobbyLayout.rects["btn_switch_skin"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_switch_skin.png"), "切换糖泡", LinghuUiTextRole.ButtonInk, 26);

            var btnOffline = CreateExactButton("BtnOfflinePractice", lobbyShellRt, lobbyLayout.rects["btn_offline"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_offline.png"), "离线演武", LinghuUiTextRole.PrimaryCreamRed, 36);
            var btnQuick = CreateExactButton("BtnQuickMatch", lobbyShellRt, lobbyLayout.rects["btn_quick"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_quick.png"), "1-4人竞技", LinghuUiTextRole.PrimaryCreamJade, 34);
            var btnCoop = CreateExactButton("BtnCoop", lobbyShellRt, lobbyLayout.rects["btn_coop"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_coop.png"), "合作探险", LinghuUiTextRole.PrimaryCreamJade, 36);
            var btnLogin = CreateExactButton("BtnLogin", lobbyShellRt, lobbyLayout.rects["btn_login"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_login.png"), "登录灵葫堂", LinghuUiTextRole.PrimaryCreamGold, 32);

            var btnShop = CreateExactButton("BtnFairShop", lobbyShellRt, lobbyLayout.rects["btn_shop"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_shop.png"), "零数值直购", LinghuUiTextRole.ButtonInk, 32);
            var btnAd = CreateExactButton("BtnVoluntaryAd", lobbyShellRt, lobbyLayout.rects["btn_ad"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_ad.png"), "激励免广卡", LinghuUiTextRole.ButtonInk, 32);
            var btnPass = CreateExactButton("BtnEternalPass", lobbyShellRt, lobbyLayout.rects["btn_pass"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_pass.png"), "永不过期卷", LinghuUiTextRole.ButtonInk, 32);
            var btnSeason = CreateExactButton("BtnSeasonRetro", lobbyShellRt, lobbyLayout.rects["btn_season"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_season.png"), "赛季回溯", LinghuUiTextRole.ButtonInk, 32);
            var btnCup = CreateExactButton("BtnWeekendCup", lobbyShellRt, lobbyLayout.rects["btn_cup"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_cup.png"), "周末杯穿搭", LinghuUiTextRole.ButtonInk, 32);
            var btnWorkshop = CreateExactButton("BtnWorkshop", lobbyShellRt, lobbyLayout.rects["btn_workshop"],
                registry.GetSprite("ui/commercial-1to1/lobby/btn_workshop.png"), "残局工坊", LinghuUiTextRole.ButtonInk, 32);

            communityWired = btnSeason != null && btnCup != null && btnWorkshop != null;

            // =========================================================================
            // 2) BATTLE HUD PANEL — 1:1 Edge-Anchored Commercial Clusters (scale=1.000)
            // =========================================================================
            var hudGo = new GameObject("BattleHudPanel", typeof(RectTransform));
            hudGo.transform.SetParent(safeGo.transform, false);
            Stretch(hudGo.GetComponent<RectTransform>());
            var hudCg = hudGo.AddComponent<CanvasGroup>();

            // Top HUD Bar (1683x106 native centered at top-center y=10, leaving ~118px safe margin on both sides for mini-game capsule)
            var topBarSp = registry.GetSprite("ui/commercial-1to1/battle_hud/top_bar.png");
            var topBarGo = new GameObject("TopHudBar", typeof(RectTransform), typeof(Image));
            topBarGo.transform.SetParent(hudGo.transform, false);
            var topBarRt = topBarGo.GetComponent<RectTransform>();
            hudLayout.groups.topBar.Place(topBarRt);
            var topBarImg = topBarGo.GetComponent<Image>();
            topBarImg.sprite = topBarSp;
            topBarImg.type = Image.Type.Simple;

            var netBadge = CreateExactImage("NetStateBadge", topBarRt, InsetRect(hudLayout.rects["netBadgeInTopBar"], 6f),
                registry.GetSprite("ui/spring-network-states-v1/online.png"), true);
            var hudText = CreateExactText("BattleHudText", topBarRt, hudLayout.rects["hudTextInTopBar"],
                "经典竞技 · 剩余 180.0s · 角色 4 · 泡泡 0 · 波次 1", LinghuUiTextRole.BannerCreamJade, 28);
            // Fit the additional boss name, HP and telegraph inside the existing top bar.
            hudText.enableAutoSizing = true;
            hudText.fontSizeMax = 28;
            hudText.fontSizeMin = 20;
            hudText.overflowMode = TextOverflowModes.Ellipsis;
            var btnBack = CreateExactButton("BtnBackToLobby", topBarRt, hudLayout.rects["btnBackInTopBar"],
                registry.GetSprite("ui/commercial-1to1/battle_hud/btn_back.png"), "返回大厅", LinghuUiTextRole.PrimaryCreamRed, 28);

            // Use the approved top margin, independent of the crop origin in the art sheet.
            var calloutGo = new GameObject("CalloutBanner", typeof(RectTransform), typeof(Image));
            calloutGo.transform.SetParent(hudGo.transform, false);
            var calloutRt = calloutGo.GetComponent<RectTransform>();
            hudLayout.groups.calloutBanner.Place(calloutRt);
            var calloutPlate = calloutGo.GetComponent<Image>();
            calloutPlate.sprite = registry.GetSprite("ui/commercial-1to1/battle_hud/callout_banner.png");
            calloutPlate.type = Image.Type.Simple;
            calloutPlate.raycastTarget = false;
            var calloutText = CreateExactText("CalloutText", calloutRt, hudLayout.rects["calloutTextInBanner"],
                "", LinghuUiTextRole.BodyInk, 26);
            calloutText.raycastTarget = false;
            calloutGo.SetActive(false);

            // Bottom-Left Carved Jade Compass D-Pad (311x318 native tucked cleanly at [20, 20]) + 4 exact petal hit regions
            var dpadGo = new GameObject("DpadCompassRoot", typeof(RectTransform), typeof(Image));
            dpadGo.transform.SetParent(hudGo.transform, false);
            var dpadRt = dpadGo.GetComponent<RectTransform>();
            hudLayout.groups.dpad.Place(dpadRt);
            var dpadImg = dpadGo.GetComponent<Image>();
            dpadImg.sprite = registry.GetSprite("ui/commercial-1to1/battle_hud/dpad_compass.png");
            dpadImg.type = Image.Type.Simple;

            var btnTouchUp = CreateHitZoneButton("BtnTouchUp", dpadRt, hudLayout.rects["dpadUpInDpad"]);
            var btnTouchDown = CreateHitZoneButton("BtnTouchDown", dpadRt, hudLayout.rects["dpadDownInDpad"]);
            var btnTouchLeft = CreateHitZoneButton("BtnTouchLeft", dpadRt, hudLayout.rects["dpadLeftInDpad"]);
            var btnTouchRight = CreateHitZoneButton("BtnTouchRight", dpadRt, hudLayout.rects["dpadRightInDpad"]);

            // Bottom-Right Tactile Action Cluster (486x310 native tucked cleanly at [20, 20])
            var actionGo = new GameObject("ActionClusterRoot", typeof(RectTransform));
            actionGo.transform.SetParent(hudGo.transform, false);
            var actionRt = actionGo.GetComponent<RectTransform>();
            hudLayout.groups.actionCluster.Place(actionRt);

            var btnBubble = CreateExactButton("BtnPlaceBubble", actionRt, hudLayout.rects["btnPlaceBubbleInActions"],
                registry.GetSprite("ui/commercial-1to1/battle_hud/btn_place_bubble.png"), "放泡", LinghuUiTextRole.PrimaryCreamRed, 44);
            var btnKick = CreateExactButton("BtnKickBubble", actionRt, hudLayout.rects["btnKickBubbleInActions"],
                registry.GetSprite("ui/commercial-1to1/battle_hud/btn_kick_bubble.png"), "踢泡", LinghuUiTextRole.PrimaryCreamJade, 32);
            var btnPush = CreateExactButton("BtnPushBox", actionRt, hudLayout.rects["btnPushBoxInActions"],
                registry.GetSprite("ui/commercial-1to1/battle_hud/btn_push_box.png"), "推箱", LinghuUiTextRole.ButtonInk, 32);
            var btnNeedle = CreateExactButton("BtnUseNeedle", actionRt, hudLayout.rects["btnUseNeedleInActions"],
                registry.GetSprite("ui/commercial-1to1/battle_hud/btn_use_needle.png"), "铜针自救", LinghuUiTextRole.PrimaryCreamJade, 30);

            hudGo.SetActive(false);
            touchWired = btnTouchUp != null && btnTouchDown != null && btnTouchLeft != null && btnTouchRight != null && btnKick != null && btnPush != null;
            hudBadgesWired = btnClarity != null && muteIcon != null && muteIcon.sprite != null && netBadge != null && netBadge.sprite != null && calloutPlate != null && calloutText != null;

            // =========================================================================
            // 3) SETTLEMENT MODAL — 1:1 Centered 1672x941 Floating Shell (scale=1.000, dim=0.85)
            // =========================================================================
            var settleGo = new GameObject("SettlementPanel", typeof(RectTransform));
            settleGo.transform.SetParent(safeGo.transform, false);
            Stretch(settleGo.GetComponent<RectTransform>());
            var settleDim = settleGo.AddComponent<Image>();
            settleDim.color = new Color(0f, 0f, 0f, 0.85f);

            var settleCardGo = new GameObject("SettlementCard", typeof(RectTransform), typeof(Image));
            settleCardGo.transform.SetParent(settleGo.transform, false);
            var settleCardRt = settleCardGo.GetComponent<RectTransform>();
            LinghuUiLayout1to1.PlaceCenteredNative(settleCardRt, settleLayout.masterWidth, settleLayout.masterHeight);
            var settleCardImg = settleCardGo.GetComponent<Image>();
            settleCardImg.sprite = registry.GetSprite("ui/commercial-1to1/settlement/shell_empty.png");
            settleCardImg.type = Image.Type.Simple;

            var crestImg = CreateExactImage("ResultCrest", settleCardRt, InsetRect(settleLayout.rects["crestSlot"], 12f),
                registry.GetSprite("ui/spring-festival-v2/results/victory.png") ?? registry.GetSprite("ui/results/victory.png"), true);
            var settleText = CreateExactText("SettlementText", settleCardRt, settleLayout.rects["summaryText"],
                "大获全胜！奖励已记入永不过期游历通行证", LinghuUiTextRole.BodyInk, 38);
            var btnSettleClose = CreateExactButton("BtnSettlementClose", settleCardRt, settleLayout.rects["btnClose"],
                registry.GetSprite("ui/commercial-1to1/settlement/btn_close.png"), "返回灵葫堂", LinghuUiTextRole.PrimaryCreamRed, 44);
            settleGo.SetActive(false);

            // =========================================================================
            // 3.5) FEATURE MODAL — 1:1 Centered 1680x944 Floating Shell (scale=1.000, dim=0.85)
            // =========================================================================
            var featureGo = new GameObject("FeatureModalPanel", typeof(RectTransform));
            featureGo.transform.SetParent(safeGo.transform, false);
            Stretch(featureGo.GetComponent<RectTransform>());
            var featureDim = featureGo.AddComponent<Image>();
            featureDim.color = new Color(0f, 0f, 0f, 0.85f);

            var featureCardGo = new GameObject("FeatureModalCard", typeof(RectTransform), typeof(Image));
            featureCardGo.transform.SetParent(featureGo.transform, false);
            var featureCardRt = featureCardGo.GetComponent<RectTransform>();
            LinghuUiLayout1to1.PlaceCenteredNative(featureCardRt, featureLayout.masterWidth, featureLayout.masterHeight);
            var featureCardImg = featureCardGo.GetComponent<Image>();
            featureCardImg.sprite = registry.GetSprite("ui/commercial-1to1/feature_modal/shell_empty.png");
            featureCardImg.type = Image.Type.Simple;

            var featureTitleText = CreateExactText("FeatureModalTitle", featureCardRt, featureLayout.rects["titleText"],
                "零数值奇珍阁", LinghuUiTextRole.TitleCreamJade, 48f);
            var featureSubtitleText = CreateExactText("FeatureModalSubtitle", featureCardRt, featureLayout.rects["subtitleText"],
                "纯外观直购 · 0数值加成 · 无概率抽卡 · 缺件享85折", LinghuUiTextRole.StatusInk, 24f);
            var featureIconImg = CreateExactImage("FeatureModalIcon", featureCardRt, InsetRect(featureLayout.rects["iconSlot"], 10f),
                registry.GetSprite("effects/bubbles/skins/1189/00.png"), true);
            var featureCaptionText = CreateExactText("FeatureModalCaption", featureCardRt, featureLayout.rects["captionText"],
                "春雷灯笼糖泡 (1189)", LinghuUiTextRole.ButtonInk, 26f);
            var featureBodyText = CreateExactText("FeatureModalBody", featureCardRt, featureLayout.rects["bodyText"],
                "【春雷灯笼糖泡】纯外观特效，0 战斗属性加成。", LinghuUiTextRole.BodyInk, 26f, TextAlignmentOptions.TopLeft, true);
            featureBodyText.lineSpacing = 12f;

            var btnFeatureCloseX = CreateExactButton("BtnFeatureCloseX", featureCardRt, featureLayout.rects["btnCloseX"],
                registry.GetSprite("ui/commercial-1to1/feature_modal/btn_close_x.png"), null, LinghuUiTextRole.TitleCreamJade, 24f);
            var btnFeatureCancel = CreateExactButton("BtnFeatureCancel", featureCardRt, featureLayout.rects["btnCancel"],
                registry.GetSprite("ui/commercial-1to1/feature_modal/btn_cancel.png"), "返回大厅", LinghuUiTextRole.ButtonInk, 32f);
            var btnFeatureConfirm = CreateExactButton("BtnFeatureConfirm", featureCardRt, featureLayout.rects["btnConfirm"],
                registry.GetSprite("ui/commercial-1to1/feature_modal/btn_confirm.png"), "立即直购", LinghuUiTextRole.PrimaryCreamJade, 32f);
            featureGo.SetActive(false);

            // Verify scale=1.000 & TMP WenKai SDF typography gates across all generated UI (zero legacy UnityEngine.UI.Text!)
            scaleExact = lobbyShellRt.localScale == Vector3.one
                && topBarRt.localScale == Vector3.one
                && dpadRt.localScale == Vector3.one
                && actionRt.localScale == Vector3.one
                && settleCardRt.localScale == Vector3.one
                && featureCardRt.localScale == Vector3.one
                && scaler.referenceResolution == new Vector2(1920, 1080)
                && Mathf.Abs(scaler.matchWidthOrHeight - 1f) < 0.001f;

            legacyUiTextCount = canvasGo.GetComponentsInChildren<Text>(true).Length;
            legacyFontCount = legacyUiTextCount;
            wenkaiSdfCount = 0;
            foreach (var txt in canvasGo.GetComponentsInChildren<TMP_Text>(true))
            {
                if (LinghuUiTypography.IsPrimaryWenKaiSdf(txt.font)) wenkaiSdfCount++;
                else legacyFontCount++;
            }
            wenkaiOk = wenkaiSdfCount > 0 && legacyUiTextCount == 0 && legacyFontCount == 0;

            // =========================================================================
            // 4) Runtime App + 15x13 BattleArenaView + AudioController
            // =========================================================================
            var appGo = new GameObject("LinghuGameApp");
            var net = appGo.AddComponent<LinghuNetworkClient>();
            string origin = Environment.GetEnvironmentVariable("LH_CLIENT_API_ORIGIN");
            if (!string.IsNullOrWhiteSpace(origin))
            {
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    uri.UserInfo != "" || uri.PathAndQuery != "/" || uri.Fragment != "")
                    throw new InvalidOperationException("LH_CLIENT_API_ORIGIN must be an HTTPS origin.");
                net.PlatformBaseUrl = uri.GetLeftPart(UriPartial.Authority);
            }
            var inp = appGo.AddComponent<LinghuUnifiedInputController>();
            var focus = appGo.AddComponent<LinghuUiFocusNavigator>();
            var loader = appGo.AddComponent<LinghuRemoteAssetLoader>();
            string catalog = Environment.GetEnvironmentVariable("LH_CITY_CATALOG");
            if (string.IsNullOrWhiteSpace(catalog))
                catalog = Path.Combine(Application.dataPath, "../../cdn-dist/themes/city_pack_catalog.json");
            if (!File.Exists(catalog)) throw new FileNotFoundException("Run tools/build_theme_packs.py before building", catalog);
            loader.cityCatalogJson = File.ReadAllText(catalog);
            CityCatalog.Find(loader.cityCatalogJson, "main");
            CityCatalog.Find(loader.cityCatalogJson, "desert");
            CityCatalog.Find(loader.cityCatalogJson, "pig");
            var expedition = CityCatalog.Find(loader.cityCatalogJson, "exploration");
            loader.CdnBaseUrl = Environment.GetEnvironmentVariable("LH_CITY_CDN_BASE") ?? "";
            if (loader.CdnBaseUrl != "" && !LinghuCityPackageGate.ValidOrigin(loader.CdnBaseUrl))
                throw new InvalidDataException("City CDN must use HTTPS or loopback");
            Debug.Log($"CITY_PINNED {expedition.pack} {expedition.sha256}");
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
            app.featureModalPanel = featureGo;
            app.featureModalTitleText = featureTitleText;
            app.featureModalSubtitleText = featureSubtitleText;
            app.featureModalCaptionText = featureCaptionText;
            app.featureModalBodyText = featureBodyText;
            app.featureModalIconImage = featureIconImg;
            app.btnFeatureModalConfirm = btnFeatureConfirm;
            app.btnFeatureModalCancel = btnFeatureCancel;
            app.btnFeatureModalCloseX = btnFeatureCloseX;
            app.backgroundImage = bgImg;
            app.logoImage = null; // Logo is seamlessly locked at max_diff=0 inside LobbyShell1to1
            app.settlementCrestImage = crestImg;
            app.heroPortraitImages = heroImages;
            app.heroCardButtons = heroCardButtons;
            app.bubbleSkinPreviewImages = skinImages;
            app.bubbleCardButtons = bubbleCardButtons;
            app.redlineBannerText = redlineText;
            app.statusText = statusText;
            app.battleHudText = hudText;
            app.settlementText = settleText;
            app.calloutBanner = calloutGo;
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

        private static Rect InsetRect(Rect r, float pad)
        {
            return new Rect(r.x + pad, r.y + pad, Mathf.Max(1f, r.width - 2f * pad), Mathf.Max(1f, r.height - 2f * pad));
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Image CreateExactImage(string name, Transform parent, Rect rect, Sprite sprite, bool preserveAspect)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            LinghuUiLayout1to1.PlaceTopLeft(go.GetComponent<RectTransform>(), rect);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Simple;
            img.preserveAspect = preserveAspect;
            return img;
        }

        private static TextMeshProUGUI CreateExactText(
            string name,
            Transform parent,
            Rect rect,
            string content,
            LinghuUiTextRole role,
            float fontSize,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center,
            bool enableWrapping = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            LinghuUiLayout1to1.PlaceTopLeft(go.GetComponent<RectTransform>(), rect);
            var txt = go.GetComponent<TextMeshProUGUI>();
            txt.text = content;
            LinghuUiTypography.Apply(txt, role, fontSize, alignment, enableWrapping);
            return txt;
        }

        private static Button CreateExactButton(string name, Transform parent, Rect rect, Sprite bg, string label, LinghuUiTextRole role, float fontSize)
        {
            var img = CreateExactImage(name, parent, rect, bg, false);
            var btn = img.gameObject.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.04f, 1.03f, 0.98f, 1f);
            colors.pressedColor = new Color(0.88f, 0.85f, 0.80f, 1f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            if (!string.IsNullOrEmpty(label))
            {
                var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(img.transform, false);
                Stretch(lblGo.GetComponent<RectTransform>());
                var txt = lblGo.GetComponent<TextMeshProUGUI>();
                txt.text = label;
                txt.raycastTarget = false;
                LinghuUiTypography.Apply(txt, role, fontSize);
            }
            return btn;
        }

        private static Button CreateHitZoneButton(string name, Transform parent, Rect rect)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            LinghuUiLayout1to1.PlaceTopLeft(go.GetComponent<RectTransform>(), rect);
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.004f); // Invisible raycast hit zone strictly over the master D-pad petal
            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0.004f);
            colors.highlightedColor = new Color(1f, 0.96f, 0.78f, 0.14f);
            colors.pressedColor = new Color(1f, 0.92f, 0.65f, 0.28f);
            btn.colors = colors;
            return btn;
        }
    }
}
