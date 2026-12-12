using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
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
    /// 注册表读写直接 P/Invoke advapi32：不用 <c>reg.exe</c>（部分环境把它列入程序黑名单，
    /// 一调用就被安全软件拦下），也不用 <c>Microsoft.Win32.Registry</c>
    /// （.NET Standard 2.1 下要额外引程序集）。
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

            if (!WinRegistry.ValueExists(@"Software\Classes\" + ProgId, null))
                return Status.NotRegistered;

            var current = WinRegistry.ReadString(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + Extension + @"\UserChoice",
                "ProgId");

            return string.Equals(current, ProgId, StringComparison.OrdinalIgnoreCase)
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
            ok &= WinRegistry.WriteString(@"Software\Classes\" + ProgId, null, "Markdown 文档");
            ok &= WinRegistry.WriteString(@"Software\Classes\" + ProgId, "FriendlyTypeName", "Markdown 文档");
            ok &= WinRegistry.WriteString(@"Software\Classes\" + ProgId + @"\DefaultIcon", null, $"\"{exe}\",0");
            ok &= WinRegistry.WriteString(@"Software\Classes\" + ProgId + @"\shell\open\command", null, $"\"{exe}\" \"%1\"");

            // 2) 能力登记：让本程序出现在「默认应用」列表里
            ok &= WinRegistry.WriteString(@"Software\" + AppKey + @"\Capabilities", "ApplicationName", "Denia-md");
            ok &= WinRegistry.WriteString(@"Software\" + AppKey + @"\Capabilities", "ApplicationDescription", "二次元风格 Markdown 阅读器");
            ok &= WinRegistry.WriteString(@"Software\" + AppKey + @"\Capabilities\FileAssociations", Extension, ProgId);
            ok &= WinRegistry.WriteString(@"Software\RegisteredApplications", AppKey, @"Software\" + AppKey + @"\Capabilities");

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

            if (TryOpen($"ms-settings:defaultapps?registeredAppUser={AppKey}")) return true;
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

    /// <summary>
    /// HKCU 下的最小注册表封装：只做「读字符串 / 写字符串 / 判断值是否存在」。
    /// 走 advapi32 的 P/Invoke，不依赖外部程序，也不需要额外程序集。
    /// </summary>
    internal static class WinRegistry
    {
        private static readonly IntPtr HkeyCurrentUser = new IntPtr(unchecked((int)0x80000001));

        private const uint KeyRead = 0x20019;
        private const uint KeyWrite = 0x20006;
        private const uint RegSz = 1;

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegCreateKeyExW(
            IntPtr hKey, string lpSubKey, uint reserved, string lpClass, uint options,
            uint samDesired, IntPtr securityAttributes, out IntPtr phkResult, out uint disposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegOpenKeyExW(
            IntPtr hKey, string lpSubKey, uint options, uint samDesired, out IntPtr phkResult);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegSetValueExW(
            IntPtr hKey, string lpValueName, uint reserved, uint dwType, byte[] lpData, uint cbData);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegQueryValueExW(
            IntPtr hKey, string lpValueName, IntPtr lpReserved, out uint lpType, byte[] lpData, ref uint lpcbData);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern int RegCloseKey(IntPtr hKey);

        public static bool WriteString(string subKey, string name, string value)
        {
            IntPtr key = IntPtr.Zero;
            try
            {
                var rc = RegCreateKeyExW(HkeyCurrentUser, subKey, 0, null, 0,
                    KeyRead | KeyWrite, IntPtr.Zero, out key, out _);

                if (rc != 0)
                {
                    SecureLog.Warn($"[Assoc] 打开注册表键失败（{subKey}）: {rc}");
                    return false;
                }

                var data = Encoding.Unicode.GetBytes(value + "\0");
                var set = RegSetValueExW(key, name, 0, RegSz, data, (uint)data.Length);
                if (set != 0)
                {
                    SecureLog.Warn($"[Assoc] 写注册表值失败（{subKey}\\{name ?? "(默认)"}）: {set}");
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Assoc] 写注册表异常: " + e.Message);
                return false;
            }
            finally
            {
                if (key != IntPtr.Zero) RegCloseKey(key);
            }
        }

        public static string ReadString(string subKey, string name)
        {
            IntPtr key = IntPtr.Zero;
            try
            {
                if (RegOpenKeyExW(HkeyCurrentUser, subKey, 0, KeyRead, out key) != 0) return null;

                uint length = 0;
                if (RegQueryValueExW(key, name, IntPtr.Zero, out _, null, ref length) != 0) return null;
                if (length == 0) return null;

                var buffer = new byte[length];
                if (RegQueryValueExW(key, name, IntPtr.Zero, out _, buffer, ref length) != 0) return null;

                var text = Encoding.Unicode.GetString(buffer, 0, (int)length);
                return text.TrimEnd('\0');
            }
            catch
            {
                return null;
            }
            finally
            {
                if (key != IntPtr.Zero) RegCloseKey(key);
            }
        }

        /// <summary>键能否打开（name 为 null 时只判断键本身）。</summary>
        public static bool ValueExists(string subKey, string name)
        {
            IntPtr key = IntPtr.Zero;
            try
            {
                if (RegOpenKeyExW(HkeyCurrentUser, subKey, 0, KeyRead, out key) != 0) return false;
                if (name == null) return true;

                uint length = 0;
                return RegQueryValueExW(key, name, IntPtr.Zero, out _, null, ref length) == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (key != IntPtr.Zero) RegCloseKey(key);
            }
        }
    }
}
