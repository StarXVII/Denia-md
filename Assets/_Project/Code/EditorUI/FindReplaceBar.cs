using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.EditorUI
{
    /// <summary>
    /// 查找条：贴在编辑区上方，Ctrl+F 打开、Esc 关闭。
    /// <para>
    /// 外观全部走 <c>Resources/UI/search</c> 素材表：外框（含投影）/ 输入框底 /
    /// 方按钮（奶油・粉）/ 胶囊底 / 图标 / 占位文字。
    /// 命中计数 0/0 用代码画 —— 数字是动态的，贴图只能写死一个值。
    /// 贴图缺失时逐项回退到纯色几何，不至于整条消失。
    /// </para>
    /// 只做「当前命中」的高亮（选中即高亮），不做全文多命中着色 ——
    /// UI Toolkit 的 TextField 无法绘制多处高亮，硬做要自绘文本层，不在本轮范围。
    /// </summary>
    public sealed class FindReplaceBar : VisualElement
    {
        // ---- 素材名（都在 Resources/UI/search/ 下）----
        private const string ArtDir = "UI/search/";
        private const string ArtOuter = "search_bar_outer_with_shadow";
        private const string ArtInput = "input_box_base";
        private const string ArtBtnCream = "btn_square_cream";
        private const string ArtBtnPink = "btn_square_pink";
        private const string ArtPill = "btn_pill_light";
        private const string ArtPlaceholder = "label_search_placeholder";

        // ---- 几何：尺寸集中在这里，改外观只动这一块 ----
        private const float RowHeight = 40f;
        private const float SquareSize = 36f;
        private const float ButtonGap = 7f;
        private const float InputGap = 10f;
        private const float PillHeight = 28f;
        private const float IconHeight = 17f;
        private const float SearchIconHeight = 18f;
        private const float PadLeft = 12f;
        private const float PadRight = 12f;
        private const float PadInner = 7f;      // 胶囊内的上下留白
        // 外框素材 = 胶囊(131px) + 底部投影(19px)。铺满时胶囊只占上 87.3%，
        // 内边距得按这个比例补，内容才会在胶囊里居中；否则贴着胶囊底边，整条看着「偏下」。
        private const float OuterCapsuleRatio = 131f / 150f;

        private readonly TextField _query;
        private readonly Label _count;
        private readonly VisualElement _caseButton;
        private readonly VisualElement _placeholder;
        private readonly List<Label> _labels = new List<Label>();

        private readonly bool _hasArt;
        private Color _textColor = Color.black;
        private float _captionSize = 12f;

        private List<int> _hits = new List<int>();
        private int _current = -1;
        private bool _caseSensitive;

        /// <summary>查询文本变化（宿主据此重新算命中）。</summary>
        public event Action<string> QueryChanged;

        /// <summary>查找选项变化（区分大小写之类），宿主需要重算命中。</summary>
        public event Action OptionsChanged;

        /// <summary>跳到某个命中（起始下标 + 长度）。</summary>
        public event Action<int, int> NavigateRequested;

        public event Action Closed;

        public FindReplaceBar()
        {
            name = "mm-findbar";
            style.flexDirection = FlexDirection.Column;
            style.flexShrink = 0;
            style.display = DisplayStyle.None;

            // 胶囊高度 = 一行内容 + 上下留白；外框再按素材比例补出投影占的高度
            var capsuleHeight = RowHeight + PadInner * 2;
            var padBottom = PadInner + (capsuleHeight / OuterCapsuleRatio - capsuleHeight);

            // 外框自带描边与投影；贴图缺失时退回旧观感（纯色底 + 下沿细线）
            _hasArt = Paint(this, ArtOuter);
            style.backgroundColor = Color.clear;
            // 编辑区被拖得极窄时（分栏 + 小窗口）宁可裁在卡片里，也别把按钮糊到正文上
            style.overflow = Overflow.Hidden;
            // 贴住工具栏，只留一点缝：留多了再叠上外框投影，整条看着偏低
            style.marginTop = 4;
            style.marginBottom = 2;
            style.marginLeft = 8;
            style.marginRight = 8;
            style.paddingLeft = PadLeft;
            style.paddingRight = PadRight;
            style.paddingTop = PadInner;
            style.paddingBottom = padBottom;

            var row = new VisualElement { name = "find-row" };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.height = RowHeight;
            row.style.minHeight = RowHeight;
            Add(row);

            var queryBox = InputBox();
            queryBox.style.flexGrow = 1;
            queryBox.style.flexShrink = 1;
            queryBox.style.minWidth = 110;
            queryBox.style.marginRight = InputGap;
            // 点输入框的任意位置都给焦点（图标/占位这些装饰件不该吃掉点击）
            queryBox.RegisterCallback<PointerDownEvent>(
                _ => _query.schedule.Execute(() => _query.Focus()).ExecuteLater(0));

            var searchIcon = Art(ArtDir + "icon_search", SearchIconHeight);
            searchIcon.style.marginLeft = 11;
            searchIcon.style.marginRight = 7;
            queryBox.Add(searchIcon);

            _query = new TextField { name = "find-query" };
            _query.style.flexGrow = 1;
            _query.style.flexShrink = 1;
            _query.style.minWidth = 0;
            _query.style.marginRight = 8;
            // 引擎默认「聚焦即全选」。跳转命中时编辑器会抢一次焦点，回来再全选的话
            // 下一个字符就把整段顶掉，输入法的合成也会被反复打断 —— 关掉，选区自己管
            if (_query.textSelection != null) _query.textSelection.selectAllOnFocus = false;
            _query.RegisterValueChangedCallback(evt =>
            {
                _current = -1;
                RefreshPlaceholder();
                QueryChanged?.Invoke(evt.newValue);
            });
            _query.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); return; }
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                Step(evt.shiftKey ? -1 : 1);
                evt.StopPropagation();
            });
            queryBox.Add(_query);

            // 占位文字用素材图（和设计稿一致）；素材缺失时退回文字
            _placeholder = new VisualElement { pickingMode = PickingMode.Ignore, name = "find-placeholder" };
            var placeholderTex = Resources.Load<Texture2D>(ArtDir + ArtPlaceholder);
            if (placeholderTex != null)
            {
                _placeholder.style.backgroundImage = new StyleBackground(placeholderTex);
                _placeholder.style.backgroundSize =
                    new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
                _placeholder.style.height = 16;
                _placeholder.style.width = 16f * placeholderTex.width / Mathf.Max(1, placeholderTex.height);
            }
            else
            {
                var hint = new Label("想要娅娅帮忙找什么？");
                hint.style.unityTextAlign = TextAnchor.MiddleLeft;
                hint.style.fontSize = Mathf.Max(11, _captionSize);
                hint.style.color = WithAlpha(_textColor, 0.42f);
                _placeholder.Add(hint);
            }
            _placeholder.style.position = Position.Absolute;
            _placeholder.style.left = 11 + 18 + 7 + 2;
            _placeholder.style.top = (RowHeight - 16) / 2f;
            queryBox.Add(_placeholder);

            row.Add(queryBox);

            // 命中计数：胶囊底走素材，数字走代码
            var pill = new VisualElement { name = "find-count", pickingMode = PickingMode.Ignore };
            pill.style.height = PillHeight;
            pill.style.minWidth = 46;
            pill.style.flexShrink = 0;
            pill.style.alignItems = Align.Center;
            pill.style.justifyContent = Justify.Center;
            pill.style.paddingLeft = 9;
            pill.style.paddingRight = 9;
            if (!Paint(pill, ArtPill, stretch: true))
            {
                pill.style.backgroundColor = WithAlpha(Color.white, 0.82f);
                SetRadius(pill, PillHeight / 2f);
            }
            _count = new Label("0/0");
            _count.style.unityTextAlign = TextAnchor.MiddleCenter;
            _count.style.whiteSpace = WhiteSpace.NoWrap;
            _count.style.flexShrink = 0;
            _labels.Add(_count);
            pill.Add(_count);
            row.Add(pill);

            row.Add(SquareButton(ArtBtnCream, "icon_prev", "上一个（Shift+Enter）", () => Step(-1)));
            row.Add(SquareButton(ArtBtnCream, "icon_next", "下一个（Enter）", () => Step(1)));
            // 替换行已移除，⇄ 改作「区分大小写」开关：按下时换成粉色
            _caseButton = SquareButton(ArtBtnCream, "icon_replace", "区分大小写", ToggleCase);
            row.Add(_caseButton);
            row.Add(SquareButton(ArtBtnPink, "icon_close", "关闭（Esc）", Close));

            StyleField(_query);
            // 聚焦时内置主题会再刷一次底/描边，补一遍
            _query.RegisterCallback<FocusInEvent>(_ => StyleField(_query));

            RefreshPlaceholder();
        }

        // ==================== 素材与几何 ====================

        /// <summary>输入框底：圆角奶白框，左图标右文字都挂在它上面。</summary>
        private VisualElement InputBox()
        {
            var box = new VisualElement { name = "find-input" };
            box.style.flexDirection = FlexDirection.Row;
            box.style.alignItems = Align.Center;
            box.style.height = RowHeight;
            box.style.minHeight = RowHeight;
            if (!Paint(box, ArtInput))
            {
                box.style.backgroundColor = WithAlpha(Color.white, 0.72f);
                SetRadius(box, 10);
            }
            return box;
        }

        /// <summary>方按钮：素材本体 + 居中图标，悬停压一点亮度。</summary>
        private VisualElement SquareButton(string art, string iconName, string tip, Action onClick)
        {
            var b = new VisualElement { name = "find-" + iconName, tooltip = tip };
            b.style.width = SquareSize;
            b.style.height = SquareSize;
            b.style.flexShrink = 0;
            b.style.marginLeft = ButtonGap;
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.pickingMode = PickingMode.Position;
            if (!Paint(b, art, stretch: true))
            {
                b.style.backgroundColor = WithAlpha(Color.white, 0.75f);
                SetRadius(b, 9);
            }

            b.Add(Art(ArtDir + iconName, IconHeight));

            b.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.opacity = 0.82f);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.opacity = 1f);
            return b;
        }

        /// <summary>铺贴图。<paramref name="stretch"/> 为真时拉满（圆角底、方按钮、胶囊这类可拉伸件），
        /// 否则按原比例装进元素（图标）。缺图返回 false，调用方自己兜底。</summary>
        private static bool Paint(VisualElement e, string artName, bool stretch = true)
        {
            var tex = Resources.Load<Texture2D>(artName.StartsWith(ArtDir) ? artName : ArtDir + artName);
            if (tex == null)
            {
                Debug.LogWarning("[FindBar] 缺少贴图 Resources/" + ArtDir + artName);
                return false;
            }

            e.style.backgroundImage = new StyleBackground(tex);
            e.style.backgroundSize = stretch
                ? new StyleBackgroundSize(new BackgroundSize(Length.Percent(100), Length.Percent(100)))
                : new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
            return true;
        }

        /// <summary>按「给定高度 + 原图比例」放一个图标。</summary>
        private static VisualElement Art(string resourcePath, float height)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return e;

            e.style.backgroundImage = new StyleBackground(tex);
            e.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
            e.style.height = height;
            e.style.width = height * tex.width / Mathf.Max(1, tex.height);
            e.style.flexShrink = 0;
            return e;
        }

        private static void SetRadius(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = radius;
            e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius;
            e.style.borderBottomRightRadius = radius;
        }

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>
        /// 文本框只要可编辑区：内置主题的九宫格底、描边、聚焦圈全部清掉，
        /// 否则会在输入框素材里再描一圈白底（四角露出来）。
        /// </summary>
        private void StyleField(TextField field)
        {
            void Clear(VisualElement e)
            {
                e.style.backgroundColor = Color.clear;
                e.style.borderTopWidth = 0;
                e.style.borderBottomWidth = 0;
                e.style.borderLeftWidth = 0;
                e.style.borderRightWidth = 0;
            }

            Clear(field);
            foreach (var child in field.Query<VisualElement>().ToList()) Clear(child);
            foreach (var text in field.Query<TextElement>().ToList())
            {
                text.style.color = _textColor;
                text.style.fontSize = Mathf.Max(11, _captionSize + 1);
            }
            field.style.color = _textColor;
            field.style.fontSize = Mathf.Max(11, _captionSize + 1);
        }

        private void RefreshPlaceholder()
        {
            if (_placeholder == null) return;
            _placeholder.style.display = string.IsNullOrEmpty(_query.value)
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }

        // ==================== 对外接口 ====================

        public string Query => _query.value ?? string.Empty;

        /// <summary>程序化设置查询词（调试参数用），会触发一次 QueryChanged。</summary>
        public void SetQuery(string query) => _query.value = query ?? string.Empty;

        /// <summary>区分大小写（⇄ 按钮切换）。</summary>
        public bool CaseSensitive => _caseSensitive;

        /// <summary>当前命中的起始下标；没有命中时为 -1。</summary>
        public int CurrentHit => _current;

        /// <summary>打开面板并聚焦输入框。</summary>
        public void Open()
        {
            style.display = DisplayStyle.Flex;
            RefreshPlaceholder();
            _query.schedule.Execute(() =>
            {
                _query.Focus();
                // 不整段选中：光标放到末尾即可。全选会让「下一个字符把整段顶掉」，
                // 也容易让输入法的合成起点错乱
                var length = _query.value?.Length ?? 0;
                _query.textSelection?.SelectRange(length, length);
            }).ExecuteLater(0);
        }

        public void Close()
        {
            style.display = DisplayStyle.None;
            Closed?.Invoke();
        }

        public bool IsOpen => resolvedStyle.display == DisplayStyle.Flex;

        /// <summary>
        /// 把焦点还给输入框。跳转命中时宿主会让编辑器 <c>SelectRange</c>
        /// （它靠聚焦把命中滚进视口），焦点就此跑到正文，接着敲的字全进文档 ——
        /// 每次跳转后都要拿回来。<c>selectAllOnFocus</c> 已关，回来时光标还在原处。
        /// </summary>
        public void RefocusQuery()
        {
            if (!IsOpen) return;
            _query.schedule.Execute(() => _query.Focus()).ExecuteLater(0);
        }

        /// <summary>宿主算完命中后回填，刷新「3 / 12」并定位到第一个。</summary>
        public void SetHits(List<int> hits, int length, bool jumpToFirst)
        {
            _hits = hits ?? new List<int>();
            if (_hits.Count == 0)
            {
                _current = -1;
                RefreshCount();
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

        /// <summary>⇄ 按钮：切换区分大小写，按下时按钮换成粉色。</summary>
        private void ToggleCase()
        {
            _caseSensitive = !_caseSensitive;
            Paint(_caseButton, _caseSensitive ? ArtBtnPink : ArtBtnCream, stretch: true);
            _caseButton.tooltip = _caseSensitive ? "区分大小写（已开启）" : "区分大小写";
            OptionsChanged?.Invoke();
        }

        private void RefreshCount()
        {
            var index = FindMatcher.IndexOf(_hits, _current);
            _count.text = _hits.Count == 0 ? "0/0" : $"{index}/{_hits.Count}";
        }

        /// <summary>
        /// 皮肤绑定。刻意收裸色值而不是 SkinTokens —— EditorUI 不能反向依赖 Theme/Shell，
        /// 否则程序集成环。外框/按钮的底色来自素材，这里只管文字。
        /// </summary>
        public void Bind(Color background, Color text, Color border, float captionSize, float hairline)
        {
            _textColor = text;
            _captionSize = captionSize;

            if (!_hasArt)
            {
                style.backgroundColor = background;
                style.borderBottomWidth = hairline;
                style.borderBottomColor = border;
            }

            foreach (var label in _labels)
            {
                label.style.color = text;
                label.style.fontSize = captionSize;
            }

            StyleField(_query);

            if (_placeholder != null && _placeholder.childCount > 0 && _placeholder[0] is Label hint)
            {
                hint.style.fontSize = Mathf.Max(11, captionSize);
                hint.style.color = WithAlpha(text, 0.42f);
            }
        }
    }
}
