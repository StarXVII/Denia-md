using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DeniaMd.Core;
using DeniaMd.Platform;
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
                // 单实例：第二个进程只负责把文件转交给已运行的那个，然后自己退出。
                // 带 -denia-* 调试参数时跳过，否则自动化截图会被运行中的实例抢走。
                if (!HasDebugArgument())
                {
                    // 转交文件放系统临时目录：两个进程一定能算出同一个位置。
                    // 不能用 Storage.CacheDir —— 它依赖存储初始化，而那个顺序不保证，
                    // 实测两个进程会算出不同目录，单实例就形同虚设。
                    var handoffDir = Path.Combine(Path.GetTempPath(), "DeniaMd");
                    if (!SingleInstance.TryAcquire(handoffDir))
                    {
                        var pending = ResolveStartupDocuments();
                        SingleInstance.ForwardToRunning(pending);
                        SecureLog.Info("[Single] 已有实例在运行，转交后退出");
                        Application.Quit();
                        return;
                    }
                }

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

                // 去掉系统标题栏（仅 Windows 播放器；编辑器与其它平台是空操作）。
                // 幂等，窗口句柄偶发拿不到时晚一点再补一次
                root.schedule.Execute(WindowControls.ApplyBorderless).ExecuteLater(60);
                root.schedule.Execute(WindowControls.ApplyBorderless).ExecuteLater(700);

                // 有未保存的草稿就直接顶上来，不再打开默认文档（否则会盖掉恢复的内容）
                // 启动顺序：命令行/文件关联指定的文档 > 上次会话 > 未保存草稿兜底 > 内置示例
                shell.EnableFileDrop();   // 拖拽入窗要等窗口样式改完再挂钩子

                var requested = ResolveCommandLineDocuments();
                if (requested.Count > 0)
                {
                    // 用户明确指定了文件（双击 .md），就别再摊开上次的一堆标签
                    foreach (var path in requested) shell.OpenDocument(path);
                }
                else
                {
                    // 「文件 → 启动时」在壳层里决定：空白 / 指定文件 / 上次文档（会话→草稿→示例）
                    shell.OpenFallbackDocument();
                }

                // 轮询其它进程转交过来的文件（双击 .md 时用）
                root.schedule.Execute(() => PollOpenRequests(shell)).Every(400);

                ApplyStartupMode(shell);
                ApplyStartupScroll(shell);
                ApplyStartupMyPanel(shell);
                ApplyStartupFind(shell);
                RunPickerSelfTest();
                RunRenderTwice(shell);
                RunCloseConfirm(shell);
                RunOpenSettings(shell);
                RunPaging(shell);
                RunToggleTask(shell);
                RunOpenZoom(shell);
                RunNameInput(shell);
                ApplyStartupZoom(shell);
                ApplyStartupMenu(shell);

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

        /// <summary>命令行里有没有 -denia-* 调试参数。</summary>
        private static bool HasDebugArgument()
        {
            foreach (var a in Environment.GetCommandLineArgs())
            {
                if (a != null && a.StartsWith("-denia-", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>取走转交过来的文件并逐个打开（已开着会切过去）。</summary>
        private static void PollOpenRequests(AppShell shell)
        {
            var paths = SingleInstance.TakeRequestedPaths();
            if (paths.Length == 0) return;

            SecureLog.Info($"[Single] 收到转交 {paths.Length} 个文件");
            foreach (var path in paths) shell.OpenDocument(path);
        }

        /// <summary>调试用：<c>-denia-settings</c> 直接打开设置面板。</summary>
        /// <summary>调试用：<c>-denia-zoom</c> 启动后直接把缩放唱片面板打开，供截图回归。</summary>
        private static void RunOpenZoom(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!a.StartsWith("-denia-zoom", StringComparison.OrdinalIgnoreCase)) continue;

                    var zoom = 0f;
                    var eq = a.IndexOf('=');
                    if (eq > 0) float.TryParse(a.Substring(eq + 1), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out zoom);

                    shell.DebugOpenZoom(zoom);
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        private static void RunOpenSettings(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!a.StartsWith("-denia-settings", StringComparison.OrdinalIgnoreCase)) continue;

                    // 支持 -denia-settings=3 指定页签
                    var tab = 0;
                    var eq = a.IndexOf('=');
                    if (eq > 0) int.TryParse(a.Substring(eq + 1), out tab);

                    shell.DebugOpenSettings(tab);
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-close-confirm</c> 制造未保存状态并触发关闭弹窗。</summary>
        private static void RunCloseConfirm(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!string.Equals(a, "-denia-close-confirm", StringComparison.OrdinalIgnoreCase)) continue;
                    shell.DebugCloseActiveTab();
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-render-twice</c> 连渲染两次，验证块缓存。</summary>
        private static void RunRenderTwice(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!string.Equals(a, "-denia-render-twice", StringComparison.OrdinalIgnoreCase)) continue;
                    shell.DebugRenderTwice();
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-picker-selftest</c> 只验 COM 绑定，不弹窗。</summary>
        private static void RunPickerSelfTest()
        {
            try
            {
                var on = false;
                foreach (var a in Environment.GetCommandLineArgs())
                    if (string.Equals(a, "-denia-picker-selftest", StringComparison.OrdinalIgnoreCase)) on = true;
                if (!on) return;

                if (FilePickerFactory.Current is WindowsFilePicker win) win.SelfTest();
                else SecureLog.Info("[Picker] 当前不是 Windows 实现，跳过自检");
            }
            catch
            {
                // 自检失败不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-find [词]</c> 启动即打开查找替换条。</summary>
        private static void ApplyStartupFind(AppShell shell)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length; i++)
                {
                    if (!string.Equals(args[i], "-denia-find", StringComparison.OrdinalIgnoreCase)) continue;

                    var query = i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "的";
                    shell.DebugOpenFind(query);
                    return;
                }
            }
            catch
            {
                // 参数异常忽略
            }
        }

        /// <summary>调试用：<c>-denia-input</c> 打开用户名输入框。</summary>
        private static void RunNameInput(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!string.Equals(a, "-denia-input", StringComparison.OrdinalIgnoreCase)) continue;
                    shell.DebugOpenNameInput();
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-toggle-task=N</c> 点击第 N 个任务复选框。</summary>
        private static void RunToggleTask(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!a.StartsWith("-denia-toggle-task", StringComparison.OrdinalIgnoreCase)) continue;
                    var index = 0;
                    var eq = a.IndexOf('=');
                    if (eq > 0) int.TryParse(a.Substring(eq + 1), out index);
                    shell.DebugToggleTask(index);
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-paging [页号]</c> 切到整页翻页并跳到指定页。</summary>
        private static void RunPaging(AppShell shell)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length; i++)
                {
                    if (!args[i].StartsWith("-denia-paging", StringComparison.OrdinalIgnoreCase)) continue;
                    var page = 0;
                    var eq = args[i].IndexOf('=');
                    if (eq > 0) int.TryParse(args[i].Substring(eq + 1), out page);
                    else if (i + 1 < args.Length) int.TryParse(args[i + 1], out page);
                    shell.DebugPaging(page);
                    return;
                }
            }
            catch
            {
                // 调试参数异常不影响启动
            }
        }

        /// <summary>调试用：<c>-denia-my-panel</c> 启动即展开「我的」卡片。</summary>
        private static void ApplyStartupMyPanel(AppShell shell)
        {
            try
            {
                foreach (var a in Environment.GetCommandLineArgs())
                {
                    if (!string.Equals(a, "-denia-my-panel", StringComparison.OrdinalIgnoreCase)) continue;
                    shell.DebugOpenMyPanel();
                    return;
                }
            }
            catch
            {
                // 参数异常忽略
            }
        }

        /// <summary>调试用：<c>-denia-menu [序号]</c> 启动即展开指定菜单（0=文件 1=编辑 2=视图 3=帮助）。</summary>
        private static void ApplyStartupMenu(AppShell shell)
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "-denia-menu", StringComparison.OrdinalIgnoreCase)) continue;

                var index = 0;
                if (i + 1 < args.Length &&
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                    index = parsed;

                shell.DebugOpenMenu(index);
                return;
            }
        }

        /// <summary>启动皮肤：<c>-denia-skin &lt;id&gt;</c> 优先，其次设置里记住的皮肤，最后默认皮肤。</summary>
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
                // 参数异常时继续读设置
            }

            try
            {
                if (Core.Services.HasStorage)
                {
                    var store = new DeniaMd.Settings.SettingsStore(Core.Services.Storage.ConfigDir);
                    store.Load();
                    var saved = store.Current?.appearance?.skinId;
                    if (!string.IsNullOrEmpty(saved) && Theme.SkinLoader.Find(saved) != null)
                        return saved;
                }
            }
            catch
            {
                // 设置读不出来就用默认皮肤
            }

            return SkinLoader.DefaultSkinId;
        }

        /// <summary>启动文档：命令行参数里的 .md 路径优先，否则打开内置示例。</summary>
        /// <summary>命令行里的全部 .md 参数；一个都没有时回退到内置示例。</summary>
        /// <summary>只取命令行 / 文件关联传进来的文档，不含示例兜底（判断「用户指定了文件」用它）。</summary>
        private static List<string> ResolveCommandLineDocuments()
        {
            var paths = new List<string>();

            try
            {
                foreach (var arg in Environment.GetCommandLineArgs())
                {
                    if (string.IsNullOrWhiteSpace(arg)) continue;
                    if (!Document.DocumentFormats.IsSupported(arg)) continue;
                    if (!File.Exists(arg)) continue;

                    var full = Path.GetFullPath(arg);
                    if (!paths.Contains(full)) paths.Add(full);
                }
            }
            catch
            {
                // 参数解析失败不影响启动
            }

            return paths;
        }

        private static List<string> ResolveStartupDocuments()
        {
            var paths = ResolveCommandLineDocuments();
            if (paths.Count > 0) return paths;

            var sample = Path.Combine(Application.streamingAssetsPath, SampleRelativePath);
            if (File.Exists(sample)) paths.Add(sample);
            return paths;
        }
    }
}
