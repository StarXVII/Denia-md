using System;
using System.IO;
using DeniaMd.Core;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 三端存储路径解析。规则与 README「数据存放位置」一节一一对应：
    /// <list type="bullet">
    /// <item>Windows: %APPDATA%\Denia-md\ ，缓存 %LOCALAPPDATA%\Denia-md\Cache</item>
    /// <item>macOS: ~/Library/Application Support/Denia-md ，缓存 ~/Library/Caches/Denia-md</item>
    /// <item>Linux: $XDG_CONFIG_HOME/Denia-md（缺省 ~/.config），缓存 $XDG_CACHE_HOME/Denia-md（缺省 ~/.cache）</item>
    /// <item>Android/iOS: Application.persistentDataPath（沙盒，无独立配置/缓存概念）</item>
    /// </list>
    /// </summary>
    public sealed class StoragePaths : IStoragePaths
    {
        public string ConfigDir { get; }
        public string CacheDir { get; }
        public string LogsDir { get; }
        public string SkinsDir { get; }

        public StoragePaths(IPlatformInfo platform, string mobileSandboxRoot = null)
        {
            if (platform == null) throw new ArgumentNullException(nameof(platform));

            var app = StorageLayout.AppFolderName;

            switch (platform.Os)
            {
                case HostOs.Windows:
                {
                    var roaming = platform.GetEnvironmentVariable("APPDATA");
                    if (string.IsNullOrEmpty(roaming))
                        roaming = Path.Combine(platform.HomeDirectory, "AppData", "Roaming");
                    ConfigDir = Path.Combine(roaming, app);

                    var local = platform.GetEnvironmentVariable("LOCALAPPDATA");
                    if (string.IsNullOrEmpty(local))
                        local = Path.Combine(platform.HomeDirectory, "AppData", "Local");
                    CacheDir = Path.Combine(local, app, "Cache");
                    break;
                }

                case HostOs.MacOS:
                {
                    var home = platform.HomeDirectory;
                    ConfigDir = Path.Combine(home, "Library", "Application Support", app);
                    CacheDir = Path.Combine(home, "Library", "Caches", app);
                    break;
                }

                case HostOs.Linux:
                {
                    var xdgConfig = platform.GetEnvironmentVariable("XDG_CONFIG_HOME");
                    ConfigDir = string.IsNullOrEmpty(xdgConfig)
                        ? Path.Combine(platform.HomeDirectory, ".config", app)
                        : Path.Combine(xdgConfig, app);

                    var xdgCache = platform.GetEnvironmentVariable("XDG_CACHE_HOME");
                    CacheDir = string.IsNullOrEmpty(xdgCache)
                        ? Path.Combine(platform.HomeDirectory, ".cache", app)
                        : Path.Combine(xdgCache, app);
                    break;
                }

                case HostOs.Android:
                case HostOs.IOS:
                {
                    // 移动端只有沙盒，配置与缓存同根
                    var root = mobileSandboxRoot;
                    if (string.IsNullOrEmpty(root))
                        throw new ArgumentException("移动端必须提供沙盒根目录（Application.persistentDataPath）", nameof(mobileSandboxRoot));
                    ConfigDir = root;
                    CacheDir = Path.Combine(root, "Cache");
                    break;
                }

                default:
                {
                    // 未知平台：退回 HOME 下的隐藏目录，保证可用
                    ConfigDir = Path.Combine(platform.HomeDirectory, "." + app.ToLowerInvariant());
                    CacheDir = Path.Combine(ConfigDir, "cache");
                    break;
                }
            }

            LogsDir = Path.Combine(ConfigDir, StorageLayout.LogsFolder);
            SkinsDir = Path.Combine(ConfigDir, StorageLayout.SkinsFolder);
        }

        public void EnsureCreated()
        {
            foreach (var dir in new[] { ConfigDir, CacheDir, LogsDir, SkinsDir })
            {
                if (string.IsNullOrEmpty(dir)) continue;
                Directory.CreateDirectory(dir);
            }
        }

        public override string ToString() =>
            $"Config={ConfigDir} | Cache={CacheDir} | Logs={LogsDir} | Skins={SkinsDir}";
    }
}
