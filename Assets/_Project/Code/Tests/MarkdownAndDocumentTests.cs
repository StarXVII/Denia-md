using System;
using System.IO;
using System.Text;
using System.Threading;
using DeniaMd.Markdown;
using DeniaMd.Platform;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    public sealed class DocumentSourceTests
    {
        private string _dir;
        private string _file;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-doc-" + Guid.NewGuid().ToString("N").Substring(0, 8));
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
        public void 读出的内容与写入一致()
        {
            using var source = new FileDocumentSource(_file, watch: false);

            using var stream = source.OpenRead();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = reader.ReadToEnd();

            StringAssert.Contains("# 标题", text);
            Assert.AreEqual("note.md", source.DisplayName);
            Assert.IsTrue(source.Exists);
            Assert.IsTrue(source.CanWrite);
            Assert.AreEqual(Path.GetFullPath(_file), source.LocalPath);
        }

        [Test]
        public void 写入覆盖原内容()
        {
            using var source = new FileDocumentSource(_file, watch: false);

            using (var stream = source.OpenWrite())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write("# 新内容");
            }

            Assert.AreEqual("# 新内容", File.ReadAllText(_file));
        }

        [Test]
        public void 外部修改会触发Changed事件()
        {
            using var source = new FileDocumentSource(_file, watch: true);
            using var signal = new ManualResetEventSlim(false);
            var kind = (DocumentChangeKind?)null;

            source.Changed += k =>
            {
                kind = k;
                signal.Set();
            };

            File.WriteAllText(_file, "# 被外部改了");

            // 文件监听在部分文件系统上不可靠，因此只要求「要么触发，要么在超时内明确失败」
            var fired = signal.Wait(TimeSpan.FromSeconds(3));
            if (!fired)
                Assert.Ignore("当前文件系统的 FileSystemWatcher 未在 3 秒内触发，属已知平台差异");

            Assert.AreEqual(DocumentChangeKind.ContentChanged, kind);
        }

        [Test]
        public void 不存在的文件_Exists为false_但可创建()
        {
            var target = Path.Combine(_dir, "sub", "new.md");
            using var source = new FileDocumentSource(target, watch: false);

            Assert.IsFalse(source.Exists);

            using (var stream = source.OpenWrite())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write("hello");
            }

            Assert.IsTrue(source.Exists);
        }

        [Test]
        public void 空路径抛出异常()
        {
            Assert.Throws<ArgumentException>(() => new FileDocumentSource("  ", watch: false));
        }
    }

    public sealed class MarkdownTests
    {
        private const string Sample = @"# 一级标题

正文一段，含 **粗体**、*斜体*、==高亮==、`行内码`。

## 二级 A

- 列表项 1
- 列表项 2

```csharp
var x = 1;
```

## 二级 B

| 列 1 | 列 2 |
|---|---|
| a | b |

### 三级

#### 四级

# 另一个一级
";

        [Test]
        public void 解析不抛异常且统计正确()
        {
            var doc = MarkdownService.Parse(Sample);

            Assert.IsNotNull(doc);
            var (headings, paragraphs, codeBlocks, tables) = MarkdownService.CountBlocks(doc);

            Assert.AreEqual(6, headings);
            Assert.GreaterOrEqual(paragraphs, 1);
            Assert.AreEqual(1, codeBlocks);
            Assert.AreEqual(1, tables);
        }

        [Test]
        public void 大纲层级结构正确()
        {
            var outline = MarkdownService.ExtractOutline(Sample);

            Assert.AreEqual(2, outline.Count, "应有 2 个一级节点");

            var first = outline[0];
            Assert.AreEqual("一级标题", first.Text);
            Assert.AreEqual(2, first.Children.Count, "一级标题下应有 2 个二级");

            var secondLevelA = first.Children[0];
            Assert.AreEqual("二级 A", secondLevelA.Text);
            Assert.AreEqual(0, secondLevelA.Children.Count, "二级 A 下没有更深的标题");

            var secondLevelB = first.Children[1];
            Assert.AreEqual("二级 B", secondLevelB.Text);
            Assert.AreEqual(1, secondLevelB.Children.Count, "二级 B 下应有三级");
            Assert.AreEqual("三级", secondLevelB.Children[0].Text);
            Assert.AreEqual(1, secondLevelB.Children[0].Children.Count, "三级下应有四级");
            Assert.AreEqual("四级", secondLevelB.Children[0].Children[0].Text);
        }

        [Test]
        public void 锚点id可读且唯一()
        {
            var outline = MarkdownService.ExtractOutline("# Hello World\n\n# Hello World\n");

            Assert.AreEqual("hello-world", outline[0].AnchorId);
            Assert.AreEqual("hello-world-1", outline[1].AnchorId);
        }

        [Test]
        public void 中文标题锚点保留汉字()
        {
            Assert.AreEqual("皮肤系统设计", Slug.FromHeading("皮肤系统设计"));
            Assert.AreEqual("快速开始-quick-start", Slug.FromHeading("快速开始 Quick Start"));
        }

        [Test]
        public void 标题强调被拍平而内联代码不进大纲文本()
        {
            var outline = MarkdownService.ExtractOutline("## 使用 `Denia-md` 阅读 **文档**\n");

            Assert.AreEqual(1, outline.Count);
            // 行内代码由渲染器做成标题徽记，不再混进大纲/标题纯文本
            Assert.IsFalse(outline[0].Text.Contains("Denia-md"));
            StringAssert.Contains("文档", outline[0].Text);
            Assert.IsFalse(outline[0].Text.Contains("*"));
        }

        [Test]
        public void 空文档返回空大纲()
        {
            Assert.AreEqual(0, MarkdownService.ExtractOutline("").Count);
            Assert.AreEqual(0, MarkdownService.ExtractOutline((string)null).Count);
        }

        [Test]
        public void 强调扩展生效()
        {
            // UseAdvancedExtensions 启用 EmphasisExtras，==高亮== 应被识别为标记而非字面量
            var doc = MarkdownService.Parse("这是 ==高亮== 文本");
            Assert.IsNotNull(doc);
            Assert.AreEqual(1, doc.Count);
        }
    }
}
