using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Linghu.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Editor
{
    internal static class LinghuSplitWeb
    {
        internal static bool Enabled => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LH_WEB_FEATURES"));

        internal static WebPlan ReadPlan() =>
            JsonUtility.FromJson<WebPlan>(File.ReadAllText(Environment.GetEnvironmentVariable("LH_WEB_FEATURES")));

        internal static void Prepare(string path)
        {
            if (!Enabled || !File.Exists(Path.Combine(Application.dataPath, "../../.linghu-split")))
                throw new InvalidOperationException("Build WebGL with tools/build_client.ps1 in a disposable project");
            var plan = ReadPlan();
            var scene = EditorSceneManager.OpenScene(path);
            var app = UnityEngine.Object.FindFirstObjectByType<LinghuGameApp>();
            var registry = app.artRegistry;
            var local = new HashSet<string>(plan.local);
            if (local.Count != plan.local.Length || local.Any(key => registry.GetSprite(key) == null))
                throw new InvalidDataException("Invalid lobby sprite list");
            var deferred = new HashSet<string>();
            foreach (var feature in plan.features)
            {
                var pack = feature.package;
                if (pack.file_count != feature.keys.Length || pack.bytes <= 0 || pack.bytes > 8*1024*1024 ||
                    pack.url != pack.sha256 + "/" + pack.pack + ".zip")
                    throw new InvalidDataException("Invalid feature catalog");
                foreach (var key in feature.keys)
                    if (local.Contains(key) || !deferred.Add(key) || registry.GetSprite(key) == null)
                        throw new InvalidDataException("Missing or duplicate WebGL key " + key);
            }
            var bindings = new List<WebImageBinding>();
            foreach (var root in scene.GetRootGameObjects())
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                if (!image.sprite) continue;
                var source = AssetDatabase.GetAssetPath(image.sprite);
                if (!source.StartsWith("Assets/Art/", StringComparison.Ordinal)) continue;
                string key = source.Substring("Assets/Art/".Length);
                if (local.Contains(key)) continue;
                if (!deferred.Contains(key)) throw new InvalidDataException("Unclassified image " + key);
                bindings.Add(new WebImageBinding { image = image, key = key });
                image.sprite = null;
            }
            app.webFeatures = plan.features;
            app.webImages = bindings.ToArray();
            registry.sprites = registry.sprites.Where(e => local.Contains(e.key)).ToArray();
            EditorUtility.SetDirty(registry);
            EditorUtility.SetDirty(app);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("Web scene save failed");
            Debug.Log($"WEB_SPLIT local={registry.sprites.Length} remote={deferred.Count} images={bindings.Count}");
        }
    }
}
