using System;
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
    /// Markdown 编辑视图：一个多行 TextField + 格式操作。
    /// <para>
    /// 格式操作基于光标/选区做「包裹」或「行首插入」，全部通过 <see cref="ITextSelection"/>，
    /// 这样用户选中一段再点加粗才是符合直觉的。
    /// </para>
    /// </summary>
    public sealed class MarkdownEditor : VisualElement
    {
        private readonly TextField _field;

        /// <summary>命中行提示带：绝对定位铺在正文上，随内容一起滚动。</summary>
        private readonly VisualElement _hitBand;

        public event Action<string> TextChanged;

        public MarkdownEditor()
        {
            style.flexGrow = 1;
            style.flexDirection = FlexDirection.Column;

            _field = new TextField { multiline = true };
            _field.AddToClassList("mm-editor");
            _field.style.flexGrow = 1;
            _field.style.whiteSpace = WhiteSpace.Normal;

            _field.RegisterValueChangedCallback(evt => TextChanged?.Invoke(evt.newValue));

            // 引擎默认聚焦描边与设计语言冲突：聚焦时把内部所有元素的边框清零
            _field.RegisterCallback<FocusInEvent>(_ =>
            {
                ZeroBorder(_field);
                foreach (var v in _field.Query<VisualElement>().ToList()) ZeroBorder(v);
            });

            Add(_field);

            // 命中提示带：画在文字之上、不吃点击。查找跳转时用它标出「就在这一行」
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
            Add(_hitBand);
        }

        private static void ZeroBorder(VisualElement e)
        {
            e.style.borderTopWidth = 0;
            e.style.borderBottomWidth = 0;
            e.style.borderLeftWidth = 0;
            e.style.borderRightWidth = 0;
        }

        public TextField Field => _field;

        public string Text
        {
            get => _field.value ?? string.Empty;
            set
            {
                if (_field.value == value) return;
                _field.SetValueWithoutNotify(value ?? string.Empty);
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

            // 换到「本元素」的坐标系：_editor 与内部文本元素都在同一段滚动内容里，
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
        /// 它没有布局（宽高 NaN），按「有真实宽度」挑</summary>
        private TextElement FindInputText()
        {
            foreach (var candidate in _field.Query<TextElement>().ToList())
                if (!float.IsNaN(candidate.layout.width) && candidate.layout.width > 1f) return candidate;
            return null;
        }

        /// <summary>
        /// 按给定宽度测高。宽度模式必须是 AtMost —— Exactly 只定宽不折行，
        /// 长段落测出来会比真实排版矮一截（差的那几段正好是折行的）。
        /// </summary>
        private static float MeasureHeight(TextElement element, string text, float width)
            => element.MeasureTextSize(text, width, MeasureMode.AtMost, 0, MeasureMode.Undefined).y;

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
