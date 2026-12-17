using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeniaMd.Core;
using DeniaMd.Theme;
using Markdig;
using DeniaMd.Net;
using MDBlock = Markdig.Syntax.Block;
using MDTable = Markdig.Extensions.Tables.Table;
using MDTableRow = Markdig.Extensions.Tables.TableRow;
using MDTableCell = Markdig.Extensions.Tables.TableCell;
using Block = System.Windows.Documents.Block;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace DeniaMd.Markdown
{
    public sealed class WpfRenderResult
    {
        public FlowDocument Document;
        public string Title;
        public string Subtitle;
        public IReadOnlyList<MarkdownOutlineNode> Outline = Array.Empty<MarkdownOutlineNode>();
        public readonly Dictionary<string, Block> Anchors = new Dictionary<string, Block>(StringComparer.Ordinal);
        public int HeadingCount;
        public int CharCount;
    }

    /// <summary>
    /// WPF 版 Markdown 渲染器：Markdig AST → FlowDocument，复用原工程的皮肤令牌、
    /// 代码高亮（CodeHighlighter）与大纲提取（MarkdownService）。
    /// </summary>
    public sealed class MarkdownRenderer
    {
        public static string Escape(string text) => text ?? string.Empty;

        private const string CodeFontName = "Cascadia Mono, Consolas, Microsoft YaHei UI";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        private SkinTokens _t;
        private double _scale;
        private string _baseDir;
        private double _gap;
        private double _lineSpacing;
        private bool _includeSticker;
        private BitmapSource _heroOverride;
        private WpfRenderResult _result;
        private List<MarkdownOutlineNode> _outlineFlat;
        private int _headingIndex;
        private bool _skippedHeading;
        private bool _skippedQuote;
        private string _heroTitle;
        private string _heroSubtitle;

        public static WpfRenderResult Render(string markdown, SkinTokens tokens, double scale, string baseDir,
            BitmapSource heroOverride, double lineSpacing, bool includeCompletionSticker)
        {
            var r = new MarkdownRenderer
            {
                _t = tokens ?? SkinTokens.Default,
                _scale = Math.Max(0.5, scale),
                _baseDir = baseDir,
                _lineSpacing = lineSpacing <= 0 ? 1.75 : lineSpacing,
                _includeSticker = includeCompletionSticker,
                _heroOverride = heroOverride,
                _result = new WpfRenderResult(),
            };
            return r.Run(markdown ?? string.Empty);
        }

        private WpfRenderResult Run(string markdown)
        {
            _gap = Math.Max(4, _t.SpacingM * Math.Clamp(_lineSpacing / 1.75, 0.4, 1.6));

            var doc = MarkdownService.Parse(markdown);
            var fd = new FlowDocument
            {
                PagePadding = new Thickness(0),
                ColumnWidth = 4000,
                FontFamily = Kit.BodyFont(_t),
                FontSize = _t.BodySize * _scale,
                Foreground = Kit.Br(_t.InkDark),
                Background = System.Windows.Media.Brushes.Transparent,
            };
            _result.Document = fd;
            _result.CharCount = MarkdownRenderer.CountChars(markdown);
            if (doc == null)
            {
                fd.Blocks.Add(new Paragraph(new Run("文档解析失败，请检查文件内容。")) { Foreground = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.55f)) });
                return _result;
            }

            _result.Outline = MarkdownService.ExtractOutline(doc);
            _outlineFlat = new List<MarkdownOutlineNode>();
            FlattenOutline(_result.Outline, _outlineFlat);
            _result.HeadingCount = _result.Outline.Count;

            _heroTitle = FindFirstH1(doc);
            _heroSubtitle = FindFirstQuote(doc);
            _result.Title = _heroTitle;
            _result.Subtitle = _heroSubtitle;

            Block heroBlock = null;
            if (!string.IsNullOrEmpty(_heroTitle))
            {
                heroBlock = BuildHero();
                fd.Blocks.Add(heroBlock);
            }

            foreach (var block in doc)
                RenderBlockInto(fd.Blocks, block, heroBlock);

            if (_includeSticker)
            {
                var img = Kit.MakeImage("UI/read_complete", 300 * _scale, double.NaN);
                if (img.Source != null)
                {
                    img.Height = 300 * _scale * ((double)img.Source.Height / Math.Max(1, img.Source.Width));
                    fd.Blocks.Add(new BlockUIContainer(img)
                    {
                        Margin = new Thickness(0, 28, 0, 44),
                        TextAlignment = TextAlignment.Center,
                    });
                }
            }
            return _result;
        }

        private static void FlattenOutline(IReadOnlyList<MarkdownOutlineNode> nodes, List<MarkdownOutlineNode> flat)
        {
            if (nodes == null) return;
            foreach (var n in nodes)
            {
                flat.Add(n);
                FlattenOutline(n.Children, flat);
            }
        }

        // ==================== 块级 ====================

        private void RenderBlockInto(BlockCollection target, MDBlock block, Block heroBlock)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    RenderHeading(target, heading, heroBlock);
                    break;
                case ParagraphBlock paragraph:
                    if (TryGetSoleImage(paragraph.Inline, out var image))
                    {
                        var imgBlock = BuildImageBlock(image);
                        if (imgBlock != null) target.Add(imgBlock);
                    }
                    else
                    {
                        target.Add(BuildParagraph(paragraph.Inline));
                    }
                    break;
                case ListBlock list:
                    target.Add(BuildList(list));
                    break;
                case QuoteBlock quote:
                    RenderQuote(target, quote);
                    break;
                case FencedCodeBlock fenced:
                    target.Add(BuildCodeBlock(fenced.Lines.ToString(), fenced.Info));
                    break;
                case CodeBlock code:
                    target.Add(BuildCodeBlock(code.Lines.ToString(), null));
                    break;
                case ThematicBreakBlock:
                    target.Add(new BlockUIContainer(new Border
                    {
                        Height = 1,
                        Background = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.22f)),
                        Margin = new Thickness(0, 8, 0, 8),
                    })
                    { Margin = new Thickness(0, 6, 0, _gap + 6) });
                    break;
                case MDTable table:
                    target.Add(BuildTable(table));
                    break;
                case HtmlBlock html:
                    var txt = ExtractHtmlText(html);
                    if (!string.IsNullOrWhiteSpace(txt))
                        target.Add(new Paragraph(new Run(txt)) { Margin = new Thickness(0, 0, 0, _gap) });
                    break;
                case ContainerBlock container:
                    foreach (var child in container)
                        RenderBlockInto(target, child, heroBlock);
                    break;
            }
        }

        private void RenderHeading(BlockCollection target, HeadingBlock heading, Block heroBlock)
        {
            var text = MarkdownService.GetPlainText(heading).Trim();
            MarkdownOutlineNode node = _headingIndex < _outlineFlat.Count ? _outlineFlat[_headingIndex] : null;
            if (_headingIndex < _outlineFlat.Count) _headingIndex++;

            // 跳过被主视觉封套吃掉的首个 H1 与首个引用
            if (!_skippedHeading && heading.Level == 1 && text == _heroTitle)
            {
                _skippedHeading = true;
                if (node != null && heroBlock != null) _result.Anchors[node.AnchorId] = heroBlock;
                return;
            }

            var size = heading.Level switch
            {
                1 => _t.H1,
                2 => _t.H2,
                3 => _t.H3,
                _ => _t.H4,
            } * _scale;
            var top = heading.Level == 1 ? 26 : heading.Level == 2 ? 22 : heading.Level == 3 ? 16 : 12;
            var p = new Paragraph
            {
                FontFamily = Kit.DisplayFont(_t),
                FontSize = size,
                FontWeight = FontWeights.Bold,
                Foreground = Kit.Br(_t.InkDark),
                Margin = new Thickness(0, top * _scale, 0, _gap * 0.8),
                LineHeight = size * 1.35,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            };
            AddInlines(p.Inlines, heading.Inline, bold: true);
            target.Add(p);
            if (node != null) _result.Anchors[node.AnchorId] = p;
        }

        private Paragraph BuildParagraph(ContainerInline inline)
        {
            var size = _t.BodySize * _scale;
            var p = new Paragraph
            {
                FontSize = size,
                Foreground = Kit.Br(_t.InkDark),
                Margin = new Thickness(0, 0, 0, _gap),
                LineHeight = size * Math.Clamp(_lineSpacing, 1.2, 2.4),
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            };
            AddInlines(p.Inlines, inline);
            return p;
        }

        private void RenderQuote(BlockCollection target, QuoteBlock quote)
        {
            var firstText = QuoteText(quote);
            if (!_skippedQuote && !string.IsNullOrEmpty(_heroSubtitle) && firstText == _heroSubtitle)
            {
                _skippedQuote = true;
                return;
            }
            _skippedQuote = true;

            var border = Kit.Br(_t.Accent);
            var bg = Kit.Br(ColorUtil.WithAlpha(_t.Accent, 0.07f));
            foreach (var child in quote)
            {
                if (child is ParagraphBlock p)
                {
                    var qp = BuildParagraph(p.Inline);
                    qp.BorderBrush = border;
                    qp.BorderThickness = new Thickness(3, 0, 0, 0);
                    qp.Background = bg;
                    qp.Padding = new Thickness(14, 8, 14, 8);
                    qp.Margin = new Thickness(0, 0, 0, _gap);
                    target.Add(qp);
                }
                else
                {
                    RenderBlockInto(target, child, null);
                }
            }
        }

        private List BuildList(ListBlock list)
        {
            var wlist = new List
            {
                MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                Margin = new Thickness(20, 0, 0, _gap),
                Padding = new Thickness(0),
                FontSize = _t.BodySize * _scale,
                Foreground = Kit.Br(_t.InkDark),
            };
            foreach (var child in list)
            {
                if (child is not ListItemBlock item) continue;
                var li = new ListItem();
                foreach (var sub in item)
                {
                    if (sub is ParagraphBlock p)
                    {
                        var para = BuildParagraph(p.Inline);
                        para.Margin = new Thickness(0, 0, 0, Math.Max(2, _gap * 0.35));
                        li.Blocks.Add(para);
                    }
                    else
                    {
                        RenderBlockInto(li.Blocks, sub, null);
                    }
                }
                wlist.ListItems.Add(li);
            }
            return wlist;
        }

        private Block BuildCodeBlock(string code, string language)
        {
            code = code ?? string.Empty;
            var inner = new Grid();
            var codeFont = new System.Windows.Media.FontFamily(CodeFontName);
            var tb = new TextBlock
            {
                FontFamily = codeFont,
                TextWrapping = TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 60, 0),
            };
            var rich = CodeHighlighter.Highlight(code, language, _t);
            Kit.FillHighlighted(tb, rich, Kit.Col(_t.InkDark), _t.CodeSize * _scale);
            foreach (var inline in tb.Inlines) if (inline is Run run) run.FontFamily = codeFont;

            inner.Children.Add(new ScrollViewer
            {
                Content = tb,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            });

            var copy = Kit.Chip("chip_cream", 24, 15, 15, 10, "复制", () =>
            {
                try { Clipboard.SetText(code); } catch { }
            }, 11, Kit.Col(_t.InkDark));
            copy.HorizontalAlignment = HorizontalAlignment.Right;
            copy.VerticalAlignment = VerticalAlignment.Top;
            copy.Margin = new Thickness(0, -2, -2, 0);
            inner.Children.Add(copy);

            var border = new Border
            {
                Background = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.055f)),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.10f)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 12, 12),
                Child = inner,
            };
            return new BlockUIContainer(border) { Margin = new Thickness(0, 2, 0, _gap + 2) };
        }

        private Block BuildTable(MDTable table)
        {
            var wt = new Table
            {
                CellSpacing = 0,
                Margin = new Thickness(0, 2, 0, _gap + 2),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.16f)),
                BorderThickness = new Thickness(0.5),
            };
            var colCount = 0;
            foreach (var b in table) if (b is MDTableRow tr) { var cc = 0; foreach (var tc in tr) if (tc is MDTableCell) cc++; colCount = Math.Max(colCount, cc); }
            for (var i = 0; i < colCount; i++) wt.Columns.Add(new TableColumn());

            var group = new TableRowGroup();
            wt.RowGroups.Add(group);
            foreach (var b in table)
            {
                if (b is not MDTableRow row) continue;
                var wr = new TableRow();
                if (row.IsHeader) wr.FontWeight = FontWeights.Bold;
                foreach (var c in row)
                {
                    if (c is not MDTableCell cell) continue;
                    var cellBorder = new Border
                    {
                        BorderBrush = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.16f)),
                        BorderThickness = new Thickness(0.5),
                        Padding = new Thickness(8, 5, 8, 5),
                        Background = row.IsHeader
                            ? Kit.Br(ColorUtil.WithAlpha(_t.SurfaceLight, 0.9f))
                            : System.Windows.Media.Brushes.Transparent,
                        Child = BuildCellContent(cell),
                    };
                    wr.Cells.Add(new TableCell(new BlockUIContainer(cellBorder)));
                }
                group.Rows.Add(wr);
            }
            return wt;
        }

        private FrameworkElement BuildCellContent(MDTableCell cell)
        {
            var sp = new StackPanel();
            if (cell != null)
            {
                foreach (var b in cell)
                {
                    if (b is ParagraphBlock p)
                    {
                        var tp = new TextBlock
                        {
                            TextWrapping = TextWrapping.Wrap,
                            FontSize = _t.BodySize * _scale,
                            Foreground = Kit.Br(_t.InkDark),
                        };
                        FillTextBlockFromInlines(tp, p.Inline);
                        sp.Children.Add(tp);
                    }
                    else if (b is ListBlock list)
                    {
                        var tp = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = _t.BodySize * _scale, Foreground = Kit.Br(_t.InkDark) };
                        tp.Text = PlainText(b);
                        sp.Children.Add(tp);
                    }
                }
            }
            return sp;
        }

        private void FillTextBlockFromInlines(TextBlock tb, ContainerInline container)
        {
            if (container == null) return;
            foreach (var inline in container)
            {
                switch (inline)
                {
                    case LiteralInline lit:
                        tb.Inlines.Add(new Run(lit.Content.ToString()));
                        break;
                    case CodeInline code:
                        tb.Inlines.Add(new Run(code.Content.ToString()) { FontFamily = new System.Windows.Media.FontFamily(CodeFontName) });
                        break;
                    case EmphasisInline em:
                        FillEmphasis(tb, em);
                        break;
                    case LinkInline link:
                        if (link.IsImage) tb.Inlines.Add(new Run("[图片]"));
                        else FillTextBlockFromInlines(tb, link);
                        break;
                    case AutolinkInline auto:
                        tb.Inlines.Add(new Run(auto.Url));
                        break;
                    case LineBreakInline:
                        tb.Inlines.Add(new Run(" "));
                        break;
                    case ContainerInline c:
                        FillTextBlockFromInlines(tb, c);
                        break;
                }
            }
        }

        private void FillEmphasis(TextBlock tb, EmphasisInline em)
        {
            var child = new TextBlock();
            FillTextBlockFromInlines(child, em);
            foreach (var inline in child.Inlines.ToList())
            {
                child.Inlines.Remove(inline);
                if (inline is Run run)
                {
                    if (em.DelimiterChar == '~' && em.DelimiterCount >= 2) run.TextDecorations = TextDecorations.Strikethrough;
                    if (em.DelimiterCount >= 2 && em.DelimiterChar == '*') run.FontWeight = FontWeights.Bold;
                    if (em.DelimiterChar == '*' && em.DelimiterCount == 1) run.FontStyle = FontStyles.Italic;
                    tb.Inlines.Add(run);
                }
            }
        }

        // ==================== 行内 ====================

        private void AddInlines(InlineCollection target, ContainerInline container, bool bold = false, bool italic = false,
            bool strike = false, bool highlight = false, System.Windows.Media.Color? color = null)
        {
            if (container == null) return;
            foreach (var inline in container)
            {
                switch (inline)
                {
                    case LiteralInline lit:
                        AddRun(target, lit.Content.ToString(), bold, italic, strike, highlight, color);
                        break;
                    case TaskList tl:
                        AddRun(target, tl.Checked ? "☑ " : "☐ ", bold, italic, strike, highlight, color);
                        break;
                    case EmphasisInline em:
                    {
                        var isStrike = em.DelimiterChar == '~' && em.DelimiterCount >= 2;
                        var isHighlight = em.DelimiterChar == '=' && em.DelimiterCount >= 2;
                        var isBold = em.DelimiterCount >= 2 && (em.DelimiterChar == '*' || em.DelimiterChar == '_');
                        var isItalic = !isBold && em.DelimiterCount == 1;
                        AddInlines(target, em, bold || isBold, italic || isItalic, strike || isStrike, highlight || isHighlight, color);
                        break;
                    }
                    case CodeInline code:
                    {
                        var chip = new Border
                        {
                            Background = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.08f)),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(4, 1, 4, 1),
                            Child = new TextBlock
                            {
                                Text = code.Content.ToString(),
                                FontFamily = new System.Windows.Media.FontFamily(CodeFontName),
                                FontSize = _t.BodySize * _scale * 0.92,
                                Foreground = Kit.Br(_t.InkDark),
                            },
                        };
                        var container2 = new InlineUIContainer(chip) { BaselineAlignment = BaselineAlignment.Center };
                        target.Add(container2);
                        break;
                    }
                    case LinkInline link:
                    {
                        if (link.IsImage)
                        {
                            AddRun(target, "[图片]", bold, italic, strike, highlight, color);
                            break;
                        }
                        var url = link.Url ?? string.Empty;
                        var hyper = new Hyperlink
                        {
                            Foreground = Kit.Br(_t.Accent),
                            TextDecorations = TextDecorations.Underline,
                            Cursor = System.Windows.Input.Cursors.Hand,
                        };
                        AddInlines(hyper.Inlines, link, bold, italic, strike, false, Kit.Col(_t.Accent));
                        hyper.Click += (_, _) => _onLink?.Invoke(url);
                        target.Add(hyper);
                        break;
                    }
                    case AutolinkInline auto:
                    {
                        var url = auto.Url ?? string.Empty;
                        var hyper = new Hyperlink(new Run(url))
                        {
                            Foreground = Kit.Br(_t.Accent),
                            TextDecorations = TextDecorations.Underline,
                            Cursor = System.Windows.Input.Cursors.Hand,
                        };
                        hyper.Click += (_, _) => _onLink?.Invoke(url);
                        target.Add(hyper);
                        break;
                    }
                    case LineBreakInline lb:
                        if (lb.IsHard) target.Add(new LineBreak());
                        else AddRun(target, " ", bold, italic, strike, highlight, color);
                        break;
                    case HtmlEntityInline entity:
                        AddRun(target, entity.Transcoded.ToString(), bold, italic, strike, highlight, color);
                        break;
                    case HtmlInline html:
                        AddRun(target, html.Tag, bold, italic, strike, highlight, color);
                        break;
                    case ContainerInline nested:
                        AddInlines(target, nested, bold, italic, strike, highlight, color);
                        break;
                }
            }
        }

        private Action<string> _onLink;
        public static Action<string> LinkHandler;

        private void AddRun(InlineCollection target, string text, bool bold, bool italic, bool strike, bool highlight, System.Windows.Media.Color? color)
        {
            if (string.IsNullOrEmpty(text)) return;
            var run = new Run(text)
            {
                Foreground = Kit.Br(color ?? Kit.Col(_t.InkDark)),
            };
            if (bold) run.FontWeight = FontWeights.Bold;
            if (italic) run.FontStyle = FontStyles.Italic;
            if (strike) run.TextDecorations = TextDecorations.Strikethrough;
            if (highlight)
            {
                run.Background = Kit.Br(ColorUtil.WithAlpha(_t.Accent, 0.22f));
            }
            target.Add(run);
        }

        // ==================== 图片与封套 ====================

        private static bool TryGetSoleImage(ContainerInline container, out LinkInline image)
        {
            image = null;
            if (container == null) return false;
            foreach (var child in container)
            {
                switch (child)
                {
                    case LinkInline link when link.IsImage:
                        if (image != null) { image = null; return false; }
                        image = link;
                        break;
                    case LineBreakInline:
                        break;
                    case LiteralInline lit:
                        if (string.IsNullOrWhiteSpace(lit.Content.ToString())) break;
                        image = null;
                        return false;
                    default:
                        image = null;
                        return false;
                }
            }
            return image != null;
        }

        private Block BuildImageBlock(LinkInline link)
        {
            var alt = AltText(link);
            var url = link.Url ?? string.Empty;
            var box = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.06f)),
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = string.IsNullOrEmpty(alt) ? "图片" : alt,
                    Foreground = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.45f)),
                    FontSize = _t.Caption * _scale,
                    Margin = new Thickness(14, 10, 14, 10),
                },
            };
            var img = new Image { Stretch = Stretch.Uniform, MaxHeight = 520 * _scale, MaxWidth = 760 * _scale, SnapsToDevicePixels = true };

            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Http.GetByteArrayAsync(url).ContinueWith(t =>
                {
                    if (t.IsFaulted || t.Result == null) return;
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            var bmp = DecodeBytes(t.Result);
                            if (bmp == null) return;
                            img.Source = bmp;
                            box.Background = System.Windows.Media.Brushes.Transparent;
                            box.Child = img;
                        }
                        catch { }
                    }));
                });
            }
            else
            {
                var full = url;
                if (!Path.IsPathRooted(full) && !string.IsNullOrEmpty(_baseDir))
                    full = Path.Combine(_baseDir, Uri.UnescapeDataString(url));
                try
                {
                    if (File.Exists(full))
                    {
                        var bmp = Kit.FromFile(full);
                        if (bmp != null)
                        {
                            img.Source = bmp;
                            box.Background = System.Windows.Media.Brushes.Transparent;
                            box.Child = img;
                        }
                    }
                }
                catch { }
            }
            return new BlockUIContainer(box) { Margin = new Thickness(0, 2, 0, _gap + 2), TextAlignment = TextAlignment.Center };
        }

        private static BitmapSource DecodeBytes(byte[] data)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(data);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        private static string AltText(LinkInline link)
        {
            var sb = new StringBuilder();
            foreach (var child in link)
                if (child is LiteralInline lit) sb.Append(lit.Content.ToString());
            if (sb.Length == 0 && !string.IsNullOrEmpty(link.Title)) sb.Append(link.Title);
            return sb.ToString().Trim();
        }

        private Block BuildHero()
        {
            var cardH = Math.Max(_t.HeroHeight, 190) * _scale;
            var grid = new Grid { MinHeight = cardH, MaxWidth = 820 * _scale, HorizontalAlignment = HorizontalAlignment.Center };

            ImageSource brushImg = _heroOverride ?? Kit.Img(_t.HeroImage);
            Brush bg = brushImg != null
                ? new ImageBrush(brushImg) { Stretch = Stretch.UniformToFill }
                : Kit.Br(_t.BgCover);

            var card = new Border
            {
                CornerRadius = new CornerRadius(_t.RadiusModal),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(_t.InkDark, 0.55f)),
                BorderThickness = new Thickness(1),
                Background = bg,
                ClipToBounds = true,
            };
            grid.Children.Add(card);

            grid.Children.Add(new Border { Background = Kit.Br(_t.HeroScrim), CornerRadius = new CornerRadius(_t.RadiusModal) });

            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.44, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.56, GridUnitType.Star) });
            grid.Children.Add(cols);

            var texts = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(18, 14, 42 * _scale, 14),
            };
            Grid.SetColumn(texts, 1);
            cols.Children.Add(texts);

            texts.Children.Add(new TextBlock
            {
                Text = _heroTitle,
                FontFamily = Kit.DisplayFont(_t),
                FontSize = 30 * _scale,
                FontWeight = FontWeights.Bold,
                Foreground = Kit.Br(_t.HeroTitleColor),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Right,
                HorizontalAlignment = HorizontalAlignment.Right,
            });

            if (!string.IsNullOrEmpty(_heroSubtitle))
            {
                var subtitleText = new TextBlock
                {
                    Text = _heroSubtitle,
                    FontFamily = Kit.BodyFont(_t),
                    FontSize = (_t.BodySize - 1) * _scale,
                    Foreground = Kit.Br(_t.HeroSubtitleColor),
                    TextWrapping = TextWrapping.Wrap,
                };
                texts.Children.Add(new Border
                {
                    Background = Kit.Br(_t.HeroSubtitleBg),
                    CornerRadius = new CornerRadius(_t.RadiusInput),
                    Padding = new Thickness(11, 7, 11, 7),
                    Margin = new Thickness(0, 8 * _scale, 0, 0),
                    MaxWidth = 360 * _scale,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Child = subtitleText,
                });
            }

            return new BlockUIContainer(grid) { Margin = new Thickness(0, 24, 0, 14) };
        }

        // ==================== 文本摘要 ====================

        private static string FindFirstH1(MarkdownDocument doc)
        {
            if (doc == null) return null;
            foreach (var block in doc)
                if (block is HeadingBlock h && h.Level == 1)
                {
                    var text = MarkdownService.GetPlainText(h).Trim();
                    if (text.Length > 0) return text;
                }
            return null;
        }

        private static string FindFirstQuote(MarkdownDocument doc)
        {
            if (doc == null) return null;
            foreach (var block in doc)
            {
                if (block is not QuoteBlock quote) continue;
                var text = QuoteText(quote);
                if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
            }
            return null;
        }

        private static string QuoteText(QuoteBlock quote)
        {
            foreach (var child in quote)
                if (child is ParagraphBlock p)
                {
                    var text = PlainText(p.Inline);
                    if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
                }
            return null;
        }

        private static string PlainText(ContainerInline container)
        {
            if (container == null) return string.Empty;
            var sb = new StringBuilder();
            foreach (var inline in container.Descendants())
                switch (inline)
                {
                    case LiteralInline lit: sb.Append(lit.Content.ToString()); break;
                    case CodeInline code: sb.Append(code.Content.ToString()); break;
                }
            return sb.ToString();
        }

        private static string PlainText(MDBlock block)
        {
            if (block == null) return string.Empty;
            var sb = new StringBuilder();
            foreach (var inline in block.Descendants())
                if (inline is LiteralInline lit) sb.Append(lit.Content.ToString());
            return sb.ToString();
        }

        private static string ExtractHtmlText(HtmlBlock html) => html.Lines.ToString().Trim();

        public static int CountChars(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var n = 0;
            foreach (var ch in text)
                if (!char.IsWhiteSpace(ch) && ch != '#' && ch != '*' && ch != '`' && ch != '>' && ch != '-' && ch != '[' && ch != ']' && ch != '(' && ch != ')')
                    n++;
            return n;
        }
    }
}
