using System;
using System.IO;
using DeniaMd.Document;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>草稿存储用例：往返、特殊字符、损坏兜底、过期判断。</summary>
    public sealed class DraftStoreTests
    {
        private string _dir;
        private DraftStore _store;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-draft-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _store = new DraftStore(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { /* 清理失败不影响结论 */ }
        }

        [Test]
        public void 写入后能读回()
        {
            Assert.IsTrue(_store.Save(new DraftRecord
            {
                originalPath = "C:/docs/a.md",
                text = "# 标题\n正文",
                encodingName = "utf-8",
                cursor = 5,
            }));

            var loaded = _store.TryLoad();
            Assert.IsNotNull(loaded);
            Assert.AreEqual("# 标题\n正文", loaded.text);
            Assert.AreEqual("C:/docs/a.md", loaded.originalPath);
            Assert.AreEqual(5, loaded.cursor);
            Assert.Greater(loaded.savedAtUtcTicks, 0);
        }

        [Test]
        public void 特殊字符不丢()
        {
            // 引号、反斜杠、换行、制表符、emoji —— JsonUtility 必须正确转义
            const string tricky = "引号\"单引号'反斜杠\\换行\n制表\t结尾";
            _store.Save(new DraftRecord { text = tricky, originalPath = null });

            Assert.AreEqual(tricky, _store.TryLoad().text);
        }

        [Test]
        public void 没有草稿时返回空()
        {
            Assert.IsFalse(_store.Exists);
            Assert.IsNull(_store.TryLoad());
        }

        [Test]
        public void 损坏的JSON不抛异常()
        {
            File.WriteAllText(Path.Combine(_dir, "draft.json"), "{ 这不是合法 JSON");
            Assert.IsNull(_store.TryLoad());
        }

        [Test]
        public void 空正文视为无草稿()
        {
            _store.Save(new DraftRecord { text = "" });
            Assert.IsNull(_store.TryLoad());
        }

        [Test]
        public void 清空后不再有草稿()
        {
            _store.Save(new DraftRecord { text = "x" });
            Assert.IsTrue(_store.Exists);

            _store.Clear();
            Assert.IsFalse(_store.Exists);
            Assert.IsNull(_store.TryLoad());
        }

        [Test]
        public void 重复写入覆盖旧草稿()
        {
            _store.Save(new DraftRecord { text = "第一版" });
            _store.Save(new DraftRecord { text = "第二版" });
            Assert.AreEqual("第二版", _store.TryLoad().text);
        }

        [Test]
        public void 新文档草稿永不过期()
        {
            var record = new DraftRecord { text = "x", originalPath = null };
            Assert.IsFalse(DraftStore.IsStale(record));
        }

        [Test]
        public void 原文件更新后草稿过期()
        {
            var file = Path.Combine(_dir, "a.md");
            File.WriteAllText(file, "磁盘上的新内容");

            var record = new DraftRecord
            {
                text = "草稿内容",
                originalPath = file,
                savedAtUtcTicks = File.GetLastWriteTimeUtc(file).Ticks - TimeSpan.TicksPerMinute,
            };

            Assert.IsTrue(DraftStore.IsStale(record), "文件比草稿新，草稿应判过期");
        }

        [Test]
        public void 原文件比草稿旧时不过期()
        {
            var file = Path.Combine(_dir, "b.md");
            File.WriteAllText(file, "旧内容");

            var record = new DraftRecord
            {
                text = "草稿内容",
                originalPath = file,
                savedAtUtcTicks = File.GetLastWriteTimeUtc(file).Ticks + TimeSpan.TicksPerMinute,
            };

            Assert.IsFalse(DraftStore.IsStale(record));
        }

        [Test]
        public void 原文件已删除时草稿仍有效()
        {
            var record = new DraftRecord
            {
                text = "草稿",
                originalPath = Path.Combine(_dir, "已删除.md"),
            };
            Assert.IsFalse(DraftStore.IsStale(record), "文件没了更该保留草稿");
        }
    }
}
