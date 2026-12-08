using System.Collections.Generic;
using System.Text;
using DeniaMd.Theme;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Markdown
{
    public sealed class MarkdownRenderOptions
    {
        /// <summary>首个 H1 已由外壳渲染成主视觉封套时，正文里跳过它避免重复。</summary>
        public bool SkipFirstHeading;

        public static readonly MarkdownRenderOptions Default = new MarkdownRenderOptions();
    }

    public sealed class MarkdownRenderResult
    {
        public VisualElement Root;
        public string Title;
        public string Subtitle;
        public IReadOnlyList<MarkdownOutlineNode> Outline;
        public readonly Dictionary<string, VisualElement> Anchors = new Dictionary<string, VisualElement>();
        public int HeadingCount;
        public int CharCount;
        public int BlockCount;
    }

    /// <summary>
    /// Markdown → VisualElement。
    /// <para>
    /// 段落与列表内容用 <b>单个 Label + 富文本</b> 渲染，而不是拆成一堆行内元素：
    /// 拆元素会让文字无法跨行、无法整段选中复制。富文本标签已确认支持
    /// <c>&lt;b&gt; &lt;i&gt; &lt;s&gt; &lt;u&gt; &lt;color&gt; &lt;mark=#RRGGBBAA&gt; &lt;mspace&gt; &lt;a&gt;</c>。
    /// </para>
    /// <para>
    /// 行内颜色是烘进文本字符串的，所以换皮肤要<b>重新渲染</b>而不是只重绑样式——这是刻意的取舍：
    /// 换来的是文字选中、换行、复制全部正常。
    /// </para>
    /// </summary>
    public sealed class MarkdownRenderer
    {
        private const float ContentMaxWidth = 820f;

        private readonly SkinTokens _t;
        private readonly MarkdownRenderOptions _options;

        public MarkdownRenderer(SkinTokens tokens, MarkdownRenderOptions options = null)
        {
            _t = tokens ?? SkinTokens.Default;
            _options = options ?? MarkdownRenderOptions.Default;
        }

        public MarkdownRenderResult Render(string markdown)
        {
            _seenSlugs.Clear();

            var result = new MarkdownRenderResult
            {
                Root = new VisualElement { name = "markdown-root" },
            };
            result.Root.AddToClassList("mm-md");
            result.Root.style.flexDirection = FlexDirection.Column;
            result.Root.style.paddingTop = _t.SpacingL;
            result.Root.style.paddingBottom = 80;
            result.Root.style.maxWidth = ContentMaxWidth;
            result.Root.style.alignSelf = Align.Center;
            result.Root.style.width = Length.Percent(100);

            var doc = MarkdownService.Parse(markdown);
            if (doc == null)
            {
                var error = new Label("文档解析失败，请检查文件内容。");
                error.AddToClassList("mm-text--muted");
                result.Root.Add(error);
                result.Outline = System.Array.Empty<MarkdownOutlineNode>();
                return result;
            }

            result.Outline = MarkdownService.ExtractOutline(doc);
            result.CharCount = CountChars(markdown);
            result.Title = FindFirstHeadingText(doc);
            result.Subtitle = FindFirstQuoteText(doc);

            RenderBlocks(doc, result.Root, result);

            return result;
        }

        private void RenderBlocks(ContainerBlock blocks, VisualElement parent, MarkdownRenderResult result)
        {
            foreach (var block in blocks)
            {
                var element = RenderBlock(block, result);
                if (element != null) parent.Add(element);
            }
        }

        private VisualElement RenderBlock(Block block, MarkdownRenderResult result)
        {
            result.BlockCount++;

            switch (block)
            {
                case HeadingBlock heading:
                    return RenderHeading(heading, result);

                case ParagraphBlock paragraph:
                    return RenderParagraph(paragraph);

                case ListBlock list:
                {
                    _listDepth++;
                    var element = RenderList(list, result);
                    _listDepth--;
                    return element;
                }

                case QuoteBlock quote:
                {
                    var container = new VisualElement();
                    container.AddToClassList("mm-md-quote");
                    container.style.marginTop = _t.SpacingS;
                    container.style.marginBottom = _t.SpacingM;
                    RenderBlocks(quote, container, result);

                    // 引用块内的段落去掉底部外边距，否则框内会空出一大截
                    foreach (var child in container.Children())
                        child.style.marginBottom = 0;

                    return container;
                }

                case Table table:
                    return RenderTable(table);

                case CodeBlock code:
                    return RenderCodeBlock(code);

                case ThematicBreakBlock:
                {
                    var hr = new VisualElement();
                    hr.AddToClassList("mm-md-hr");
                    return hr;
                }

                case HtmlBlock html:
                {
                    // M1 不渲染 HTML，但保留原文可见，避免内容静默丢失
                    var label = new Label(Escape(html.Lines.ToString()));
                    label.AddToClassList("mm-md-p");
                    label.style.color = ColorUtil.WithAlpha(_t.InkDark, 0.55f);
                    return label;
                }

                default:
                    return null;
            }
        }

        private bool _skippedHeroHeading;

        private VisualElement RenderHeading(HeadingBlock heading, MarkdownRenderResult result)
        {
            var text = MarkdownService.GetPlainText(heading).Trim();

            if (_options.SkipFirstHeading && !_skippedHeroHeading && heading.Level == 1)
            {
                _skippedHeroHeading = true;
                return null;   // 已由封套呈现
            }
            var slug = Slug.MakeUnique(Slug.FromHeading(text), _seenSlugs);

            var label = new Label(text);
            label.AddToClassList("mm-md-h" + Mathf.Clamp(heading.Level, 1, 4));
            label.name = "anchor:" + slug;
            label.selection.isSelectable = true;

            result.Anchors[slug] = label;
            result.HeadingCount++;

            return label;
        }

        private readonly Dictionary<string, int> _seenSlugs = new Dictionary<string, int>();
        private int _listDepth;

        private VisualElement RenderParagraph(ParagraphBlock paragraph)
        {
            var label = new Label(RenderInlines(paragraph.Inline));
            label.AddToClassList("mm-md-p");
            label.enableRichText = true;
            label.selection.isSelectable = true;
            label.style.marginTop = 0;
            label.style.marginBottom = _t.SpacingM;
            return label;
        }

        private VisualElement RenderList(ListBlock list, MarkdownRenderResult result)
        {
            var container = new VisualElement();
            container.style.flexDirection = FlexDirection.Column;
            container.style.marginBottom = _t.SpacingM;

            var index = 1;
            foreach (var item in list)
            {
                if (item is not ListItemBlock listItem) continue;

                // 一级用实心圆点，嵌套层用空心圆点，颜色都来自令牌
                var bullet = list.IsOrdered
                    ? index + "."
                    : (_listDepth > 1 ? "◦" : "•");
                var markerColor = _listDepth > 1 ? _t.EnvTint : _t.Accent;
                var marker = $"<color={ColorUtil.ToRichText(markerColor)}>{Escape(bullet)}</color>";

                foreach (var child in listItem)
                {
                    if (child is ParagraphBlock p)
                    {
                        // 单项一个 Label + <indent> 悬挂缩进：换行后能与文字对齐，
                        // 且整段可选中复制（拆成多个元素就做不到）。
                        var body = RenderInlines(p.Inline);
                        var label = new Label($"<indent=1.5em>{marker} {body}</indent>");
                        label.AddToClassList("mm-md-li");
                        label.enableRichText = true;
                        label.style.whiteSpace = WhiteSpace.Normal;
                        label.style.marginTop = 0;
                        label.style.marginBottom = 2;
                        container.Add(label);
                    }
                    else
                    {
                        var nested = RenderBlock(child, result);
                        if (nested == null) continue;
                        nested.style.marginLeft = _t.SpacingL;
                        container.Add(nested);
                    }
                }

                index++;
            }

            return container;
        }

        private VisualElement RenderTable(Table table)
        {
            var container = new VisualElement();
            container.AddToClassList("mm-md-table");
            container.style.marginTop = _t.SpacingS;
            container.style.marginBottom = _t.SpacingM;
            container.style.flexDirection = FlexDirection.Column;

            var rowIndex = 0;
            foreach (var rowObj in table)
            {
                if (rowObj is not TableRow row) continue;

                var rowElement = new VisualElement();
                rowElement.style.flexDirection = FlexDirection.Row;

                var isHeader = row.IsHeader;
                var colIndex = 0;

                foreach (var cellObj in row)
                {
                    if (cellObj is not TableCell cell) continue;

                    var text = ExtractCellText(cell);
                    var label = new Label(text);
                    label.AddToClassList(isHeader ? "mm-md-th" : "mm-md-td");
                    if (!isHeader && rowIndex % 2 == 1) label.AddToClassList("mm-md-td--odd");
                    label.style.flexGrow = 1;
                    label.style.flexBasis = 0;
                    label.style.whiteSpace = WhiteSpace.Normal;

                    if (colIndex > 0)
                    {
                        label.style.borderLeftWidth = _t.StrokeHair;
                        label.style.borderLeftColor = ColorUtil.WithAlpha(_t.InkDark, 0.25f);
                    }

                    rowElement.Add(label);
                    colIndex++;
                }

                if (rowIndex > 0)
                {
                    rowElement.style.borderTopWidth = _t.StrokeHair;
                    rowElement.style.borderTopColor = ColorUtil.WithAlpha(_t.InkDark, 0.25f);
                }

                container.Add(rowElement);
                rowIndex++;
            }

            return container;
        }

        private static string ExtractCellText(TableCell cell)
        {
            var sb = new StringBuilder();
            foreach (var child in cell)
            {
                if (child is ParagraphBlock p)
                {
                    foreach (var inline in p.Inline?.Descendants() ?? System.Linq.Enumerable.Empty<Inline>())
                        if (inline is LiteralInline lit) sb.Append(lit.Content.ToString());
                }
            }
            return sb.ToString().Trim();
        }

        private VisualElement RenderCodeBlock(CodeBlock code)
        {
            var container = new VisualElement();
            container.AddToClassList("mm-md-pre");

            var lang = (code as FencedCodeBlock)?.Info?.Trim();
            if (!string.IsNullOrEmpty(lang))
            {
                var langLabel = new Label(lang);
                langLabel.AddToClassList("mm-md-pre__lang");
                container.Add(langLabel);
            }

            var codeText = code.Lines.ToString();
            var highlighted = CodeHighlighter.Highlight(codeText, lang, _t);

            var label = new Label(highlighted);
            label.AddToClassList("mm-md-pre__code");
            label.enableRichText = true;
            label.selection.isSelectable = true;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            label.style.fontSize = _t.CodeSize;
            container.Add(label);

            return container;
        }

        // ==================== 行内富文本 ====================

        public string RenderInlines(ContainerInline container)
        {
            if (container == null) return string.Empty;

            var sb = new StringBuilder();
            foreach (var inline in container)
                AppendInline(sb, inline);
            return sb.ToString();
        }

        private void AppendInline(StringBuilder sb, Inline inline)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    sb.Append(Escape(literal.Content.ToString()));
                    break;

                case CodeInline code:
                    sb.Append($"<color={ColorUtil.ToRichText(_t.InkDark)}><mspace=0.6em>{Escape(code.Content)}</mspace></color>");
                    break;

                case EmphasisInline emphasis:
                    AppendEmphasis(sb, emphasis);
                    break;

                case LinkInline link:
                {
                    var inner = new StringBuilder();
                    foreach (var child in link) AppendInline(inner, child);
                    var url = link.Url ?? string.Empty;

                    if (link.IsImage)
                    {
                        sb.Append($"<color={ColorUtil.ToRichText(_t.EnvTint)}>[图片: {Escape(link.Title ?? url)}]</color>");
                    }
                    else
                    {
                        sb.Append($"<a href=\"{Escape(url)}\"><color={ColorUtil.ToRichText(_t.Accent)}>{inner}</color></a>");
                    }
                    break;
                }

                case AutolinkInline autolink:
                    sb.Append($"<a href=\"{Escape(autolink.Url)}\"><color={ColorUtil.ToRichText(_t.Accent)}>{Escape(autolink.Url)}</color></a>");
                    break;

                case LineBreakInline:
                    sb.Append(' ');
                    break;

                case HtmlInline html:
                    // 不解释 HTML，但也不能让用户写的内容凭空消失
                    // （CommonMark 会把 <int> 当 HTML 标签解析，直接丢弃会让 C# 泛型写法丢字）
                    sb.Append(Escape(html.Tag));
                    break;

                case ContainerInline nested:
                    foreach (var child in nested) AppendInline(sb, child);
                    break;
            }
        }

        private void AppendEmphasis(StringBuilder sb, EmphasisInline emphasis)
        {
            var inner = new StringBuilder();
            foreach (var child in emphasis) AppendInline(inner, child);

            var text = inner.ToString();
            var delim = emphasis.DelimiterChar;
            var count = emphasis.DelimiterCount;

            string open, close;

            if (delim == '=' && count >= 2)
            {
                // ==高亮== → 半透明强调色覆盖（规范要求 mark 必须半透明才能透出文字）
                open = $"<mark={ColorUtil.ToRichText(ColorUtil.WithAlpha(_t.Accent, 0.35f))}>";
                close = "</mark>";
            }
            else if (delim == '~' && count >= 2)
            {
                open = "<s>";
                close = "</s>";
            }
            else if (delim == '+' && count >= 2)
            {
                open = "<u>";
                close = "</u>";
            }
            else if (count >= 2)
            {
                open = "<b>";
                close = "</b>";
            }
            else
            {
                open = "<i>";
                close = "</i>";
            }

            sb.Append(open).Append(text).Append(close);
        }

        private static string FindFirstHeadingText(MarkdownDocument doc)
        {
            if (doc == null) return null;
            foreach (var block in doc)
            {
                if (block is HeadingBlock heading && heading.Level == 1)
                {
                    var text = MarkdownService.GetPlainText(heading).Trim();
                    if (text.Length > 0) return text;
                }
            }
            return null;
        }

        private static string FindFirstQuoteText(MarkdownDocument doc)
        {
            if (doc == null) return null;
            foreach (var block in doc)
            {
                if (block is not QuoteBlock quote) continue;

                foreach (var child in quote)
                {
                    if (child is ParagraphBlock paragraph)
                    {
                        var text = PlainTextOf(paragraph.Inline);
                        if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
                    }
                }
            }
            return null;
        }

        private static string PlainTextOf(ContainerInline container)
        {
            if (container == null) return string.Empty;
            var sb = new StringBuilder();
            foreach (var inline in container.Descendants())
                if (inline is LiteralInline literal)
                    sb.Append(literal.Content.ToString());
            return sb.ToString();
        }

        /// <summary>转义会破坏富文本解析的字符。</summary>
        public static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }

        /// <summary>字数统计：中文按字、英文按词，忽略空白。</summary>
        public static int CountChars(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;

            var count = 0;
            var inWord = false;

            foreach (var c in text)
            {
                if (char.IsWhiteSpace(c)) { inWord = false; continue; }

                // 中日韩字符逐字计数
                if (c >= 0x2E80)
                {
                    count++;
                    inWord = false;
                    continue;
                }

                if (!inWord) { count++; inWord = true; }
            }

            return count;
        }
    }
}
