using System;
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

        /// <summary>
        /// 渲染标签对应的源码范围。<see cref="Offsets"/> 是纯文本逐字符 → 源码偏移的映射，
        /// 供阅读模式把「选中的可见字符」换算回 md 源码位置；为 null 时只能块级定位。
        /// </summary>
        public readonly struct SourceSpan
        {
            public readonly int Start;
            public readonly int End;
            public readonly int[] Offsets;

            public SourceSpan(int start, int end, int[] offsets = null)
            {
                Start = start;
                End = end;
                Offsets = offsets;
            }
        }

        private readonly SkinTokens _t;
        private readonly MarkdownRenderOptions _options;
        private string _source = string.Empty;

        public MarkdownRenderer(SkinTokens tokens, MarkdownRenderOptions options = null)
        {
            _t = tokens ?? SkinTokens.Default;
            _options = options ?? MarkdownRenderOptions.Default;
        }

        public MarkdownRenderResult Render(string markdown)
        {
            _source = markdown ?? string.Empty;
            _seenSlugs.Clear();
            _skippedHeroHeading = false;
            _skippedHeroQuote = false;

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
                    // 首个引用块已由封套呈现为副标题，正文里跳过避免重复
                    if (_options.SkipFirstHeading && !_skippedHeroQuote)
                    {
                        _skippedHeroQuote = true;
                        return null;
                    }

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
                    label.userData = new SourceSpan(html.Span.Start, html.Span.End);
                    return label;
                }

                default:
                    return null;
            }
        }

        private bool _skippedHeroHeading;
        private bool _skippedHeroQuote;

        private VisualElement RenderHeading(HeadingBlock heading, MarkdownRenderResult result)
        {
            result.HeadingCount++;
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
            label.userData = BuildSpan(heading.Span.Start, heading.Span.End, heading.Inline);

            // 标题里的行内代码渲染成独立徽记（白底细框小胶囊），不混进标题文字
            VisualElement element = label;
            var codes = new List<string>();
            if (heading.Inline != null)
                foreach (var inline in heading.Inline.Descendants())
                    if (inline is CodeInline code) codes.Add(code.Content.ToString());

            if (codes.Count > 0)
            {
                var row = new VisualElement();
                row.AddToClassList("mm-md-hrow");
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.Add(label);
                foreach (var content in codes)
                {
                    var badge = new Label(content);
                    badge.AddToClassList("mm-md-badge");
                    badge.style.marginLeft = 10;
                    badge.style.flexShrink = 0;
                    row.Add(badge);
                }
                element = row;
            }

            result.Anchors[slug] = element;

            return element;
        }

        private readonly Dictionary<string, int> _seenSlugs = new Dictionary<string, int>();
        private int _listDepth;

        private VisualElement RenderParagraph(ParagraphBlock paragraph)
        {
            if (HasChipInlines(paragraph.Inline))
            {
                var runs = RenderInlineRuns(paragraph.Inline, "mm-md-p");
                runs.style.marginTop = 0;
                runs.style.marginBottom = _t.SpacingM;
                return runs;
            }

            var label = new Label(RenderInlines(paragraph.Inline));
            label.AddToClassList("mm-md-p");
            label.enableRichText = true;
            label.selection.isSelectable = true;
            label.userData = BuildSpan(paragraph.Span.Start, paragraph.Span.End, paragraph.Inline);
            label.style.marginTop = 0;
            label.style.marginBottom = _t.SpacingM;
            return label;
        }

        /// <summary>是否含需要真实底色的行内片（行内代码 / ==高亮==）。</summary>
        private static bool HasChipInlines(ContainerInline container)
        {
            if (container == null) return false;
            foreach (var d in container.Descendants())
            {
                if (d is CodeInline) return true;
                if (d is EmphasisInline em && em.DelimiterChar == '=' && em.DelimiterCount >= 2) return true;
            }
            return false;
        }

        /// <summary>
        /// 把行内内容拆成 run 元素横排（flex-wrap 换行）。
        /// 行内代码与高亮的底色用真实元素背景：此版本引擎的 &lt;mark&gt; 富文本底色块位置/高度不可靠。
        /// </summary>
        private VisualElement RenderInlineRuns(ContainerInline container, string rowClass)
        {
            var row = new VisualElement();
            row.AddToClassList(rowClass);
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.FlexStart;
            var pending = string.Empty;
            Label lastPlain = null;
            if (container != null)
                foreach (var inline in container) AppendRun(row, inline, ref pending, ref lastPlain);
            if (pending.Length > 0)
            {
                if (lastPlain != null && row[row.childCount - 1] == lastPlain) lastPlain.text += pending;
                else
                {
                    var l = new Label(pending);
                    l.AddToClassList("mm-md-run");
                    row.Add(l);
                }
            }
            return row;
        }

        /// <summary>CJK 标点独立成 run 会失去排版挤压、两侧露出全角留白，故并入相邻文本 run。</summary>
        private static bool IsPunctChunk(string s)
        {
            foreach (var ch in s)
                if ("、。，；：！？…—·）」』】〉》".IndexOf(ch) < 0) return false;
            return s.Length > 0;
        }

        private void AppendRun(VisualElement row, Inline inline, ref string pending, ref Label lastPlain)
        {
            switch (inline)
            {
                case CodeInline code:
                {
                    FlushPunct(row, ref pending);
                    var chip = new Label(code.Content.ToString());
                    chip.AddToClassList("mm-md-run");
                    chip.style.backgroundColor = ColorUtil.WithAlpha(ColorUtil.Mix(_t.SurfaceLight, _t.InkDark, 0.09f), 0.6f);
                    chip.style.color = _t.InkDark;
                    chip.style.borderTopLeftRadius = 4;
                    chip.style.borderTopRightRadius = 4;
                    chip.style.borderBottomLeftRadius = 4;
                    chip.style.borderBottomRightRadius = 4;
                    chip.style.paddingLeft = 4;
                    chip.style.paddingRight = 4;
                    chip.style.flexShrink = 0;
                    TightenPunctBoundary(row, chip, chip.text);
                    row.Add(chip);
                    break;
                }

                case EmphasisInline em when em.DelimiterChar == '=' && em.DelimiterCount >= 2:
                {
                    FlushPunct(row, ref pending);
                    var hl = new Label(RenderInlines(em));
                    hl.AddToClassList("mm-md-run");
                    hl.enableRichText = true;
                    // color-lint:ignore 荧光笔语义色，不属于设计令牌
                    hl.style.backgroundColor = ColorUtil.WithAlpha(ColorUtil.Parse("#FFD966", new Color(1f, 0.85f, 0.4f)), 0.5f);
                    hl.style.paddingLeft = 2;
                    hl.style.paddingRight = 2;
                    hl.style.flexShrink = 0;
                    TightenPunctBoundary(row, hl, hl.text);
                    row.Add(hl);
                    break;
                }

                case LiteralInline literal:
                    foreach (var chunk in SplitChunks(literal.Content.ToString()))
                    {
                        if (IsPunctChunk(chunk))
                        {
                            // 并入前一个文本 run 尾部：单 Label 内标点间距才自然（跨 Label 边界引擎会加留白）
                            if (lastPlain != null && row.childCount > 0 && row[row.childCount - 1] == lastPlain)
                                lastPlain.text += chunk;
                            else pending += chunk;
                            continue;
                        }
                        var l = new Label(pending + chunk);
                        pending = string.Empty;
                        l.AddToClassList("mm-md-run");
                        TightenPunctBoundary(row, l, l.text);
                        row.Add(l);
                        lastPlain = l;
                    }
                    break;

                case ContainerInline nested when HasChipInlines(nested):
                    foreach (var child in nested) AppendRun(row, child, ref pending, ref lastPlain);
                    break;

                default:
                {
                    var sb = new StringBuilder();
                    AppendInline(sb, inline);
                    var l = new Label(pending + sb);
                    pending = string.Empty;
                    l.AddToClassList("mm-md-run");
                    l.enableRichText = true;
                    TightenPunctBoundary(row, l, l.text);
                    row.Add(l);
                    lastPlain = l;
                    break;
                }
            }
        }

        private void FlushPunct(VisualElement row, ref string pending)
        {
            if (pending.Length == 0) return;
            var l = new Label(pending);
            l.AddToClassList("mm-md-run");
            TightenPunctBoundary(row, l, pending);
            row.Add(l);
            pending = string.Empty;
        }

        /// <summary>
        /// 引擎在 flex 子盒边界附加约 0.6em 留白，标点跨盒时两侧露白、与单 Label 排版不一致。
        /// 边界任一侧是标点时把后盒左移抵消（只动 margin 不动宽度，避免文本盒被压缩裁切）。
        /// </summary>
        private void TightenPunctBoundary(VisualElement row, VisualElement add, string text)
        {
            if (row.childCount == 0) return;
            var prev = row[row.childCount - 1] as Label;
            var prevEndsPunct = prev != null && prev.text.Length > 0 &&
                                IsPunctChunk(prev.text[prev.text.Length - 1].ToString());
            var startsPunct = text.Length > 0 && IsPunctChunk(text[0].ToString());
            if (startsPunct || prevEndsPunct) add.style.marginLeft = -_t.BodySize * 0.6f;
        }

        /// <summary>按空格拆块供 flex 换行；中文保持整块（块内 Label 自行换行）。</summary>
        private static IEnumerable<string> SplitChunks(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s)
            {
                if (ch == ' ')
                {
                    if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                    yield return " ";
                }
                else sb.Append(ch);
            }
            if (sb.Length > 0) yield return sb.ToString();
        }

        private VisualElement RenderList(ListBlock list, MarkdownRenderResult result)
        {
            var container = new VisualElement();
            container.style.flexDirection = FlexDirection.Column;
            container.style.marginBottom = 6;

            var index = 1;
            foreach (var item in list)
            {
                if (item is not ListItemBlock listItem) continue;

                // 一级用实心圆点，嵌套层用空心圆点，颜色与正文同源（样例图为深色圆点）
                var markerColor = ColorUtil.WithAlpha(_t.InkDark, _listDepth > 1 ? 0.6f : 1f);

                foreach (var child in listItem)
                {
                    if (child is ParagraphBlock p)
                    {
                        // 圆点/序号是独立元素：点径与行距不受字体度量影响，正文仍整段可选中复制
                        VisualElement bodyEl;
                        if (HasChipInlines(p.Inline))
                        {
                            bodyEl = RenderInlineRuns(p.Inline, "mm-md-runrow");
                        }
                        else
                        {
                            var label = new Label(RenderInlines(p.Inline));
                            label.AddToClassList("mm-md-li");
                            label.enableRichText = true;
                            label.style.whiteSpace = WhiteSpace.Normal;
                            label.userData = BuildSpan(p.Span.Start, p.Span.End, p.Inline);
                            bodyEl = label;
                        }
                        bodyEl.style.flexGrow = 1;
                        // 字体默认行盒约 30px，样例图行距约 24px；此版本无 lineHeight 样式，用负外边距收紧
                        bodyEl.style.marginTop = -7;
                        bodyEl.style.marginBottom = 0;

                        var row = new VisualElement();
                        row.style.flexDirection = FlexDirection.Row;
                        row.style.marginBottom = 1;

                        if (list.IsOrdered)
                        {
                            var num = new Label(index + ".");
                            num.AddToClassList("mm-md-li__num");
                            num.style.width = 20;
                            num.style.flexShrink = 0;
                            num.style.fontSize = _t.BodySize;
                            num.style.marginTop = -7;
                            num.style.color = markerColor;
                            row.Add(num);
                        }
                        else
                        {
                            var dot = new VisualElement();
                            dot.AddToClassList("mm-md-li__dot");
                            var nested = _listDepth > 1;
                            dot.style.width = nested ? 6 : 5;
                            dot.style.height = nested ? 6 : 5;
                            dot.style.flexShrink = 0;
                            dot.style.marginTop = nested ? 5 : 6;
                            dot.style.marginRight = 10;
                            dot.style.borderTopLeftRadius = 999;
                            dot.style.borderTopRightRadius = 999;
                            dot.style.borderBottomLeftRadius = 999;
                            dot.style.borderBottomRightRadius = 999;
                            if (nested)
                            {
                                dot.style.backgroundColor = Color.clear;
                                dot.style.borderTopWidth = 1.5f;
                                dot.style.borderBottomWidth = 1.5f;
                                dot.style.borderLeftWidth = 1.5f;
                                dot.style.borderRightWidth = 1.5f;
                                dot.style.borderTopColor = markerColor;
                                dot.style.borderBottomColor = markerColor;
                                dot.style.borderLeftColor = markerColor;
                                dot.style.borderRightColor = markerColor;
                            }
                            else
                            {
                                dot.style.backgroundColor = markerColor;
                            }
                            row.Add(dot);
                        }

                        row.Add(bodyEl);
                        container.Add(row);
                    }
                    else
                    {
                        var nested = RenderBlock(child, result);
                        if (nested == null) continue;
                        nested.style.marginLeft = _t.SpacingL;
                        nested.style.marginTop = 0;
                        nested.style.marginBottom = 2;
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
                    ContainerInline cellInline = null;
                    ParagraphBlock cellParagraph = null;
                    foreach (var child in cell)
                        if (child is ParagraphBlock cp) { cellParagraph = cp; cellInline = cp.Inline; break; }

                    VisualElement label;
                    if (HasChipInlines(cellInline))
                    {
                        label = RenderInlineRuns(cellInline, isHeader ? "mm-md-th" : "mm-md-td");
                    }
                    else
                    {
                        var cellLabel = new Label(text);
                        cellLabel.enableRichText = true;
                        if (cellParagraph != null)
                            cellLabel.userData = BuildSpan(cellParagraph.Span.Start, cellParagraph.Span.End, cellInline);
                        label = cellLabel;
                    }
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

            // 代码正文在源码里与围栏头紧邻，逐字符偏移直接从首行代码起点顺延
            var firstNewline = _source.IndexOf('\n', code.Span.Start);
            var codeStart = firstNewline < 0 ? code.Span.Start : firstNewline + 1;
            var offsets = new int[codeText.Length];
            for (var i = 0; i < offsets.Length; i++) offsets[i] = codeStart + i;
            label.userData = new SourceSpan(codeStart, codeStart + codeText.Length, offsets);

            container.Add(label);

            return container;
        }

        // ==================== 行内富文本 ====================

        /// <summary>块 → 源码范围 + 纯文本逐字符偏移（行内结构逐个展开）。</summary>
        private SourceSpan BuildSpan(int start, int end, ContainerInline inline)
        {
            if (inline == null) return new SourceSpan(start, end);

            var plain = new StringBuilder();
            var offsets = new List<int>();
            AppendInlineMap(inline, plain, offsets);
            return new SourceSpan(start, end, offsets.ToArray());
        }

        private void AppendInlineMap(Inline inline, StringBuilder plain, List<int> offsets)
        {
            switch (inline)
            {
                case LiteralInline lit:
                {
                    var s = lit.Content.ToString();
                    for (var i = 0; i < s.Length; i++)
                    {
                        plain.Append(s[i]);
                        offsets.Add(lit.Span.Start + i);
                    }
                    break;
                }
                case CodeInline code:
                {
                    var s = code.Content.ToString();
                    var ticks = 0;
                    while (code.Span.Start + ticks < code.Span.End &&
                           code.Span.Start + ticks < _source.Length &&
                           _source[code.Span.Start + ticks] == '`') ticks++;
                    for (var i = 0; i < s.Length; i++)
                    {
                        plain.Append(s[i]);
                        offsets.Add(code.Span.Start + ticks + i);
                    }
                    break;
                }
                case AutolinkInline auto:
                {
                    var s = auto.Url;
                    for (var i = 0; i < s.Length; i++)
                    {
                        plain.Append(s[i]);
                        offsets.Add(auto.Span.Start + i);
                    }
                    break;
                }
                case HtmlInline html:
                {
                    var s = html.Tag;
                    for (var i = 0; i < s.Length; i++)
                    {
                        plain.Append(s[i]);
                        offsets.Add(html.Span.Start + i);
                    }
                    break;
                }
                case LineBreakInline br:
                    plain.Append('\n');
                    offsets.Add(br.Span.Start);
                    break;
                case ContainerInline container:
                    foreach (var child in container) AppendInlineMap(child, plain, offsets);
                    break;
            }
        }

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
                    // 深层嵌套兜底：纯文本（底色片由 RenderInlineRuns 负责）
                    sb.Append(Escape(code.Content));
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
                // ==高亮== 的底色由 RenderInlineRuns 的真实元素承担；深层嵌套兜底仅保留文字
                open = string.Empty;
                close = string.Empty;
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

        /// <summary>
        /// 让用户文本里的 <c>&lt;...&gt;</c> 不被富文本解析器当成标签。
        /// <para>
        /// 做法是每个 <c>&lt;</c> 后面插一个零宽空格：标签名和尖括号被隔开，解析器就不认了，
        /// 而零宽字符本身不可见，显示出来仍是 <c>List&lt;int&gt;</c>。
        /// </para>
        /// <para>
        /// 试过转成 <c>&amp;lt;</c> 实体 —— 这版引擎的 Label <b>不解码实体</b>，
        /// 屏幕上会原样显示 "&amp;lt;"，所以只能走零宽空格。
        /// 也试过只对白名单标签插入，但 <c>List&lt;int&gt;</c> 不在白名单里，照样被吞字，
        /// 因此这里对<b>所有</b> <c>&lt;</c> 一律处理。
        /// </para>
        /// </summary>
        public static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0) return text ?? string.Empty;
            return text.Replace("<", "<\u200B");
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
