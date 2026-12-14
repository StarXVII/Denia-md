using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DeniaMd.Document;
using DeniaMd.Markdown;
using DeniaMd.Theme;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Tests
{
    public sealed class ColorUtilTests
    {
        [Test]
        public void 解析十六进制()
        {
            Assert.IsTrue(ColorUtil.TryParse("#FF0000", out var c));
            Assert.AreEqual(1f, c.r, 0.01f);
            Assert.AreEqual(0f, c.g, 0.01f);
            Assert.AreEqual(1f, c.a, 0.01f);

            Assert.IsTrue(ColorUtil.TryParse("#00FF0080", out var withAlpha));
            Assert.AreEqual(0.5f, withAlpha.a, 0.01f);
        }

        [Test]
        public void 解析三位简写()
        {
            Assert.IsTrue(ColorUtil.TryParse("#F00", out var c));
            Assert.AreEqual(1f, c.r, 0.01f);
            Assert.AreEqual(0f, c.g, 0.01f);
        }

        [Test]
        public void 解析rgba()
        {
            Assert.IsTrue(ColorUtil.TryParse("rgba(25,25,24,0.35)", out var c));
            Assert.AreEqual(25f / 255f, c.r, 0.01f);
            Assert.AreEqual(0.35f, c.a, 0.01f);
        }

        [Test]
        public void 非法输入返回false且不抛异常()
        {
            Assert.IsFalse(ColorUtil.TryParse("not-a-color", out _));
            Assert.IsFalse(ColorUtil.TryParse("#GGGGGG", out _));
            Assert.IsFalse(ColorUtil.TryParse("", out _));
            Assert.IsFalse(ColorUtil.TryParse(null, out _));

            var fallback = Color.magenta;
            Assert.AreEqual(fallback, ColorUtil.Parse("nope", fallback));
        }

        [Test]
        public void 对比度计算符合WCAG()
        {
            var black = Color.black;
            var white = Color.white;

            Assert.AreEqual(21f, ColorUtil.ContrastRatio(black, white), 0.1f);
            Assert.AreEqual(1f, ColorUtil.ContrastRatio(black, black), 0.01f);
        }

        [Test]
        public void 富文本颜色格式为八位十六进制()
        {
            var s = ColorUtil.ToRichText(new Color32(0xE8, 0x6A, 0x5C, 0xFF));
            Assert.AreEqual("#E86A5CFF", s);
        }
    }

    public sealed class SkinTests
    {
        [Test]
        public void 默认皮肤令牌齐全且对比度达标()
        {
            var tokens = SkinTokens.FromManifest(SkinManifest.CreateDefault(), null);

            Assert.AreEqual(0, tokens.Warnings.Length, "默认皮肤不应有解析警告");
            Assert.GreaterOrEqual(ColorUtil.ContrastRatio(tokens.InkDark, tokens.BgMain), 4.5f);
            Assert.GreaterOrEqual(ColorUtil.ContrastRatio(tokens.InkDark, tokens.SurfaceLight), 4.5f);
            Assert.AreEqual(10, tokens.RadiusButton);
            Assert.AreEqual(13, tokens.RadiusAction);
            Assert.AreEqual(15, tokens.RadiusSegment);
            Assert.AreEqual(1f, tokens.StrokeHair, 0.001f);
        }

        [Test]
        public void 字号缩放只改字号不改调色盘()
        {
            var tokens = SkinTokens.Default;
            var scaled = tokens.Scaled(1.5f);

            Assert.AreEqual(Mathf.RoundToInt(tokens.BodySize * 1.5f), scaled.BodySize);
            Assert.AreEqual(Mathf.RoundToInt(tokens.H2 * 1.5f), scaled.H2);
            Assert.AreEqual(tokens.Accent, scaled.Accent);
            Assert.AreEqual(tokens.RadiusButton, scaled.RadiusButton);
            Assert.AreEqual(tokens.BodySize, SkinTokens.Default.BodySize, "缩放不应污染原令牌");
        }

        [Test]
        public void 缺字段的旧皮肤能加载并回退默认值()
        {
            const string partial = "{ \"meta\": { \"id\": \"tiny\" }, \"palette\": { \"accent\": \"#123456\" } }";

            var manifest = SkinManifest.FromJson(partial);
            var tokens = SkinTokens.FromManifest(manifest, null);

            Assert.AreEqual("tiny", manifest.meta.id);
            Assert.AreEqual("#F3E9DC", manifest.palette.bgMain, "缺失字段应保留默认值");
            Assert.IsTrue(ColorUtil.TryParse("#123456", out var accent));
            Assert.AreEqual(accent.r, tokens.Accent.r, 0.01f);
        }

        [Test]
        public void 非法色值只产生警告不崩溃()
        {
            const string broken = "{ \"palette\": { \"accent\": \"rgb-oops\" } }";

            var tokens = SkinTokens.FromManifest(SkinManifest.FromJson(broken), null);

            Assert.GreaterOrEqual(tokens.Warnings.Length, 1);
            Assert.IsTrue(ColorUtil.TryParse("#E86A5C", out var fallback));
            Assert.AreEqual(fallback.r, tokens.Accent.r, 0.01f, "应回退到默认强调色");
        }

        [Test]
        public void JSON往返一致()
        {
            var original = SkinManifest.CreateDefault();
            var json = original.ToJson();
            var restored = SkinManifest.FromJson(json);

            Assert.AreEqual(original.palette.accent, restored.palette.accent);
            Assert.AreEqual(original.typography.h1, restored.typography.h1);
            Assert.AreEqual(original.metrics.radius.pill, restored.metrics.radius.pill);
        }

        [Test]
        public void 校验器能识别低对比度皮肤()
        {
            var manifest = SkinManifest.CreateDefault();
            manifest.palette.inkDark = "#EEEEEE";   // 浅灰字配奶油底 → 看不清

            var issues = SkinValidator.Validate(manifest);

            Assert.IsTrue(SkinValidator.HasError(issues));
            Assert.IsTrue(issues.Exists(i => i.Message.Contains("对比度")));
        }

        [Test]
        public void 所有内置皮肤都通过校验()
        {
            var dir = Path.Combine(Application.streamingAssetsPath, "skins");
            if (!Directory.Exists(dir)) Assert.Ignore("找不到 StreamingAssets/skins");

            var files = Directory.GetFiles(dir, "*.json");
            Assert.Greater(files.Length, 0, "至少应有一套内置皮肤");

            foreach (var file in files)
            {
                var manifest = SkinManifest.FromJson(File.ReadAllText(file));
                var issues = SkinValidator.Validate(manifest);
                Assert.IsFalse(SkinValidator.HasError(issues),
                    Path.GetFileName(file) + " 未通过校验：\n" + SkinValidator.Format(issues));
            }
        }

        [Test]
        public void 校验器对默认皮肤通过()
        {
            var issues = SkinValidator.Validate(SkinManifest.CreateDefault());

            Assert.IsFalse(SkinValidator.HasError(issues), SkinValidator.Format(issues));
        }
    }

    public sealed class MarkdownRendererTests
    {
        private static MarkdownRenderer NewRenderer() => new MarkdownRenderer(SkinTokens.Default);

        [Test]
        public void 标题生成锚点且可定位()
        {
            var result = NewRenderer().Render("# 一级\n\n## 二级 A\n\n## 二级 A\n");

            Assert.AreEqual(3, result.HeadingCount);
            Assert.IsTrue(result.Anchors.ContainsKey("一级"));
            Assert.IsTrue(result.Anchors.ContainsKey("二级-a"));
            Assert.IsTrue(result.Anchors.ContainsKey("二级-a-1"), "同名标题应去重编号");
        }

        [Test]
        public void 重复段落各自成块_不会被块缓存搬走()
        {
            // 缓存开着时，两段完全相同的文字过去会命中同一个键：
            // 第二次命中把第一个实例的控件 RemoveFromHierarchy 搬过来，第一段就空了。
            // 键里带块在源码里的位置以后，两个实例各建一次。
            var renderer = new MarkdownRenderer(SkinTokens.Default, new MarkdownRenderOptions
            {
                Cache = new BlockCache(),
                InitialBlockBudget = 0,
            });
            var result = renderer.Render("# 标题\n\n## A\n\n重复内容重复内容。\n\n## B\n\n重复内容重复内容。\n");

            var paragraphs = result.Root.Query<Label>(className: "mm-md-p").ToList();
            Assert.AreEqual(2, paragraphs.Count, "两段相同的正文都应该在树上");
            Assert.AreEqual("重复内容重复内容。", paragraphs[0].text);
            Assert.AreEqual("重复内容重复内容。", paragraphs[1].text);
        }

        [Test]
        public void 大纲与渲染结果一致()
        {
            var result = NewRenderer().Render("# A\n\n## B\n\n### C\n");

            Assert.AreEqual(1, result.Outline.Count);
            Assert.AreEqual("A", result.Outline[0].Text);
            Assert.AreEqual("B", result.Outline[0].Children[0].Text);
            Assert.AreEqual("C", result.Outline[0].Children[0].Children[0].Text);
        }

        [Test]
        public void 行内强调与底色片()
        {
            var renderer = NewRenderer();
            var result = renderer.Render("普通 **粗体** *斜体* ==高亮== ~~删除~~ `代码`\n");

            var row = result.Root.Q(className: "mm-md-p");
            Assert.IsNotNull(row);

            var labels = row.Query<Label>().ToList();
            Assert.IsTrue(labels.Exists(l => l.text.Contains("<b>粗体</b>")));
            Assert.IsTrue(labels.Exists(l => l.text.Contains("<i>斜体</i>")));
            Assert.IsTrue(labels.Exists(l => l.text.Contains("<s>删除</s>")));

            var chip = labels.Find(l => l.text == "代码");
            Assert.IsNotNull(chip, "行内代码应是独立底色片");
            Assert.Greater(chip.style.backgroundColor.value.a, 0f);

            var hl = labels.Find(l => l.text == "高亮");
            Assert.IsNotNull(hl, "高亮应是独立底色片");
            Assert.Greater(hl.style.backgroundColor.value.a, 0f);
        }

        [Test]
        public void 尖括号被转义避免破坏富文本()
        {
            var result = NewRenderer().Render("比较 List<int> 与 Dictionary<string, int>\n");

            var label = result.Root.Q<Label>(className: "mm-md-p");
            // 每个 < 后面必须跟零宽空格，否则会被当成富文本标签吞掉
            StringAssert.Contains("<\u200Bint>", label.text);
            Assert.IsFalse(label.text.Contains("<int>"));
            Assert.IsFalse(label.text.Contains("&lt;"), "这版引擎不解码实体，不能转义成 &lt;");
        }

        [Test]
        public void 代码块带语言标签且高亮着色()
        {
            var result = NewRenderer().Render("```csharp\npublic class Foo { }\n```\n");

            var pre = result.Root.Q<VisualElement>(className: "mm-md-pre");
            Assert.IsNotNull(pre);
            Assert.IsNotNull(pre.Q<Label>(className: "mm-md-pre__lang"));

            var code = pre.Q<Label>(className: "mm-md-pre__code");
            Assert.IsNotNull(code);
            Assert.IsTrue(code.enableRichText);
            StringAssert.Contains("<color=", code.text);
        }

        [Test]
        public void 表格渲染出表头与数据行()
        {
            var result = NewRenderer().Render("| A | B |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n");

            var headers = result.Root.Query<Label>(className: "mm-md-th").ToList();
            var cells = result.Root.Query<Label>(className: "mm-md-td").ToList();

            Assert.AreEqual(2, headers.Count);
            Assert.AreEqual(4, cells.Count);
            Assert.AreEqual("A", headers[0].text);
        }

        [Test]
        public void 列表渲染出标记与内容()
        {
            // 标记是独立元素（实心/空心圆点、序号 Label），正文整段可选中复制
            var result = NewRenderer().Render("- 第一项\n- 第二项\n\n1. 有序一\n");

            var items = result.Root.Query<Label>(className: "mm-md-li").ToList();
            Assert.AreEqual(3, items.Count);
            Assert.AreEqual("第一项", items[0].text);

            var dots = result.Root.Query(className: "mm-md-li__dot").ToList();
            Assert.AreEqual(2, dots.Count);
            Assert.Greater(dots[0].style.backgroundColor.value.a, 0f, "一级圆点应为实心");

            var nums = result.Root.Query<Label>(className: "mm-md-li__num").ToList();
            Assert.AreEqual(1, nums.Count);
            Assert.AreEqual("1.", nums[0].text);
        }

        [Test]
        public void 引用与分割线生成对应元素()
        {
            var result = NewRenderer().Render("> 引用内容\n\n---\n");

            Assert.IsNotNull(result.Root.Q<VisualElement>(className: "mm-md-quote"));
            Assert.IsNotNull(result.Root.Q<VisualElement>(className: "mm-md-hr"));
        }

        [Test]
        public void 字数统计中文按字英文按词()
        {
            Assert.AreEqual(4, MarkdownRenderer.CountChars("中文测试"));
            Assert.AreEqual(2, MarkdownRenderer.CountChars("hello world"));
            Assert.AreEqual(0, MarkdownRenderer.CountChars("   "));
        }

        [Test]
        public void 空文档不抛异常()
        {
            var result = NewRenderer().Render(string.Empty);
            Assert.IsNotNull(result.Root);
            Assert.AreEqual(0, result.HeadingCount);
        }
    }

    public sealed class TextFileReaderTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-txt-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void 无BOM的UTF8正确识别()
        {
            var path = Path.Combine(_dir, "utf8.md");
            File.WriteAllText(path, "# 中文标题", new UTF8Encoding(false));

            var text = TextFileReader.ReadAllText(path, out var enc);

            Assert.AreEqual("# 中文标题", text);
            StringAssert.Contains("utf-8", enc.WebName.ToLowerInvariant());
        }

        [Test]
        public void 带BOM的UTF8剥离BOM()
        {
            var path = Path.Combine(_dir, "bom.md");
            File.WriteAllText(path, "内容", new UTF8Encoding(true));

            var text = TextFileReader.ReadAllText(path, out _);

            Assert.AreEqual("内容", text);
            Assert.IsFalse(text.Length > 0 && text[0] == '\uFEFF', "BOM 应被剥离");
        }

        [Test]
        public void GBK文件不乱码()
        {
            var gb = TextFileReader.Gb18030;
            if (gb == null) Assert.Ignore("当前环境不支持 GB18030（见 docs/bcl-matrix.md）");

            var path = Path.Combine(_dir, "gbk.md");
            File.WriteAllBytes(path, gb.GetBytes("# 中文标题"));

            var text = TextFileReader.ReadAllText(path, out _);

            Assert.AreEqual("# 中文标题", text);
        }

        [Test]
        public void 强制编码时跳过探测()
        {
            var path = Path.Combine(_dir, "forced.md");
            File.WriteAllText(path, "hello", new UTF8Encoding(false));

            var text = TextFileReader.ReadAllText(path, Encoding.UTF8, out var enc);

            Assert.AreEqual("hello", text);
            Assert.AreEqual(Encoding.UTF8.WebName, enc.WebName);
        }
    }

    public sealed class MarkdownFileScannerTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-scan-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void 大小写扩展名都能识别()
        {
            Assert.IsTrue(MarkdownFileScanner.IsMarkdownFile("a.md"));
            Assert.IsTrue(MarkdownFileScanner.IsMarkdownFile("a.MD"));
            Assert.IsTrue(MarkdownFileScanner.IsMarkdownFile("a.Markdown"));
            Assert.IsFalse(MarkdownFileScanner.IsMarkdownFile("a.txt"));
            Assert.IsFalse(MarkdownFileScanner.IsMarkdownFile("a"));
        }

        [Test]
        public void 扫描只返回Markdown且排序稳定()
        {
            File.WriteAllText(Path.Combine(_dir, "b.md"), "b");
            File.WriteAllText(Path.Combine(_dir, "a.md"), "a");
            File.WriteAllText(Path.Combine(_dir, "c.txt"), "c");

            var files = MarkdownFileScanner.Scan(_dir);

            Assert.AreEqual(2, files.Count);
            Assert.AreEqual("a.md", Path.GetFileName(files[0]));
            Assert.AreEqual("b.md", Path.GetFileName(files[1]));
        }

        [Test]
        public void 递归扫描跳过node_modules()
        {
            var nm = Path.Combine(_dir, "node_modules", "pkg");
            Directory.CreateDirectory(nm);
            File.WriteAllText(Path.Combine(nm, "bad.md"), "x");
            File.WriteAllText(Path.Combine(_dir, "good.md"), "y");

            var files = MarkdownFileScanner.ScanRecursive(_dir, 3);

            Assert.AreEqual(1, files.Count);
            Assert.AreEqual("good.md", Path.GetFileName(files[0]));
        }
    }

    public sealed class ShellMenuTests
    {
        [Test]
        public void 菜单浮层包含条目图标与虚线分隔()
        {
            var host = new VisualElement();
            var anchor = new VisualElement();
            host.Add(anchor);

            var closed = false;
            DeniaMd.Shell.Ui.ShowMenu(host, anchor, new DeniaMd.Shell.Ui.MenuEntry[]
            {
                new DeniaMd.Shell.Ui.MenuEntry("打开", () => { }, "open"),
                DeniaMd.Shell.Ui.MenuEntry.Separator,
                new DeniaMd.Shell.Ui.MenuEntry("退出", () => { }, "exit", true),
            }, SkinTokens.Default, () => closed = true);

            var popup = host.Q<VisualElement>("shell-popup");
            Assert.IsNotNull(popup);
            var all = popup.Query<VisualElement>().Build();
            Assert.AreEqual(2, all.Count(v => v.ClassListContains("mm-menu__item")));
            Assert.AreEqual(1, all.Count(v => v.ClassListContains("mm-menu__sep")));
            Assert.AreEqual(2, all.Count(v => v.ClassListContains("mm-menu__icon")));
            Assert.IsFalse(closed, "构建浮层不应触发关闭回调");
        }
    }
}
