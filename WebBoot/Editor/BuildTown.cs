using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildTown
{
    // Run only on the isolated generated town project, never the main client.
    public static void Run()
    {
        if (!File.Exists(".linghu-town")) throw new InvalidOperationException("Not the town build project");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("LinghuTown", typeof(BootLoop));
        if (!EditorSceneManager.SaveScene(scene, "Assets/Town.unity")) throw new IOException("Scene save failed");
        var web = NamedBuildTarget.WebGL;
        PlayerSettings.productName = "LinghuDazhuozhan";
        PlayerSettings.companyName = "Linghu";
        PlayerSettings.SetIl2CppCodeGeneration(web, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetManagedStrippingLevel(web, ManagedStrippingLevel.High);
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.stripUnusedMeshComponents = true;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.initialMemorySize = 32;
        var settings = Type.GetType("UnityEditor.WebGL.UserBuildSettings, UnityEditor.WebGL.Extensions", true);
        var prop = settings.GetProperty("codeOptimization");
        prop.SetValue(null, Enum.Parse(prop.PropertyType, "DiskSizeLTO"));
        var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
        graphics.FindProperty("m_AlwaysIncludedShaders").arraySize = 0;
        graphics.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/Town.unity" }, locationPathName = "Town",
            target = BuildTarget.WebGL, options = BuildOptions.None
        });
        if (result.summary.result != BuildResult.Succeeded) throw new Exception("Town build failed");
        Debug.Log("TOWN_WASM_OK");
    }
}
