using UnityEditor;
using UnityEngine;

namespace DeniaMd.EditorTools
{
    /// <summary>
    /// 把 WebP 解码用的原生动态库（<c>libwebp-7.dll</c> + 它的依赖 <c>libsharpyuv-0.dll</c>）
    /// 配置成 Unity 原生插件，确保打包 Windows 时会被拷到 exe 旁边。
    /// 命令行：<c>Unity.exe -batchmode -quit -projectPath . -executeMethod DeniaMd.EditorTools.WebPPluginSetup.Configure</c>
    /// </summary>
    public static class WebPPluginSetup
    {
        private static readonly string[] WindowsX64Dlls =
        {
            "Assets/Plugins/x86_64/libwebp-7.dll",
            "Assets/Plugins/x86_64/libsharpyuv-0.dll",
        };

        public static void Configure()
        {
            foreach (var path in WindowsX64Dlls)
            {
                // 先让它按「原生插件」重导入一次（新拷进来的 dll 初次可能被当成 DefaultAsset）
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                var importer = AssetImporter.GetAtPath(path) as PluginImporter;
                if (importer == null)
                {
                    Debug.LogError($"[WebPPluginSetup] {path} 不是 PluginImporter（当前 {AssetImporter.GetAtPath(path)?.GetType().Name}）");
                    continue;
                }

                importer.SetCompatibleWithAnyPlatform(false);
                importer.SetCompatibleWithEditor(false);
                importer.SetCompatibleWithEditor(true);
                importer.SetEditorData("CPU", "x86_64");
                importer.SetCompatibleWithPlatform(BuildTarget.StandaloneLinux64, false);
                importer.SetCompatibleWithPlatform(BuildTarget.StandaloneOSX, false);
                importer.SetCompatibleWithPlatform(BuildTarget.StandaloneWindows64, true);
                importer.SetPlatformData(BuildTarget.StandaloneWindows64, "CPU", "x86_64");
                importer.SaveAndReimport();

                Debug.Log($"[WebPPluginSetup] 已配置原生插件 {path}");
            }

            AssetDatabase.SaveAssets();
        }
    }
}
