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

        public static VisualElement ProgressBar()
        {
            var track = new VisualElement();
            track.AddToClassList("mm-progress");
            track.style.height = 6;
            track.style.flexDirection = FlexDirection.Row;

            var fill = new VisualElement { name = "progress-fill" };
            fill.AddToClassList("mm-progress__fill");
            fill.style.width = Length.Percent(0);
            fill.style.height = Length.Percent(100);
            fill.style.flexDirection = FlexDirection.Row;

            // 菱形手柄：旋转 45° 的小方块，挂在进度末端
            var knob = new VisualElement { name = "progress-knob" };
            knob.AddToClassList("mm-progress__knob");
            knob.style.position = Position.Absolute;
            knob.style.right = -4;
            knob.style.top = Length.Percent(50);
            knob.style.marginTop = -4.5f;
            knob.style.rotate = new Rotate(new Angle(45f));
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
                var toLeft = target.layout.x;
                var toWidth = target.layout.width;
                if (toWidth <= 0) return;

                if (!animate || _indicator.layout.width <= 0)
                {
                    _indicator.style.left = toLeft;
                    _indicator.style.width = toWidth;
                    return;
                }

                var fromLeft = _indicator.layout.x;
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
        /// 简易下拉菜单。UI Toolkit 没有运行期菜单控件，
        /// 这里用绝对定位的浮层实现：点外部或选中条目即关闭。
        /// </summary>
        public static void ShowMenu(VisualElement host, VisualElement anchor, IReadOnlyList<(string label, Action action)> items)
        {
            if (host == null || anchor == null || items == null || items.Count == 0) return;

            var existing = host.Q<VisualElement>("shell-popup");
            existing?.RemoveFromHierarchy();

            var popup = new VisualElement { name = "shell-popup" };
            popup.AddToClassList("mm-card");
            popup.style.position = Position.Absolute;
            popup.style.minWidth = 180;
            popup.style.paddingTop = 6;
            popup.style.paddingBottom = 6;
            popup.style.backgroundColor = Color.white;   // 由 binder 覆盖
            popup.style.flexDirection = FlexDirection.Column;

            foreach (var (label, action) in items)
            {
                var item = new Button(() =>
                {
                    popup.RemoveFromHierarchy();
                    action?.Invoke();
                })
                {
                    text = label,
                    focusable = false,
                };
                item.AddToClassList("mm-btn");
                item.AddToClassList("mm-btn--ghost");
                item.style.unityTextAlign = TextAnchor.MiddleLeft;
                item.style.justifyContent = Justify.FlexStart;
                popup.Add(item);
            }

            host.Add(popup);

            // 定位：锚点左对齐，落在锚点下方
            var anchorRect = anchor.worldBound;
            var hostRect = host.worldBound;
            popup.style.left = anchorRect.x - hostRect.x;
            popup.style.top = anchorRect.yMax - hostRect.y + 4;

            // 点外部关闭
            void Dismiss(PointerDownEvent evt)
            {
                if (popup.worldBound.Contains(evt.position)) return;
                popup.RemoveFromHierarchy();
                host.UnregisterCallback<PointerDownEvent>(Dismiss);
            }

            host.RegisterCallback<PointerDownEvent>(Dismiss, TrickleDown.TrickleDown);
        }
    }
}
