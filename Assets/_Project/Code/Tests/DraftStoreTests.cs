using System;
using System.IO;
using DeniaMd.Document;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>草稿存储用例：往返、特殊字符、损坏兜底、过期判断、按文档隔离、淘汰。</summary>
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

        private static DraftRecord Rec(string path, string text, int cursor = 0) => new DraftRecord
        {
            originalPath = path,
            text = text,
            encodingName = "utf-8",
            cursor = cursor,
        };

        [Test]
        public void 写入后能读回()
        {
            Assert.IsTrue(_store.Save(Rec("C:/docs/a.md", "# 标题\n正文", 5)));

            var loaded = _store.TryLoad("C:/docs/a.md");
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
            _store.Save(Rec("C:/docs/t.md", tricky));

            Assert.AreEqual(tricky, _store.TryLoad("C:/docs/t.md").text);
        }

        [Test]
        public void 没有草稿时返回空()
        {
            Assert.AreEqual(0, _store.Count);
            Assert.IsNull(_store.TryLoad("C:/docs/none.md"));
            Assert.IsNull(_store.TryLoadNewest());
        }

        [Test]
        public void 损坏的JSON不抛异常()
        {
            _store.Save(Rec("C:/docs/bad.md", "正常内容"));

            // 把目录里唯一的草稿改成非法 JSON
            foreach (var f in Directory.GetFiles(Path.Combine(_dir, "drafts"), "*.json"))
                File.WriteAllText(f, "{ 这不是合法 JSON");

            Assert.IsNull(_store.TryLoad("C:/docs/bad.md"));
            Assert.IsNull(_store.TryLoadNewest(), "损坏的不能挡住启动");
        }

        [Test]
        public void 空正文视为无草稿()
        {
            _store.Save(Rec("C:/docs/empty.md", ""));
            Assert.IsNull(_store.TryLoad("C:/docs/empty.md"));
        }

        [Test]
        public void 清空后不再有草稿()
        {
            _store.Save(Rec("C:/docs/c.md", "x"));
            Assert.AreEqual(1, _store.Count);

            _store.Clear("C:/docs/c.md");
            Assert.AreEqual(0, _store.Count);
            Assert.IsNull(_store.TryLoad("C:/docs/c.md"));
        }

        [Test]
        public void 重复写入覆盖旧草稿()
        {
            _store.Save(Rec("C:/docs/d.md", "第一版"));
            _store.Save(Rec("C:/docs/d.md", "第二版"));
            Assert.AreEqual("第二版", _store.TryLoad("C:/docs/d.md").text);
            Assert.AreEqual(1, _store.Count, "同一文档只应有一份草稿");
        }

        // ---- 多标签之后新增：按文档隔离 ----

        [Test]
        public void 不同文档的草稿互不覆盖()
        {
            _store.Save(Rec("C:/docs/a.md", "A 的内容"));
            _store.Save(Rec("C:/docs/b.md", "B 的内容"));

            Assert.AreEqual("A 的内容", _store.TryLoad("C:/docs/a.md").text);
            Assert.AreEqual("B 的内容", _store.TryLoad("C:/docs/b.md").text);
            Assert.AreEqual(2, _store.Count);
        }

        [Test]
        public void 路径大小写不敏感()
        {
            _store.Save(Rec("C:/Docs/A.md", "内容"));
            Assert.IsNotNull(_store.TryLoad("c:/docs/a.md"), "Windows 上大小写不应影响匹配");
        }

        [Test]
        public void 未命名文档只有一份()
        {
            _store.Save(Rec(null, "未命名一"));
            _store.Save(Rec(null, "未命名二"));

            Assert.AreEqual("未命名二", _store.TryLoad(null).text);
            Assert.AreEqual(1, _store.Count);
        }

        [Test]
        public void 取最新的一份()
        {
            _store.Save(Rec("C:/docs/old.md", "旧的"));
            System.Threading.Thread.Sleep(15);
            _store.Save(Rec("C:/docs/new.md", "新的"));

            var newest = _store.TryLoadNewest();
            Assert.IsNotNull(newest);
            Assert.AreEqual("C:/docs/new.md", newest.originalPath);
        }

        [Test]
        public void 超出上限淘汰最旧的()
        {
            for (var i = 0; i < DraftStore.Capacity + 3; i++)
            {
                _store.Save(Rec($"C:/docs/{i}.md", "内容" + i));
                System.Threading.Thread.Sleep(5);
            }

            Assert.LessOrEqual(_store.Count, DraftStore.Capacity);
            Assert.IsNull(_store.TryLoad("C:/docs/0.md"), "最旧的应被淘汰");
            Assert.IsNotNull(_store.TryLoad($"C:/docs/{DraftStore.Capacity + 2}.md"), "最新的必须还在");
        }

        // ---- 过期判断 ----

        [Test]
        public void 新文档草稿永不过期()
        {
            Assert.IsFalse(DraftStore.IsStale(new DraftRecord { text = "x", originalPath = null }));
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
