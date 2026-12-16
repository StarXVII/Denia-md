using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DeniaMd.EditorTools
{
    /// <summary>
    /// 三端构建入口。命令行示例：
    ///   Unity.exe -batchmode -quit -projectPath &lt;path&gt;
    ///     -executeMethod DeniaMd.EditorTools.BuildScript.BuildWindows
    /// </summary>
    public static class BuildScript
    {
        private const string ProductName = "Denia-md";
        private const string AppIconPath = "Assets/_Project/Resources/AppIcon.png";

        private static string[] EnabledScenes =>
            EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Build/Windows", ProductName + ".exe");

        public static void BuildMacOS() => Build(BuildTarget.StandaloneOSX, "Build/macOS", ProductName + ".app");

        public static void BuildLinux() => Build(BuildTarget.StandaloneLinux64, "Build/Linux", ProductName);

        public static void BuildAndroid() => Build(BuildTarget.Android, "Build/Android", ProductName + ".apk");

        private static void Build(BuildTarget target, string outputDir, string executableName)
        {
            var scenes = EnabledScenes;
            if (scenes.Length == 0)
            {
                Debug.LogError("[Build] Build Settings 中没有启用的场景");
                EditorApplication.Exit(1);
                return;
            }

            ApplyAppIcon(target);

            Directory.CreateDirectory(outputDir);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(outputDir, executableName),
                target = target,
                options = BuildOptions.None,
            };

            Debug.Log($"[Build] 开始构建 {target}，场景: {string.Join(", ", scenes)}");
            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;

            foreach (var step in report.steps)
            foreach (var message in step.messages)
                if (message.type == LogType.Error)
                    Debug.LogError("[Build] " + message.content);

            Debug.Log($"[Build] {target} 结果={summary.result} " +
                      $"大小={summary.totalSize / 1024f / 1024f:F1}MB " +
                      $"耗时={summary.totalTime}");

            EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static void ApplyAppIcon(BuildTarget target)
        {
            var group = target == BuildTarget.Android
                ? BuildTargetGroup.Android
                : target == BuildTarget.StandaloneWindows64
                  || target == BuildTarget.StandaloneLinux64
                  || target == BuildTarget.StandaloneOSX
                    ? BuildTargetGroup.Standalone
                    : BuildTargetGroup.Unknown;

            if (group == BuildTargetGroup.Unknown) return;

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
            if (icon == null)
            {
                Debug.LogWarning("[Build] 找不到应用图标 " + AppIconPath);
                return;
            }

            // Unity 要求图标数组长度与平台图标槽位数一致，否则静默忽略
            var sizes = PlayerSettings.GetIconSizesForTargetGroup(group, IconKind.Application);
            var icons = new Texture2D[sizes.Length];
            for (var i = 0; i < icons.Length; i++)
                icons[i] = icon;

            PlayerSettings.SetIconsForTargetGroup(group, icons, IconKind.Application);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Build] 应用图标已设置 {icon.width}x{icon.height}，槽位 {icons.Length}（{group}）");
        }
    }
}
