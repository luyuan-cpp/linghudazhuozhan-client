// [UNITY-SKILL:SPRITEATLAS]
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;

namespace Linghu.Editor
{
    /// <summary>
    /// Prebuild SpriteAtlas V2 generator enabling WebGL/Mobile batching for the 15x13 arena and Spring UI
    /// without rotating 9-slice UI panels or pulling non-Assets sprites.
    /// </summary>
    public sealed class LinghuSpriteAtlasPrebuildGenerator : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public const string ArenaAtlasPath = "Assets/Atlases/LinghuArena.spriteatlasv2";
        public const string UiAtlasPath = "Assets/Atlases/LinghuUI.spriteatlasv2";

        public void OnPreprocessBuild(BuildReport report)
        {
            EnsureProjectAtlases(out _, out _);
        }

        public static bool EnsureProjectAtlases(out bool packerEnabled, out int atlasCount)
        {
            // Enable SpriteAtlasV2 and read back from EditorSettings to confirm it is not Disabled.
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            AssetDatabase.SaveAssets();
            packerEnabled = EditorSettings.spritePackerMode == SpritePackerMode.SpriteAtlasV2;

            if (!AssetDatabase.IsValidFolder("Assets/Atlases"))
                AssetDatabase.CreateFolder("Assets", "Atlases");

            int built = 0;
            if (BuildAtlasFromFolders(
                new[]
                {
                    "Assets/Art/maps",
                    "Assets/Art/effects",
                    "Assets/Art/items",
                    "Assets/Art/characters",
                    "Assets/Art/creatures",
                    "Assets/Art/runtime",
                    "Assets/Art/native-final-d48dead2"
                },
                ArenaAtlasPath,
                tightPacking: true,
                allowRotation: false,
                alphaDilation: true,
                padding: 2))
            {
                built++;
            }

            if (BuildAtlasFromFolders(
                new[]
                {
                    "Assets/Art/ui/controls",
                    "Assets/Art/ui/touch-icons-20261113",
                    "Assets/Art/ui/results",
                    "Assets/Art/ui/spring-mode-badges-v1",
                    "Assets/Art/ui/spring-network-states-v1",
                    "Assets/Art/ui/spring-sound-toggle-v1",
                    "Assets/Art/ui/spring-player-readiness-v1"
                },
                UiAtlasPath,
                tightPacking: false,
                allowRotation: false,
                alphaDilation: false,
                padding: 2))
            {
                built++;
            }

            AssetDatabase.SaveAssets();
            atlasCount = built;
            return packerEnabled && built == 2;
        }

        public static bool IsRemoteCitySprite(string assetPath) =>
            assetPath.StartsWith("Assets/Art/maps/exploration/", System.StringComparison.OrdinalIgnoreCase) ||
            assetPath.StartsWith("Assets/Art/maps/desert/", System.StringComparison.OrdinalIgnoreCase) ||
            assetPath.StartsWith("Assets/Art/maps/pig/", System.StringComparison.OrdinalIgnoreCase);

        private static bool IsValidProjectSprite(string assetPath)
        {
            string norm = assetPath.Replace("\\", "/");
            return norm.StartsWith("Assets/Art/") && !norm.Contains("/Packages/") && !IsRemoteCitySprite(norm);
        }

        private static bool BuildAtlasFromFolders(
            string[] folders,
            string atlasPath,
            bool tightPacking,
            bool allowRotation,
            bool alphaDilation,
            int padding)
        {
            var existingFolders = folders.Where(AssetDatabase.IsValidFolder).ToArray();
            if (existingFolders.Length == 0) return false;

            string[] guids = AssetDatabase.FindAssets("t:Sprite", existingFolders);
            var spriteObjs = new List<Object>(guids.Length);
            // A sprite assigned to an excluded atlas can lose its texture in the player.
            // In the isolated WebGL project, build both atlases using only the local keys.
            var local = LinghuSplitWeb.Enabled ? new HashSet<string>(LinghuSplitWeb.ReadPlan().local) : null;
            foreach (string g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                if (!IsValidProjectSprite(path)) continue;
                if (local != null && !local.Contains(path.Substring("Assets/Art/".Length))) continue;
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp != null) spriteObjs.Add(sp);
            }
            if (spriteObjs.Count == 0) return false;

            var atlasAsset = new SpriteAtlasAsset();
            atlasAsset.Add(spriteObjs.ToArray());
            SpriteAtlasAsset.Save(atlasAsset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath);

            if (AssetImporter.GetAtPath(atlasPath) is SpriteAtlasImporter importer)
            {
                var texSettings = importer.textureSettings;
                texSettings.filterMode = FilterMode.Bilinear;
                texSettings.generateMipMaps = false;
                importer.textureSettings = texSettings;

                var packSettings = importer.packingSettings;
                packSettings.padding = padding;
                packSettings.enableTightPacking = tightPacking;
                packSettings.enableRotation = allowRotation;
                packSettings.enableAlphaDilation = alphaDilation;
                importer.packingSettings = packSettings;

                importer.includeInBuild = true;

                SetPlatform(importer, "Android", 2048, TextureImporterFormat.ASTC_6x6);
                SetPlatform(importer, "iPhone", 2048, TextureImporterFormat.ASTC_6x6);
                SetPlatform(importer, "WebGL", 2048, TextureImporterFormat.Automatic);

                importer.SaveAndReimport();
            }

            return File.Exists(atlasPath);
        }

        private static void SetPlatform(SpriteAtlasImporter importer, string platformName, int maxSize, TextureImporterFormat format)
        {
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = platformName,
                overridden = true,
                maxTextureSize = maxSize,
                format = format
            });
        }
    }
}
