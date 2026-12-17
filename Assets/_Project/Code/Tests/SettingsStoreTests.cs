using System;
using System.IO;
using System.Text;
using DeniaMd.Settings;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>设置读写：往返、默认值、损坏兜底、相对路径。</summary>
    public sealed class SettingsStoreTests
    {
        private string _dir;
        private SettingsStore _store;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-settings-test-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _store = new SettingsStore(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { /* 清理失败不影响结论 */ }
        }

        [Test]
        public void 没有文件时用默认值()
        {
            Assert.IsFalse(_store.Load());
            Assert.IsNotNull(_store.Current);
            Assert.IsNotNull(_store.Current.profile);
            Assert.AreEqual(1, _store.Current.version);
            Assert.AreEqual(string.Empty, _store.Current.profile.displayName);
        }

        [Test]
        public void 保存后能读回()
        {
            _store.Current.profile.displayName = "小娅";
            _store.Current.profile.signature = "今天也要好好读书";
            _store.Current.profile.avatarFile = "assets/avatar.png";
            Assert.IsTrue(_store.Save());

            var reloaded = new SettingsStore(_dir);
            Assert.IsTrue(reloaded.Load());
            Assert.AreEqual("小娅", reloaded.Current.profile.displayName);
            Assert.AreEqual("今天也要好好读书", reloaded.Current.profile.signature);
            Assert.AreEqual("assets/avatar.png", reloaded.Current.profile.avatarFile);
        }

        [Test]
        public void 损坏的JSON不抛异常()
        {
            File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ 这不是合法 JSON", new UTF8Encoding(false));

            Assert.IsFalse(_store.Load());
            Assert.IsNotNull(_store.Current.profile, "损坏也要给出可用的默认对象");
        }

        [Test]
        public void 空文件不抛异常()
        {
            File.WriteAllText(Path.Combine(_dir, "settings.json"), string.Empty);
            Assert.IsFalse(_store.Load());
            Assert.AreEqual(string.Empty, _store.Current.profile.displayName);
        }

        [Test]
        public void 缺字段时补默认值()
        {
            // 只有 version，没有 profile —— 老版本设置文件的典型形态
            File.WriteAllText(Path.Combine(_dir, "settings.json"), "{\"version\":1}");

            Assert.IsTrue(_store.Load());
            Assert.IsNotNull(_store.Current.profile);
        }

        [Test]
        public void 头像路径存相对形式()
        {
            _store.Current.profile.avatarFile = "assets/avatar.png";
            _store.Save();

            var json = File.ReadAllText(Path.Combine(_dir, "settings.json"));
            StringAssert.DoesNotContain(_dir, json, "不能把绝对路径写进去，换机器就失效了");
            StringAssert.Contains("assets/avatar.png", json);
        }

        [Test]
        public void 没有自定义头像时返回空贴图()
        {
            Assert.IsNull(_store.LoadAvatarTexture());
        }

        [Test]
        public void 头像文件缺失时返回空贴图()
        {
            _store.Current.profile.avatarFile = "assets/不存在.png";
            Assert.IsNull(_store.LoadAvatarTexture(), "文件没了不能让启动炸掉");
        }

        [Test]
        public void 编辑器偏好默认值与往返()
        {
            Assert.IsFalse(_store.Load());
            Assert.AreEqual(1.7f, _store.Current.editor.lineSpacing, 1e-4);
            Assert.AreEqual(30, _store.Current.editor.autoSaveSeconds);
            Assert.AreEqual("read", _store.Current.editor.defaultMode);
            Assert.AreEqual(4, _store.Current.editor.tabWidth);

            _store.Current.editor.lineSpacing = 2.1f;
            _store.Current.editor.autoSaveSeconds = 0;
            _store.Current.editor.defaultMode = "split";
            _store.Current.editor.tabWidth = 8;
            Assert.IsTrue(_store.Save());

            var again = new SettingsStore(_dir);
            Assert.IsTrue(again.Load());
            Assert.AreEqual(2.1f, again.Current.editor.lineSpacing, 1e-4);
            Assert.AreEqual(0, again.Current.editor.autoSaveSeconds);
            Assert.AreEqual("split", again.Current.editor.defaultMode);
            Assert.AreEqual(8, again.Current.editor.tabWidth);
        }

        [Test]
        public void 旧版设置缺editor节时补默认()
        {
            File.WriteAllText(Path.Combine(_dir, "settings.json"),
                "{\"version\":1,\"profile\":{\"displayName\":\"A\"}}", new UTF8Encoding(false));

            Assert.IsTrue(_store.Load());
            Assert.IsNotNull(_store.Current.editor);
            Assert.AreEqual(1.7f, _store.Current.editor.lineSpacing, 1e-4);
            Assert.AreEqual(30, _store.Current.editor.autoSaveSeconds);
            Assert.AreEqual("read", _store.Current.editor.defaultMode);
            Assert.AreEqual(4, _store.Current.editor.tabWidth);
            Assert.IsNotNull(_store.Current.file);
            Assert.AreEqual("last", _store.Current.file.startup);
            Assert.AreEqual(8, _store.Current.file.recentLimit);
            Assert.AreEqual("auto", _store.Current.file.defaultEncoding);
            Assert.IsNotNull(_store.Current.appearance);
            Assert.AreEqual(string.Empty, _store.Current.appearance.heroFile);
        }

        [Test]
        public void 封面图偏好往返()
        {
            Assert.IsFalse(_store.Load());
            Assert.AreEqual(string.Empty, _store.Current.appearance.heroFile);
            Assert.IsNull(_store.LoadHeroTexture());

            _store.Current.appearance.heroFile = "assets/hero.png";
            Assert.IsTrue(_store.Save());

            var again = new SettingsStore(_dir);
            Assert.IsTrue(again.Load());
            Assert.AreEqual("assets/hero.png", again.Current.appearance.heroFile);
            Assert.IsNull(again.LoadHeroTexture(), "文件不存在时回退皮肤，不能崩");
        }

        [Test]
        public void 外观偏好往返()
        {
            Assert.IsFalse(_store.Load());
            Assert.AreEqual(string.Empty, _store.Current.appearance.skinId);
            Assert.AreEqual(100, _store.Current.appearance.fontSize);
            Assert.IsFalse(_store.Current.appearance.reduceMotion);
            Assert.AreEqual(string.Empty, _store.Current.appearance.windowBgFile);
            Assert.AreEqual(string.Empty, _store.Current.appearance.paneDecoFile);

            _store.Current.appearance.skinId = "ink-night";
            _store.Current.appearance.fontSize = 130;
            _store.Current.appearance.reduceMotion = true;
            _store.Current.appearance.windowBgFile = "assets/window_bg.png";
            _store.Current.appearance.paneDecoFile = "assets/pane_deco.png";
            Assert.IsTrue(_store.Save());

            var again = new SettingsStore(_dir);
            Assert.IsTrue(again.Load());
            Assert.AreEqual("ink-night", again.Current.appearance.skinId);
            Assert.AreEqual(130, again.Current.appearance.fontSize);
            Assert.IsTrue(again.Current.appearance.reduceMotion);
            Assert.AreEqual("assets/window_bg.png", again.Current.appearance.windowBgFile);
            Assert.AreEqual("assets/pane_deco.png", again.Current.appearance.paneDecoFile);
        }

        [Test]
        public void 封面图可导入并读回()
        {
            // 1x1 PNG；测试程序集没引 ImageConversion，直接落字节
            var srcPath = Path.Combine(_dir, "pick.png");
            File.WriteAllBytes(srcPath, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));

            Assert.IsNull(_store.ImportHeroImage(Path.Combine(_dir, "missing.png")));

            var relative = _store.ImportHeroImage(srcPath);
            Assert.AreEqual("assets/hero.png", relative);
            _store.Current.appearance.heroFile = relative;
            Assert.IsTrue(_store.Save());

            var again = new SettingsStore(_dir);
            Assert.IsTrue(again.Load());
            var tex = again.LoadHeroTexture();
            Assert.IsNotNull(tex);
            Assert.AreEqual(1, tex.width);
            Assert.AreEqual(1, tex.height);
            UnityEngine.Object.DestroyImmediate(tex);
        }

        [Test]
        public void 文件偏好往返()
        {
            _store.Current.file.startup = "file";
            _store.Current.file.startupFile = "D:/docs/readme.md";
            _store.Current.file.recentLimit = 4;
            _store.Current.file.defaultEncoding = "utf-16";
            Assert.IsTrue(_store.Save());

            var again = new SettingsStore(_dir);
            Assert.IsTrue(again.Load());
            Assert.AreEqual("file", again.Current.file.startup);
            Assert.AreEqual("D:/docs/readme.md", again.Current.file.startupFile);
            Assert.AreEqual(4, again.Current.file.recentLimit);
            Assert.AreEqual("utf-16", again.Current.file.defaultEncoding);
        }
    }
}
