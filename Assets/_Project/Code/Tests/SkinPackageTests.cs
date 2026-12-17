using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using DeniaMd.Theme;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>皮肤压缩包安装：清单发现、顶层目录剥离、非法路径过滤。</summary>
    public sealed class SkinPackageTests
    {
        private string _work;
        private string _skinsRoot;

        [SetUp]
        public void SetUp()
        {
            _work = Path.Combine(Path.GetTempPath(), "denia-skin-test-" + Guid.NewGuid().ToString("N"));
            _skinsRoot = Path.Combine(_work, "skins");
            Directory.CreateDirectory(_skinsRoot);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_work, true); } catch { /* 清理失败不影响结论 */ }
        }

        private string MakeZip(string fileName, Action<ZipArchive> fill)
        {
            var path = Path.Combine(_work, fileName);
            using (var fs = File.Create(path))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                fill(zip);
            return path;
        }

        private static void AddEntry(ZipArchive zip, string name, byte[] bytes)
        {
            var entry = zip.CreateEntry(name);
            using (var s = entry.Open()) s.Write(bytes, 0, bytes.Length);
        }

        [Test]
        public void 安装带顶层目录的皮肤包()
        {
            var zipPath = MakeZip("my-skin.zip", zip =>
            {
                var manifest = "{\"schemaVersion\":1,\"meta\":{\"id\":\"my-skin\",\"name\":\"测试皮肤\"},\"palette\":{\"bgMain\":\"#FFFFFF\"}}";
                AddEntry(zip, "my-skin/skin.json", Encoding.UTF8.GetBytes(manifest));
                AddEntry(zip, "my-skin/hero.png", new byte[] { 1, 2, 3 });
                AddEntry(zip, "my-skin/pane_deco.png", new byte[] { 4, 5, 6 });
                AddEntry(zip, "../evil.txt", Encoding.UTF8.GetBytes("bad"));
            });

            var result = SkinPackage.Install(zipPath, _skinsRoot);
            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual("my-skin", result.SkinId);
            Assert.AreEqual("测试皮肤", result.SkinName);

            var dir = Path.Combine(_skinsRoot, "my-skin");
            Assert.IsTrue(File.Exists(Path.Combine(dir, "skin.json")));
            Assert.IsTrue(File.Exists(Path.Combine(dir, "hero.png")));
            Assert.IsTrue(File.Exists(Path.Combine(dir, "pane_deco.png")));
            Assert.IsFalse(File.Exists(Path.Combine(_skinsRoot, "evil.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(_work, "evil.txt")));
        }

        [Test]
        public void 覆盖安装同id皮肤()
        {
            var first = MakeZip("first.zip", zip =>
                AddEntry(zip, "skin.json", Encoding.UTF8.GetBytes(
                    "{\"meta\":{\"id\":\"dup\",\"name\":\"旧\"},\"palette\":{}}")));
            var second = MakeZip("second.zip", zip =>
            {
                AddEntry(zip, "skin.json", Encoding.UTF8.GetBytes(
                    "{\"meta\":{\"id\":\"dup\",\"name\":\"新\"},\"palette\":{}}"));
                AddEntry(zip, "sticker.png", new byte[] { 7 });
            });

            Assert.IsTrue(SkinPackage.Install(first, _skinsRoot).Success);
            var result = SkinPackage.Install(second, _skinsRoot);
            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual("新", result.SkinName);
            Assert.IsTrue(File.Exists(Path.Combine(_skinsRoot, "dup", "sticker.png")));

            var dirs = Directory.GetDirectories(_skinsRoot);
            Assert.AreEqual(1, dirs.Length, "覆盖安装不应残留临时目录或旧目录");
        }

        [Test]
        public void 非皮肤压缩包被拒绝()
        {
            var badZip = MakeZip("bad.zip", zip =>
                AddEntry(zip, "readme.txt", Encoding.UTF8.GetBytes("hello")));
            var result = SkinPackage.Install(badZip, _skinsRoot);
            Assert.IsFalse(result.Success);
            Assert.AreEqual(0, Directory.GetDirectories(_skinsRoot).Length);
        }
    }
}
