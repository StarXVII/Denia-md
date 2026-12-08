using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Theme
{
    /// <summary>
    /// 悬停 / 按下状态。USS 的 <c>:hover</c> 伪类在运行期内联样式下不可用，
    /// 所以用指针事件手动切换背景色。
    /// <para>
    /// 记录在元素的 <c>userData</c> 里而不是静态字典：元素被移除时不会泄漏。
    /// </para>
    /// </summary>
    public static class InteractionStates
    {
        private sealed class State
        {
            public Color Normal;
            public Color Hover;
            public Color? TextColor;
            public bool Pressed;
        }

        /// <param name="normal">常态背景</param>
        /// <param name="hover">悬停背景</param>
        /// <param name="textColor">可选：悬停/按下时同时改变文字色（主按钮反白用）</param>
        public static void Attach(VisualElement e, SkinTokens tokens, Color normal, Color hover, Color? textColor = null)
        {
            if (e == null) return;

            var state = new State { Normal = normal, Hover = hover, TextColor = textColor };
            e.userData = state;

            e.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (e.userData is State s && !s.Pressed) e.style.backgroundColor = s.Hover;
            });

            e.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (e.userData is not State s) return;
                s.Pressed = false;
                e.style.backgroundColor = s.Normal;
            });

            e.RegisterCallback<PointerDownEvent>(_ =>
            {
                if (e.userData is not State s) return;
                s.Pressed = true;
                e.style.backgroundColor = ColorUtil.Lighten(s.Hover, -0.05f);
            });

            e.RegisterCallback<PointerUpEvent>(_ =>
            {
                if (e.userData is not State s) return;
                s.Pressed = false;
                e.style.backgroundColor = s.Hover;
            });
        }

        /// <summary>皮肤切换后同步常态色，避免残留旧皮肤的颜色。</summary>
        public static void UpdateColors(VisualElement e, Color normal, Color hover)
        {
            if (e?.userData is not State s) return;
            s.Normal = normal;
            s.Hover = hover;
            e.style.backgroundColor = normal;
        }
    }
}
