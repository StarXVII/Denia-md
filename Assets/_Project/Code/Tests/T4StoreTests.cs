using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DeniaMd.Document;
using DeniaMd.Platform;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>T4-03 最近打开：落盘、去重、容量、脏数据容错。</summary>
    public sealed class RecentStoreTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-recent-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void 移出记录只删那一条_且落盘后不再出现()
        {
            var store = new RecentStore(_dir);
            var list = new List<RecentEntry>();
            RecentStore.Touch(list, @"C://docs//a.md", "a.md", 3000);
            RecentStore.Touch(list, @"C://docs//b.md", "b.md", 2000);
            RecentStore.Touch(list, @"C://docs//c.md", "c.md", 1000);

            Assert.IsTrue(RecentStore.Forget(list, @"C://docs//b.md"));
            Assert.AreEqual(2, list.Count);
            Assert.IsNull(RecentStore.Find(list, @"C://docs//b.md"));

            Assert.IsTrue(store.Save(list));
            var loaded = store.Load();
            Assert.AreEqual(2, loaded.Count);
            // Touch 是「插到最前」，落盘顺序会是 c、a；这里只关心「留下的正好是这两条」
            CollectionAssert.AreEquivalent(new[] { @"C://docs//a.md", @"C://docs//c.md" },
                loaded.ConvertAll(e => e.path));
        }

        [Test]
        public void 移出不存在的记录返回false_不误删别的()
        {
            var list = new List<RecentEntry>();
            RecentStore.Touch(list, @"C://docs//a.md", "a.md", 1000);

            Assert.IsFalse(RecentStore.Forget(list, @"C://docs//missing.md"));
            Assert.IsFalse(RecentStore.Forget(list, null));
            Assert.AreEqual(1, list.Count);
        }

        [Test]
        public void 保存后能原样读回()
        {
            var store = new RecentStore(_dir);
            var list = new List<RecentEntry>();
            RecentStore.Touch(list, @"C:\docs\a.md", "a.md", 1000);
            RecentStore.SetProgress(list, @"C:\docs\a.md", 0.42f);

            Assert.IsTrue(store.Save(list));

            var loaded = store.Load();
            Assert.AreEqual(1, loaded.Count);
            Assert.AreEqual(@"C:\docs\a.md", loaded[0].path);
            Assert.AreEqual("a.md", loaded[0].title);
            Assert.AreEqual(1000, loaded[0].openedAtUtcTicks);
            Assert.AreEqual(0.42f, loaded[0].progress, 0.0001f);
        }

        [Test]
        public void 置顶去重_同一路径不会出现两条()
        {
            var list = new List<RecentEntry>();
            RecentStore.Touch(list, @"C:\a.md", "a.md", 1);
            RecentStore.Touch(list, @"C:\b.md", "b.md", 2);
            RecentStore.Touch(list, @"C:\a.md", "a.md", 3);

            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(@"C:\a.md", list[0].path, "再次打开应置顶");
            Assert.AreEqual(3, list[0].openedAtUtcTicks, "时间戳应更新");
        }

        [Test]
        public void 路径大小写不同视为同一条()
        {
            var list = new List<RecentEntry>();
            RecentStore.Touch(list, @"C:\Docs\A.md", "A.md", 1);
            RecentStore.Touch(list, @"c:\docs\a.md", "a.md", 2);

            Assert.AreEqual(1, list.Count);
        }

        [Test]
        public void 超出容量只留最新的二十条()
        {
            var list = new List<RecentEntry>();
            for (var i = 0; i < RecentStore.Capacity + 5; i++)
                RecentStore.Touch(list, $@"C:\doc{i}.md", $"doc{i}.md", i);

            Assert.AreEqual(RecentStore.Capacity, list.Count);
            Assert.AreEqual($@"C:\doc{RecentStore.Capacity + 4}.md", list[0].path, "最新的在最前");
            Assert.IsFalse(list.Exists(e => e.path == @"C:\doc0.md"), "最旧的应被挤掉");
        }

        [Test]
        public void 进度被夹在0到1之间()
        {
            var list = new List<RecentEntry>();
            RecentStore.Touch(list, @"C:\a.md", "a.md", 1);

            RecentStore.SetProgress(list, @"C:\a.md", 5f);
            Assert.AreEqual(1f, list[0].progress, 0.0001f);

            RecentStore.SetProgress(list, @"C:\a.md", -1f);
            Assert.AreEqual(0f, list[0].progress, 0.0001f);
        }

        [Test]
        public void 更新不存在的条目被忽略()
        {
            var list = new List<RecentEntry>();
            RecentStore.SetProgress(list, @"C:\nope.md", 0.5f);
            Assert.AreEqual(0, list.Count);
        }

        [Test]
        public void 脏数据不会抛异常()
        {
            File.WriteAllText(Path.Combine(_dir, "recent.json"), "{ 这不是 JSON", new UTF8Encoding(false));

            var store = new RecentStore(_dir);
            var loaded = store.Load();

            Assert.IsNotNull(loaded);
            Assert.AreEqual(0, loaded.Count);
        }

        [Test]
        public void 空路径条目在读取时被丢弃()
        {
            File.WriteAllText(Path.Combine(_dir, "recent.json"),
                "{\"entries\":[{\"path\":\"\",\"title\":\"x\"},{\"path\":\"C:\\\\ok.md\"}]}",
                new UTF8Encoding(false));

            var loaded = new RecentStore(_dir).Load();

            Assert.AreEqual(1, loaded.Count);
            Assert.AreEqual(@"C:\ok.md", loaded[0].path);
        }

        [Test]
        public void 说明文字带时间与进度()
        {
            var entry = new RecentEntry
            {
                path = @"C:\a.md",
                title = "a.md",
                openedAtUtcTicks = new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Utc).Ticks,
                progress = 0.5f,
            };

            var text = RecentStore.Describe(entry);
            StringAssert.Contains("a.md", text);
            StringAssert.Contains("50%", text);
        }
    }

    /// <summary>T4-08 会话：往返、版本校验、窗口可见性判定。</summary>
    public sealed class SessionStoreTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-session-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void 保存后能原样读回()
        {
            var store = new SessionStore(_dir);
            var record = new SessionRecord
            {
                windowX = 120,
                windowY = 80,
                windowWidth = 1440,
                windowHeight = 900,
                maximized = false,
                leftBarWidth = 300,
                mode = 2,
                zoom = 1.25f,
                paths = new[] { @"C:\a.md", @"C:\b.md" },
                scrolls = new[] { 12.5f, 0f },
                activeIndex = 1,
            };

            Assert.IsTrue(store.Save(record));

            var loaded = store.Load();
            Assert.IsNotNull(loaded);
            Assert.AreEqual(120, loaded.windowX);
            Assert.AreEqual(1440, loaded.windowWidth);
            Assert.AreEqual(300f, loaded.leftBarWidth, 0.001f);
            Assert.AreEqual(2, loaded.mode);
            Assert.AreEqual(2, loaded.paths.Length);
            Assert.AreEqual(@"C:\b.md", loaded.paths[1]);
            Assert.AreEqual(12.5f, loaded.scrolls[0], 0.001f);
            Assert.AreEqual(1, loaded.activeIndex);
        }

        [Test]
        public void 没有会话文件时返回空()
        {
            Assert.IsNull(new SessionStore(_dir).Load());
        }

        [Test]
        public void 版本不匹配的会话被丢弃()
        {
            File.WriteAllText(Path.Combine(_dir, "session.json"),
                "{\"version\":999,\"paths\":[\"C:\\\\a.md\"]}", new UTF8Encoding(false));

            Assert.IsNull(new SessionStore(_dir).Load());
        }

        [Test]
        public void 窗口栈里的错误数据不抛异常()
        {
            File.WriteAllText(Path.Combine(_dir, "session.json"), "null", new UTF8Encoding(false));
            Assert.IsNull(new SessionStore(_dir).Load());
        }

        [Test]
        public void 完全在屏幕内的窗口判定为可见()
        {
            Assert.IsTrue(SessionStore.IsOnScreen(100, 100, 800, 600, 1, _ => (0, 0, 1920, 1080)));
        }

        [Test]
        public void 完全在屏幕外的窗口判定为不可见()
        {
            Assert.IsFalse(SessionStore.IsOnScreen(3000, 2000, 800, 600, 1, _ => (0, 0, 1920, 1080)));
        }

        [Test]
        public void 只露出二十像素不算可见()
        {
            // 右下角只探出 20px，用户根本够不到
            Assert.IsFalse(SessionStore.IsOnScreen(1900, 200, 800, 600, 1, _ => (0, 0, 1920, 1080)));
        }

        [Test]
        public void 落在第二块屏幕上也算可见()
        {
            Assert.IsTrue(SessionStore.IsOnScreen(2000, 100, 800, 600, 2,
                i => i == 0 ? (0, 0, 1920, 1080) : (1920, 0, 1920, 1080)));
        }

        [Test]
        public void 尺寸非法的窗口判定为不可见()
        {
            Assert.IsFalse(SessionStore.IsOnScreen(0, 0, 0, 600, 1, _ => (0, 0, 1920, 1080)));
        }
    }

    /// <summary>T4-01 / T4-05 支撑：文档源读写与「外部改过没有」的指纹。</summary>
    public sealed class DocumentSourceT4Tests
    {
        private string _dir;
        private string _file;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-t4-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_dir);
            _file = Path.Combine(_dir, "note.md");
            File.WriteAllText(_file, "# 标题\n正文", new UTF8Encoding(false));
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void 经文档源读写_内容一致()
        {
            using (var source = new FileDocumentSource(_file, watch: false))
            {
                using (var stream = source.OpenWrite())
                    TextFileReader.WriteAll(stream, "# 改过了", new UTF8Encoding(false));
            }

            using (var source = new FileDocumentSource(_file, watch: false))
            using (var stream = source.OpenRead())
            {
                var text = TextFileReader.ReadAll(stream, null, out _);
                Assert.AreEqual("# 改过了", text);
            }
        }

        [Test]
        public void 指纹在文件未变时稳定_改动后变化()
        {
            var before = DocumentTab.StampOf(_file);
            Assert.AreEqual(before, DocumentTab.StampOf(_file), "没动过就应该一样");

            File.WriteAllText(_file, "# 标题\n正文\n外加一行", new UTF8Encoding(false));
            var after = DocumentTab.StampOf(_file);

            Assert.AreNotEqual(before, after);
        }

        [Test]
        public void 不存在的文件指纹为零()
        {
            Assert.AreEqual(0L, DocumentTab.StampOf(Path.Combine(_dir, "nope.md")));
        }

        [Test]
        public void 外部变更标记取一次就清空()
        {
            var tab = new DocumentTab();
            tab.NoteExternalChange();

            Assert.IsTrue(tab.TakeExternalChange(), "置位后第一次取应为真");
            Assert.IsFalse(tab.TakeExternalChange(), "取过就该清零");
        }

        [Test]
        public void 绑定文档源时记录磁盘指纹()
        {
            var tab = new DocumentTab();
            tab.Model.Load(_file, "x", new UTF8Encoding(false));

            using (var source = new FileDocumentSource(_file, watch: false))
            {
                tab.BindSource(source);
                Assert.AreNotEqual(0L, tab.DiskStamp);
            }
        }
    }
}
