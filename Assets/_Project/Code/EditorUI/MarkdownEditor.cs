using System;
using System.Linq;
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
