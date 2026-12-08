using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace DeniaMd.EditorTools
{
    /// <summary>
    /// T0-03：BCL 可用性自检。
    /// 目的是回答一个具体问题——Unity 的 .NET Standard 2.1 档位下，
    /// GBK 解码、DPAPI 加密、AES-GCM 到底能不能用，从而决定
    /// PlayerSettings.apiCompatibilityLevel 要不要改成 .NET Framework。
    /// <para>
    /// 全部用反射探测：即使类型不存在，本脚本也能编译并通过，给出「不可用」结论。
    /// </para>
    /// </summary>
    public static class BclProbe
    {
        private const string ReportPath = "docs/bcl-matrix.md";

        private sealed class ProbeResult
        {
            public string Name;
            public string Purpose;
            public bool Ok;
            public string Detail;

            /// <summary>是否为必需能力。非必需项失败不影响整体结论（例如 AesGcm 有 CBC+HMAC 替代）。</summary>
            public bool Required = true;
        }

        [MenuItem("Denia-md/诊断/BCL 可用性自检", false, 100)]
        public static void RunFromMenu() => Run(false);

        /// <summary>batchmode 入口：Unity.exe -executeMethod DeniaMd.EditorTools.BclProbe.Run</summary>
        public static void Run()
        {
            var failed = Run(true);
            EditorApplication.Exit(failed ? 1 : 0);
        }

        private static bool Run(bool batch)
        {
            var results = new List<ProbeResult>
            {
                ProbeCodePages(),
                ProbeProtectedData(),
                ProbeAesGcm(),
                ProbeAesCbcHmac(),
                ProbeFileSystemWatcher(),
                ProbeEnvironment(),
            };

            var anyFail = results.Any(r => r.Required && !r.Ok);

            foreach (var r in results)
                Debug.Log($"[BclProbe] {(r.Ok ? "OK  " : (r.Required ? "FAIL" : "WARN"))} {r.Name} — {r.Detail}");

            WriteReport(results);

            Debug.Log($"[BclProbe] 报告已写入 {ReportPath}；总体={(anyFail ? "存在不可用项" : "全部可用")}");
            return anyFail;
        }

        // ---------- 各项探测 ----------

        private static ProbeResult ProbeCodePages()
        {
            var r = new ProbeResult
            {
                Name = "GBK/GB18030 编码（CodePagesEncodingProvider）",
                Purpose = "打开老的 GBK 编码 md 文档不乱码",
            };

            try
            {
                var providerType = ResolveType(
                    "System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages",
                    "System.Text.CodePagesEncodingProvider");

                if (providerType == null)
                {
                    r.Ok = false;
                    r.Detail = "找不到 System.Text.CodePagesEncodingProvider（System.Text.Encoding.CodePages 未随 profile 提供）";
                    return r;
                }

                // 该类型没有公共无参构造，只能取静态 Instance
                object providerObj = null;
                var instanceProp = providerType.GetProperty("Instance",
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                if (instanceProp != null) providerObj = instanceProp.GetValue(null);
                providerObj ??= Activator.CreateInstance(providerType, nonPublic: true);

                if (providerObj is not EncodingProvider provider)
                {
                    r.Ok = false;
                    r.Detail = "CodePagesEncodingProvider 实例化失败（无 Instance 属性且无可用构造）";
                    return r;
                }

                Encoding.RegisterProvider(provider);

                var gbk = Encoding.GetEncoding(936);
                // "中文" 的 GBK 字节
                var bytes = new byte[] { 0xD6, 0xD0, 0xCE, 0xC4 };
                var decoded = gbk.GetString(bytes);

                r.Ok = decoded == "中文";
                r.Detail = $"Encoding.GetEncoding(936) = {gbk.WebName}，解码测试 = \"{decoded}\"";
                return r;
            }
            catch (Exception e)
            {
                r.Ok = false;
                r.Detail = "异常: " + e.GetType().Name + " " + e.Message;
                return r;
            }
        }

        private static ProbeResult ProbeProtectedData()
        {
            var r = new ProbeResult
            {
                Name = "Windows DPAPI（ProtectedData）",
                Purpose = "BYOK 密钥保险库的 Windows 首选方案",
            };

            try
            {
                var t = ResolveType(
                    "System.Security.Cryptography.ProtectedData, System.Security.Cryptography.ProtectedData",
                    "System.Security.Cryptography.ProtectedData");

                if (t == null)
                {
                    r.Ok = false;
                    r.Detail = "找不到 ProtectedData 类型（.NET Standard 2.1 档位不含，需 .NET Framework 或补 NuGet DLL）";
                    return r;
                }

                var scopeType = t.Assembly.GetType("System.Security.Cryptography.DataProtectionScope");
                if (scopeType == null)
                {
                    r.Ok = false;
                    r.Detail = "找到 ProtectedData 但缺少 DataProtectionScope 枚举";
                    return r;
                }

                var scope = Enum.Parse(scopeType, "CurrentUser");
                var plain = Encoding.UTF8.GetBytes("denia-probe-secret");

                var protect = t.GetMethod("Protect", new[] { typeof(byte[]), typeof(byte[]), scopeType });
                var unprotect = t.GetMethod("Unprotect", new[] { typeof(byte[]), typeof(byte[]), scopeType });

                if (protect == null || unprotect == null)
                {
                    r.Ok = false;
                    r.Detail = "ProtectedData 存在但缺少 Protect/Unprotect 方法";
                    return r;
                }

                var cipher = (byte[])protect.Invoke(null, new object[] { plain, null, scope });
                var back = (byte[])unprotect.Invoke(null, new object[] { cipher, null, scope });
                var roundTrip = Encoding.UTF8.GetString(back) == "denia-probe-secret";

                r.Ok = roundTrip && cipher.Length > plain.Length;
                r.Detail = $"往返测试={(roundTrip ? "通过" : "失败")}，密文长度={cipher.Length}";
                return r;
            }
            catch (TargetInvocationException tie)
            {
                r.Ok = false;
                r.Detail = "调用失败: " + (tie.InnerException?.Message ?? tie.Message);
                return r;
            }
            catch (Exception e)
            {
                r.Ok = false;
                r.Detail = "异常: " + e.GetType().Name + " " + e.Message;
                return r;
            }
        }

        private static ProbeResult ProbeAesGcm()
        {
            var r = new ProbeResult
            {
                Name = "AES-256-GCM（AesGcm）",
                Purpose = "Linux 无 keyring 时的首选兜底加密",
                Required = false,
            };

            try
            {
                var t = ResolveType(
                    "System.Security.Cryptography.AesGcm",
                    "System.Security.Cryptography.AesGcm, System.Security.Cryptography.Algorithms");

                if (t == null)
                {
                    r.Ok = false;
                    r.Detail = "找不到 AesGcm 类型";
                    return r;
                }

                var key = new byte[32];
                for (var i = 0; i < key.Length; i++) key[i] = (byte)(i + 1);

                // 不同 .NET 版本构造函数签名不同：优先 (byte[], int)，退回 (byte[])
                object gcm;
                try { gcm = Activator.CreateInstance(t, key, 16); }
                catch { gcm = Activator.CreateInstance(t, key); }

                using (gcm as IDisposable)
                {
                    var nonce = new byte[12];
                    var plain = Encoding.UTF8.GetBytes("denia-probe");
                    var cipher = new byte[plain.Length];
                    var tag = new byte[16];

                    t.GetMethod("Encrypt", new[] { typeof(byte[]), typeof(byte[]), typeof(byte[]), typeof(byte[]) })
                        ?.Invoke(gcm, new object[] { nonce, plain, cipher, tag });

                    var decrypted = new byte[plain.Length];
                    t.GetMethod("Decrypt", new[] { typeof(byte[]), typeof(byte[]), typeof(byte[]), typeof(byte[]) })
                        ?.Invoke(gcm, new object[] { nonce, cipher, tag, decrypted });

                    var ok = Encoding.UTF8.GetString(decrypted) == "denia-probe";
                    r.Ok = ok;
                    r.Detail = $"加密/解密往返={(ok ? "通过" : "失败")}，类型={t.FullName}";
                }

                return r;
            }
            catch (Exception e)
            {
                var inner = e is TargetInvocationException tie ? tie.InnerException : e;
                r.Ok = false;
                r.Detail = "异常: " + inner.GetType().Name + " " + inner.Message;
                return r;
            }
        }

        private static ProbeResult ProbeAesCbcHmac()
        {
            var r = new ProbeResult
            {
                Name = "AES-256-CBC + HMAC-SHA256（加密-再认证）",
                Purpose = "AesGcm 不可用时的兜底加密方案",
            };

            try
            {
                var plain = Encoding.UTF8.GetBytes("denia-probe-cbc");
                var key = new byte[32];
                var macKey = new byte[32];
                for (var i = 0; i < 32; i++) { key[i] = (byte)(i + 1); macKey[i] = (byte)(255 - i); }

                byte[] cipher;
                using (var aes = System.Security.Cryptography.Aes.Create())
                {
                    if (aes == null) { r.Ok = false; r.Detail = "Aes.Create() 返回 null"; return r; }

                    aes.KeySize = 256;
                    aes.Mode = System.Security.Cryptography.CipherMode.CBC;
                    aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
                    aes.Key = key;
                    aes.GenerateIV();

                    using var encryptor = aes.CreateEncryptor();
                    cipher = encryptor.TransformFinalBlock(plain, 0, plain.Length);

                    // 认证：IV + 密文 一起做 HMAC
                    var macInput = new byte[aes.IV.Length + cipher.Length];
                    Buffer.BlockCopy(aes.IV, 0, macInput, 0, aes.IV.Length);
                    Buffer.BlockCopy(cipher, 0, macInput, aes.IV.Length, cipher.Length);

                    using var hmac = new System.Security.Cryptography.HMACSHA256(macKey);
                    var tag = hmac.ComputeHash(macInput);

                    r.Ok = tag.Length == 32 && cipher.Length > 0;
                    r.Detail = $"AES-256-CBC 可用，HMAC-SHA256 标签 {tag.Length} 字节，密文 {cipher.Length} 字节";
                }

                return r;
            }
            catch (Exception e)
            {
                var inner = e is TargetInvocationException tie ? tie.InnerException : e;
                r.Ok = false;
                r.Detail = "异常: " + inner.GetType().Name + " " + inner.Message;
                return r;
            }
        }

        private static ProbeResult ProbeFileSystemWatcher()
        {
            var r = new ProbeResult
            {
                Name = "文件监听（FileSystemWatcher / inotify）",
                Purpose = "感知文档被外部编辑器修改",
            };

            var dir = Path.Combine(Path.GetTempPath(), "denia-probe-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(dir);
                var target = Path.Combine(dir, "probe.md");
                File.WriteAllText(target, "v1");

                using var signal = new ManualResetEventSlim(false);
                using var watcher = new FileSystemWatcher(dir, "*.md")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    EnableRaisingEvents = true,
                };

                watcher.Changed += (_, _) => signal.Set();
                watcher.Created += (_, _) => signal.Set();

                File.WriteAllText(target, "v2-changed");

                var fired = signal.Wait(TimeSpan.FromSeconds(3));
                r.Ok = fired;
                r.Detail = fired ? "3 秒内收到变更事件" : "3 秒内未收到事件（监听不可靠，需依赖 mtime 兜底）";
                return r;
            }
            catch (Exception e)
            {
                r.Ok = false;
                r.Detail = "异常: " + e.GetType().Name + " " + e.Message;
                return r;
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        private static ProbeResult ProbeEnvironment()
        {
            var r = new ProbeResult
            {
                Name = "环境变量与用户目录",
                Purpose = "校验三端路径解析依赖的变量是否齐全",
            };

            var appData = Safe(() => Environment.GetEnvironmentVariable("APPDATA"));
            var localAppData = Safe(() => Environment.GetEnvironmentVariable("LOCALAPPDATA"));
            var xdgConfig = Safe(() => Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));
            var xdgCache = Safe(() => Environment.GetEnvironmentVariable("XDG_CACHE_HOME"));
            var home = Safe(() => Environment.GetEnvironmentVariable("HOME"))
                       ?? Safe(() => Environment.GetEnvironmentVariable("USERPROFILE"));

            r.Ok = !string.IsNullOrEmpty(home);
            r.Detail = $"HOME/USERPROFILE={home ?? "null"} | APPDATA={appData ?? "null"} | " +
                       $"LOCALAPPDATA={localAppData ?? "null"} | XDG_CONFIG_HOME={xdgConfig ?? "null"} | " +
                       $"XDG_CACHE_HOME={xdgCache ?? "null"}";
            return r;
        }

        // ---------- 工具 ----------

        private static string Safe(Func<string> get)
        {
            try { return get(); } catch { return null; }
        }

        private static Type ResolveType(params string[] names)
        {
            foreach (var name in names)
            {
                var t = Type.GetType(name, false);
                if (t != null) return t;
            }

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                foreach (var name in names)
                {
                    var shortName = name.Split(',')[0].Trim();
                    var t = asm.GetType(shortName, false);
                    if (t != null) return t;
                }
            }

            return null;
        }

        private static void WriteReport(List<ProbeResult> results)
        {
            try
            {
                Directory.CreateDirectory("docs");

                var sb = new StringBuilder();
                sb.AppendLine("# BCL 可用性矩阵（自动生成）");
                sb.AppendLine();
                sb.AppendLine($"> 由 `DeniaMd.EditorTools.BclProbe` 于 {DateTime.Now:yyyy-MM-dd HH:mm:ss} 自动生成，请勿手工编辑。");
                sb.AppendLine($"> 运行环境：Unity {Application.unityVersion} / {Application.platform} / {SystemInfo.operatingSystem}");
                sb.AppendLine();
                sb.AppendLine("| 能力 | 用途 | 必需 | 结果 | 细节 |");
                sb.AppendLine("|---|---|---|---|---|");
                foreach (var r in results)
                {
                    var detail = (r.Detail ?? string.Empty).Replace("|", "\\|");
                    var status = r.Ok ? "✅ 可用" : (r.Required ? "❌ 不可用" : "⚠️ 不可用（有替代）");
                    sb.AppendLine($"| {r.Name} | {r.Purpose} | {(r.Required ? "是" : "否")} | {status} | {detail} |");
                }
                sb.AppendLine();

                var codePages = results.FirstOrDefault(x => x.Name.Contains("GBK"));
                var dpapi = results.FirstOrDefault(x => x.Name.Contains("DPAPI"));
                var aes = results.FirstOrDefault(x => x.Name.Contains("GCM"));

                sb.AppendLine("## 结论与决策");
                sb.AppendLine();

                if (dpapi is { Ok: false } || codePages is { Ok: false })
                {
                    sb.AppendLine("**建议把 `PlayerSettings.apiCompatibilityLevel` 从 .NET Standard 2.1 改为 .NET Framework。**");
                    sb.AppendLine();
                    sb.AppendLine("原因：以下能力在 .NET Standard 2.1 档位缺失，而它们都是本项目必需项——");
                    if (codePages is { Ok: false }) sb.AppendLine("- GBK 解码不可用 → 老中文文档会乱码（T4-02 无法完成）");
                    if (dpapi is { Ok: false }) sb.AppendLine("- DPAPI 不可用 → Windows 密钥保险库需改用 AES-GCM 兜底或补 NuGet DLL（T8-01）");
                }
                else
                {
                    sb.AppendLine("**当前 `apiCompatibilityLevel`（.NET Standard 2.1）满足需求，无需切换。**");
                }

                var cbc = results.FirstOrDefault(x => x.Name.Contains("CBC"));

                if (aes is { Ok: false })
                {
                    sb.AppendLine();
                    if (cbc is { Ok: true })
                        sb.AppendLine("⚠️ AesGcm 不可用（Mono 下抛 PlatformNotSupported），" +
                                      "**兜底加密改用 AES-256-CBC + HMAC-SHA256（加密-再认证）**，已实测可用。");
                    else
                        sb.AppendLine("⚠️ AesGcm 与 AES-CBC 均不可用，加密方案需重新设计。");
                }

                sb.AppendLine();
                sb.AppendLine("## 备注");
                sb.AppendLine();
                sb.AppendLine("- 本探测全部通过反射实现，类型缺失不会导致编译失败。");
                sb.AppendLine("- 换过 `apiCompatibilityLevel` 或升级 Unity 后需重新运行：`Unity.exe -batchmode -quit -executeMethod DeniaMd.EditorTools.BclProbe.Run`");

                File.WriteAllText(ReportPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("[BclProbe] 写报告失败: " + e.Message);
            }
        }
    }
}
