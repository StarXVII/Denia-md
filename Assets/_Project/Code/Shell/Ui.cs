using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Shell
{
    /// <summary>
    /// 控件工厂。只负责结构与语义 class，<b>不设颜色</b>——
    /// 颜色统一由 <c>SkinBinder</c> 按令牌注入，这样换皮肤才能一处生效。
    /// </summary>
    public static class Ui
    {
        public static VisualElement Row(params string[] classes)
        {
            var e = new VisualElement();
            e.style.flexDirection = FlexDirection.Row;
            e.style.alignItems = Align.Center;
            foreach (var c in classes) e.AddToClassList(c);
            return e;
        }

        public static VisualElement Column(params string[] classes)
        {
            var e = new VisualElement();
            e.style.flexDirection = FlexDirection.Column;
            foreach (var c in classes) e.AddToClassList(c);
            return e;
        }

        public static Label Text(string text, params string[] classes)
        {
            var label = new Label(text);
            foreach (var c in classes) label.AddToClassList(c);
            return label;
        }

        public static Button Btn(string text, string extraClass, Action onClick, string tooltip = null)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("mm-btn");
            if (!string.IsNullOrEmpty(extraClass))
                foreach (var cls in extraClass.Split(' ', System.StringSplitOptions.RemoveEmptyEntries))
                    button.AddToClassList(cls);
            if (!string.IsNullOrEmpty(tooltip)) button.tooltip = tooltip;
            button.focusable = false;
            return button;
        }

        public static Button IconBtn(string glyph, string tooltip, Action onClick)
        {
            var button = new Button(onClick) { text = glyph };
            button.AddToClassList("mm-btn");
            button.AddToClassList("mm-btn--icon");
            button.tooltip = tooltip;
            button.focusable = false;
            return button;
        }

        public static Button Pill(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("mm-pill");
            button.focusable = false;
            return button;
        }

        /// <summary>
        /// 柔和投影托底：三层递进圆角暗片垫在内容后面，模拟样例图的描边外阴影。
        /// 层是绝对定位，不参与排版；内容随后加入，渲染在暗片之上。
        /// </summary>
        public static VisualElement ShadowWrap(VisualElement inner, bool large = false)
        {
            var wrap = new VisualElement();
            wrap.AddToClassList("mm-shadow-wrap");
            wrap.style.position = Position.Relative;
            wrap.style.flexShrink = 0;
            var p = large ? 1 : 0;
            // 五层递进：外圈最淡、贴边最浓，叠出接近高斯模糊的柔和外阴影
            wrap.Add(ShadowLayer("mm-shadow--a", -5 - p, -2 - p, -5 - p, -6 - p, 15 + p));
            wrap.Add(ShadowLayer("mm-shadow--b", -4 - p, -1 - p, -4 - p, -6 - p, 14 + p));
            wrap.Add(ShadowLayer("mm-shadow--c", -3 - p, -1 - p, -3 - p, -5 - p, 13 + p));
            wrap.Add(ShadowLayer("mm-shadow--d", -2 - p, 0, -2 - p, -4 - p, 12 + p));
            wrap.Add(ShadowLayer("mm-shadow--e", -1 - p, 1, -1 - p, -3 - p, 11 + p));
            wrap.Add(inner);
            return wrap;
        }

        private static VisualElement ShadowLayer(string cls, float left, float top, float right, float bottom, float radius)
        {
            var e = new VisualElement();
            e.AddToClassList("mm-shadow");
            e.AddToClassList(cls);
            e.style.position = Position.Absolute;
            e.style.left = left;
            e.style.top = top;
            e.style.right = right;
            e.style.bottom = bottom;
            e.style.borderTopLeftRadius = radius;
            e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius;
            e.style.borderBottomRightRadius = radius;
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        public static VisualElement Divider(bool vertical = false)
        {
            var e = new VisualElement();
            e.AddToClassList("mm-divider");
            if (vertical)
            {
                e.style.width = 1;
                e.style.alignSelf = Align.Stretch;
                e.style.marginLeft = 8;
                e.style.marginRight = 8;
            }
            else
            {
                e.style.height = 1;
                e.style.marginTop = 8;
                e.style.marginBottom = 8;
            }
            return e;
        }

        public static VisualElement Spacer()
        {
            var e = new VisualElement();
            e.style.flexGrow = 1;
            return e;
        }

        /// <summary>
        /// 侧栏折叠组：▼/► 手绘箭头 + 标题 + 可选尾部图标。
        /// 不用内置 Foldout：它的箭头是贴图复选框，换成皮肤色后观感不可控。
        /// </summary>
        public sealed class Fold : VisualElement
        {
            private readonly Label _arrow;
            private readonly VisualElement _body;
            private bool _expanded;

            public VisualElement Body => _body;

            public Fold(string title, bool expanded = true, VisualElement trailing = null)
            {
                AddToClassList("mm-fold");
                style.flexDirection = FlexDirection.Column;

                var head = Row("mm-fold__head");
                _arrow = Text("▼", "mm-fold__arrow");
                _arrow.style.marginRight = 6;
                head.Add(_arrow);

                var label = Text(title, "mm-fold__title");
                label.style.flexGrow = 1;
                head.Add(label);

                if (trailing != null) head.Add(trailing);

                _body = Column("mm-fold__body");
                Add(head);
                Add(_body);

                head.RegisterCallback<ClickEvent>(_ => SetExpanded(!_expanded));
                SetExpanded(expanded);
            }

            public void SetExpanded(bool expanded)
            {
                _expanded = expanded;
                _arrow.text = expanded ? "▼" : "►";
                _body.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>搜索框：胶囊底 + 透明输入 + 占位符 + 右侧手绘放大镜。</summary>
        public sealed class SearchBox : VisualElement
        {
            private readonly Label _placeholder;
            private readonly TextField _field;

            public SearchBox(string placeholder, Action<string> onChanged)
            {
                AddToClassList("mm-search");
                style.flexDirection = FlexDirection.Row;
                style.alignItems = Align.Center;
                style.height = 34;
                style.minHeight = 34;

                var host = new VisualElement();
                host.style.flexGrow = 1;
                host.style.flexShrink = 1;
                host.style.minWidth = 0;
                host.style.position = Position.Relative;

                _field = new TextField();
                _field.AddToClassList("mm-search__input");
                _field.style.flexGrow = 1;
                host.Add(_field);

                _placeholder = Text(placeholder, "mm-search__placeholder");
                _placeholder.style.position = Position.Absolute;
                _placeholder.style.left = 0;
                _placeholder.style.top = 0;
                _placeholder.style.bottom = 0;
                _placeholder.style.unityTextAlign = TextAnchor.MiddleLeft;
                _placeholder.pickingMode = PickingMode.Ignore;
                host.Add(_placeholder);

                _field.RegisterValueChangedCallback(evt =>
                {
                    _placeholder.style.display = string.IsNullOrEmpty(evt.newValue)
                        ? DisplayStyle.Flex
                        : DisplayStyle.None;
                    onChanged?.Invoke(evt.newValue);
                });

                Add(host);
                Add(Magnifier());
            }
        }

        /// <summary>手绘放大镜：圆环 + 45° 短柄，纯元素绘制，1.5px 线宽走令牌。</summary>
        public static VisualElement Magnifier()
        {
            var wrap = new VisualElement();
            wrap.AddToClassList("mm-icon-magnifier");
            wrap.style.width = 15;
            wrap.style.height = 15;
            wrap.style.flexShrink = 0;
            wrap.pickingMode = PickingMode.Ignore;

            var ring = new VisualElement();
            ring.AddToClassList("mm-icon-stroke");
            ring.style.position = Position.Absolute;
            ring.style.left = 0;
            ring.style.top = 0;
            ring.style.width = 10;
            ring.style.height = 10;
            ring.style.borderTopLeftRadius = 999;
            ring.style.borderTopRightRadius = 999;
            ring.style.borderBottomLeftRadius = 999;
            ring.style.borderBottomRightRadius = 999;
            wrap.Add(ring);

            var handle = new VisualElement();
            handle.AddToClassList("mm-icon-fill");
            handle.style.position = Position.Absolute;
            handle.style.left = 10;
            handle.style.top = 10;
            handle.style.width = 5;
            handle.style.height = 1.5f;
            handle.style.rotate = new Rotate(new Angle(45f));
            wrap.Add(handle);

            return wrap;
        }

        /// <summary>手绘文件夹：上沿小页签 + 圆角盒体。</summary>
        public static VisualElement FolderIcon()
        {
            var wrap = new VisualElement();
            wrap.AddToClassList("mm-icon-folder");
            wrap.style.width = 16;
            wrap.style.height = 13;
            wrap.style.flexShrink = 0;
            wrap.pickingMode = PickingMode.Ignore;

            var tab = new VisualElement();
            tab.AddToClassList("mm-icon-stroke");
            tab.AddToClassList("mm-icon-open");
            tab.style.position = Position.Absolute;
            tab.style.left = 0;
            tab.style.top = 0;
            tab.style.width = 7;
            tab.style.height = 4;
            tab.style.borderTopLeftRadius = 2;
            tab.style.borderTopRightRadius = 2;
            wrap.Add(tab);

            var body = new VisualElement();
            body.AddToClassList("mm-icon-stroke");
            body.style.position = Position.Absolute;
            body.style.left = 0;
            body.style.top = 3;
            body.style.width = 16;
            body.style.height = 10;
            body.style.borderTopLeftRadius = 2;
            body.style.borderTopRightRadius = 3;
            body.style.borderBottomLeftRadius = 3;
            body.style.borderBottomRightRadius = 3;
            wrap.Add(body);

            return wrap;
        }

        public static VisualElement ProgressBar()
        {
            var track = new VisualElement();
            track.AddToClassList("mm-progress");
            track.style.height = 7;
            track.style.flexDirection = FlexDirection.Row;

            var fill = new VisualElement { name = "progress-fill" };
            fill.AddToClassList("mm-progress__fill");
            fill.style.width = Length.Percent(0);
            fill.style.height = Length.Percent(100);
            fill.style.flexDirection = FlexDirection.Row;

            // 圆形手柄挂在进度末端（样式由 binder 注入）
            var knob = new VisualElement { name = "progress-knob" };
            knob.AddToClassList("mm-progress__knob");
            knob.style.position = Position.Absolute;
            knob.style.width = 14;
            knob.style.height = 14;
            knob.style.right = -7;
            knob.style.top = Length.Percent(50);
            knob.style.marginTop = -7;
            fill.Add(knob);

            track.Add(fill);
            return track;
        }

        public static void SetProgress(VisualElement track, float ratio)
        {
            var fill = track?.Q<VisualElement>("progress-fill");
            if (fill == null) return;
            fill.style.width = Length.Percent(Mathf.Clamp01(ratio) * 100f);
        }

        /// <summary>
        /// 分段控件：一个胶囊轨道里放若干选项，选中块的背景会「滑」过去。
        /// 选中块是独立的绝对定位元素，不参与排版，所以滑动只是改 left/width。
        /// </summary>
        public sealed class SegmentedControl : VisualElement
        {
            private readonly List<Button> _items = new List<Button>();
            private readonly VisualElement _indicator;
            private int _selected = -1;
            private IVisualElementScheduledItem _animation;

            public event Action<int> SelectionChanged;

            public SegmentedControl()
            {
                AddToClassList("mm-segment");
                style.flexDirection = FlexDirection.Row;
                style.position = Position.Relative;
                style.flexShrink = 0;

                _indicator = new VisualElement();
                _indicator.AddToClassList("mm-segment__indicator");
                _indicator.style.position = Position.Absolute;
                _indicator.pickingMode = PickingMode.Ignore;
                Add(_indicator);

                // 首次布局完成后再摆指示块（此时才拿得到子项的真实位置）
                RegisterCallback<GeometryChangedEvent>(_ => PlaceIndicator(_selected, false));
            }

            public int SelectedIndex => _selected;

            public void AddSegment(string text)
            {
                var index = _items.Count;
                var button = new Button(() => Select(index)) { text = text, focusable = false };
                button.AddToClassList("mm-segment__item");
                Add(button);
                _items.Add(button);

                if (index == 0) _selected = 0;
            }

            public void Select(int index, bool animate = true)
            {
                if (index < 0 || index >= _items.Count) return;

                var changed = index != _selected;
                _selected = index;

                for (var i = 0; i < _items.Count; i++)
                    _items[i].EnableInClassList("mm-segment__item--selected", i == index);

                PlaceIndicator(index, animate);
                if (changed) SelectionChanged?.Invoke(index);
            }

            private void PlaceIndicator(int index, bool animate)
            {
                if (index < 0 || index >= _items.Count) return;

                var target = _items[index];
                // 子项 layout.x 从边框外沿算起，而绝对定位 left 从边框内沿算起，
                // 不扣掉边框+内边距，选中块会整体右偏、末项还会顶出胶囊描边
                var origin = resolvedStyle.borderLeftWidth + resolvedStyle.paddingLeft;
                var toLeft = target.layout.x - origin;
                var toWidth = target.layout.width;
                if (toWidth <= 0) return;

                if (!animate || _indicator.layout.width <= 0)
                {
                    _indicator.style.left = toLeft;
                    _indicator.style.width = toWidth;
                    return;
                }

                var fromLeft = _indicator.layout.x - origin;
                var fromWidth = _indicator.layout.width;

                _animation?.Pause();

                var start = Time.realtimeSinceStartup;
                const float duration = 0.18f;

                _animation = schedule.Execute(() =>
                {
                    var t = Mathf.Clamp01((Time.realtimeSinceStartup - start) / duration);
                    var eased = t * t * (3f - 2f * t);   // smoothstep
                    _indicator.style.left = Mathf.Lerp(fromLeft, toLeft, eased);
                    _indicator.style.width = Mathf.Lerp(fromWidth, toWidth, eased);
                    if (t >= 1f) _animation.Pause();
                }).Every(16);
            }
        }

        /// <summary>
        /// 下拉菜单浮层：白底圆角卡片 + 线性图标条目，悬停行变粉并露出星芒；
        /// 点外部或选中条目即关闭。面板对齐窗口左边距、落在格式工具栏下方（样例图）。
        /// </summary>
        public static void ShowMenu(VisualElement host, VisualElement anchor,
            IReadOnlyList<(string label, Action action, string icon, bool accent)> items,
            Theme.SkinTokens t, Action onClose = null)
        {
            if (host == null || anchor == null || items == null || items.Count == 0) return;

            var existing = host.Q<VisualElement>("shell-popup");
            if (existing != null)
            {
                (existing.userData as Action)?.Invoke();
                existing.RemoveFromHierarchy();
            }

            var popup = new VisualElement();
            popup.AddToClassList("mm-menu");
            popup.style.width = 178;
            popup.style.flexDirection = FlexDirection.Column;

            var wrap = ShadowWrap(popup, true);
            wrap.name = "shell-popup";
            wrap.userData = onClose;
            wrap.style.position = Position.Absolute;

            foreach (var (label, action, icon, accent) in items)
            {
                if (action == null && label == "-")
                {
                    // 6000.3 的 IStyle 没有 border-style，虚线用真实小横段拼
                    var sep = new VisualElement();
                    sep.AddToClassList("mm-menu__sep");
                    sep.style.flexDirection = FlexDirection.Row;
                    var dashColor = Theme.ColorUtil.WithAlpha(t.InkDark, 0.25f);
                    for (var d = 0; d < 23; d++)
                    {
                        var dash = new VisualElement();
                        dash.style.width = 3;
                        dash.style.height = 1;
                        dash.style.marginRight = d == 22 ? 0 : 3;
                        dash.style.backgroundColor = dashColor;
                        sep.Add(dash);
                    }
                    popup.Add(sep);
                    continue;
                }

                var item = new Button(() =>
                {
                    Close();
                    action?.Invoke();
                })
                { focusable = false };
                item.AddToClassList("mm-menu__item");
                item.style.flexDirection = FlexDirection.Row;
                item.style.alignItems = Align.Center;

                if (!string.IsNullOrEmpty(icon))
                {
                    // 图标是编辑期烘好的白色字形 PNG，运行期 tint 上色，不依赖系统字体
                    var tex = Resources.Load<Texture2D>("menu-icons/" + icon);
                    if (tex != null)
                    {
                        var ic = new VisualElement();
                        ic.AddToClassList("mm-menu__icon");
                        if (accent) ic.AddToClassList("mm-menu__icon--accent");
                        ic.style.backgroundImage = new StyleBackground(tex);
                        ic.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
                        item.Add(ic);
                    }
                    // 素材缺失时不占位：图标位固定 18+10px，留着会让文字整体右移、和别的项对不齐
                }

                var lb = new Label(label);
                lb.AddToClassList("mm-menu__label");
                item.Add(lb);

                var sparkBig = Spark(t, 12, 10, 7);
                var sparkSmall = Spark(t, 8, 26, 20);
                item.Add(sparkBig);
                item.Add(sparkSmall);

                var hoverBg = Theme.ColorUtil.Mix(t.SurfaceLight, t.Accent, 0.16f);
                item.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    item.style.backgroundColor = hoverBg;
                    sparkBig.style.display = DisplayStyle.Flex;
                    sparkSmall.style.display = DisplayStyle.Flex;
                });
                item.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    item.style.backgroundColor = Color.clear;
                    sparkBig.style.display = DisplayStyle.None;
                    sparkSmall.style.display = DisplayStyle.None;
                });

                popup.Add(item);
            }

            host.Add(wrap);
            Theme.SkinBinder.Bind(wrap, t);

            // 构建期 worldBound 还是 0，等首次布局后再落位
            void Place()
            {
                var hb = host.worldBound;
                var tb = host.Q<VisualElement>(className: "mm-toolbar");
                var below = tb != null ? tb.worldBound.yMax : anchor.worldBound.yMax;
                wrap.style.left = t.SpacingM;
                wrap.style.top = below - hb.y + 6;
            }
            Place();
            wrap.RegisterCallback<GeometryChangedEvent>(_ => Place());

            void Close()
            {
                wrap.RemoveFromHierarchy();
                host.UnregisterCallback<PointerDownEvent>(Dismiss);
                (wrap.userData as Action)?.Invoke();
            }

            // 点外部关闭
            void Dismiss(PointerDownEvent evt)
            {
                if (wrap.worldBound.Contains(evt.position)) return;
                Close();
            }

            host.RegisterCallback<PointerDownEvent>(Dismiss, TrickleDown.TrickleDown);
        }

        private static VisualElement Spark(Theme.SkinTokens t, float size, float right, float top)
        {
            var s = new VisualElement();
            s.style.position = Position.Absolute;
            s.style.right = right;
            s.style.top = top;
            s.style.width = size;
            s.style.height = size;
            var tex = Resources.Load<Texture2D>("menu-icons/spark");
            if (tex != null) s.style.backgroundImage = new StyleBackground(tex);
            s.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
            s.style.unityBackgroundImageTintColor = t.Accent;
            s.style.display = DisplayStyle.None;
            s.pickingMode = PickingMode.Ignore;
            return s;
        }
    }
}
