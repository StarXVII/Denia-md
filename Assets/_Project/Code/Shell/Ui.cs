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
                // 底图铺在搜索框本体上（不是内部 host）——否则外层还会自己画一圈描边，
                // 视觉上就是双层边框
                if (Resources.Load<Texture2D>("UI/editor/container_search_bar") != null)
                {
                    AddToClassList("mm-search--art");
                    SetBackground(this, "UI/editor/container_search_bar", stretch: true);
                }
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

                if (Resources.Load<Texture2D>("UI/editor/icon_search") != null)
                {
                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.style.width = 15;
                    icon.style.height = 15;
                    SetBackground(icon, "UI/editor/icon_search");
                    Add(icon);
                }
                else
                {
                    Add(Magnifier());
                }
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
            private readonly List<VisualElement> _itemImages = new List<VisualElement>();
            private readonly List<string> _normalPaths = new List<string>();
            private readonly List<string> _whitePaths = new List<string>();

            /// <summary>选中块的背景元素（外壳可以给它贴胶囊素材）。</summary>
            public VisualElement Indicator => _indicator;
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

            public void AddSegment(string text, string imagePath = null, string whitePath = null)
            {
                var index = _items.Count;
                var hasImage = !string.IsNullOrEmpty(imagePath);

                var button = new Button(() => Select(index))
                {
                    text = hasImage ? string.Empty : text,
                    focusable = false,
                };
                button.AddToClassList("mm-segment__item");

                VisualElement img = null;
                if (hasImage)
                {
                    // 图片是绝对定位的，按钮没有固有宽度 —— 必须显式给宽高，
                    // 否则各项会挤在一起、文字互相压住。
                    const float imgH = 16f;
                    const float padX = 11f;
                    var imgW = imgH * TextureAspect(imagePath);

                    button.style.width = imgW + padX * 2f;
                    button.style.height = imgH + 8f;
                    button.style.paddingLeft = 0;
                    button.style.paddingRight = 0;

                    img = new VisualElement { pickingMode = PickingMode.Ignore };
                    img.style.position = Position.Absolute;
                    img.style.left = padX;
                    img.style.right = padX;
                    img.style.top = 4;
                    img.style.bottom = 4;
                    ApplyTexture(img, imagePath);
                    button.Add(img);
                }

                Add(button);
                _items.Add(button);
                _itemImages.Add(img);
                _normalPaths.Add(imagePath);
                _whitePaths.Add(string.IsNullOrEmpty(whitePath) ? imagePath + "_white" : whitePath);

                if (index == 0) _selected = 0;
            }

            public void Select(int index, bool animate = true)
            {
                if (index < 0 || index >= _items.Count) return;

                var changed = index != _selected;
                _selected = index;

                for (var i = 0; i < _items.Count; i++)
                {
                    _items[i].EnableInClassList("mm-segment__item--selected", i == index);

                    // 选中项换成白色字形（tint 只能乘暗不能提亮，必须换图）
                    var img = i < _itemImages.Count ? _itemImages[i] : null;
                    if (img == null) continue;
                    ApplyTexture(img, i == index ? _whitePaths[i] : _normalPaths[i]);
                }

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
        /// 贴图底板：底层是按钮本体（btn_*），上层是文字/图形（label_* / glyph_*），
        /// 用四边 inset 把上层缩进到中间，Contain 铺满。
        /// <para>
        /// 素材里 label_*_active 烘的是粉字，而设计稿选中态是白字粉底，
        /// 所以选中态要用 <paramref name="fgTint"/> 把字形染成白色。
        /// </para>
        /// </summary>
        public static VisualElement ImagePlate(string basePath, string fgPath, float w, float h,
            float fgHeight, Color? fgTint = null)
        {
            var plate = new VisualElement { pickingMode = PickingMode.Ignore };
            plate.style.width = w;
            plate.style.height = h;
            ApplyTexture(plate, basePath);

            if (!string.IsNullOrEmpty(fgPath))
            {
                // 绝对定位 + 四边 inset 0，再用 margin 把上层缩到目标高度，
                // Contain 负责等比缩放并居中 —— 比依赖父级 justifyContent 可靠。
                var fg = new VisualElement { pickingMode = PickingMode.Ignore };
                fg.style.position = Position.Absolute;
                fg.style.left = 0;
                fg.style.right = 0;
                fg.style.top = 0;
                fg.style.bottom = 0;

                var fgWidth = fgHeight * TextureAspect(fgPath);
                fg.style.marginLeft = Mathf.Max(0f, (w - fgWidth) * 0.5f);
                fg.style.marginRight = fg.style.marginLeft;
                fg.style.marginTop = Mathf.Max(0f, (h - fgHeight) * 0.5f);
                fg.style.marginBottom = fg.style.marginTop;

                ApplyTexture(fg, fgPath);
                if (fgTint.HasValue) fg.style.unityBackgroundImageTintColor = fgTint.Value;
                plate.Add(fg);
            }

            return plate;
        }

        /// <summary>
        /// 可点击的贴图按钮：底板 + 上层文字/图形。
        /// 用 VisualElement 而不是 Button —— Button 是 TextElement，挂子元素后
        /// 绝对定位会按文字区域解析，上层图形会跑到右边去。
        /// </summary>
        public static VisualElement ImageButton(string basePath, string fgPath, float w, float h,
            float fgHeight, string tooltip, Action onClick, Color? fgTint = null)
        {
            var element = ImagePlate(basePath, fgPath, w, h, fgHeight, fgTint);
            element.pickingMode = PickingMode.Position;
            element.AddToClassList("mm-imgbtn");

            if (!string.IsNullOrEmpty(tooltip)) element.tooltip = tooltip;

            element.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());
            element.RegisterCallback<PointerEnterEvent>(_ => element.style.opacity = 0.82f);
            element.RegisterCallback<PointerLeaveEvent>(_ => element.style.opacity = 1f);

            return element;
        }

        /// <summary>
        /// 给元素铺贴图。<paramref name="stretch"/> 为 true 时拉伸铺满（适合胶囊底、搜索条
        /// 这类可拉伸的纯色圆角底），否则等比 Contain 居中（适合按钮本体与图形）。
        /// </summary>
        public static void SetBackground(VisualElement e, string resourcePath, bool stretch = false)
        {
            if (string.IsNullOrEmpty(resourcePath)) return;

            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null)
            {
                Debug.LogWarning("[Ui] 缺少贴图 Resources/" + resourcePath);
                return;
            }

            e.style.backgroundImage = new StyleBackground(tex);
            e.style.backgroundSize = stretch
                ? new StyleBackgroundSize(new BackgroundSize(Length.Percent(100), Length.Percent(100)))
                : new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
        }

        /// <summary>取贴图宽高比；缺失时返回 1。</summary>
        public static float TextureAspect(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return 1f;
            var tex = Resources.Load<Texture2D>(resourcePath);
            return tex == null || tex.height == 0 ? 1f : (float)tex.width / tex.height;
        }

        /// <summary>
        /// 九宫格贴图：四边切片按纹理像素给定，中间区域随元素尺寸拉伸。
        /// 运行时建的 Sprite 不带 border 也要显式写 slice 样式，UITK 才会走切图管线。
        /// </summary>
        public static void SetSlicedBackground(VisualElement e, string resourcePath,
            float left, float top, float right, float bottom)
        {
            var sprite = GetSlicedSprite(resourcePath, left, top, right, bottom);
            if (sprite == null) return;

            e.style.backgroundImage = new StyleBackground(sprite);
            e.style.unitySliceLeft = Mathf.RoundToInt(left);
            e.style.unitySliceTop = Mathf.RoundToInt(top);
            e.style.unitySliceRight = Mathf.RoundToInt(right);
            e.style.unitySliceBottom = Mathf.RoundToInt(bottom);
            e.style.unitySliceScale = 1f;
        }

        // 面板反复开合时同一张贴图会被重度复用，按路径缓存 Sprite，避免每次重建泄漏
        private static readonly Dictionary<string, Sprite> SliceCache = new Dictionary<string, Sprite>();

        private static Sprite GetSlicedSprite(string resourcePath,
            float left, float top, float right, float bottom)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (SliceCache.TryGetValue(resourcePath, out var cached) && cached != null) return cached;

            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null)
            {
                Debug.LogWarning("[Ui] 缺少贴图 Resources/" + resourcePath);
                return null;
            }

            var border = new Vector4(left, bottom, right, top);
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            SliceCache[resourcePath] = sprite;
            return sprite;
        }

        private static void ApplyTexture(VisualElement e, string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return;

            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null)
            {
                Debug.LogWarning("[Ui] 缺少贴图 Resources/" + resourcePath);
                return;
            }

            e.style.backgroundImage = new StyleBackground(tex);
            e.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
        }

        /// <summary>
        /// 菜单条目。<paramref name="artLabel"/> 非空时整条用贴图渲染（<c>icon_*</c> + <c>label_*</c>），
        /// 否则退回文字 + <c>menu-icons/</c> 白色字形。
        /// </summary>
        public readonly struct MenuEntry
        {
            public readonly string Label;
            public readonly Action Action;
            public readonly string Icon;
            public readonly bool Accent;
            public readonly string ArtIcon;
            public readonly string ArtLabel;

            public MenuEntry(string label, Action action, string icon = null, bool accent = false,
                string artIcon = null, string artLabel = null)
            {
                Label = label;
                Action = action;
                Icon = icon;
                Accent = accent;
                ArtIcon = artIcon;
                ArtLabel = artLabel;
            }

            public static MenuEntry Separator => new MenuEntry("-", null);

            public bool IsSeparator => Action == null && Label == "-";
        }

        /// <summary>
        /// 贴图态菜单的容器规格。容器贴图是定尺素材，浮层尺寸必须锁成它的宽高比，
        /// 否则圆角、描边和阴影都会被拉伸；内边距按面板在素材里的内缩量留。
        /// </summary>
        public readonly struct MenuArt
        {
            public readonly string Container;
            public readonly string HoverBg;
            public readonly float Width;
            public readonly float Height;
            public readonly float PadLeft;
            public readonly float PadRight;
            public readonly float PadTop;
            public readonly float PadBottom;
            public readonly float ItemHeight;
            public readonly float ItemGap;
            public readonly float LabelHeight;
            public readonly Justify Justify;
            public readonly float Left;
            public readonly float TopOffset;

            public MenuArt(string container, string hoverBg, float width, float height,
                float padLeft, float padRight, float padTop, float padBottom,
                float itemHeight, float itemGap, float labelHeight, Justify justify,
                float left = 7f, float topOffset = -4f)
            {
                Container = container;
                HoverBg = hoverBg;
                Width = width;
                Height = height;
                PadLeft = padLeft;
                PadRight = padRight;
                PadTop = padTop;
                PadBottom = padBottom;
                ItemHeight = itemHeight;
                ItemGap = itemGap;
                LabelHeight = labelHeight;
                Justify = justify;
                Left = left;
                TopOffset = topOffset;
            }

            public bool IsEmpty => string.IsNullOrEmpty(Container);

            // 「文件」用完整的 474×558 容器（面板占 x 22~450、y 7~525）；
            // 「编辑/视图」用同一容器裁去中段后拼接的 474×331 版，面板边距、圆角、阴影同源。
            private const string ContainerArt = "UI/menu/menu_container_with_shadow";
            private const string ContainerArt3 = "UI/menu/menu_container_with_shadow_3item";

            /// <summary>「文件」：5 条 + 分割线，刚好填满面板。</summary>
            public static readonly MenuArt File = new MenuArt(
                ContainerArt, "UI/menu/item_hover_bg",
                159f, 187f, 14f, 15f, 9f, 18f, 28f, 1f, 14f, Justify.FlexStart);

            /// <summary>「编辑」：3 条。高度 = 3 个按钮 + 上下留白（9/18，与「文件」的面板边距一致）。</summary>
            public static readonly MenuArt Edit = new MenuArt(
                ContainerArt3, "UI/menu/item_active_bg",
                159f, 111f, 14f, 15f, 9f, 18f, 28f, 0f, 14f, Justify.FlexStart);

            /// <summary>「视图」：同尺寸，但「切换皮肤（下一套）」在 130 宽的内容里放不下 14px 文字
            /// ——悬停底图的星芒占右侧 17%，14px 文字会一路压上去并溢出条目，只能降到 11px。</summary>
            public static readonly MenuArt View = new MenuArt(
                ContainerArt3, "UI/menu/item_active_bg",
                159f, 111f, 14f, 15f, 9f, 18f, 28f, 0f, 11f, Justify.FlexStart);

            /// <summary>「帮助」：只有「关于 Denia-md」一条。容器用不带阴影的 menu_container_bg，
            /// 已按「裁掉中段、上下拼接」压到一个按钮的高度（面板仍与其余菜单同宽）。
            /// 该素材面板几乎贴边（x3/y3 起），落位比其余菜单向右下微调，使面板外沿对齐。</summary>
            public static readonly MenuArt About = new MenuArt(
                "UI/menu/menu_container_bg", "UI/menu/item_active_bg",
                146f, 44f, 7f, 7f, 8f, 8f, 28f, 0f, 12f, Justify.Center,
                left: 13.4f, topOffset: -2.7f);
        }

        /// <summary>
        /// 下拉菜单浮层。两种形态：传了 <paramref name="art"/> 就整块用美术素材铺，
        /// 否则是代码绘制的卡片。点外部或选中条目即关闭。
        /// 面板对齐窗口左边距、落在格式工具栏下方（样例图）。
        /// </summary>
        public static void ShowMenu(VisualElement host, VisualElement anchor,
            IReadOnlyList<MenuEntry> items, Theme.SkinTokens t, Action onClose = null,
            MenuArt art = default)
        {
            if (host == null || anchor == null || items == null || items.Count == 0) return;

            var existing = host.Q<VisualElement>("shell-popup");
            if (existing != null)
            {
                (existing.userData as Action)?.Invoke();
                existing.RemoveFromHierarchy();
            }

            VisualElement wrap = null;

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

            wrap = art.IsEmpty ? BuildTextMenu(items, t, Close) : BuildArtMenu(items, art, Close);
            wrap.name = "shell-popup";
            wrap.userData = onClose;
            wrap.style.position = Position.Absolute;

            host.Add(wrap);
            Theme.SkinBinder.Bind(wrap, t);

            // 构建期 worldBound 还是 0，等首次布局后再落位
            void Place()
            {
                var hb = host.worldBound;
                var tb = host.Q<VisualElement>(className: "mm-toolbar");
                var below = tb != null ? tb.worldBound.yMax : anchor.worldBound.yMax;
                wrap.style.left = art.IsEmpty ? t.SpacingM : art.Left;
                wrap.style.top = below - hb.y + (art.IsEmpty ? 6 : art.TopOffset);
            }
            Place();
            wrap.RegisterCallback<GeometryChangedEvent>(_ => Place());

            host.RegisterCallback<PointerDownEvent>(Dismiss, TrickleDown.TrickleDown);
        }

        private static VisualElement BuildArtMenu(IReadOnlyList<MenuEntry> items, MenuArt art, Action close)
        {
            var popup = new VisualElement();
            popup.AddToClassList("mm-menu-art");
            popup.style.width = art.Width;
            popup.style.height = art.Height;
            popup.style.flexDirection = FlexDirection.Column;
            popup.style.justifyContent = art.Justify;
            popup.style.paddingLeft = art.PadLeft;
            popup.style.paddingRight = art.PadRight;
            popup.style.paddingTop = art.PadTop;
            popup.style.paddingBottom = art.PadBottom;
            SetBackground(popup, art.Container, stretch: true);

            foreach (var entry in items)
            {
                if (entry.IsSeparator)
                {
                    var sep = new VisualElement { pickingMode = PickingMode.Ignore };
                    sep.AddToClassList("mm-menu-art__sep");
                    sep.style.height = 4;
                    sep.style.marginTop = 5;
                    sep.style.marginBottom = 6;
                    SetBackground(sep, "UI/menu/menu_separator", stretch: true);
                    popup.Add(sep);
                    continue;
                }

                popup.Add(ArtMenuItem(entry, art, () =>
                {
                    close();
                    entry.Action?.Invoke();
                }));
            }

            return popup;
        }

        private static VisualElement ArtMenuItem(MenuEntry entry, MenuArt art, Action activate)
        {
            var item = new VisualElement();
            item.AddToClassList("mm-menu-art__item");
            item.style.flexDirection = FlexDirection.Row;
            item.style.alignItems = Align.Center;
            item.style.height = art.ItemHeight;
            item.style.minHeight = art.ItemHeight;
            item.style.marginBottom = art.ItemGap;
            item.style.paddingLeft = 8;

            // 悬停底图先加进来：UI Toolkit 按 DOM 顺序绘制，它在图标与文字之下
            var hover = new VisualElement { pickingMode = PickingMode.Ignore };
            hover.style.position = Position.Absolute;
            hover.style.left = 0;
            hover.style.right = 0;
            hover.style.top = 0;
            hover.style.bottom = 0;
            hover.style.display = DisplayStyle.None;
            SetBackground(hover, art.HoverBg, stretch: true);
            item.Add(hover);

            if (!string.IsNullOrEmpty(entry.ArtIcon))
            {
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.style.height = 14;
                icon.style.width = 14 * TextureAspect(entry.ArtIcon);
                icon.style.marginRight = 8;
                icon.style.flexShrink = 0;
                SetBackground(icon, entry.ArtIcon);
                item.Add(icon);
            }

            var label = new VisualElement { pickingMode = PickingMode.Ignore };
            label.style.height = art.LabelHeight;
            label.style.width = art.LabelHeight * TextureAspect(entry.ArtLabel);
            label.style.flexShrink = 0;
            SetBackground(label, entry.ArtLabel);
            item.Add(label);

            item.RegisterCallback<PointerEnterEvent>(_ => hover.style.display = DisplayStyle.Flex);
            item.RegisterCallback<PointerLeaveEvent>(_ => hover.style.display = DisplayStyle.None);
            item.RegisterCallback<ClickEvent>(_ => activate());

            return item;
        }

        private static VisualElement BuildTextMenu(IReadOnlyList<MenuEntry> items, Theme.SkinTokens t, Action close)
        {
            var popup = new VisualElement();
            popup.AddToClassList("mm-menu");
            popup.style.width = 178;
            popup.style.flexDirection = FlexDirection.Column;

            var wrap = ShadowWrap(popup, true);

            foreach (var entry in items)
            {
                if (entry.IsSeparator)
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
                    close();
                    entry.Action?.Invoke();
                })
                { focusable = false };
                item.AddToClassList("mm-menu__item");
                item.style.flexDirection = FlexDirection.Row;
                item.style.alignItems = Align.Center;

                if (!string.IsNullOrEmpty(entry.Icon))
                {
                    // 图标是编辑期烘好的白色字形 PNG，运行期 tint 上色，不依赖系统字体
                    var tex = Resources.Load<Texture2D>("menu-icons/" + entry.Icon);
                    if (tex != null)
                    {
                        var ic = new VisualElement();
                        ic.AddToClassList("mm-menu__icon");
                        if (entry.Accent) ic.AddToClassList("mm-menu__icon--accent");
                        ic.style.backgroundImage = new StyleBackground(tex);
                        ic.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
                        item.Add(ic);
                    }
                    // 素材缺失时不占位：图标位固定 18+10px，留着会让文字整体右移、和别的项对不齐
                }

                var lb = new Label(entry.Label);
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

            return wrap;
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
