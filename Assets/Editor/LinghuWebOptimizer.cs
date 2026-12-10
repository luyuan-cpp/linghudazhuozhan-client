using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Linghu.Editor
{
    /// <summary>
    /// Applies recommended WebGL/MiniGame release PlayerSettings via Unity Editor API
    /// (aligned with optimize-web skill and deploy/nginx-wss-cdn.conf Brotli/Wasm rules).
    /// </summary>
    public static class LinghuWebOptimizer
    {
        [MenuItem("灵葫大作战/3. 应用 WebGL 小游戏发布优化设置")]
        public static void ApplyWebReleaseSettingsMenu()
        {
            ApplyWebReleaseSettings(out string summary);
            Debug.Log("[LinghuWebOptimizer]\n" + summary);
        }

        public static bool ApplyWebReleaseSettings(out string summary)
        {
            var target = NamedBuildTarget.WebGL;
            PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
            // Medium stripping + Assets/link.xml preserves JsonUtility DTOs & WebSocket types without bloat.
            PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Medium);
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.stripUnusedMeshComponents = true;

            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = false;
            // Client network code uses try/catch around JSON parsing & WebSocket lifecycle.
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;

            string codeOptLabel = ApplyOptionalWebCodeOptimization();
            AssetDatabase.SaveAssets();

            bool ok = PlayerSettings.stripEngineCode
                && PlayerSettings.WebGL.compressionFormat == WebGLCompressionFormat.Brotli
                && !PlayerSettings.WebGL.decompressionFallback
                && PlayerSettings.WebGL.initialMemorySize >= 64
                && PlayerSettings.GetManagedStrippingLevel(target) == ManagedStrippingLevel.Medium
                && PlayerSettings.GetIl2CppCodeGeneration(target) == Il2CppCodeGeneration.OptimizeSize;

            summary =
                $"  il2cppCodeGeneration = {PlayerSettings.GetIl2CppCodeGeneration(target)}\n" +
                $"  managedStrippingLevel = {PlayerSettings.GetManagedStrippingLevel(target)}\n" +
                $"  stripEngineCode = {PlayerSettings.stripEngineCode}\n" +
                $"  stripUnusedMeshComponents = {PlayerSettings.stripUnusedMeshComponents}\n" +
                $"  compressionFormat = {PlayerSettings.WebGL.compressionFormat}\n" +
                $"  decompressionFallback = {PlayerSettings.WebGL.decompressionFallback}\n" +
                $"  exceptionSupport = {PlayerSettings.WebGL.exceptionSupport}\n" +
                $"  debugSymbolMode = {PlayerSettings.WebGL.debugSymbolMode}\n" +
                $"  dataCaching = {PlayerSettings.WebGL.dataCaching}\n" +
                $"  initialMemorySize = {PlayerSettings.WebGL.initialMemorySize} MB\n" +
                $"  memoryGrowthMode = {PlayerSettings.WebGL.memoryGrowthMode}\n" +
                $"  codeOptimization = {codeOptLabel}";
            return ok;
        }

        // Reflection avoids compile failure on machines without the WebGL Build Support module installed.
        private static string ApplyOptionalWebCodeOptimization()
        {
            try
            {
                Type ubsType = Type.GetType("UnityEditor.WebGL.UserBuildSettings, UnityEditor.WebGL.Extensions");
                Type enumType = Type.GetType("UnityEditor.WebGL.WasmCodeOptimization, UnityEditor.WebGL.Extensions");
                if (ubsType == null || enumType == null) return "(WebGL module not installed)";
                PropertyInfo prop = ubsType.GetProperty("codeOptimization", BindingFlags.Public | BindingFlags.Static);
                if (prop == null) return "(property unavailable)";
                object val = Enum.Parse(enumType, "DiskSizeLTO");
                prop.SetValue(null, val);
                return prop.GetValue(null)?.ToString() ?? "DiskSizeLTO";
            }
            catch (Exception ex)
            {
                return $"(skipped: {ex.Message})";
            }
        }
    }
}
