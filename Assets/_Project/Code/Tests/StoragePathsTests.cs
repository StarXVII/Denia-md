using System.Collections.Generic;
using System.IO;
using DeniaMd.Platform;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>
    /// 三端路径解析测试。<see cref="IPlatformInfo"/> 的存在就是为了这个：
    /// 在任意一台机器上验证 Windows / macOS / Linux 的路径规则，
    /// 不用真去三台机器上跑。
    /// </summary>
    public sealed class StoragePathsTests
    {
        private sealed class FakePlatform : IPlatformInfo
        {
            public HostOs Os { get; set; }
            public string HomeDirectory { get; set; }
            public Dictionary<string, string> Vars { get; } = new Dictionary<string, string>();

            public string GetEnvironmentVariable(string name) =>
                Vars.TryGetValue(name, out var v) ? v : null;
        }

        private static FakePlatform WindowsPlatform() => new FakePlatform
        {
            Os = HostOs.Windows,
            HomeDirectory = @"C:\Users\denia",
            Vars =
            {
                ["APPDATA"] = @"C:\Users\denia\AppData\Roaming",
                ["LOCALAPPDATA"] = @"C:\Users\denia\AppData\Local",
            },
        };

        private static FakePlatform MacPlatform() => new FakePlatform
        {
            Os = HostOs.MacOS,
            HomeDirectory = "/Users/denia",
        };

        [Test]
        public void Windows_使用_APPDATA()
        {
            var paths = new StoragePaths(WindowsPlatform());

            Assert.AreEqual(@"C:\Users\denia\AppData\Roaming\Denia-md", paths.ConfigDir);
            Assert.AreEqual(@"C:\Users\denia\AppData\Local\Denia-md\Cache", paths.CacheDir);
            Assert.AreEqual(Path.Combine(paths.ConfigDir, "logs"), paths.LogsDir);
            Assert.AreEqual(Path.Combine(paths.ConfigDir, "skins"), paths.SkinsDir);
        }

        [Test]
        public void Windows_缺_APPDATA_时回退到_Home()
        {
            var platform = new FakePlatform { Os = HostOs.Windows, HomeDirectory = @"C:\Users\denia" };
            var paths = new StoragePaths(platform);

            Assert.AreEqual(Path.Combine(@"C:\Users\denia", "AppData", "Roaming", "Denia-md"), paths.ConfigDir);
        }

        [Test]
        public void MacOS_使用_Application_Support_与_Caches()
        {
            var paths = new StoragePaths(MacPlatform());

            Assert.AreEqual(Path.Combine("/Users/denia", "Library", "Application Support", "Denia-md"), paths.ConfigDir);
            Assert.AreEqual(Path.Combine("/Users/denia", "Library", "Caches", "Denia-md"), paths.CacheDir);
        }

        [Test]
        public void Linux_优先使用_XDG_变量()
        {
            var platform = new FakePlatform
            {
                Os = HostOs.Linux,
                HomeDirectory = "/home/denia",
                Vars =
                {
                    ["XDG_CONFIG_HOME"] = "/home/denia/.xdg-config",
                    ["XDG_CACHE_HOME"] = "/home/denia/.xdg-cache",
                },
            };

            var paths = new StoragePaths(platform);

            Assert.AreEqual(Path.Combine("/home/denia/.xdg-config", "Denia-md"), paths.ConfigDir);
            Assert.AreEqual(Path.Combine("/home/denia/.xdg-cache", "Denia-md"), paths.CacheDir);
        }

        [Test]
        public void Linux_无_XDG_时回退到_dot_config()
        {
            var paths = new StoragePaths(new FakePlatform { Os = HostOs.Linux, HomeDirectory = "/home/denia" });

            Assert.AreEqual(Path.Combine("/home/denia", ".config", "Denia-md"), paths.ConfigDir);
            Assert.AreEqual(Path.Combine("/home/denia", ".cache", "Denia-md"), paths.CacheDir);
        }

        [Test]
        public void 移动端必须提供沙盒根()
        {
            var platform = new FakePlatform { Os = HostOs.Android, HomeDirectory = "/" };

            Assert.Throws<System.ArgumentException>(() => new StoragePaths(platform));

            var paths = new StoragePaths(platform, Path.Combine("data", "user", "0", "com.deniamd", "files"));
            Assert.AreEqual(Path.Combine("data", "user", "0", "com.deniamd", "files"), paths.ConfigDir);
        }

        [Test]
        public void EnsureCreated_真的建目录()
        {
            var root = Path.Combine(Path.GetTempPath(), "denia-paths-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                var platform = new FakePlatform
                {
                    Os = HostOs.Linux,
                    HomeDirectory = root,
                };

                var paths = new StoragePaths(platform);
                paths.EnsureCreated();

                Assert.IsTrue(Directory.Exists(paths.ConfigDir));
                Assert.IsTrue(Directory.Exists(paths.LogsDir));
                Assert.IsTrue(Directory.Exists(paths.SkinsDir));
                Assert.IsTrue(Directory.Exists(paths.CacheDir));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
