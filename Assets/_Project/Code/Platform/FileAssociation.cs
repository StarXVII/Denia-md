using System;
using System.Diagnostics;
using System.IO;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 把本程序登记为 .md 的打开方式。
    /// <para>
    /// Windows 10/11 出于安全考虑**不允许程序静默把自己设为默认**——
    /// <c>UserChoice</c> 注册表项带哈希保护，第三方写入会被系统判定无效。
    /// 所以这里只做两件事：把 ProgID 和能力登记好（这样它出现在「默认应用」列表里），
    /// 然后打开系统设置页让用户点一下。
    /// </para>
    /// <para>
    /// 注册表读写走 <c>reg.exe</c> 而不是 <c>Microsoft.Win32.Registry</c>：
    /// 后者在 .NET Standard 2.1 下要额外引程序集，而这里只是几次一次性写入，
    /// 起个进程足够，还省掉一份 interop。
    /// </para>
    /// </summary>
    public static class FileAssociation
    {
        private const string ProgId = "DeniaMd.md";
        private const string AppKey = "DeniaMd";
        private const string Extension = ".md";

        public enum Status
        {
            /// <summary>本平台暂不支持。</summary>
            Unsupported,

            /// <summary>还没登记过，系统里看不到本程序。</summary>
            NotRegistered,

            /// <summary>已登记，但 .md 的默认程序不是本程序。</summary>
            RegisteredOnly,

            /// <summary>已经是 .md 的默认打开程序。</summary>
            Default,
        }

        public static bool Supported => Application.platform == RuntimePlatform.WindowsPlayer
                                        || Application.platform == RuntimePlatform.WindowsEditor;

        public static string ExecutablePath
        {
            get
            {
                try
                {
                    using var process = Process.GetCurrentProcess();
                    return process.MainModule?.FileName ?? string.Empty;
                }
                catch
                {
                    return string.Empty;
                }
            }
        }

        public static Status GetStatus()
        {
            if (!Supported) return Status.Unsupported;

            if (!RegQuery(@"HKCU\Software\Classes\" + ProgId, null, out _))
                return Status.NotRegistered;

            var key = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + Extension + @"\UserChoice";
            return RegQuery(key, "ProgId", out var current)
                   && string.Equals(current, ProgId, StringComparison.OrdinalIgnoreCase)
                ? Status.Default
                : Status.RegisteredOnly;
        }

        public static string Describe(Status status) => status switch
        {
            Status.Default => "已是 .md 的默认打开方式",
            Status.RegisteredOnly => "已登记，但当前默认程序不是本程序",
            Status.NotRegistered => "尚未登记为 .md 的打开方式",
            _ => "当前平台暂不支持",
        };

        /// <summary>写 HKCU 下的 ProgID 与能力登记（不需要管理员权限）。</summary>
        public static bool Register()
        {
            if (!Supported) return false;

            var exe = ExecutablePath;
            if (string.IsNullOrEmpty(exe))
            {
                SecureLog.Warn("[Assoc] 取不到可执行文件路径，跳过登记");
                return false;
            }

            var ok = true;

            // 1) ProgID：双击 .md 时系统照这里启动
            ok &= RegAdd(@"HKCU\Software\Classes\" + ProgId, null, "Markdown 文档");
            ok &= RegAdd(@"HKCU\Software\Classes\" + ProgId, "FriendlyTypeName", "Markdown 文档");
            ok &= RegAdd(@"HKCU\Software\Classes\" + ProgId + @"\DefaultIcon", null, $"\"{exe}\",0");
            ok &= RegAdd(@"HKCU\Software\Classes\" + ProgId + @"\shell\open\command", null, $"\"{exe}\" \"%1\"");

            // 2) 能力登记：让本程序出现在「默认应用」列表里
            ok &= RegAdd(@"HKCU\Software\" + AppKey + @"\Capabilities", "ApplicationName", "Denia-md");
            ok &= RegAdd(@"HKCU\Software\" + AppKey + @"\Capabilities", "ApplicationDescription", "二次元风格 Markdown 阅读器");
            ok &= RegAdd(@"HKCU\Software\" + AppKey + @"\Capabilities\FileAssociations", Extension, ProgId);
            ok &= RegAdd(@"HKCU\Software\RegisteredApplications", AppKey, @"Software\" + AppKey + @"\Capabilities");

            if (ok) SecureLog.Info("[Assoc] 已登记 .md 打开方式");
            else SecureLog.Warn("[Assoc] 登记过程中有步骤失败，详情见上");

            return ok;
        }

        /// <summary>
        /// 打开系统「默认应用」设置页。
        /// Win11 支持 registeredAppUser 参数直达本程序那一页；Win10 会落到列表页。
        /// </summary>
        public static bool OpenSystemSettings()
        {
            if (!Supported) return false;

            // Win11 优先：直达本应用
            if (TryOpen($"ms-settings:defaultapps?registeredAppUser={AppKey}")) return true;

            // Win10 回退：只能到列表页
            return TryOpen("ms-settings:defaultapps");
        }

        /// <summary>一次完整的「设为默认」流程：登记 → 打开系统设置。返回给用户看的说明。</summary>
        public static string StartSetup()
        {
            if (!Supported) return "当前平台暂不支持，macOS / Linux 的关联方式不同";

            if (!Register()) return "登记失败，详情见日志";

            return OpenSystemSettings()
                ? "已登记。请在打开的「默认应用」页里选 Denia-md —— Windows 不允许程序替你点这一步"
                : "已登记，但没能打开系统设置，请手动到「设置 → 应用 → 默认应用」选择";
        }

        // ==================== reg.exe ====================

        private static bool RegAdd(string key, string name, string value)
        {
            // /ve 表示写默认值（名字为空）
            var args = name == null
                ? $"add \"{key}\" /ve /d \"{value}\" /f"
                : $"add \"{key}\" /v \"{name}\" /d \"{value}\" /f";

            return RunReg(args, out _);
        }

        private static bool RegQuery(string key, string name, out string value)
        {
            value = null;

            var args = name == null ? $"query \"{key}\"" : $"query \"{key}\" /v \"{name}\"";
            if (!RunReg(args, out var output)) return false;

            if (name == null) return true;

            // 输出形如：    ProgId    REG_SZ    DeniaMd.md
            foreach (var line in output.Split('\n'))
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;

                var parts = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3) value = parts[parts.Length - 1].Trim();
                return true;
            }

            return false;
        }

        private static bool RunReg(string arguments, out string output)
        {
            output = string.Empty;

            try
            {
                var info = new ProcessStartInfo("reg.exe", arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using var process = Process.Start(info);
                if (process == null) return false;

                output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(5000);

                if (process.ExitCode != 0)
                {
                    SecureLog.Warn($"[Assoc] reg.exe 返回 {process.ExitCode}: {arguments}");
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Assoc] 调用 reg.exe 失败: " + e.Message);
                return false;
            }
        }

        private static bool TryOpen(string target)
        {
            try
            {
                var info = new ProcessStartInfo(target) { UseShellExecute = true };
                Process.Start(info);
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn($"[Assoc] 打开系统设置失败（{target}）: {e.Message}");
                return false;
            }
        }
    }
}
