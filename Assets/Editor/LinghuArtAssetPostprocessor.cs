using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Linghu.Editor
{
    /// <summary>
    /// Automatically imports Assets/Art PNGs as Sprites, applies exact 9-slice borders from
    /// Assets/Art/ui/controls/nine_slice_borders.json, and sets ASTC 6x6 mobile & WebGL compression.
    /// </summary>
    public sealed class LinghuArtAssetPostprocessor : AssetPostprocessor
    {
        private static Dictionary<string, Vector4> _borders;
        private static long _lastLoadTicks;

        public static Dictionary<string, Vector4> LoadNineSliceBorders()
        {
            string jsonPath = Path.Combine(Application.dataPath, "Art", "ui", "controls", "nine_slice_borders.json");
            if (!File.Exists(jsonPath)) return new Dictionary<string, Vector4>();
            long ticks = File.GetLastWriteTimeUtc(jsonPath).Ticks;
            if (_borders != null && ticks == _lastLoadTicks) return _borders;

            _borders = new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase);
            _lastLoadTicks = ticks;
            string text = File.ReadAllText(jsonPath);
            // Parse lightweight deterministic JSON entries: "<rel>": { ... "border": [l, b, r, t] }
            int idx = 0;
            while (true)
            {
                int borderPos = text.IndexOf("\"border\"", idx, StringComparison.Ordinal);
                if (borderPos < 0) break;
                int keyEnd = text.LastIndexOf("\":", borderPos, StringComparison.Ordinal);
                int keyStart = keyEnd > 0 ? text.LastIndexOf('"', keyEnd - 1) : -1;
                // Walk backwards past "height"/"width" to the enclosing asset path key containing ".png"
                int pngPos = text.LastIndexOf(".png\"", borderPos, StringComparison.OrdinalIgnoreCase);
                if (pngPos > 0)
                {
                    int pathStart = text.LastIndexOf('"', pngPos - 1);
                    if (pathStart >= 0)
                    {
                        string rel = text.Substring(pathStart + 1, pngPos - pathStart + 3).Replace("\\", "/");
                        int arrStart = text.IndexOf('[', borderPos);
                        int arrEnd = arrStart > 0 ? text.IndexOf(']', arrStart) : -1;
                        if (arrStart > 0 && arrEnd > arrStart)
                        {
                            string[] parts = text.Substring(arrStart + 1, arrEnd - arrStart - 1).Split(',');
                            if (parts.Length == 4 &&
                                float.TryParse(parts[0].Trim(), out float l) &&
                                float.TryParse(parts[1].Trim(), out float b) &&
                                float.TryParse(parts[2].Trim(), out float r) &&
                                float.TryParse(parts[3].Trim(), out float t))
                            {
                                _borders[rel] = new Vector4(l, b, r, t);
                            }
                        }
                    }
                }
                idx = borderPos + 8;
            }
            return _borders;
        }

        // A 941px-high native shell can sample across texel boundaries even
        // after aligning its geometry. Keep this standalone texture out of UI atlases.
        internal static bool RequiresPointSampling(string rel) =>
            rel.Equals("ui/commercial-1to1/settlement/shell_empty.png", StringComparison.OrdinalIgnoreCase);

        private void OnPreprocessTexture()
        {
            string norm = assetPath.Replace("\\", "/");
            if (!norm.StartsWith("Assets/Art/", StringComparison.OrdinalIgnoreCase)) return;

            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            string rel = norm.Substring("Assets/Art/".Length);
            ti.filterMode = RequiresPointSampling(rel) ? FilterMode.Point : FilterMode.Bilinear;
            bool isCommercial1to1 = rel.StartsWith("ui/commercial-1to1/", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("ui/spring-festival-v1/arena/", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("ui/spring-festival-v1/courtyard/", StringComparison.OrdinalIgnoreCase);

            var borders = LoadNineSliceBorders();
            if (borders.TryGetValue(rel, out Vector4 border))
            {
                ti.spriteBorder = border;
            }

            int maxSz = isCommercial1to1 ? 2048 : 1024;
            if (isCommercial1to1)
            {
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
            }

            // Mobile ASTC 6x6 compression (2048 for 1:1 commercial UI shells & master arenas)
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = maxSz;
            android.format = isCommercial1to1 ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);

            var ios = ti.GetPlatformTextureSettings("iPhone");
            ios.overridden = true;
            ios.maxTextureSize = maxSz;
            ios.format = isCommercial1to1 ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(ios);

            // WebGL / MiniGame memory cap (2048 for 1:1 commercial UI shells)
            var webgl = ti.GetPlatformTextureSettings("WebGL");
            webgl.overridden = true;
            webgl.maxTextureSize = maxSz;
            webgl.format = TextureImporterFormat.Automatic;
            ti.SetPlatformTextureSettings(webgl);
        }
    }
}
