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

        private static string[] EnabledScenes =>
            EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Build/Windows", ProductName + ".exe");

        public static void BuildMacOS() => Build(BuildTarget.StandaloneOSX, "Build/macOS", ProductName + ".app");

        public static void BuildLinux() => Build(BuildTarget.StandaloneLinux64, "Build/Linux", ProductName);

        private static void Build(BuildTarget target, string outputDir, string executableName)
        {
            var scenes = EnabledScenes;
            if (scenes.Length == 0)
            {
                Debug.LogError("[Build] Build Settings 中没有启用的场景");
                EditorApplication.Exit(1);
                return;
            }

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
    }
}
