#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Linghu.Art;
using Linghu.Gameplay;
using Linghu.Network;
using Linghu.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Linghu.Editor
{
    /// <summary>
    /// Xuanming Standard V2 offscreen 1:1 Unity fidelity capture & hard gate verification:
    /// captures real 1920x1080 rendered screenshots of Lobby, Live Battle Arena + HUD, and Settlement Modal.
    /// </summary>
    public static class LinghuUi1to1FidelityCapture
    {
        private const string MainScenePath = "Assets/Scenes/LinghuMain.unity";
        private const int CaptureWidth = 1920;
        private const int CaptureHeight = 1080;

        [Serializable]
        private sealed class CaptureReport
        {
            public bool ok;
            public string capturedAtUtc;
            public int width;
            public int height;
            public int legacyUiTextCount;
            public int legacyTextFontCount;
            public int wenkaiTextCount;
            public bool crisp2dShaderLoaded;
            public string[] screenshots;
            public string[] checks;
            public string error;
        }

        [MenuItem("灵葫大作战/3. 1:1 商业级 UI 实机离屏截屏验收 (1920x1080)")]
        public static void CaptureAllBatch()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.Combine(repoRoot, "art", "commercial-1to1", "unity-captures");
            Directory.CreateDirectory(outDir);

            var report = new CaptureReport
            {
                capturedAtUtc = DateTime.UtcNow.ToString("O"),
                width = CaptureWidth,
                height = CaptureHeight
            };
            var shots = new List<string>();
            var checks = new List<string>();

            RenderTexture rtWorld = null;
            RenderTexture rtUi = null;
            Texture2D texWorld = null;
            Texture2D texUi = null;
            Texture2D texOut = null;
            GameObject uiCamGo = null;
            var prevActive = RenderTexture.active;

            try
            {
                // Ensure scene & 1:1 assets are freshly verified first
                LinghuSceneAndVerifyBuilder.BuildAndVerifyMenu();
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);

                var app = UnityEngine.Object.FindFirstObjectByType<LinghuGameApp>();
                var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
                var mainCam = Camera.main;
                if (app == null || canvas == null || mainCam == null)
                    throw new InvalidOperationException("LinghuMain scene is missing LinghuGameApp, Canvas, or Main Camera.");

                if (app.artRegistry == null)
                    app.artRegistry = Resources.Load<LinghuArtRegistry>("LinghuArtRegistry");

                // Audit typography across every TMP_Text node in scene (ZERO legacy UnityEngine.UI.Text & ZERO non-WenKai fonts!)
                int legacyUiCount = canvas.GetComponentsInChildren<Text>(true).Length;
                int nonWenkaiCount = legacyUiCount;
                int wenkaiCount = 0;
                foreach (var t in canvas.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (LinghuUiTypography.IsPrimaryWenKaiSdf(t.font)) wenkaiCount++;
                    else nonWenkaiCount++;
                }
                report.legacyUiTextCount = legacyUiCount;
                report.legacyTextFontCount = nonWenkaiCount;
                report.wenkaiTextCount = wenkaiCount;
                report.crisp2dShaderLoaded = Shader.Find("Linghu/Crisp2DSprite") != null;
                checks.Add($"TMP WenKai SDF audit: wenkai_sdf={wenkaiCount}, legacy_ui_text={legacyUiCount}, non_wenkai={nonWenkaiCount}, crisp_shader={report.crisp2dShaderLoaded}");
                if (legacyUiCount != 0 || nonWenkaiCount != 0 || wenkaiCount == 0 || !report.crisp2dShaderLoaded)
                    throw new InvalidOperationException($"Typography/Shader gate failed: wenkai={wenkaiCount}, legacyUi={legacyUiCount}, nonWenkai={nonWenkaiCount}, shader={report.crisp2dShaderLoaded}");

                // Audit CanvasScaler 1920x1080 height-locked scale=1.000
                var scaler = canvas.GetComponent<CanvasScaler>();
                if (scaler == null || scaler.referenceResolution != new Vector2(1920, 1080) || Mathf.Abs(scaler.matchWidthOrHeight - 1f) > 0.001f)
                    throw new InvalidOperationException("CanvasScaler must be 1920x1080 with matchWidthOrHeight=1.0");
                checks.Add("CanvasScaler gate PASS: 1920x1080 height-locked (scale=1.000)");

                rtWorld = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                rtUi = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                rtWorld.Create();
                rtUi.Create();
                texWorld = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                texUi = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                texOut = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);

                // Dedicated Base Camera for UI renders pure transparent RGBA (exact ScreenSpaceOverlay equivalent over mainCam)
                uiCamGo = new GameObject("FidelityUiCaptureCamera");
                var uiCam = uiCamGo.AddComponent<Camera>();
                uiCam.orthographic = true;
                uiCam.orthographicSize = 540f;
                uiCam.nearClipPlane = -100f;
                uiCam.farClipPlane = 100f;
                uiCam.clearFlags = CameraClearFlags.SolidColor;
                uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                uiCam.cullingMask = 1 << 5; // UI layer
                uiCam.targetTexture = rtUi;

                SetLayerRecursive(canvas.gameObject, 5);
                mainCam.cullingMask = ~(1 << 5);
                mainCam.targetTexture = rtWorld;
                mainCam.aspect = (float)CaptureWidth / CaptureHeight;

                var origRenderMode = canvas.renderMode;
                var origWorldCam = canvas.worldCamera;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = uiCam;
                canvas.planeDistance = 10f;

                void Capture(string fileName, bool renderWorld)
                {
                    // Force dynamic TMP SDF glyph atlas population for every active text node before GPU render
                    foreach (var tmp in canvas.GetComponentsInChildren<TMP_Text>(false))
                        tmp.ForceMeshUpdate(true, true);
                    Canvas.ForceUpdateCanvases();
                    foreach (var rtComp in canvas.GetComponentsInChildren<RectTransform>(false))
                        LayoutRebuilder.ForceRebuildLayoutImmediate(rtComp);
                    Canvas.ForceUpdateCanvases();

                    uiCam.backgroundColor = renderWorld ? new Color(0f, 0f, 0f, 0f) : new Color(0.08f, 0.14f, 0.12f, 1f);
                    uiCam.Render();
                    RenderTexture.active = rtUi;
                    texUi.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                    texUi.Apply(false, false);

                    string path = Path.Combine(outDir, fileName);
                    string relShot = "art/commercial-1to1/unity-captures/" + fileName;
                    if (!renderWorld)
                    {
                        File.WriteAllBytes(path, texUi.EncodeToPNG());
                        shots.Add(relShot);
                        return;
                    }

                    // Warmup pass binds SpriteAtlasV2 textures cleanly in batchmode before final GPU capture
                    mainCam.Render();
                    mainCam.Render();
                    RenderTexture.active = rtWorld;
                    texWorld.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                    texWorld.Apply(false, false);

                    var wp = texWorld.GetPixels32();
                    var up = texUi.GetPixels32();
                    var op = new Color32[wp.Length];
                    for (int i = 0; i < wp.Length; i++)
                    {
                        byte ua = up[i].a;
                        if (ua == 0)
                        {
                            op[i] = new Color32(wp[i].r, wp[i].g, wp[i].b, 255);
                        }
                        else if (ua == 255)
                        {
                            op[i] = up[i];
                        }
                        else
                        {
                            int inv = 255 - ua;
                            op[i] = new Color32(
                                (byte)((up[i].r * ua + wp[i].r * inv) / 255),
                                (byte)((up[i].g * ua + wp[i].g * inv) / 255),
                                (byte)((up[i].b * ua + wp[i].b * inv) / 255),
                                255);
                        }
                    }
                    texOut.SetPixels32(op);
                    texOut.Apply(false, false);
                    File.WriteAllBytes(path, texOut.EncodeToPNG());
                    shots.Add(relShot);
                }

                // 1) Lobby 1920x1080
                app.lobbyPanel.SetActive(true);
                app.battleHudPanel.SetActive(false);
                app.settlementPanel.SetActive(false);
                if (app.featureModalPanel != null) app.featureModalPanel.SetActive(false);
                if (app.redlineBannerText != null)
                    app.redlineBannerText.text = "不肝·不氪·不像上班·随时玩 ｜ 零数值外观直购 ｜ 通行证永不过期";
                app.ShowLobbyHint();
                Capture("01_lobby_1920x1080.png", renderWorld: false);
                if (app.statusText == null || app.statusText.isTextOverflowing ||
                    app.statusText.preferredWidth > app.statusText.rectTransform.rect.width)
                    throw new InvalidOperationException("Lobby hint exceeds its approved status slot.");
                checks.Add("PASS: runtime lobby hint fits status slot");
                checks.Add("PASS: 01_lobby_1920x1080.png");

                // 2) Live Battle Arena + 1:1 Battle HUD 1920x1080
                app.lobbyPanel.SetActive(false);
                app.battleHudPanel.SetActive(true);
                app.settlementPanel.SetActive(false);
                if (app.featureModalPanel != null) app.featureModalPanel.SetActive(false);
                if (app.calloutBanner != null) app.calloutBanner.SetActive(true);
                if (app.calloutText != null) app.calloutText.text = "道友喊话 · 欢迎来到灵葫演武场";
                if (app.battleHudText != null)
                    app.battleHudText.text = "经典竞技 · 剩余 176.5s · 角色 4 · 泡泡 3 · 波次 1";

                if (app.arenaView != null)
                {
                    app.arenaView.Initialize(app.artRegistry, mainCam);
                    var sampleSnap = BuildShowcaseBattleSnapshot();
                    app.arenaView.RenderSnapshot(sampleSnap);
                }
                Capture("02_battle_arena_hud_1920x1080.png", renderWorld: true);
                checks.Add("PASS: 02_battle_arena_hud_1920x1080.png");

                // 3) Settlement Modal 1672x941 (scale=1.000) over live battle + 0.85 dim backdrop
                app.settlementPanel.SetActive(true);
                if (app.settlementText != null)
                    app.settlementText.text = "大获全胜！奖励已记入永不过期游历通行证";
                if (app.settlementCrestImage != null)
                    app.settlementCrestImage.sprite = app.artRegistry.GetSprite("ui/spring-festival-v2/results/victory.png");
                Capture("03_settlement_modal_1920x1080.png", renderWorld: true);
                checks.Add("PASS: 03_settlement_modal_1920x1080.png");

                // 4) Feature Modal 1680x944 (scale=1.000) over Lobby + 0.85 dim backdrop
                app.lobbyPanel.SetActive(true);
                app.battleHudPanel.SetActive(false);
                app.settlementPanel.SetActive(false);
                app.ShowBubbleOffer(false, null);
                Capture("04_feature_modal_1920x1080.png", renderWorld: false);
                checks.Add("PASS: 04_feature_modal_1920x1080.png");
                app.CloseFeatureModal();

                // Reuse the approved feature modal. Verify dynamic city copy, action states and cleanup.
                void CheckCity(CityPhase phase, string shot, string confirm, string cancel)
                {
                    app.PreviewCityDialog(phase);
                    Capture(shot, renderWorld: false);
                    if (!app.featureModalPanel.activeInHierarchy ||
                        app.btnFeatureModalConfirm.interactable != (phase != CityPhase.Downloading) ||
                        app.btnFeatureModalConfirm.GetComponentInChildren<TMP_Text>().text != confirm ||
                        app.btnFeatureModalCancel.GetComponentInChildren<TMP_Text>().text != cancel)
                        throw new InvalidOperationException("City modal action mismatch: " + phase);
                    foreach (var text in app.featureModalPanel.GetComponentsInChildren<TMP_Text>())
                    {
                        text.ForceMeshUpdate();
                        if (text.isTextOverflowing || text.preferredHeight > text.rectTransform.rect.height + 1f ||
                            (text.textWrappingMode == TextWrappingModes.NoWrap && text.preferredWidth > text.rectTransform.rect.width + 1f))
                            throw new InvalidOperationException($"City text overflow: {phase} {text.name}");
                    }
                    app.CloseFeatureModal();
                    if (app.featureModalPanel.activeSelf || !app.btnFeatureModalConfirm.interactable ||
                        app.btnFeatureModalCancel.GetComponentInChildren<TMP_Text>(true).text != "返回大厅")
                        throw new InvalidOperationException("City modal state leaked");
                    checks.Add("PASS: city labels fit and controls reset " + phase);
                }
                CheckCity(CityPhase.Consent, "05_city_consent_1920x1080.png", "立即下载并进入", "暂不进入");
                CheckCity(CityPhase.Downloading, "06_city_connecting_1920x1080.png", "准备中", "取消下载");
                CheckCity(CityPhase.Failed, "07_city_retry_1920x1080.png", "重新下载", "暂不进入");

                // Restore canvas mode cleanly without saving temp camera changes
                canvas.renderMode = origRenderMode;
                canvas.worldCamera = origWorldCam;
                mainCam.targetTexture = null;

                report.ok = true;
                report.screenshots = shots.ToArray();
                report.checks = checks.ToArray();
            }
            catch (Exception ex)
            {
                report.ok = false;
                report.error = ex.ToString();
                report.screenshots = shots.ToArray();
                report.checks = checks.ToArray();
                Debug.LogError("[LinghuFidelityCapture] FAILED: " + ex);
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (uiCamGo != null) UnityEngine.Object.DestroyImmediate(uiCamGo);
                if (rtWorld != null) { rtWorld.Release(); UnityEngine.Object.DestroyImmediate(rtWorld); }
                if (rtUi != null) { rtUi.Release(); UnityEngine.Object.DestroyImmediate(rtUi); }
                if (texWorld != null) UnityEngine.Object.DestroyImmediate(texWorld);
                if (texUi != null) UnityEngine.Object.DestroyImmediate(texUi);
                if (texOut != null) UnityEngine.Object.DestroyImmediate(texOut);
            }

            string repPath = Path.Combine(outDir, "fidelity_capture_report.json");
            File.WriteAllText(repPath, JsonUtility.ToJson(report, true) + "\n");
            Debug.Log("[LinghuFidelityCapture] " + JsonUtility.ToJson(report, true));
            if (!report.ok && Application.isBatchMode)
                EditorApplication.Exit(1);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private static BattleSnapshotDto BuildShowcaseBattleSnapshot()
        {
            var crates = new List<BattleCrateDto>();
            int[,] crateCoords =
            {
                {3,1},{5,1},{9,1},{11,1},{4,3},{10,3},{3,5},{11,5},{5,7},{9,7},{4,9},{10,9},{3,11},{5,11},{9,11},{11,11},
                {7,3},{7,9},{1,5},{13,7}
            };
            for (int i = 0; i < crateCoords.GetLength(0); i++)
                crates.Add(new BattleCrateDto { grid_x = crateCoords[i, 0], grid_y = crateCoords[i, 1] });

            return new BattleSnapshotDto
            {
                type = "snapshot",
                tick = 70,
                room_id = "lh_fidelity_showcase",
                mode = "classic_pvp",
                affix = "chain_fire",
                phase = "running",
                remaining_sec = 176.5f,
                wave = 1,
                players = new[]
                {
                    new BattlePlayerDto { user_id = "p1", hero_id = "guan_yu", facing = "S", state = "alive", x = 1.5f, y = 1.5f, speed = 4.2f, bubble_skin_id = "1189" },
                    new BattlePlayerDto { user_id = "p2", hero_id = "lin_chong", facing = "W", state = "alive", x = 13.5f, y = 1.5f, speed = 4.2f, bubble_skin_id = "1445", is_bot = true },
                    new BattlePlayerDto { user_id = "p3", hero_id = "sun_wukong", facing = "E", state = "alive", x = 1.5f, y = 11.5f, speed = 4.2f, bubble_skin_id = "1189", is_bot = true },
                    new BattlePlayerDto { user_id = "p4", hero_id = "zhao_yun", facing = "N", state = "alive", x = 13.5f, y = 11.5f, speed = 4.2f, bubble_skin_id = "1445", is_bot = true }
                },
                crates = crates.ToArray(),
                bubbles = new[]
                {
                    new BattleBubbleDto { id = 1, grid_x = 3, grid_y = 2, x = 3.5f, y = 2.5f, skin_id = "1189" },
                    new BattleBubbleDto { id = 2, grid_x = 7, grid_y = 6, x = 7.5f, y = 6.5f, skin_id = "1445" },
                    new BattleBubbleDto { id = 3, grid_x = 11, grid_y = 10, x = 11.5f, y = 10.5f, skin_id = "1189" }
                },
                flames = new[]
                {
                    new BattleFlameDto { grid_x = 6, grid_y = 6 },
                    new BattleFlameDto { grid_x = 8, grid_y = 6 }
                },
                pickups = new[]
                {
                    new BattlePickupDto { grid_x = 5, grid_y = 5, kind = "capacity" },
                    new BattlePickupDto { grid_x = 9, grid_y = 5, kind = "power" },
                    new BattlePickupDto { grid_x = 7, grid_y = 8, kind = "speed" }
                }
            };
        }
    }
}
#endif
