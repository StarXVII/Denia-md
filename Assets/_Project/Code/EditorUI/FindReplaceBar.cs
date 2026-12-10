using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.EditorUI
{
    /// <summary>
    /// 查找 / 替换条：贴在编辑区上方，Ctrl+F 打开、Esc 关闭。
    /// 只做「当前命中」的高亮（选中即高亮），不做全文多命中着色 ——
    /// UI Toolkit 的 TextField 无法绘制多处高亮，硬做要自绘文本层，不在本轮范围。
    /// </summary>
    public sealed class FindReplaceBar : VisualElement
    {
        private readonly TextField _query;
        private readonly TextField _replacement;
        private readonly Label _count;
        private readonly VisualElement _replaceRow;
        private readonly Button _toggleReplace;

        private readonly List<Button> _glyphButtons = new List<Button>();
        private List<int> _hits = new List<int>();
        private int _current = -1;
        private bool _caseSensitive;

        /// <summary>查询文本变化（宿主据此重新算命中）。</summary>
        public event Action<string> QueryChanged;

        /// <summary>跳到某个命中（起始下标 + 长度）。</summary>
        public event Action<int, int> NavigateRequested;

        /// <summary>替换当前命中 / 全部替换。</summary>
        public event Action ReplaceRequested;

        public event Action ReplaceAllRequested;
        public event Action Closed;

        public FindReplaceBar()
        {
            name = "mm-findbar";
            style.flexDirection = FlexDirection.Column;
            style.flexShrink = 0;
            style.display = DisplayStyle.None;
            style.paddingLeft = 12;
            style.paddingRight = 12;
            style.paddingTop = 8;
            style.paddingBottom = 8;

            // ---- 第一行：查找 ----
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            _query = new TextField { name = "find-query" };
            ZeroFieldBorder(_query);
            _query.style.flexGrow = 1;
            _query.style.marginRight = 8;
            _query.RegisterValueChangedCallback(evt =>
            {
                _current = -1;
                QueryChanged?.Invoke(evt.newValue);
            });
            _query.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); return; }
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                Step(evt.shiftKey ? -1 : 1);
                evt.StopPropagation();
            });
            row.Add(_query);

            _count = new Label("0/0");
            _count.style.minWidth = 44;
            _count.style.unityTextAlign = UnityEngine.TextAnchor.MiddleCenter;
            row.Add(_count);

            row.Add(MakeGlyphButton("‹", "上一个（Shift+Enter）", () => Step(-1)));
            row.Add(MakeGlyphButton("›", "下一个（Enter）", () => Step(1)));

            _toggleReplace = MakeGlyphButton("⇄", "切换替换行", ToggleReplaceRow);
            row.Add(_toggleReplace);

            row.Add(MakeGlyphButton("×", "关闭（Esc）", Close));

            Add(row);

            // ---- 第二行：替换 ----
            _replaceRow = new VisualElement();
            _replaceRow.style.flexDirection = FlexDirection.Row;
            _replaceRow.style.alignItems = Align.Center;
            _replaceRow.style.marginTop = 8;
            _replaceRow.style.display = DisplayStyle.None;

            _replacement = new TextField { name = "find-replace" };
            ZeroFieldBorder(_replacement);
            _replacement.style.flexGrow = 1;
            _replacement.style.marginRight = 8;
            _replacement.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); return; }
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                ReplaceRequested?.Invoke();
                evt.StopPropagation();
            });
            _replaceRow.Add(_replacement);

            var replaceOne = MakeTextButton("替换", () => ReplaceRequested?.Invoke());
            replaceOne.style.marginRight = 6;
            _replaceRow.Add(replaceOne);

            _replaceRow.Add(MakeTextButton("全部替换", () => ReplaceAllRequested?.Invoke()));

            Add(_replaceRow);
        }

        /// <summary>去掉内置主题的蓝色焦点圈：与设计语言冲突（编辑器里也这么处理）。</summary>
        private static void ZeroFieldBorder(TextField field)
        {
            void Zero(VisualElement e)
            {
                e.style.borderTopWidth = 0;
                e.style.borderBottomWidth = 0;
                e.style.borderLeftWidth = 0;
                e.style.borderRightWidth = 0;
            }

            Zero(field);
            field.RegisterCallback<FocusInEvent>(_ =>
            {
                Zero(field);
                foreach (var v in field.Query<VisualElement>().ToList()) Zero(v);
            });
        }

        public string Query => _query.value ?? string.Empty;

        /// <summary>程序化设置查询词（调试参数用），会触发一次 QueryChanged。</summary>
        public void SetQuery(string query) => _query.value = query ?? string.Empty;

        public string Replacement => _replacement.value ?? string.Empty;

        public bool CaseSensitive => _caseSensitive;

        /// <summary>当前命中的起始下标；没有命中时为 -1。</summary>
        public int CurrentHit => _current;

        /// <summary>打开面板并聚焦输入框。<paramref name="withReplace"/> 为真时展开替换行。</summary>
        public void Open(bool withReplace)
        {
            style.display = DisplayStyle.Flex;
            _replaceRow.style.display = withReplace ? DisplayStyle.Flex : DisplayStyle.None;
            _query.schedule.Execute(() => _query.Focus()).ExecuteLater(0);
        }

        public void Close()
        {
            style.display = DisplayStyle.None;
            _replaceRow.style.display = DisplayStyle.None;
            Closed?.Invoke();
        }

        public bool IsOpen => resolvedStyle.display == DisplayStyle.Flex;

        /// <summary>宿主算完命中后回填，刷新「3 / 12」并定位到第一个。</summary>
        public void SetHits(List<int> hits, int length, bool jumpToFirst)
        {
            _hits = hits ?? new List<int>();
            if (_hits.Count == 0)
            {
                _current = -1;
                _count.text = string.IsNullOrEmpty(Query) ? "0/0" : "0/0";
                return;
            }

            if (jumpToFirst || _current < 0) _current = _hits[0];
            RefreshCount();
            if (jumpToFirst) NavigateRequested?.Invoke(_current, length);
        }

        /// <summary>宿主完成跳转后同步当前项。</summary>
        public void SetCurrent(int position)
        {
            _current = position;
            RefreshCount();
        }

        public void Step(int direction)
        {
            if (_hits.Count == 0)
            {
                QueryChanged?.Invoke(Query);
                return;
            }

            _current = FindMatcher.Navigate(_hits, _current, direction);
            RefreshCount();
            NavigateRequested?.Invoke(_current, Query.Length);
        }

        public void ToggleReplaceRow()
        {
            _replaceRow.style.display = _replaceRow.resolvedStyle.display == DisplayStyle.Flex
                ? DisplayStyle.None
                : DisplayStyle.Flex;
            if (_replaceRow.resolvedStyle.display == DisplayStyle.Flex)
                _replacement.schedule.Execute(() => _replacement.Focus()).ExecuteLater(0);
        }

        private void RefreshCount()
        {
            var index = FindMatcher.IndexOf(_hits, _current);
            _count.text = _hits.Count == 0 ? "0/0" : $"{index}/{_hits.Count}";
        }

        private Button MakeTextButton(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text, focusable = false };
            b.AddToClassList("mm-btn");
            b.AddToClassList("mm-btn--small");
            return b;
        }

        private Button MakeGlyphButton(string glyph, string tip, Action onClick)
        {
            var b = new Button(onClick) { text = glyph, tooltip = tip, focusable = false };
            b.style.width = 26;
            b.style.height = 26;
            b.style.marginLeft = 2;
            b.style.backgroundColor = Color.clear;
            b.style.borderTopWidth = 0;
            b.style.borderBottomWidth = 0;
            b.style.borderLeftWidth = 0;
            b.style.borderRightWidth = 0;
            b.style.borderTopLeftRadius = 6;
            b.style.borderTopRightRadius = 6;
            b.style.borderBottomLeftRadius = 6;
            b.style.borderBottomRightRadius = 6;
            b.style.fontSize = 15;

            // 悬停给一点底色，否则扁平按钮看不出可点
            b.RegisterCallback<PointerEnterEvent>(_ =>
                b.style.backgroundColor = new Color(0f, 0f, 0f, 0.06f));
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = Color.clear);

            _glyphButtons.Add(b);
            return b;
        }

        /// <summary>
        /// 皮肤绑定。刻意收裸色值而不是 SkinTokens —— EditorUI 不能反向依赖 Theme/Shell，
        /// 否则程序集成环。
        /// </summary>
        public void Bind(Color background, Color text, Color border, float captionSize, float hairline)
        {
            style.backgroundColor = background;
            style.borderBottomWidth = hairline;
            style.borderBottomColor = border;
            _count.style.color = text;
            _count.style.fontSize = captionSize;
            foreach (var b in _glyphButtons) b.style.color = text;
        }
    }
}
