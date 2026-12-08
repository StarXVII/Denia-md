using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Theme
{
    /// <summary>
    /// 把令牌注入视觉树。
    /// <para>
    /// <b>为什么用内联样式而不是 USS 变量？</b>
    /// UI Toolkit 的 USS 自定义属性（<c>--mm-accent</c>）在导入期就被解析进 StyleSheet，
    /// 运行期没有 API 能改；换皮肤只能换整张 StyleSheet 资产，而那是构建期资源，
    /// 「AI 一张图生成皮肤」根本接不进来。所以颜色/字体/圆角这些<b>可变</b>的东西走内联样式，
    /// USS 只负责布局（本项目的布局直接写在 C# 里，连 USS 都不需要）。
    /// </para>
    /// <para>
    /// 约定：元素挂语义 class（<c>mm-btn mm-btn--primary</c>），这里按 class 派发。
    /// 新增控件时在 <see cref="Apply"/> 里加一个分支即可，不要在业务代码里写死颜色。
    /// </para>
    /// </summary>
    public static class SkinBinder
    {
        // ==================== 公共入口 ====================

        public static void Bind(VisualElement root, SkinTokens tokens)
        {
            if (root == null || tokens == null) return;
            Walk(root, tokens);
        }

        private static void Walk(VisualElement element, SkinTokens t)
        {
            Apply(element, t);
            for (var i = 0; i < element.childCount; i++)
                Walk(element[i], t);
        }

        // ==================== 派发 ====================

        private static void Apply(VisualElement e, SkinTokens t)
        {
            // 基础画布
            if (e.ClassListContains("mm-root")) ApplyRoot(e, t);
            if (e.ClassListContains("mm-titlebar")) ApplyTitlebar(e, t);
            if (e.ClassListContains("mm-titlebar__title")) ApplyFont(e, t.BodyFont, t.Caption + 1, ColorUtil.WithAlpha(t.InkDark, 0.78f));
            if (e.ClassListContains("mm-toolbtn")) ApplyToolButton(e, t);
            if (e.ClassListContains("mm-sidebar__overlay")) e.style.backgroundColor = t.Overlay;
            if (e.ClassListContains("mm-avatar")) ApplyAvatar(e, t);
            if (e.ClassListContains("mm-sticker")) ApplySticker(e, t);
            if (e.ClassListContains("mm-hero")) ApplyHero(e, t);
            if (e.ClassListContains("mm-hero__scrim")) e.style.backgroundColor = t.HeroScrim;
            if (e.ClassListContains("mm-hero__title")) ApplyFont(e, t.DisplayFont, 28, t.HeroTitleColor);
            if (e.ClassListContains("mm-hero__subtitle"))
            {
                e.style.backgroundColor = t.HeroSubtitleBg;
                SetRadius(e, t.RadiusInput);
            }
            if (e.ClassListContains("mm-hero__subtitle-text"))
                ApplyFont(e, t.BodyFont, t.BodySize - 1, t.HeroSubtitleColor);
            if (e.ClassListContains("mm-progress__knob")) ApplyProgressKnob(e, t);
            if (e.ClassListContains("mm-badge-star")) ApplyBadgeStar(e, t);
            if (e.ClassListContains("mm-editor")) ApplyEditor(e, t);
            if (e.ClassListContains("mm-segment")) ApplySegment(e, t);
            if (e.ClassListContains("mm-segment__indicator")) ApplySegmentIndicator(e, t);
            if (e.ClassListContains("mm-segment__item")) ApplySegmentItem(e, t);
            if (e.ClassListContains("mm-segment__item--selected")) ApplySegmentItemSelected(e, t);
            if (e.ClassListContains("mm-menubar")) ApplyBar(e, t, true);
            if (e.ClassListContains("mm-toolbar")) ApplyBar(e, t, true);
            if (e.ClassListContains("mm-statusbar")) ApplyBar(e, t, false);
            if (e.ClassListContains("mm-sidebar")) ApplySidebar(e, t);
            if (e.ClassListContains("mm-main")) ApplyMain(e, t);
            if (e.ClassListContains("mm-divider")) ApplyDivider(e, t);

            // 按钮族（基础 → 变体，顺序不能反）
            if (e.ClassListContains("mm-btn")) ApplyButton(e, t);
            if (e.ClassListContains("mm-btn--primary")) ApplyButtonPrimary(e, t);
            if (e.ClassListContains("mm-btn--ghost")) ApplyButtonGhost(e, t);
            if (e.ClassListContains("mm-btn--icon")) ApplyButtonIcon(e, t);
            if (e.ClassListContains("mm-btn--small")) ApplyButtonSmall(e, t);

            if (e.ClassListContains("mm-pill")) ApplyPill(e, t);
            if (e.ClassListContains("mm-pill--selected")) ApplyPillSelected(e, t);

            if (e.ClassListContains("mm-input")) ApplyInput(e, t);
            if (e.ClassListContains("mm-progress")) ApplyProgress(e, t);
            if (e.ClassListContains("mm-progress__fill")) ApplyProgressFill(e, t);
            if (e.ClassListContains("mm-scroll")) ApplyScroll(e, t);
            if (e.ClassListContains("mm-foldout")) ApplyFoldout(e, t);
            if (e.ClassListContains("mm-listitem")) ApplyListItem(e, t);
            if (e.ClassListContains("mm-listitem--active")) ApplyListItemActive(e, t);
            if (e.ClassListContains("mm-badge")) ApplyBadge(e, t);
            if (e.ClassListContains("mm-empty")) ApplyEmpty(e, t);

            // 文本
            if (e.ClassListContains("mm-text")) ApplyText(e, t);
            if (e.ClassListContains("mm-text--caption")) ApplyTextCaption(e, t);
            if (e.ClassListContains("mm-text--muted")) ApplyTextMuted(e, t);
            if (e.ClassListContains("mm-text--title")) ApplyTextTitle(e, t);

            // Markdown
            ApplyMarkdown(e, t);
        }

        // ==================== 容器 ====================

        private static void ApplyRoot(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgMain;
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);
        }

        private static void ApplyBar(VisualElement e, SkinTokens t, bool bottomHairline)
        {
            e.style.backgroundColor = t.BgMain;
            if (bottomHairline) SetBorderBottom(e, t.StrokeHair, t.InkDark);
        }

        private static void ApplySidebar(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgMain;

            var texture = e.ClassListContains("mm-sidebar--left") ? t.SidebarLeft : t.SidebarRight;
            ApplyCoverBackground(e, texture);

            if (e.ClassListContains("mm-sidebar--left")) SetBorderRight(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.18f));
            else if (e.ClassListContains("mm-sidebar--right")) SetBorderLeft(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.18f));
        }

        /// <summary>铺满式底图（cover），没有贴图时保持纯色。</summary>
        private static void ApplyCoverBackground(VisualElement e, Texture2D texture)
        {
            if (texture == null) return;

            e.style.backgroundImage = new StyleBackground(Background.FromTexture2D(texture));
            e.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Cover));
        }

        private static void ApplyTitlebar(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = ColorUtil.WithAlpha(t.BgCover, 0.55f);
            SetBorderBottom(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.14f));
        }

        private static void ApplyToolButton(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.22f));
            SetRadius(e, 9);
            ApplyFont(e, t.DisplayFont, t.BodySize - 1, t.InkDark);
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
            e.style.paddingLeft = 0;
            e.style.paddingRight = 0;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;

            InteractionStates.Attach(e, t, t.SurfaceLight, t.BgCover);
        }

        private static void ApplyAvatar(VisualElement e, SkinTokens t)
        {
            if (t.Avatar != null)
            {
                e.style.backgroundImage = new StyleBackground(Background.FromTexture2D(t.Avatar));
                e.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Cover));
            }
            else
            {
                e.style.backgroundColor = t.BgCover;
            }

            SetRadius(e, t.RadiusPill);
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.25f));
        }

        private static void ApplySticker(VisualElement e, SkinTokens t)
        {
            if (t.Sticker == null) return;

            e.style.backgroundImage = new StyleBackground(Background.FromTexture2D(t.Sticker));
            e.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
        }

        private static void ApplyHero(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgCover;
            ApplyCoverBackground(e, t.HeroImage);
            SetRadius(e, t.RadiusModal);
            e.style.height = t.HeroHeight;
            e.style.overflow = Overflow.Hidden;
        }

        private static void ApplySegment(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.22f));
            SetRadius(e, t.RadiusSegment);
            e.style.paddingLeft = 3;
            e.style.paddingRight = 3;
            e.style.paddingTop = 3;
            e.style.paddingBottom = 3;
            e.style.height = 36;
            e.style.minHeight = 36;
        }

        private static void ApplySegmentIndicator(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            // 内嵌圆角要比外框小一圈，否则转角处会露白边
            SetRadius(e, Mathf.Max(4, t.RadiusSegment - 3));
            e.style.top = 3;
            e.style.bottom = 3;
        }

        private static void ApplySegmentItem(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetBorder(e, 0f, Color.clear);
            SetRadius(e, t.RadiusPill);
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
            e.style.paddingLeft = t.SpacingXl - 4;
            e.style.paddingRight = t.SpacingXl - 4;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;
            e.style.marginLeft = 0;
            e.style.marginRight = 0;
        }

        private static void ApplySegmentItemSelected(VisualElement e, SkinTokens t)
        {
            ApplyFont(e, t.BodyFont, t.BodySize, t.SurfaceLight);
            e.style.unityFontStyleAndWeight = FontStyle.Bold;
        }

        private static void ApplyEditor(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgMain;
            SetBorder(e, 0f, Color.clear);
            // 内置主题的输入框边框是九宫格贴图，只清 border 宽度去不掉
            e.style.backgroundImage = StyleKeyword.None;
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);

            if (e is not TextField field) return;

            field.style.paddingLeft = t.SpacingXl;
            field.style.paddingRight = t.SpacingL;
            field.style.paddingTop = t.SpacingL;
            field.style.marginLeft = 0;
            field.style.marginRight = 0;

            var input = field.Q(className: "unity-text-field__input");
            if (input == null) return;

            input.style.backgroundColor = Color.clear;
            input.style.backgroundImage = StyleKeyword.None;
            input.style.color = t.InkDark;
            input.style.whiteSpace = WhiteSpace.Normal;
            input.style.borderTopWidth = 0;
            input.style.borderBottomWidth = 0;
            input.style.borderLeftWidth = 0;
            input.style.borderRightWidth = 0;
            input.style.paddingLeft = 0;
            input.style.paddingRight = 0;
            if (t.BodyFont != null) input.style.unityFontDefinition = FontDefinition.FromFont(t.BodyFont);
        }

        private static void ApplyBadgeStar(VisualElement e, SkinTokens t)
        {
            var texture = Resources.Load<Texture2D>("UI/star");
            if (texture == null) return;

            e.style.backgroundImage = new StyleBackground(Background.FromTexture2D(texture));
            e.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
            // 星星是带描边的插画资源（金色填充 + 深梅色描边），不再染色
        }

        private static void ApplyProgressKnob(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.55f));
            e.style.width = 9;
            e.style.height = 9;
        }

        private static void ApplyMain(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgMain;
        }

        private static void ApplyDivider(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.12f);
        }

        // ==================== 按钮 ====================

        private static void ApplyButton(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, t.InkDark);
            SetRadius(e, t.RadiusButton);
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
            e.style.paddingLeft = t.SpacingL;
            e.style.paddingRight = t.SpacingL;
            e.style.paddingTop = t.SpacingS;
            e.style.paddingBottom = t.SpacingS;
            e.style.marginLeft = 0;
            e.style.marginRight = 0;
            e.style.marginTop = 0;
            e.style.marginBottom = 0;

            InteractionStates.Attach(e, t, t.SurfaceLight, t.BgCover);
        }

        private static void ApplyButtonPrimary(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            SetBorder(e, t.StrokeAccent, t.InkDark);
            ApplyFont(e, t.BodyFont, t.BodySize, t.SurfaceLight);

            InteractionStates.Attach(e, t, t.Accent, ColorUtil.Lighten(t.Accent, -0.06f), t.SurfaceLight);
        }

        private static void ApplyButtonGhost(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetBorder(e, 0f, Color.clear);
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);

            InteractionStates.Attach(e, t, Color.clear, ColorUtil.WithAlpha(t.InkDark, 0.06f));
        }

        private static void ApplyButtonIcon(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetBorder(e, 0f, Color.clear);
            SetRadius(e, t.RadiusInput);
            ApplyFont(e, t.DisplayFont, t.BodySize, t.InkDark);
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
            e.style.paddingLeft = 0;
            e.style.paddingRight = 0;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;
            e.style.width = 32;
            e.style.height = 32;

            InteractionStates.Attach(e, t, Color.clear, t.BgCover);
        }

        private static void ApplyButtonSmall(VisualElement e, SkinTokens t)
        {
            e.style.paddingLeft = t.SpacingM;
            e.style.paddingRight = t.SpacingM;
            e.style.paddingTop = t.SpacingXs;
            e.style.paddingBottom = t.SpacingXs;
            ApplyFont(e, t.BodyFont, t.Caption + 1, e.ClassListContains("mm-btn--primary") ? t.SurfaceLight : t.InkDark);
        }

        private static void ApplyPill(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, t.InkDark);
            SetRadius(e, t.RadiusPill);
            ApplyFont(e, t.BodyFont, t.Caption + 1, t.InkDark);
            e.style.paddingLeft = t.SpacingM;
            e.style.paddingRight = t.SpacingM;
            e.style.paddingTop = t.SpacingXs;
            e.style.paddingBottom = t.SpacingXs;
            e.style.unityTextAlign = TextAnchor.MiddleCenter;

            InteractionStates.Attach(e, t, t.SurfaceLight, t.BgCover);
        }

        private static void ApplyPillSelected(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            SetBorder(e, t.StrokeAccent, t.InkDark);
            ApplyFont(e, t.BodyFont, t.Caption + 1, t.SurfaceLight);

            InteractionStates.Attach(e, t, t.Accent, ColorUtil.Lighten(t.Accent, -0.06f), t.SurfaceLight);
        }

        // ==================== 输入与反馈 ====================

        private static void ApplyInput(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, t.InkDark);
            SetRadius(e, t.RadiusInput);
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);
            e.style.paddingLeft = t.SpacingM;
            e.style.paddingRight = t.SpacingM;
            e.style.marginLeft = 0;
            e.style.marginRight = 0;

            if (e is TextField field)
            {
                var input = field.Q(className: "unity-text-field__input");
                if (input != null)
                {
                    input.style.backgroundColor = Color.clear;
                    input.style.color = t.InkDark;
                    input.style.borderTopWidth = 0;
                    input.style.borderBottomWidth = 0;
                    input.style.borderLeftWidth = 0;
                    input.style.borderRightWidth = 0;
                    input.style.paddingLeft = 0;
                    if (t.BodyFont != null) input.style.unityFontDefinition = FontDefinition.FromFont(t.BodyFont);
                }
            }
        }

        private static void ApplyProgress(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, t.InkDark);
            SetRadius(e, t.RadiusPill);
        }

        private static void ApplyProgressFill(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            SetRadius(e, t.RadiusPill);
        }

        private static void ApplyScroll(VisualElement e, SkinTokens t)
        {
            if (e is not ScrollView sv) return;

            sv.verticalScrollerVisibility = ScrollerVisibility.Auto;
            sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;

            StyleScroller(sv.verticalScroller, t);
        }

        private static void StyleScroller(Scroller scroller, SkinTokens t)
        {
            if (scroller == null) return;

            scroller.style.width = 10;
            scroller.style.backgroundColor = Color.clear;
            // 内置主题的滚动条轨道是用九宫格贴图画出来的，只清 backgroundColor 没用，
            // 必须把 backgroundImage 也置空，否则深色皮肤下会露出一条白条。
            scroller.style.backgroundImage = StyleKeyword.None;

            var slider = scroller.slider;
            if (slider == null) return;

            slider.style.backgroundColor = Color.clear;
            slider.style.backgroundImage = StyleKeyword.None;
            slider.style.borderTopWidth = 0;
            slider.style.borderBottomWidth = 0;
            slider.style.borderLeftWidth = 0;
            slider.style.borderRightWidth = 0;

            // 内置主题给滚动条轨道和拖动容器都上了底色，不清掉会在深色皮肤下露出一条白条
            foreach (var child in slider.Children())
                child.style.backgroundColor = Color.clear;

            var dragContainer = slider.Q<VisualElement>("unity-drag-container");
            if (dragContainer != null) dragContainer.style.backgroundColor = Color.clear;

            var dragger = slider.Q<VisualElement>("unity-dragger");
            if (dragger == null) return;

            dragger.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.35f);
            dragger.style.backgroundImage = StyleKeyword.None;
            SetRadius(dragger, t.RadiusPill);
            dragger.style.width = 6;
            dragger.style.marginLeft = 2;
            dragger.style.marginRight = 2;
        }

        private static void ApplyFoldout(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            e.style.marginLeft = 0;
            e.style.marginRight = 0;

            // Foldout 的标题是内部 Toggle 里的 Label，需要单独上色
            var label = e.Q<Label>();
            if (label != null)
            {
                label.style.color = t.InkDark;
                if (t.BodyFont != null) label.style.unityFontDefinition = FontDefinition.FromFont(t.BodyFont);
                label.style.fontSize = t.BodySize;
            }

            var toggle = e.Q<Toggle>();
            if (toggle != null)
            {
                toggle.style.marginLeft = 0;
                toggle.style.marginRight = 0;
                var check = toggle.Q<VisualElement>(className: "unity-checkmark");
                if (check != null) check.style.unityBackgroundImageTintColor = t.InkDark;
            }
        }

        private static void ApplyListItem(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetRadius(e, t.RadiusXs);
            e.style.paddingLeft = t.SpacingS;
            e.style.paddingRight = t.SpacingS;
            e.style.paddingTop = 3;
            e.style.paddingBottom = 3;

            ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
            InteractionStates.Attach(e, t, Color.clear, ColorUtil.WithAlpha(t.InkDark, 0.06f));
        }

        private static void ApplyListItemActive(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = ColorUtil.WithAlpha(t.Accent, 0.16f);
            ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
        }

        private static void ApplyBadge(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            e.style.color = t.SurfaceLight;
            SetRadius(e, t.RadiusPill);
            e.style.fontSize = t.Caption - 2;
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
            e.style.width = 8;
            e.style.height = 8;
        }

        private static void ApplyEmpty(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            ApplyFont(e, t.BodyFont, t.BodySize, ColorUtil.WithAlpha(t.InkDark, 0.55f));
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
        }

        // ==================== 文本 ====================

        private static void ApplyText(VisualElement e, SkinTokens t) =>
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);

        private static void ApplyTextCaption(VisualElement e, SkinTokens t) =>
            ApplyFont(e, t.BodyFont, t.Caption, ColorUtil.WithAlpha(t.InkDark, 0.62f));

        private static void ApplyTextMuted(VisualElement e, SkinTokens t) =>
            ApplyFont(e, t.BodyFont, t.BodySize, ColorUtil.WithAlpha(t.InkDark, 0.55f));

        private static void ApplyTextTitle(VisualElement e, SkinTokens t) =>
            ApplyFont(e, t.DisplayFont, t.H3, t.InkDark);

        // ==================== Markdown ====================

        private static void ApplyMarkdown(VisualElement e, SkinTokens t)
        {
            if (e.ClassListContains("mm-md")) ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);

            if (e.ClassListContains("mm-md-h1")) ApplyHeading(e, t, t.H1);
            if (e.ClassListContains("mm-md-h2")) ApplyHeading(e, t, t.H2);
            if (e.ClassListContains("mm-md-h3")) ApplyHeading(e, t, t.H3);
            if (e.ClassListContains("mm-md-h4")) ApplyHeading(e, t, t.H4);

            if (e.ClassListContains("mm-md-p")) ApplyBody(e, t, t.LineHeight);

            if (e.ClassListContains("mm-md-quote"))
            {
                e.style.backgroundColor = ColorUtil.WithAlpha(t.BgCover, 0.45f);
                e.style.borderLeftWidth = t.StrokeAccent * 2;
                e.style.borderLeftColor = t.Accent;
                e.style.borderTopWidth = 0;
                e.style.borderRightWidth = 0;
                e.style.borderBottomWidth = 0;
                e.style.paddingLeft = t.SpacingM;
                e.style.paddingRight = t.SpacingM;
                e.style.paddingTop = t.SpacingS;
                e.style.paddingBottom = t.SpacingS;
                SetRadius(e, t.RadiusXs);
                ApplyFont(e, t.BodyFont, t.BodySize, ColorUtil.WithAlpha(t.InkDark, 0.82f));
            }

            if (e.ClassListContains("mm-md-code"))
            {
                e.style.backgroundColor = ColorUtil.WithAlpha(t.BgCover, 0.5f);
                e.style.color = t.InkDark;
                SetRadius(e, t.RadiusXs);
                e.style.paddingLeft = 4;
                e.style.paddingRight = 4;
            }

            if (e.ClassListContains("mm-md-pre"))
            {
                e.style.backgroundColor = t.SurfaceLight;
                SetBorder(e, t.StrokeHair, t.InkDark);
                SetRadius(e, t.RadiusCard);
                e.style.paddingLeft = t.SpacingM;
                e.style.paddingRight = t.SpacingM;
                e.style.paddingTop = t.SpacingS;
                e.style.paddingBottom = t.SpacingS;
                e.style.marginTop = t.SpacingM;
                e.style.marginBottom = t.SpacingM;
            }

            if (e.ClassListContains("mm-md-pre__lang"))
                ApplyFont(e, t.BodyFont, t.Caption, ColorUtil.WithAlpha(t.InkDark, 0.5f));

            if (e.ClassListContains("mm-md-hr"))
            {
                e.style.height = t.StrokeHair;
                e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.2f);
                e.style.marginTop = t.SpacingL;
                e.style.marginBottom = t.SpacingL;
            }

            if (e.ClassListContains("mm-md-table"))
            {
                SetBorder(e, t.StrokeHair, t.InkDark);
                SetRadius(e, t.RadiusXs);
            }

            if (e.ClassListContains("mm-md-th"))
            {
                e.style.backgroundColor = ColorUtil.WithAlpha(t.BgCover, 0.6f);
                ApplyFont(e, t.DisplayFont, t.BodySize - 1, t.InkDark);
                e.style.paddingLeft = t.SpacingS;
                e.style.paddingRight = t.SpacingS;
                e.style.paddingTop = 6;
                e.style.paddingBottom = 6;
                e.style.unityTextAlign = TextAnchor.MiddleLeft;
            }

            if (e.ClassListContains("mm-md-td"))
            {
                ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
                e.style.paddingLeft = t.SpacingS;
                e.style.paddingRight = t.SpacingS;
                e.style.paddingTop = 6;
                e.style.paddingBottom = 6;
                e.style.unityTextAlign = TextAnchor.MiddleLeft;
            }

            if (e.ClassListContains("mm-md-td--odd"))
                e.style.backgroundColor = ColorUtil.WithAlpha(t.BgCover, 0.22f);

            if (e.ClassListContains("mm-md-li")) ApplyBody(e, t, t.LineHeight);
            if (e.ClassListContains("mm-md-li__marker"))
                ApplyFont(e, t.BodyFont, t.BodySize, ColorUtil.WithAlpha(t.InkDark, 0.6f));

            if (e.ClassListContains("mm-md-task--done"))
                e.style.color = ColorUtil.WithAlpha(t.InkDark, 0.45f);

            if (e.ClassListContains("mm-md-img"))
            {
                SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.25f));
                SetRadius(e, t.RadiusXs);
            }
        }

        private static void ApplyHeading(VisualElement e, SkinTokens t, int size)
        {
            ApplyFont(e, t.DisplayFont, size, t.InkDark);
            e.style.unityFontStyleAndWeight = FontStyle.Bold;
            e.style.marginTop = size * 0.6f;
            e.style.marginBottom = size * 0.3f;
            e.style.whiteSpace = WhiteSpace.Normal;
        }

        private static void ApplyBody(VisualElement e, SkinTokens t, float lineHeight)
        {
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);
            e.style.whiteSpace = WhiteSpace.Normal;
            // UI Toolkit 的行高是像素值，令牌里是倍数
            e.style.unityTextAlign = TextAnchor.UpperLeft;
        }

        // ==================== 工具 ====================

        private static void ApplyFont(VisualElement e, Font font, int size, Color color)
        {
            if (font != null) e.style.unityFontDefinition = FontDefinition.FromFont(font);
            e.style.fontSize = size;
            e.style.color = color;
        }

        private static void SetBorder(VisualElement e, float width, Color color)
        {
            e.style.borderTopWidth = width;
            e.style.borderBottomWidth = width;
            e.style.borderLeftWidth = width;
            e.style.borderRightWidth = width;
            e.style.borderTopColor = color;
            e.style.borderBottomColor = color;
            e.style.borderLeftColor = color;
            e.style.borderRightColor = color;
        }

        private static void SetBorderBottom(VisualElement e, float width, Color color)
        {
            e.style.borderBottomWidth = width;
            e.style.borderBottomColor = color;
        }

        private static void SetBorderRight(VisualElement e, float width, Color color)
        {
            e.style.borderRightWidth = width;
            e.style.borderRightColor = color;
        }

        private static void SetBorderLeft(VisualElement e, float width, Color color)
        {
            e.style.borderLeftWidth = width;
            e.style.borderLeftColor = color;
        }

        private static void SetRadius(VisualElement e, int radius)
        {
            e.style.borderTopLeftRadius = radius;
            e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius;
            e.style.borderBottomRightRadius = radius;
        }
    }
}
