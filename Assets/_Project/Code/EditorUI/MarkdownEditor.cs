using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.EditorUI
{
    public enum MarkdownFormat
    {
        Bold,
        Italic,
        Highlight,
        Strike,
        InlineCode,
        Heading1,
        Heading2,
        BulletList,
        OrderedList,
        Quote,
        Link,
        Image,
        Table,
        Divider,
    }

    /// <summary>
    /// Markdown 编辑视图：左侧行号槽 + 一个多行 TextField + 格式操作。
    /// <para>
    /// 格式操作基于光标/选区做「包裹」或「行首插入」，全部通过 <see cref="ITextSelection"/>，
    /// 这样用户选中一段再点加粗才是符合直觉的。
    /// </para>
    /// <para>
    /// 行号与当前行高亮都建立在一张「行位置表」上：<see cref="_lineTops"/> / <see cref="_lineHeights"/>
    /// 按 <b>逻辑行</b>（<c>\n</c> 分隔）记录每行相对正文顶部的 y 与高度。自动折行的一行会有多行高，
    /// 所以这张表不能靠「行号 × 行高」算，得真的排版；为了不拖慢输入，只对<b>可能折行</b>的行去测量，
    /// 其余行直接按单行高度累加。
    /// </para>
    /// </summary>
    public sealed class MarkdownEditor : VisualElement
    {
        /// <summary>数字右端到分隔线的距离。</summary>
        private const float GutterGap = 10f;

        /// <summary>单个数字的估算宽度（行号槽宽度按位数算）。</summary>
        private const float GutterDigitWidth = 7.4f;

        private const float GutterPadLeft = 6f;

        /// <summary>行号字号：比正文小一档，且固定下来 —— 行号不需要跟随主题缩放。</summary>
        private const int GutterFontSize = 11;

        private readonly TextField _field;

        /// <summary>Tab 键插入的空格数（设置项）。≤0 时不拦截，交还焦点导航。</summary>
        public int TabSpaces { get; set; } = 4;
        private readonly VisualElement _content;
        private readonly VisualElement _gutter;
        private readonly VisualElement _gutterDivider;
        private readonly VisualElement _hitBand;
        private readonly VisualElement _lineBand;
        private readonly List<Label> _numbers = new List<Label>();

        // ---- 行位置表（按容量复用，避免每次重建都分配新数组）----
        private float[] _lineTops = Array.Empty<float>();
        private float[] _lineHeights = Array.Empty<float>();
        private int[] _lineStarts = Array.Empty<int>();
        private int _lineCount;
        private bool _mapDirty = true;
        private float _mapWidth = -1f;

        /// <summary>正文第一行的顶相对本元素顶部的偏移（含 TextField 内边距）。</summary>
        private float _textOriginY;

        private int _gutterDigits = -1;
        private int _bandLine = -1;
        private double _lastRebuildAt = -1;

        /// <summary>缓存的可见窗口，用于行号虚拟化：只维护视口内那几十个 Label。</summary>
        private int _winFrom = -1;
        private int _winTo = -1;

        private ScrollView _scroll;
        private TextElement _input;

        private Color _gutterTextColor = new Color(0f, 0f, 0f, 0.35f);
        private Color _dividerColor = new Color(0f, 0f, 0f, 0.08f);
        private Color _currentLineColor = new Color(0.5f, 0.5f, 0.5f, 0.08f);

        public event Action<string> TextChanged;

        public MarkdownEditor()
        {
            style.flexGrow = 1;
            style.flexDirection = FlexDirection.Row;
            style.minWidth = 0;

            // 行号槽：不吃点击，超出裁掉（只放视口内的行号）
            _gutter = new VisualElement { name = "mm-editor-gutter", pickingMode = PickingMode.Ignore };
            _gutter.style.flexShrink = 0;
            _gutter.style.width = 32f;
            _gutter.style.overflow = Overflow.Hidden;
            Add(_gutter);

            _gutterDivider = new VisualElement { name = "mm-editor-gutter-divider", pickingMode = PickingMode.Ignore };
            _gutterDivider.style.position = Position.Absolute;
            _gutterDivider.style.top = 0;
            _gutterDivider.style.bottom = 0;
            _gutterDivider.style.right = 0;
            _gutterDivider.style.width = 1;
            _gutterDivider.style.backgroundColor = _dividerColor;
            _gutter.Add(_gutterDivider);

            // 正文区：TextField 与两条提示带都在这里，坐标以它为准（不含行号槽）
            _content = new VisualElement { name = "mm-editor-content" };
            _content.style.flexGrow = 1;
            _content.style.flexDirection = FlexDirection.Column;
            _content.style.minWidth = 0;
            Add(_content);

            _field = new TextField { multiline = true };
            _field.AddToClassList("mm-editor");
            _field.style.flexGrow = 1;
            _field.style.whiteSpace = WhiteSpace.Normal;

            _field.RegisterValueChangedCallback(evt =>
            {
                _mapDirty = true;
                TextChanged?.Invoke(evt.newValue);
            });

            // 引擎默认聚焦描边与设计语言冲突：聚焦时把内部所有元素的边框清零
            _field.RegisterCallback<FocusInEvent>(_ =>
            {
                ZeroBorder(_field);
                foreach (var v in _field.Query<VisualElement>().ToList()) ZeroBorder(v);
            });

            _content.Add(_field);

            // 当前行高亮：画在文字之上（TextField 自己有底色，画在下面会被盖住），
            // 半透明淡色，不吃点击，随内容一起滚动
            _lineBand = new VisualElement { name = "mm-editor-current-line", pickingMode = PickingMode.Ignore };
            _lineBand.style.position = Position.Absolute;
            _lineBand.style.left = 0;
            _lineBand.style.right = 0;
            _lineBand.style.top = 0;
            _lineBand.style.height = 18;
            _lineBand.style.display = DisplayStyle.None;
            _lineBand.style.backgroundColor = _currentLineColor;
            _lineBand.style.borderTopLeftRadius = 4;
            _lineBand.style.borderTopRightRadius = 4;
            _lineBand.style.borderBottomLeftRadius = 4;
            _lineBand.style.borderBottomRightRadius = 4;
            _content.Add(_lineBand);

            // 命中提示带：查找跳转时用它标出「就在这一行」
            _hitBand = new VisualElement { name = "mm-editor-hit", pickingMode = PickingMode.Ignore };
            _hitBand.style.position = Position.Absolute;
            _hitBand.style.left = 0;
            _hitBand.style.right = 0;
            _hitBand.style.top = 0;
            _hitBand.style.height = 20;
            _hitBand.style.display = DisplayStyle.None;
            _hitBand.style.borderTopLeftRadius = 4;
            _hitBand.style.borderTopRightRadius = 4;
            _hitBand.style.borderBottomLeftRadius = 4;
            _hitBand.style.borderBottomRightRadius = 4;
            _content.Add(_hitBand);

            // 行号/高亮跟随：光标移动、滚动、窗口改宽都没有事件可靠地覆盖到，
            // 统一在 16ms 的节拍里比对几个数（都是读字段，不做排版），有变化才动
            schedule.Execute(Tick).Every(16);
        }

        private static void ZeroBorder(VisualElement e)
        {
            e.style.borderTopWidth = 0;
            e.style.borderBottomWidth = 0;
            e.style.borderLeftWidth = 0;
            e.style.borderRightWidth = 0;
        }

        /// <summary>
        /// 行号槽与当前行高亮的三处颜色。EditorUI 不依赖 Theme，
        /// 颜色由宿主按当前皮肤令牌传进来。
        /// </summary>
        public void SetChrome(Color gutterText, Color divider, Color currentLine)
        {
            _gutterTextColor = gutterText;
            _dividerColor = divider;
            _currentLineColor = currentLine;

            _gutterDivider.style.backgroundColor = divider;
            _lineBand.style.backgroundColor = currentLine;
            foreach (var label in _numbers) label.style.color = gutterText;
            _bandLine = -1;   // 强制下一次重画当前行
        }

        public TextField Field => _field;

        public string Text
        {
            get => _field.value ?? string.Empty;
            set
            {
                if (_field.value == value) return;
                _field.SetValueWithoutNotify(value ?? string.Empty);
                _mapDirty = true;
                TextChanged?.Invoke(_field.value);
            }
        }

        public void Focus() => _field.Focus();

        /// <summary>选中一段文本（查找跳转用），同时聚焦让 TextField 自动滚到可见处。</summary>
        public void SelectRange(int start, int length)
        {
            var selection = _field.textSelection;
            if (selection == null) return;

            var max = Text.Length;
            start = Math.Clamp(start, 0, max);
            var end = Math.Clamp(start + length, start, max);

            _field.Focus();
            selection.SelectRange(start, end);
        }

        /// <summary>把光标放到指定位置（撤销/重做后恢复位置用）。</summary>
        public void SetCursor(int index)
        {
            var selection = _field.textSelection;
            if (selection == null) return;

            var max = Text.Length;
            index = Math.Clamp(index, 0, max);
            selection.SelectRange(index, index);
        }

        /// <summary>
        /// 在光标/选区处插入 <see cref="TabSpaces"/> 个空格并返回新光标位置。
        /// Tab 键拦截在 AppShell 的根级回调里做（UITK 的焦点导航时序靠单点无法兼顾）。
        /// </summary>
        public int InsertTabSpaces()
        {
            if (TabSpaces <= 0) return -1;

            var selection = _field.textSelection;
            if (selection == null) return -1;

            var text = Text;
            var start = Math.Clamp(Math.Min(selection.selectIndex, selection.cursorIndex), 0, text.Length);
            var end = Math.Clamp(Math.Max(selection.selectIndex, selection.cursorIndex), 0, text.Length);
            var spaces = new string(' ', TabSpaces);
            ReplaceRange(start, end, spaces, start + spaces.Length, start + spaces.Length);
            return start + spaces.Length;
        }

        /// <summary>
        /// 把命中位置亮出来：在命中所在行铺一条淡色提示带，返回该行相对内容顶部的 y
        /// （算不出来时返回 -1）。
        /// <para>
        /// 编辑器外面还套着一层 ScrollView、TextField 自己是撑满高度的，
        /// 所以「聚焦后自动滚到光标」在这是失效的 —— 位置在这里算，滚动交给宿主。
        /// </para>
        /// </summary>
        public float RevealRange(int start, int length, Color color)
        {
            var text = Text;
            var textElement = FindInputText();
            if (textElement == null || text.Length == 0)
            {
                HideHitBand();
                return -1f;
            }

            var pad = textElement.resolvedStyle;
            var width = textElement.contentRect.width;
            if (!(width > 1f))
            {
                HideHitBand();
                return -1f;
            }

            // 行高：单行与两行的高度差，比自己乘系数靠谱
            var lineHeight = MeasureHeight(textElement, "A\nA", width) - MeasureHeight(textElement, "A", width);
            if (!(lineHeight > 1f)) lineHeight = pad.fontSize * 1.5f;

            start = Math.Clamp(start, 0, text.Length);

            // 命中行的位置 = 真实排版总高 − 从命中点起算的后半段高度。
            // 用「真实高度」当锚点，测量误差只来自后半段这一处，不会像累加前缀那样越攒越多；
            // 命中点落在行中间时，后半段的第一行会被算作一整行，正好抵掉这半行。
            var suffix = text.Substring(start);
            var top = textElement.contentRect.height - MeasureHeight(textElement, suffix, width);
            // 后半段的第一行若是「半行」（命中点落在行中间），它不会被算进测量高度，
            // 这里补掉这一行，提示带才落在命中行上而不是下一行
            if (start > 0 && text[start - 1] != '\n') top -= lineHeight;

            // 换到「本元素」的坐标系：_content 与内部文本元素都在同一段滚动内容里，
            // 世界坐标相减即本地偏移，不受滚动位置影响
            top += textElement.worldBound.yMin - worldBound.yMin + pad.paddingTop;

            _hitBand.style.display = DisplayStyle.Flex;
            _hitBand.style.top = Mathf.Max(0f, top - 2f);
            _hitBand.style.height = Mathf.Max(lineHeight, 8f) + 4f;
            _hitBand.style.backgroundColor = color;
            return top;
        }

        /// <summary>收起命中提示带（关掉查找条、清空查询词时用）。</summary>
        public void HideHitBand()
        {
            if (_hitBand != null) _hitBand.style.display = DisplayStyle.None;
        }

        /// <summary>取输入区那个 TextElement：TextField 内部还有一个隐藏的 label，
        /// 它没有布局（宽高 NaN），按「有真实宽度」挑。查到就缓存，避免每帧遍历子树。</summary>
        private TextElement FindInputText()
        {
            if (_input != null && _input.panel != null) return _input;

            foreach (var candidate in _field.Query<TextElement>().ToList())
            {
                if (float.IsNaN(candidate.layout.width) || candidate.layout.width <= 1f) continue;
                _input = candidate;
                return _input;
            }
            return null;
        }

        /// <summary>
        /// 按给定宽度测高。宽度模式必须是 AtMost —— Exactly 只定宽不折行，
        /// 长段落测出来会比真实排版矮一截（差的那几段正好是折行的）。
        /// </summary>
        private static float MeasureHeight(TextElement element, string text, float width)
            => element.MeasureTextSize(text, width, MeasureMode.AtMost, 0, MeasureMode.Undefined).y;

        // ==================== 行位置表 ====================

        private void Tick()
        {

            var element = FindInputText();
            if (element == null) return;

            // 宽度变了（拖分隔线、调窗口、换字体）就要重排；滚动不会改 contentRect，不会误触
            if (Mathf.Abs(element.contentRect.width - _mapWidth) > 0.5f) _mapDirty = true;

            if (_mapDirty)
            {
                // 大文档不做逐键重建：等手停下来再算，避免连续输入时每帧几千次排版测量
                var interval = Text.Length > 40000 ? 0.12 : 0.0;
                var now = Time.realtimeSinceStartupAsDouble;
                if (interval <= 0.0 || now - _lastRebuildAt >= interval)
                {
                    _lastRebuildAt = now;
                    if (DeniaMd.Core.PerfProbe.Enabled)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        RebuildLineMap(element);
                        sw.Stop();
                        DeniaMd.Core.PerfProbe.LogRebuild(sw.Elapsed.TotalMilliseconds, _lineCount);
                    }
                    else
                    {
                        RebuildLineMap(element);
                    }
                }
            }

            UpdateGutterWindow();
            UpdateCurrentLineBand();
        }

        private void RebuildLineMap(TextElement element)
        {
            var width = element.contentRect.width;
            if (!(width > 1f) || element.contentRect.height <= 1f) return;   // 还没排版，下一帧再试

            var text = Text;
            var fontSize = element.resolvedStyle.fontSize;
            if (!(fontSize > 1f)) fontSize = 14f;

            // 行高：单行与两行的高度差（与 RevealRange 同一口径）
            var lineHeight = MeasureHeight(element, "A\nA", width) - MeasureHeight(element, "A", width);
            if (!(lineHeight > 1f)) lineHeight = fontSize * 1.5f;

            var count = 1;
            for (var i = 0; i < text.Length; i++) if (text[i] == '\n') count++;

            EnsureCapacity(count);

            var starts = 0;
            _lineStarts[starts++] = 0;
            for (var i = 0; i < text.Length; i++) if (text[i] == '\n') _lineStarts[starts++] = i + 1;

            var y = 0f;
            for (var i = 0; i < count; i++)
            {
                var begin = _lineStarts[i];
                var end = i + 1 < count ? _lineStarts[i + 1] - 1 : text.Length;
                var length = Mathf.Max(0, end - begin);

                // 只有「按全角字符算都塞不下一行」的行才真去排版测量：普通 Markdown 行远小于这个宽度，
                // 10 万字符的文档里这条捷径能省掉绝大部分 MeasureTextSize。
                // 不用「平均字宽」去估 —— 估低了会把折行误判成单行，行号会整体错位，宁可多测几行
                var height = lineHeight;
                if (length * fontSize > width * 0.97f)
                {
                    var measured = MeasureHeight(element, text.Substring(begin, length), width);
                    if (measured > 1f) height = measured;
                }

                _lineTops[i] = y;
                _lineHeights[i] = height;
                y += height;
            }

            // 与真实排版高度对齐：累加出来的总高和 contentRect 有系统偏差时按比例分摊，
            // 否则文档一长，行号会越往下越偏（实测每行差零点几像素，一百行就差一行）
            var real = element.contentRect.height;
            if (real > 1f && y > 1f && Mathf.Abs(real - y) > 1.5f)
            {
                var k = real / y;
                for (var i = 0; i < count; i++)
                {
                    _lineTops[i] *= k;
                    _lineHeights[i] *= k;
                }
            }

            var pad = element.resolvedStyle;
            _textOriginY = element.worldBound.yMin - worldBound.yMin + pad.paddingTop;

            _lineCount = count;
            _mapWidth = width;
            _mapDirty = false;

            UpdateGutterWidth();
            _winFrom = -1;                 // 行数/位置都换了，强制重画可见窗口
            UpdateGutterWindow();
            UpdateCurrentLineBand(force: true);
        }

        private void EnsureCapacity(int count)
        {
            if (_lineTops.Length >= count && _lineHeights.Length >= count && _lineStarts.Length >= count) return;

            var size = Mathf.Max(64, Mathf.NextPowerOfTwo(count));
            Array.Resize(ref _lineTops, size);
            Array.Resize(ref _lineHeights, size);
            Array.Resize(ref _lineStarts, size);
        }

        private void UpdateGutterWidth()
        {
            var digits = Mathf.Max(2, _lineCount.ToString().Length);
            if (digits == _gutterDigits) return;

            _gutterDigits = digits;
            _gutter.style.width = GutterPadLeft + digits * GutterDigitWidth + GutterGap;

            // 槽变宽 → 正文可用宽度变了 → 得按新宽度重排一次（下一次 Tick 会做）
            _mapWidth = -1f;
            _mapDirty = true;
        }

        /// <summary>行号虚拟化：只给视口里的行放 Label，池子按需长。</summary>
        private void UpdateGutterWindow()
        {
            if (_lineCount <= 0) return;

            // 切换模式会把编辑器搬到另一个面板里，缓存的祖先滚动容器会失效，这里补一次
            if (_scroll == null || _scroll.panel == null)
                _scroll = this.GetFirstAncestorOfType<ScrollView>();
            var scroll = _scroll;
            var top = 0f;
            var viewHeight = 0f;
            if (scroll != null)
            {
                top = scroll.scrollOffset.y;
                viewHeight = scroll.contentViewport.layout.height;
            }
            if (!(viewHeight > 1f)) viewHeight = layout.height;
            if (!(viewHeight > 1f)) return;

            var from = LineAt(top);
            var to = Mathf.Min(_lineCount - 1, LineAt(top + viewHeight));
            if (from == _winFrom && to == _winTo) return;

            _winFrom = from;
            _winTo = to;

            var need = to - from + 1;
            while (_numbers.Count < need) _numbers.Add(CreateNumberLabel());

            for (var i = 0; i < _numbers.Count; i++)
            {
                var label = _numbers[i];
                var line = from + i;
                if (line > to)
                {
                    label.style.display = DisplayStyle.None;
                    continue;
                }

                label.style.display = DisplayStyle.Flex;
                label.text = (line + 1).ToString();
                label.style.color = _gutterTextColor;
                label.style.top = _textOriginY + _lineTops[line];
                label.style.height = Mathf.Max(8f, _lineHeights[line]);
            }
        }

        private Label CreateNumberLabel()
        {
            var label = new Label { pickingMode = PickingMode.Ignore, name = "mm-editor-lineno" };
            label.style.position = Position.Absolute;
            label.style.left = 0;
            label.style.right = GutterGap;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.fontSize = GutterFontSize;
            label.style.unityTextAlign = TextAnchor.MiddleRight;
            label.style.color = _gutterTextColor;
            _gutter.Add(label);
            return label;
        }

        /// <summary>给定内容内的 y，返回它落在第几个逻辑行（0 起）。</summary>
        private int LineAt(float y)
        {
            var low = 0;
            var high = _lineCount - 1;
            while (low < high)
            {
                var mid = (low + high) / 2;
                if (_lineTops[mid] + _lineHeights[mid] * 0.5f < y) low = mid + 1;
                else high = mid;
            }
            return low;
        }

        /// <summary>给定字符偏移，返回它所在的逻辑行（0 起）。</summary>
        private int LineIndexOf(int index)
        {
            if (_lineCount <= 0) return -1;

            var low = 0;
            var high = _lineCount - 1;
            while (low < high)
            {
                var mid = (low + high + 1) / 2;
                if (_lineStarts[mid] <= index) low = mid;
                else high = mid - 1;
            }
            return low;
        }

        private void UpdateCurrentLineBand(bool force = false)
        {
            var selection = _field.textSelection;
            var caret = selection?.cursorIndex ?? -1;
            var line = caret < 0 ? -1 : LineIndexOf(caret);

            if (!force && line == _bandLine) return;
            _bandLine = line;

            if (line < 0 || line >= _lineCount || _lineCount <= 0)
            {
                _lineBand.style.display = DisplayStyle.None;
                return;
            }

            _lineBand.style.display = DisplayStyle.Flex;
            _lineBand.style.top = _textOriginY + _lineTops[line];
            _lineBand.style.height = Mathf.Max(6f, _lineHeights[line]);
            _lineBand.style.backgroundColor = _currentLineColor;
        }

        // ==================== 格式命令 ====================

        /// <summary>对当前选区/光标应用一个 Markdown 格式。</summary>
        public void ApplyFormat(MarkdownFormat format)
        {
            var selection = _field.textSelection;
            if (selection == null) return;

            var text = Text;
            var start = Math.Min(selection.selectIndex, selection.cursorIndex);
            var end = Math.Max(selection.selectIndex, selection.cursorIndex);
            start = Math.Clamp(start, 0, text.Length);
            end = Math.Clamp(end, 0, text.Length);

            switch (format)
            {
                case MarkdownFormat.Bold:
                    Wrap(selection, text, start, end, "**", "**", "粗体");
                    break;
                case MarkdownFormat.Italic:
                    Wrap(selection, text, start, end, "*", "*", "斜体");
                    break;
                case MarkdownFormat.Highlight:
                    Wrap(selection, text, start, end, "==", "==", "高亮");
                    break;
                case MarkdownFormat.Strike:
                    Wrap(selection, text, start, end, "~~", "~~", "删除线");
                    break;
                case MarkdownFormat.InlineCode:
                    Wrap(selection, text, start, end, "`", "`", "代码");
                    break;
                case MarkdownFormat.Heading1:
                    PrefixLine(selection, text, start, end, "# ");
                    break;
                case MarkdownFormat.Heading2:
                    PrefixLine(selection, text, start, end, "## ");
                    break;
                case MarkdownFormat.BulletList:
                    PrefixLine(selection, text, start, end, "- ");
                    break;
                case MarkdownFormat.OrderedList:
                    PrefixLine(selection, text, start, end, "1. ");
                    break;
                case MarkdownFormat.Quote:
                    PrefixLine(selection, text, start, end, "> ");
                    break;
                case MarkdownFormat.Link:
                    Wrap(selection, text, start, end, "[", "](https://)", "链接文字");
                    break;
                case MarkdownFormat.Image:
                    Wrap(selection, text, start, end, "![", "](图片地址)", "图片说明");
                    break;
                case MarkdownFormat.Table:
                    InsertBlock(selection, text, start,
                        "| 列 1 | 列 2 |\n|---|---|\n| a | b |\n");
                    break;
                case MarkdownFormat.Divider:
                    InsertBlock(selection, text, start, "\n---\n");
                    break;
            }
        }

        /// <summary>
        /// 替换 [start,end) 区间并重设选区。
        /// <c>ITextSelection</c> 没有 ReplaceSelection，直接操作 value 反而更可控。
        /// </summary>
        private void ReplaceRange(int start, int end, string replacement, int selectFrom, int selectTo)
        {
            var text = Text;
            start = Math.Clamp(start, 0, text.Length);
            end = Math.Clamp(end, start, text.Length);

            var updated = text.Substring(0, start) + replacement + text.Substring(end);
            _field.value = updated;      // 触发 TextChanged → 模型更新

            var selection = _field.textSelection;
            selection?.SelectRange(selectFrom, selectTo);
        }

        private void Wrap(ITextSelection selection, string text, int start, int end, string open, string close,
            string placeholder)
        {
            var selected = text.Substring(start, end - start);
            if (selected.Length == 0) selected = placeholder;

            ReplaceRange(start, end, open + selected + close,
                start + open.Length, start + open.Length + selected.Length);
        }

        private void PrefixLine(ITextSelection selection, string text, int start, int end, string prefix)
        {
            // 退到行首
            var lineStart = start;
            while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;

            // 已经以该前缀开头则取消（再点一次 = 取消格式）
            var hasPrefix = lineStart + prefix.Length <= text.Length &&
                            string.CompareOrdinal(text, lineStart, prefix, 0, prefix.Length) == 0;

            if (hasPrefix)
            {
                ReplaceRange(lineStart, lineStart + prefix.Length, string.Empty,
                    Math.Max(0, start - prefix.Length), Math.Max(0, end - prefix.Length));
                return;
            }

            ReplaceRange(lineStart, lineStart, prefix, start + prefix.Length, end + prefix.Length);
        }

        private void InsertBlock(ITextSelection selection, string text, int start, string block)
        {
            // 前后补空行，避免和上一段黏在一起
            var needsLeadingNewline = start > 0 && text[start - 1] != '\n';
            var insertion = (needsLeadingNewline ? "\n" : string.Empty) + block;
            var caret = start + insertion.Length;

            ReplaceRange(start, start, insertion, caret, caret);
        }
    }
}
