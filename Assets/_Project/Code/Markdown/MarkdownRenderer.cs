using System;
using System.Collections.Generic;
using System.Text;
using DeniaMd.Core;
using DeniaMd.Theme;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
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

        /// <summary>当前文档所在目录，用于解析相对图片路径。</summary>
        public string BaseDirectory;

        /// <summary>块控件缓存；为 null 时每次都重建。</summary>
        public BlockCache Cache;

        /// <summary>
        /// 代码块右上角「复制」按钮的落点：传这一段代码的原文。
        /// 为 null 时不画按钮 —— 渲染器不碰剪贴板，落点交给宿主（也方便测试时不加按钮）。
        /// </summary>
        public Action<string> CopyCode;

        /// <summary>
        /// 任务清单勾选回调：传 <c>[ ]</c>/<c>[x]</c> 标记在原文里的范围与当前是否勾选。
        /// 为 null 时不画复选框（测试用）。
        /// </summary>
        public Action<int, int, bool> ToggleTask;

        /// <summary>
        /// 首屏同步渲染的块数上限，其余分帧补齐。
        /// 设成 0 或负数表示一次性全渲染（测试用）。
        /// </summary>
        public int InitialBlockBudget = 40;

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

        // ---- 渐进式渲染（T3-07）----
        // 首屏只渲染前若干块，其余分帧补齐，避免 1MB 文档卡在首帧。

        /// <summary>还没渲染的块（首屏预算之外）。</summary>
        internal Queue<Block> Pending;

        /// <summary>渲染单块并挂到 <see cref="PendingParent"/> 上。</summary>
        internal Func<Block, VisualElement> RenderOne;

        internal VisualElement PendingParent;

        public bool HasPending => Pending != null && Pending.Count > 0;

        /// <summary>
        /// 每补齐一块就回调一次。外壳用它补 <c>SkinBinder.Bind</c> —— 首屏之外的元素
        /// 是在 <c>Bind(_content)</c> 之后才挂上来的，不补绑就带着默认样式（白字、NoWrap），
        /// 长句会被右边裁掉。
        /// </summary>
        public Action<VisualElement> OnFilled;

        /// <summary>待渲染块数（跨程序集只读，不暴露队列本身）。</summary>
        public int PendingCount => Pending?.Count ?? 0;

        /// <summary>本帧补渲染，最多 <paramref name="max"/> 块。返回实际渲染数。</summary>
        public int FillNext(int max)
        {
            if (!HasPending || RenderOne == null || PendingParent == null) return 0;

            var done = 0;
            while (done < max && Pending.Count > 0)
            {
                var block = Pending.Dequeue();
                var element = RenderOne(block);
                if (element == null) { done++; continue; }

                if (element == PendingParent)
                {
                    SecureLog.Warn($"[Render] 块渲染返回了父节点本身，已跳过：{block.GetType().Name}");
                    done++;
                    continue;
                }

                PendingParent.Add(element);
                OnFilled?.Invoke(element);
                done++;
            }

            return done;
        }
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

        /// <summary>
        /// 行距缩放：UITK 的 Label 没有逐行行距接口，这里把「行距倍率」换算成
        /// 段落块间距的缩放（1 = 基线 12px），整篇的疏密观感随设置改变。
        /// </summary>
        public float LineSpacingScale = 1f;

        private float BlockGap => Mathf.Max(4f, _t.SpacingM * Mathf.Clamp(LineSpacingScale, 0.4f, 1.6f));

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

            _allowSplit = true;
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

            // 标题数从 AST 数，不能靠渲染时累加 —— 渐进式渲染下首屏只渲染了几十块，
            // 累加出来的数字会远小于实际（1MB 文档实测只数到 7 个）
            result.HeadingCount = CountHeadings(result.Outline);
            result.CharCount = CountChars(markdown);
            result.Title = FindFirstHeadingText(doc);
            result.Subtitle = FindFirstQuoteText(doc);

            RenderBlocks(doc, result.Root, result);

            return result;
        }

        /// <summary>
        /// 只允许「最外层那一次」RenderBlocks 切分队列。
        /// 用一次性开关而不是递归深度：FillNext 补渲染时深度已经归零，
        /// 用深度判断会把引用块内部的递归误当成顶层，把 PendingParent 指到子容器上，
        /// 结果就是「元素加到自身」。
        /// </summary>
        private bool _allowSplit;

        private void RenderBlocks(ContainerBlock blocks, VisualElement parent, MarkdownRenderResult result)
        {
            var canSplit = _allowSplit;
            _allowSplit = false;

            var budget = canSplit ? (_options?.InitialBlockBudget ?? 0) : 0;

            if (budget <= 0)
            {
                // 一次性渲染（单元测试与短文档走这条）
                foreach (var block in blocks)
                {
                    var element = RenderBlock(block, result);
                    if (element != null) parent.Add(element);
                }
                return;
            }

            var rendered = 0;
            foreach (var block in blocks)
            {
                if (rendered < budget)
                {
                    var element = RenderBlock(block, result);
                    if (element != null) parent.Add(element);
                    rendered++;
                    continue;
                }

                // 超出首屏预算：排队，交给外壳分帧补
                result.Pending ??= new Queue<Block>();
                result.Pending.Enqueue(block);
            }

            if (result.Pending != null && result.Pending.Count > 0)
            {
                result.RenderOne = block => RenderBlock(block, result);
                result.PendingParent = parent;
            }
        }

        private VisualElement RenderBlock(Block block, MarkdownRenderResult result)
        {
            result.BlockCount++;

            // 按「块源码 + 渲染选项」做键：同一段内容第二次进来直接复用上次的元素
            var key = BlockKey(block);
            if (_options?.Cache != null && _options.Cache.TryTake(key, out var cached))
            {
                cached.RemoveFromHierarchy();
                return cached;
            }

            var built = RenderBlockCore(block, result);
            _options?.Cache?.Put(key, built);
            return built;
        }

        /// <summary>
        /// 缓存键：块在源码里的位置 + 原文，加上会影响渲染结果的选项。
        /// <para>
        /// 只用原文当键会出事：同一篇文档里两段内容完全相同（模板、重复章节）时，
        /// 第二次命中会把第一个实例的控件 <c>RemoveFromHierarchy</c> 搬过来，第一段就空了；
        /// 搬进列表行这种 Row 容器里还会按 max-content 撑开，长句直接被右边裁掉。
        /// 位置进键以后，同一篇重渲染（换皮肤、切模式）照样命中，文档内的重复块各用各的。
        /// </para>
        /// </summary>
        private string BlockKey(Block block)
        {
            if (_options?.Cache == null || _source.Length == 0) return null;

            var start = System.Math.Max(0, block.Span.Start);
            var end = System.Math.Min(_source.Length, block.Span.End);
            if (end <= start) return null;

            // 相对图片按 BaseDirectory 解析，换个目录就得重建
            return (_options.SkipFirstHeading ? "s1|" : "s0|") + start + "|" +
                   (_options.BaseDirectory ?? string.Empty) + "|" +
                   _source.Substring(start, end - start);
        }

        private VisualElement RenderBlockCore(Block block, MarkdownRenderResult result)
        {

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
                    container.style.marginBottom = BlockGap;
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

        private static int CountHeadings(IReadOnlyList<MarkdownOutlineNode> nodes)
        {
            if (nodes == null) return 0;

            var count = 0;
            foreach (var node in nodes)
            {
                count++;
                count += CountHeadings(node.Children);
            }
            return count;
        }

        /// <summary>取图片的 alt 文字（链接节点的纯文本内容）。</summary>
        private static string ExtractAltText(LinkInline link)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var child in link)
            {
                if (child is LiteralInline literal) sb.Append(literal.Content);
                else if (child is ContainerInline nested)
                    foreach (var grand in nested.Descendants())
                        if (grand is LiteralInline gl) sb.Append(gl.Content);
            }
            return sb.ToString();
        }

        /// <summary>段落是否「只有一张图」（允许夹着空白文本）。</summary>
        private static bool TryGetSoleImage(ContainerInline container, out LinkInline image)
        {
            image = null;
            if (container == null) return false;

            foreach (var inline in container)
            {
                switch (inline)
                {
                    case LinkInline link when link.IsImage:
                        if (image != null) return false;   // 两张图就不是独占一行了
                        image = link;
                        break;

                    case LiteralInline literal:
                        if (literal.Content.ToString().Trim().Length > 0) return false;
                        break;

                    default:
                        return false;
                }
            }

            return image != null;
        }

        /// <summary>
        /// 块级图片：先摆骨架，加载完按真实宽高比撑开；失败退化成带替代文字的占位框。
        /// 全程不阻塞渲染，断网也只是这一块显示失败样式。
        /// </summary>
        private VisualElement RenderImage(LinkInline link)
        {
            // alt 是链接的子节点（![] 里的文字），不是 Title（那是 "title" 属性）
            var alt = ExtractAltText(link);
            if (string.IsNullOrWhiteSpace(alt)) alt = link.Title;
            if (string.IsNullOrWhiteSpace(alt)) alt = "图片";
            alt = alt.Trim();

            var wrap = new VisualElement();
            wrap.AddToClassList("mm-md-image");
            wrap.style.marginTop = 0;
            wrap.style.marginBottom = BlockGap;
            wrap.style.width = Length.Percent(100);

            var box = new VisualElement();
            box.style.width = Length.Percent(100);
            box.style.height = 180;
            box.style.borderTopLeftRadius = 10;
            box.style.borderTopRightRadius = 10;
            box.style.borderBottomLeftRadius = 10;
            box.style.borderBottomRightRadius = 10;
            box.style.backgroundColor = ColorUtil.WithAlpha(_t.InkDark, 0.06f);
            box.style.overflow = Overflow.Hidden;
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            wrap.Add(box);

            var resolved = ImageSource.Resolve(link.Url, _options?.BaseDirectory);
            if (resolved == null)
            {
                ShowImageFallback(box, alt, "不支持的图片地址");
                return wrap;
            }

            // 已缓存就直接铺，避免重新加载时的骨架闪烁
            var cached = ImageLoader.GetCached(resolved.Url);
            if (cached != null)
            {
                ApplyImage(box, cached);
                return wrap;
            }

            if (ImageLoader.HasFailed(resolved.Url))
            {
                ShowImageFallback(box, alt, "加载失败");
                return wrap;
            }

            var hint = new Label(alt);
            hint.style.color = ColorUtil.WithAlpha(_t.InkDark, 0.42f);
            hint.style.fontSize = _t.Caption;
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            box.Add(hint);

            ImageLoader.Load(
                resolved.Url,
                texture =>
                {
                    if (box.panel == null) return;   // 已经不在树上，别白改
                    hint.RemoveFromHierarchy();
                    ApplyImage(box, texture);
                },
                _ =>
                {
                    if (box.panel == null) return;
                    ShowImageFallback(box, alt, "加载失败");
                });

            return wrap;
        }

        /// <summary>把纹理铺进占位框，并按宽高比定高（宽度跟容器走）。</summary>
        /// <summary>图片最大高度。默认 520；整页翻页时由壳层按视口高度调小。</summary>
        public static float MaxImageHeight = 520f;

        private static void ApplyImage(VisualElement box, Texture2D texture)
        {
            box.style.backgroundColor = Color.clear;
            box.style.backgroundImage = new StyleBackground(Background.FromTexture2D(texture));
            box.style.backgroundSize = new StyleBackgroundSize(
                new BackgroundSize(BackgroundSizeType.Contain));

            if (texture.height <= 0) return;
            var aspect = (float)texture.width / texture.height;

            // 竖图按宽度铺会高到占满整屏（560x728 的图在 820 宽下就是 1066px），
            // 所以限一个最大高度，超了就按比例缩窄并居中。
            // 整页翻页模式下壳层会把它压到「一页装得下」，保证图片不被切页。
            var maxHeight = MaxImageHeight;

            void Fit()
            {
                var avail = box.parent?.resolvedStyle.width ?? 0;
                if (avail <= 1f) avail = box.resolvedStyle.width;
                if (avail <= 1f) return;

                var width = avail;
                var height = width / aspect;
                if (height > maxHeight)
                {
                    height = maxHeight;
                    width = height * aspect;
                }

                box.style.width = Mathf.Round(width);
                box.style.height = Mathf.Round(height);
                box.style.alignSelf = Align.Center;
            }

            Fit();
            box.RegisterCallback<GeometryChangedEvent>(_ => Fit());
        }

        private void ShowImageFallback(VisualElement box, string alt, string reason)
        {
            box.Clear();
            box.style.backgroundColor = ColorUtil.WithAlpha(_t.InkDark, 0.04f);
            box.style.borderTopWidth = 1;
            box.style.borderBottomWidth = 1;
            box.style.borderLeftWidth = 1;
            box.style.borderRightWidth = 1;
            var border = ColorUtil.WithAlpha(_t.InkDark, 0.14f);
            box.style.borderTopColor = border;
            box.style.borderBottomColor = border;
            box.style.borderLeftColor = border;
            box.style.borderRightColor = border;

            var label = new Label($"{alt}（{reason}）");
            label.style.color = ColorUtil.WithAlpha(_t.InkDark, 0.58f);
            label.style.fontSize = _t.BodySize - 1;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.whiteSpace = WhiteSpace.Normal;
            box.Add(label);
        }

        private VisualElement RenderParagraph(ParagraphBlock paragraph)
        {
            // 整段只有一张图 → 当块级图片渲染（Markdown 里图片通常独占一行）
            if (TryGetSoleImage(paragraph.Inline, out var soleImage)) return RenderImage(soleImage);

            if (HasChipInlines(paragraph.Inline))
            {
                var runs = RenderInlineRuns(paragraph.Inline, "mm-md-p");
                runs.style.marginTop = 0;
                runs.style.marginBottom = BlockGap;
                return runs;
            }

            var label = new Label(RenderInlines(paragraph.Inline));
            label.AddToClassList("mm-md-p");
            label.enableRichText = true;
            label.selection.isSelectable = true;
            label.userData = BuildSpan(paragraph.Span.Start, paragraph.Span.End, paragraph.Inline);
            label.style.marginTop = 0;
            label.style.marginBottom = BlockGap;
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

                        var task = FindTaskList(p.Inline);
                        if (task != null)
                        {
                            row.Add(BuildTaskCheckbox(task));
                        }
                        else if (list.IsOrdered)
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
            container.style.marginBottom = BlockGap;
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
            var codeText = code.Lines.ToString();
            var canCopy = _options?.CopyCode != null && codeText.Length > 0;

            // 头一行：左边语言名、右边复制按钮。按钮占着右上角就不会压到第一行代码；
            // 没有语言名时留个弹性占位，按钮照样靠右
            if (!string.IsNullOrEmpty(lang) || canCopy)
            {
                var header = new VisualElement();
                header.AddToClassList("mm-md-pre__head");
                header.style.flexDirection = FlexDirection.Row;
                header.style.alignItems = Align.Center;
                header.style.justifyContent = Justify.SpaceBetween;

                if (!string.IsNullOrEmpty(lang))
                {
                    var langLabel = new Label(lang);
                    langLabel.AddToClassList("mm-md-pre__lang");
                    header.Add(langLabel);
                }
                else
                {
                    var spacer = new VisualElement { pickingMode = PickingMode.Ignore };
                    spacer.style.flexGrow = 1;
                    header.Add(spacer);
                }

                if (canCopy) header.Add(BuildCopyButton(codeText));
                container.Add(header);
            }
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

        /// <summary>代码块右上角的「复制」小按钮：常驻半透明，指针上来变实，点一下把原文放进剪贴板。</summary>
        /// <summary>段落行首是否是任务清单标记（<c>[ ]</c> / <c>[x]</c>）。</summary>
        private static TaskList FindTaskList(ContainerInline container)
        {
            if (container == null) return null;
            foreach (var inline in container)
                return inline as TaskList;   // 只认段首那个
            return null;
        }

        /// <summary>任务清单复选框：未勾选是空心方框，勾选后填色并画勾。</summary>
        private VisualElement BuildTaskCheckbox(TaskList task)
        {
            var checkedNow = task.Checked;

            var box = new VisualElement { name = "mm-md-task", pickingMode = PickingMode.Position };
            box.style.width = 16;
            box.style.height = 16;
            box.style.flexShrink = 0;
            box.style.marginTop = 4;
            box.style.marginRight = 9;
            box.style.borderTopLeftRadius = 4;
            box.style.borderTopRightRadius = 4;
            box.style.borderBottomLeftRadius = 4;
            box.style.borderBottomRightRadius = 4;
            box.style.borderTopWidth = 1.5f;
            box.style.borderBottomWidth = 1.5f;
            box.style.borderLeftWidth = 1.5f;
            box.style.borderRightWidth = 1.5f;
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            box.tooltip = checkedNow ? "取消完成" : "标记为已完成";

            var lineColor = checkedNow ? _t.Accent : ColorUtil.WithAlpha(_t.InkDark, 0.55f);
            box.style.borderTopColor = lineColor;
            box.style.borderBottomColor = lineColor;
            box.style.borderLeftColor = lineColor;
            box.style.borderRightColor = lineColor;
            box.style.backgroundColor = checkedNow ? _t.Accent : Color.clear;

            if (checkedNow)
            {
                // 用两条边旋转 45° 画勾，不依赖字体里有没有 ✓ 字形
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.style.width = 4;
                tick.style.height = 8;
                tick.style.borderRightWidth = 2;
                tick.style.borderBottomWidth = 2;
                tick.style.borderRightColor = Color.white;
                tick.style.borderBottomColor = Color.white;
                tick.style.rotate = new Rotate(45f);
                tick.style.marginTop = -2;
                box.Add(tick);
            }

            // 按下就拦掉：预览区自绘选区在 TrickleDown 起手，别让它把这当成拖选
            box.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            box.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _options?.ToggleTask?.Invoke(task.Span.Start, task.Span.End, checkedNow);
            });

            return box;
        }

        private VisualElement BuildCopyButton(string codeText)
        {
            var button = new VisualElement { name = "mm-md-pre-copy", pickingMode = PickingMode.Position };
            button.AddToClassList("mm-md-pre__copy");
            button.style.width = 26;
            button.style.height = 26;
            button.style.flexShrink = 0;
            button.style.marginLeft = _t.SpacingS;
            button.style.justifyContent = Justify.Center;
            button.style.alignItems = Align.Center;
            button.style.borderTopLeftRadius = _t.RadiusXs;
            button.style.borderTopRightRadius = _t.RadiusXs;
            button.style.borderBottomLeftRadius = _t.RadiusXs;
            button.style.borderBottomRightRadius = _t.RadiusXs;
            button.style.backgroundColor = ColorUtil.WithAlpha(_t.BgCover, 0.62f);
            button.style.opacity = 0.72f;
            button.tooltip = "复制这段代码";

            var icon = new VisualElement { name = "icon", pickingMode = PickingMode.Ignore };
            icon.style.height = 15;
            icon.style.width = 15f * 74f / 82f;      // 贴图 74×82，按高取宽不拉伸
            var tex = Resources.Load<Texture2D>("UI/context/icon_copy");
            if (tex != null)
            {
                icon.style.backgroundImage = new StyleBackground(tex);
                icon.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            }
            button.Add(icon);

            button.RegisterCallback<PointerEnterEvent>(_ => button.style.opacity = 1f);
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.opacity = 0.72f);
            // 按下就拦掉：预览区的自绘选区在 TrickleDown 里起手，别让它把这当成拖选
            button.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

            button.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();

                // 只复制，不弹「已复制」：图标已经说明了这一步做什么，再弹字反而打断阅读
                _options.CopyCode(codeText.TrimEnd('\n', '\r'));
            });

            return button;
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
