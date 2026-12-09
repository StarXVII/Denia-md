using System;
using System.IO;
using DeniaMd.Core;
using DeniaMd.Theme;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Shell
{
    /// <summary>
    /// 运行期入口。场景里只放一个挂了 <see cref="UIDocument"/> 的空物体，
    /// 界面全部由代码构建——这样不用维护 .unity 场景的序列化引用，
    /// 也就避免了「场景里的 GUID 被谁改坏了」这类问题。
    /// </summary>
    public static class ShellBootstrap
    {
        private const string SampleRelativePath = "samples/welcome.md";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            try
            {
                var document = UnityEngine.Object.FindFirstObjectByType<UIDocument>();
                if (document == null)
                {
                    SecureLog.Error("[Shell] 场景里找不到 UIDocument，无法构建界面");
                    return;
                }

                var root = document.rootVisualElement;
                if (root == null)
                {
                    SecureLog.Error("[Shell] UIDocument 的 rootVisualElement 为空");
                    return;
                }

                root.Clear();

                var theme = new ThemeService();
                theme.Apply(ResolveStartupSkin());

                SkinLoader.EnsureUserCopyOfDefault();

                var shell = new AppShell(root, theme);
                shell.Build();

                var path = ResolveStartupDocument();
                if (!string.IsNullOrEmpty(path)) shell.OpenDocument(path);

                ApplyStartupMode(shell);
                ApplyStartupScroll(shell);
                ApplyStartupZoom(shell);
                ApplyStartupMenu(shell);
                DumpSearchTree(root);
                HandleScreenshotArgument(root);
                HandleDumpArgument(root);

                SecureLog.Info($"[Shell] 界面就绪，皮肤={theme.Tokens.Meta?.name}");
            }
            catch (Exception e)
            {
                SecureLog.Error("[Shell] 启动失败", e);
            }
        }

        /// <summary>
        /// 调试用：<c>-denia-dump</c> 打印文档树前若干元素的实际布局数值。
        /// 排查「间距不对但看不出原因」这类问题时的唯一可靠手段。
        /// </summary>
        private static void HandleDumpArgument(VisualElement root)
        {
            var enabled = false;
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                    if (string.Equals(a, "-denia-dump", StringComparison.OrdinalIgnoreCase)) enabled = true;
            }
            catch { return; }

            if (!enabled || root == null) return;

            root.schedule.Execute(() =>
            {
                var md = root.Q<VisualElement>(className: "mm-main") ?? root.Q<VisualElement>(className: "mm-md");
                if (md == null) { SecureLog.Info("[Dump] 找不到 mm-md"); return; }

                var count = 0;
                WalkDump(md, 0, ref count);
            }).ExecuteLater(1200);
        }

        private static void WalkDump(VisualElement e, int depth, ref int count)
        {
            if (count >= 40) return;
            count++;

            var cls = string.Join(".", e.GetClasses());
            var rs = e.resolvedStyle;
            var text = e is Label label ? " | " + Truncate(label.text) : string.Empty;

            SecureLog.Info($"[Dump] {new string(' ', depth * 2)}{e.GetType().Name}.{cls} " +
                           $"h={rs.height:F1} w={rs.width:F1} mt={rs.marginTop:F1} mb={rs.marginBottom:F1} " +
                           $"fs={rs.fontSize:F1}{text}");

            for (var i = 0; i < e.childCount; i++)
                WalkDump(e[i], depth + 1, ref count);
        }

        private static string Truncate(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= 30 ? s : s.Substring(0, 30) + "…";
        }

        /// <summary>
        /// 调试用：<c>-denia-shot &lt;绝对路径&gt;</c> 启动后自动截图并退出。
        /// 用于无人工介入的界面回归（CI 或本地验收）。
        /// </summary>
        private static void HandleScreenshotArgument(VisualElement root)
        {
            string path = null;
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (!string.Equals(args[i], "-denia-shot", StringComparison.OrdinalIgnoreCase)) continue;
                    path = args[i + 1];
                    break;
                }
            }
            catch
            {
                return;
            }

            if (string.IsNullOrEmpty(path) || root == null) return;

            root.schedule.Execute(() =>
            {
                ScreenCapture.CaptureScreenshot(path);
                SecureLog.Info("[Shell] 已截图: " + path);
            }).ExecuteLater(1800);

            root.schedule.Execute(Application.Quit).ExecuteLater(2800);
        }

        /// <summary>调试用：<c>-denia-scroll-to 0.8</c> 启动后把预览滚到指定比例。</summary>
        private static void ApplyStartupScroll(AppShell shell)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (!string.Equals(args[i], "-denia-scroll-to", StringComparison.OrdinalIgnoreCase)) continue;
                    if (float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var ratio))
                        shell.DebugScrollTo(ratio);
                    return;
                }
            }
            catch
            {
                // 参数异常忽略
            }
        }

        /// <summary>调试用：<c>-denia-dump-search</c> 打印搜索框的完整子树，排查残留描边。</summary>
        private static void DumpSearchTree(VisualElement root)
        {
            var on = false;
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                    if (string.Equals(a, "-denia-dump-search", StringComparison.OrdinalIgnoreCase)) on = true;
            }
            catch { return; }

            if (!on || root == null) return;

            root.schedule.Execute(() =>
            {
                var field = root.Q<TextField>(className: "mm-search__input");
                if (field == null) { SecureLog.Info("[Search] 没找到搜索框"); return; }

                // 从外到内：先打印祖先链，再打印整个搜索框子树
                VisualElement node = field;
                var chain = new System.Text.StringBuilder();
                while (node != null)
                {
                    chain.Insert(0, node.GetType().Name + "[" + string.Join(".", node.GetClasses()) + "] < ");
                    node = node.parent;
                }
                SecureLog.Info("[Search] 祖先链: " + chain);

                var outer = field.parent?.parent ?? field;
                Walk(outer, 0);
            }).ExecuteLater(1500);

            static void Walk(VisualElement e, int depth)
            {
                var rs = e.resolvedStyle;
                SecureLog.Info($"[Search] {new string(' ', depth * 2)}{e.GetType().Name} " +
                               $"cls={string.Join(".", e.GetClasses())} " +
                               $"bw=({rs.borderTopWidth:F0},{rs.borderRightWidth:F0},{rs.borderBottomWidth:F0},{rs.borderLeftWidth:F0}) " +
                               $"bg={(rs.backgroundColor.a > 0.01f ? rs.backgroundColor.ToString() : "-")} " +
                               $"img={(rs.backgroundImage.texture != null ? rs.backgroundImage.texture.name : "-")}");
                for (var i = 0; i < e.childCount; i++) Walk(e[i], depth + 1);
            }
        }

        /// <summary>调试用：<c>-denia-mode read|edit|split</c> 启动时直接进指定模式。</summary>
        private static void ApplyStartupMode(AppShell shell)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (!string.Equals(args[i], "-denia-mode", StringComparison.OrdinalIgnoreCase)) continue;

                    var mode = args[i + 1].ToLowerInvariant();
                    shell.SetMode(mode switch
                    {
                        "edit" => 1,
                        "split" => 2,
                        _ => 0,
                    });
                    return;
                }
            }
            catch
            {
                // 参数异常保持默认阅读模式
            }
        }

        /// <summary>调试用：<c>-denia-zoom &lt;0.5–3&gt;</c> 启动即设定预览缩放，供缩放回归截图。</summary>
        private static void ApplyStartupZoom(AppShell shell)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (!string.Equals(args[i], "-denia-zoom", StringComparison.OrdinalIgnoreCase)) continue;
                    if (float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var zoom))
                        shell.SetZoom(zoom);
                    return;
                }
            }
            catch
            {
                // 参数异常保持默认缩放
            }
        }

        /// <summary>调试用：<c>-denia-menu</c> 启动即展开文件菜单，供菜单回归截图。</summary>
        private static void ApplyStartupMenu(AppShell shell)
        {
            foreach (var a in Environment.GetCommandLineArgs())
            {
                if (!string.Equals(a, "-denia-menu", StringComparison.OrdinalIgnoreCase)) continue;
                shell.DebugOpenMenu();
                return;
            }
        }

        /// <summary>启动皮肤：<c>-denia-skin &lt;id&gt;</c> 优先，否则用默认皮肤。</summary>
        private static string ResolveStartupSkin()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length - 1; i++)
                    if (string.Equals(args[i], "-denia-skin", StringComparison.OrdinalIgnoreCase))
                        return args[i + 1];
            }
            catch
            {
                // 参数异常时退回默认皮肤
            }

            return SkinLoader.DefaultSkinId;
        }

        /// <summary>启动文档：命令行参数里的 .md 路径优先，否则打开内置示例。</summary>
        private static string ResolveStartupDocument()
        {
            try
            {
                foreach (var arg in Environment.GetCommandLineArgs())
                {
                    if (string.IsNullOrWhiteSpace(arg)) continue;
                    if (!arg.EndsWith(".md", StringComparison.OrdinalIgnoreCase) &&
                        !arg.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(arg)) return Path.GetFullPath(arg);
                }
            }
            catch
            {
                // 参数解析失败不影响启动
            }

            var sample = Path.Combine(Application.streamingAssetsPath, SampleRelativePath);
            return File.Exists(sample) ? sample : null;
        }
    }
}
