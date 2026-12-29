using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Linghu.UI
{
    public enum LinghuUiTextRole
    {
        BodyInk,
        ButtonInk,
        PrimaryCreamRed,
        PrimaryCreamJade,
        PrimaryCreamGold,
        BannerCreamJade,
        StatusInk,
        TitleCreamJade
    }

    /// <summary>
    /// Unified commercial CJK typography helper (Xuanming Standard V2 R4 + QdaoUguiTheme WenKai SDF calibration):
    /// renders ALL UI text via TextMeshProUGUI + LXGWWenKaiLite-Medium SDF (zero legacy UnityEngine.UI.Text, zero .font= overrides).
    /// </summary>
    public static class LinghuUiTypography
    {
        public const string PrimarySdfResourcePath = "Fonts/LXGWWenKaiLite SDF";
        public const string PrimaryFontResourcePath = "Fonts/LXGWWenKaiLite-Medium";

        public static readonly Color InkDark = new Color32(34, 24, 15, 255);
        public static readonly Color InkStatus = new Color32(30, 40, 28, 255);
        public static readonly Color CreamGold = new Color32(254, 250, 225, 255);

        private static TMP_FontAsset _cachedSdf;
        private static Material _matBase;
        private static readonly Dictionary<LinghuUiTextRole, Material> _roleMaterials = new Dictionary<LinghuUiTextRole, Material>();

        public static TMP_FontAsset ResolvePrimarySdf()
        {
            if (HasValidAtlas(_cachedSdf)) return _cachedSdf;

            var loaded = Resources.Load<TMP_FontAsset>(PrimarySdfResourcePath);
            if (HasValidAtlas(loaded))
            {
                _cachedSdf = loaded;
                ProtectAtlas(_cachedSdf);
                return _cachedSdf;
            }

            var source = Resources.Load<Font>(PrimaryFontResourcePath);
            if (source == null)
            {
                Debug.LogError($"[LinghuUiTypography] Missing font resource: Resources/{PrimaryFontResourcePath}.ttf");
                return null;
            }

            _cachedSdf = TMP_FontAsset.CreateFontAsset(
                source, 60, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            _cachedSdf.name = "LXGWWenKaiLite SDF (Runtime)";
            _cachedSdf.isMultiAtlasTexturesEnabled = true;
            _cachedSdf.hideFlags = HideFlags.DontSave;
            if (_cachedSdf.material != null) _cachedSdf.material.hideFlags = HideFlags.DontSave;
            ProtectAtlas(_cachedSdf);
            return _cachedSdf;
        }

        public static string RoleMaterialName(LinghuUiTextRole role) => "LinghuWenKai_" + role;

        public static void ConfigureRoleMaterial(Material mat, LinghuUiTextRole role)
        {
            if (mat == null) return;
            // Exact Xuanming QdaoUguiTheme isWenKai SDF calibration for authentic brush weight & zero dark-halo muddiness
            switch (role)
            {
                case LinghuUiTextRole.BodyInk:
                case LinghuUiTextRole.StatusInk:
                    mat.DisableKeyword("UNDERLAY_ON");
                    mat.SetFloat("_FaceDilate", 0.03f);
                    mat.SetFloat("_OutlineSoftness", 0.015f);
                    break;
                case LinghuUiTextRole.ButtonInk:
                    mat.DisableKeyword("UNDERLAY_ON");
                    mat.SetFloat("_FaceDilate", 0.055f);
                    mat.SetFloat("_OutlineSoftness", 0.015f);
                    break;
                case LinghuUiTextRole.PrimaryCreamJade:
                case LinghuUiTextRole.BannerCreamJade:
                    mat.SetFloat("_FaceDilate", 0.06f);
                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor("_UnderlayColor", new Color(0.01f, 0.09f, 0.045f, 0.84f));
                    mat.SetFloat("_UnderlayOffsetX", 0f);
                    mat.SetFloat("_UnderlayOffsetY", -0.34f);
                    mat.SetFloat("_UnderlayDilate", 0.06f);
                    mat.SetFloat("_UnderlaySoftness", 0.18f);
                    break;
                case LinghuUiTextRole.PrimaryCreamRed:
                    mat.SetFloat("_FaceDilate", 0.065f);
                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor("_UnderlayColor", new Color(0.28f, 0.05f, 0.02f, 0.86f));
                    mat.SetFloat("_UnderlayOffsetX", 0f);
                    mat.SetFloat("_UnderlayOffsetY", -0.34f);
                    mat.SetFloat("_UnderlayDilate", 0.06f);
                    mat.SetFloat("_UnderlaySoftness", 0.18f);
                    break;
                case LinghuUiTextRole.PrimaryCreamGold:
                    mat.SetFloat("_FaceDilate", 0.06f);
                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor("_UnderlayColor", new Color(0.26f, 0.13f, 0.02f, 0.85f));
                    mat.SetFloat("_UnderlayOffsetX", 0f);
                    mat.SetFloat("_UnderlayOffsetY", -0.34f);
                    mat.SetFloat("_UnderlayDilate", 0.06f);
                    mat.SetFloat("_UnderlaySoftness", 0.18f);
                    break;
                case LinghuUiTextRole.TitleCreamJade:
                    mat.SetFloat("_FaceDilate", 0.085f);
                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor("_UnderlayColor", new Color(0.01f, 0.08f, 0.04f, 0.86f));
                    mat.SetFloat("_UnderlayOffsetX", 0f);
                    mat.SetFloat("_UnderlayOffsetY", -0.40f);
                    mat.SetFloat("_UnderlayDilate", 0.08f);
                    mat.SetFloat("_UnderlaySoftness", 0.20f);
                    break;
            }
        }

        public static bool IsPrimaryWenKaiSdf(TMP_FontAsset font)
        {
            return font != null && font.name.IndexOf("LXGWWenKai", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static void Apply(
            TMP_Text txt,
            LinghuUiTextRole role,
            float fontSize,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center,
            bool enableWrapping = false)
        {
            if (txt == null) return;
            var sdf = ResolvePrimarySdf();
            if (sdf != null) txt.font = sdf;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyles.Normal;
            txt.fontWeight = FontWeight.Regular;
            txt.alignment = alignment;
            txt.textWrappingMode = enableWrapping ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            txt.overflowMode = enableWrapping ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
            txt.richText = false;

            switch (role)
            {
                case LinghuUiTextRole.BodyInk:
                case LinghuUiTextRole.ButtonInk:
                    txt.color = InkDark;
                    break;
                case LinghuUiTextRole.StatusInk:
                    txt.color = InkStatus;
                    break;
                default:
                    txt.color = CreamGold;
                    break;
            }

            var mat = ResolveRoleMaterial(sdf, role);
            if (mat != null) txt.fontSharedMaterial = mat;
        }

        private static Material ResolveRoleMaterial(TMP_FontAsset font, LinghuUiTextRole role)
        {
            if (font == null || font.material == null) return null;
            if (!ReferenceEquals(_matBase, font.material))
            {
                ClearCachedMaterials();
                _matBase = font.material;
                // Prefer persistent sub-asset materials bundled inside LXGWWenKaiLite SDF.asset so scenes serialize cleanly
                var persisted = Resources.LoadAll<Material>(PrimarySdfResourcePath);
                if (persisted != null)
                {
                    foreach (LinghuUiTextRole r in System.Enum.GetValues(typeof(LinghuUiTextRole)))
                    {
                        string expectedName = RoleMaterialName(r);
                        for (int i = 0; i < persisted.Length; i++)
                        {
                            if (persisted[i] != null && persisted[i].name == expectedName)
                            {
                                _roleMaterials[r] = persisted[i];
                                break;
                            }
                        }
                    }
                }
            }
            if (_roleMaterials.TryGetValue(role, out var existing) && existing != null)
                return existing;

            var mat = new Material(_matBase) { name = RoleMaterialName(role), hideFlags = HideFlags.DontSave };
            ConfigureRoleMaterial(mat, role);
            _roleMaterials[role] = mat;
            return mat;
        }

        private static bool HasValidAtlas(TMP_FontAsset font)
        {
            if (font == null || font.atlasTexture == null) return false;
            var list = font.atlasTextures;
            if (list == null || list.Length == 0) return false;
            for (int i = 0; i < list.Length; i++)
                if (list[i] == null) return false;
            return true;
        }

        private static void ProtectAtlas(TMP_FontAsset font)
        {
            if (font == null) return;
            if (font.atlasTexture != null) font.atlasTexture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        }

        private static void ClearCachedMaterials()
        {
            foreach (var kv in _roleMaterials)
            {
                if (kv.Value == null) continue;
                if ((kv.Value.hideFlags & HideFlags.DontSave) == 0) continue; // Never destroy persistent sub-asset materials
                if (Application.isPlaying) Object.Destroy(kv.Value);
                else Object.DestroyImmediate(kv.Value);
            }
            _roleMaterials.Clear();
        }
    }
}
