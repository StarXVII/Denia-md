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
            if (e.ClassListContains("mm-sticker-caption")) ApplyStickerCaption(e, t);
            if (e.ClassListContains("mm-hero")) ApplyHero(e, t);
            if (e.ClassListContains("mm-hero__scrim")) e.style.backgroundColor = t.HeroScrim;
            if (e.ClassListContains("mm-hero__title")) ApplyFont(e, t.DisplayFont, 32, t.HeroTitleColor);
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
            if (e.ClassListContains("mm-menu")) ApplyMenu(e, t);
            if (e.ClassListContains("mm-shadow--a")) e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.05f);
            if (e.ClassListContains("mm-shadow--b")) e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.08f);
            if (e.ClassListContains("mm-shadow--c")) e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.11f);
            if (e.ClassListContains("mm-shadow--d")) e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.15f);
            if (e.ClassListContains("mm-shadow--e")) e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.20f);
            if (e.ClassListContains("mm-menu__item")) ApplyMenuItem(e, t);
            if (e.ClassListContains("mm-menu__label")) ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
            if (e.ClassListContains("mm-menu__caret")) ApplyFont(e, t.BodyFont, 10, t.InkDark);
            if (e.ClassListContains("mm-menu__icon")) ApplyMenuIcon(e, t);
            if (e.ClassListContains("mm-menu__icon--accent")) e.style.unityBackgroundImageTintColor = t.Accent;
            if (e.ClassListContains("mm-menu__sep")) ApplyMenuSep(e, t);
            if (e.ClassListContains("mm-segment__indicator")) ApplySegmentIndicator(e, t);
            if (e.ClassListContains("mm-segment__item")) ApplySegmentItem(e, t);
            if (e.ClassListContains("mm-segment__item--selected")) ApplySegmentItemSelected(e, t);
            if (e.ClassListContains("mm-toolbar")) ApplyBar(e, t, true);
            if (e.ClassListContains("mm-statusbar")) ApplyBar(e, t, false);
            if (e.ClassListContains("mm-sidebar")) ApplySidebar(e, t);
            if (e.ClassListContains("mm-main")) ApplyMain(e, t);
            if (e.ClassListContains("mm-divider")) ApplyDivider(e, t);
            if (e.ClassListContains("mm-search")) ApplySearch(e, t);
            if (e.ClassListContains("mm-search__input")) ApplySearchInput(e, t);
            if (e.ClassListContains("mm-search__placeholder")) ApplyFont(e, t.BodyFont, t.BodySize - 1, ColorUtil.WithAlpha(t.InkDark, 0.85f));
            if (e.ClassListContains("mm-fold__head")) ApplyFoldHead(e, t);
            if (e.ClassListContains("mm-fold__arrow")) ApplyFont(e, t.BodyFont, 10, ColorUtil.WithAlpha(t.InkDark, 0.8f));
            if (e.ClassListContains("mm-fold__title"))
            {
                ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
                e.style.unityFontStyleAndWeight = FontStyle.Bold;
            }
            if (e.ClassListContains("mm-icon-stroke"))
            {
                var stroke = ColorUtil.WithAlpha(t.InkDark, 0.9f);
                SetBorder(e, t.StrokeIcon, stroke);
                if (e.ClassListContains("mm-icon-open")) e.style.borderBottomWidth = 0;
            }
            if (e.ClassListContains("mm-icon-fill"))
                e.style.backgroundColor = ColorUtil.WithAlpha(t.InkDark, 0.9f);

            // 按钮族（基础 → 变体，顺序不能反）
            if (e.ClassListContains("mm-btn")) ApplyButton(e, t);
            if (e.ClassListContains("mm-btn--primary")) ApplyButtonPrimary(e, t);
            if (e.ClassListContains("mm-btn--ghost")) ApplyButtonGhost(e, t);
            if (e.ClassListContains("mm-btn--icon")) ApplyButtonIcon(e, t);
            if (e.ClassListContains("mm-btn--menu")) ApplyButtonMenu(e, t);
            if (e.ClassListContains("mm-btn--menu--open")) ApplyButtonMenuOpen(e, t);
            if (e.ClassListContains("mm-btn--menu--dim")) ApplyButtonMenuDim(e, t);
            if (e.ClassListContains("mm-btn__text"))
            {
                ApplyFont(e, t.BodyFont, t.Caption + 1, t.InkDark);
                e.style.unityFontStyleAndWeight = FontStyle.Bold;
            }
            if (e.ClassListContains("mm-btn--small")) ApplyButtonSmall(e, t);

            if (e.ClassListContains("mm-pill")) ApplyPill(e, t);
            if (e.ClassListContains("mm-pill--selected")) ApplyPillSelected(e, t);

            if (e.ClassListContains("mm-input")) ApplyInput(e, t);
            if (e.ClassListContains("mm-progress")) ApplyProgress(e, t);
            if (e.ClassListContains("mm-progress__fill")) ApplyProgressFill(e, t);
            if (e.ClassListContains("mm-scroll")) ApplyScroll(e, t);
            if (e.ClassListContains("mm-listitem")) ApplyListItem(e, t);
            if (e.ClassListContains("mm-listitem--active")) ApplyListItemActive(e, t);
            if (e.ClassListContains("mm-badge")) ApplyBadge(e, t);
            if (e.ClassListContains("mm-empty")) ApplyEmpty(e, t);

            // 文本
            if (e.ClassListContains("mm-text")) ApplyText(e, t);
            if (e.ClassListContains("mm-text--caption")) ApplyTextCaption(e, t);
            if (e.ClassListContains("mm-text--stat")) ApplyFont(e, t.BodyFont, t.Caption, t.InkDark);
            if (e.ClassListContains("mm-text--muted")) ApplyTextMuted(e, t);
            if (e.ClassListContains("mm-text--title")) ApplyTextTitle(e, t);
            if (e.ClassListContains("mm-profile__name")) ApplyProfileName(e, t);
            if (e.ClassListContains("mm-profile__version")) ApplyProfileVersion(e, t);

            // Markdown
            ApplyMarkdown(e, t);
        }

        // ==================== 容器 ====================

        private static void ApplyRoot(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgMain;
            ApplyCoverBackground(e, t.WindowBackground);
            ApplyFont(e, t.BodyFont, t.BodySize, t.InkDark);
        }

        private static void ApplyBar(VisualElement e, SkinTokens t, bool bottomHairline)
        {
            // 顶栏/工具栏/状态栏用不透明的浅粉调，窗体底图只从两侧栏透出来
            e.style.backgroundColor = ColorUtil.Mix(t.BgCover, t.SurfaceLight, 0.3f);
            if (bottomHairline) SetBorderBottom(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.14f));
            else SetBorderTop(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.9f));
        }

        private static void ApplySidebar(VisualElement e, SkinTokens t)
        {
            var texture = e.ClassListContains("mm-sidebar--left") ? t.SidebarLeft : t.SidebarRight;
            if (texture != null)
            {
                e.style.backgroundColor = t.BgMain;
                ApplyCoverBackground(e, texture);
            }
            else
            {
                // 无独立侧栏底图时保持透明，让根节点的整窗底图连续透出
                e.style.backgroundColor = Color.clear;
                e.style.backgroundImage = StyleKeyword.None;
            }

            if (e.ClassListContains("mm-sidebar--left")) SetBorderRight(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.18f));
            else if (e.ClassListContains("mm-sidebar--right")) SetBorderLeft(e, 0f, Color.clear);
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
            e.style.backgroundColor = ColorUtil.Mix(t.BgCover, t.SurfaceLight, 0.3f);
            SetBorderBottom(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.9f));
        }

        private static void ApplyToolButton(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.55f));
            SetRadius(e, 10);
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

        private static void ApplyStickerCaption(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = ColorUtil.WithAlpha(t.SurfaceLight, 0.92f);
            SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.3f));
            SetRadius(e, t.RadiusPill);
            ApplyFont(e, t.BodyFont, t.Caption - 1, ColorUtil.WithAlpha(t.InkDark, 0.8f));
            e.style.paddingLeft = 10;
            e.style.paddingRight = 10;
            e.style.paddingTop = 2;
            e.style.paddingBottom = 2;
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
        }

        private static void ApplyHero(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.BgCover;
            ApplyCoverBackground(e, t.HeroImage);
            SetRadius(e, t.RadiusModal);
            SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.55f));
            e.style.height = t.HeroHeight;
            e.style.overflow = Overflow.Hidden;
        }

        private static void ApplySegment(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.85f));
            SetRadius(e, t.RadiusSegment);
            // 选中块要完全填满胶囊：不留内边距，否则四周露白缝
            e.style.paddingLeft = 0;
            e.style.paddingRight = 0;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;
            e.style.height = 30;
            e.style.minHeight = 30;
        }

        private static void ApplySegmentIndicator(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            SetRadius(e, t.RadiusSegment - t.StrokeIcon);
            e.style.top = 0;
            e.style.bottom = 0;
        }

        private static void ApplySegmentItem(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetBorder(e, 0f, Color.clear);
            SetRadius(e, t.RadiusSegment - t.StrokeIcon);
            ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
            e.style.unityTextAlign = TextAnchor.MiddleCenter;
            e.style.paddingLeft = 18;
            e.style.paddingRight = 18;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;
            e.style.marginLeft = 0;
            e.style.marginRight = 0;
        }

        private static void ApplySegmentItemSelected(VisualElement e, SkinTokens t)
        {
            ApplyFont(e, t.BodyFont, t.BodySize - 1, t.SurfaceLight);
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

            // 不同版本内部 input 的 class/name 不同，全部候选都清一遍，避免残留默认聚焦蓝框
            foreach (var input in new[]
                     {
                         field.Q(className: "unity-text-field__input"),
                         field.Q(className: "unity-base-text-field__input"),
                         field.Q("unity-text-input"),
                     })
            {
                if (input == null) continue;
                input.style.backgroundColor = Color.clear;
                input.style.backgroundImage = StyleKeyword.None;
                input.style.color = t.InkDark;
                input.style.whiteSpace = WhiteSpace.Normal;
                input.style.borderTopWidth = 0;
                input.style.borderBottomWidth = 0;
                input.style.borderLeftWidth = 0;
                input.style.borderRightWidth = 0;
                input.style.borderTopColor = Color.clear;
                input.style.borderBottomColor = Color.clear;
                input.style.borderLeftColor = Color.clear;
                input.style.borderRightColor = Color.clear;
                input.style.paddingLeft = 0;
                input.style.paddingRight = 0;
                if (t.BodyFont != null) input.style.unityFontDefinition = FontDefinition.FromFont(t.BodyFont);
            }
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
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.9f));
            SetRadius(e, t.RadiusPill);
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
            e.style.paddingLeft = 15;
            e.style.paddingRight = 15;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;
            e.style.height = 30;
            e.style.minHeight = 30;
            SetRadius(e, t.RadiusAction);
            ApplyFont(e, t.BodyFont, t.Caption + 1, e.ClassListContains("mm-btn--primary") ? t.SurfaceLight : t.InkDark);
        }

        /// <summary>标题栏菜单按钮：白底小圆角矩形 + 深色细框（样例图的 文件/编辑/视图/帮助）。</summary>
        private static void ApplyButtonMenu(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.9f));
            SetRadius(e, 10);
            ApplyFont(e, t.BodyFont, t.Caption + 1, t.InkDark);
            e.style.paddingLeft = 12;
            e.style.paddingRight = 12;
            e.style.paddingTop = 5;
            e.style.paddingBottom = 5;
            // 间距挂在外层投影托上，按钮自身 margin 归零，投影才不会跟着外扩
            e.style.marginRight = 0;

            InteractionStates.Attach(e, t, t.SurfaceLight, t.BgCover);
        }

        /// <summary>菜单展开态：粉底 + 深描边（样例图展开的「文件」）。</summary>
        private static void ApplyButtonMenuOpen(VisualElement e, SkinTokens t)
        {
            var bg = ColorUtil.Mix(t.SurfaceLight, t.Accent, 0.22f);
            e.style.backgroundColor = bg;
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.95f));
            InteractionStates.Attach(e, t, bg, bg);
        }

        /// <summary>有菜单展开时其余触发器退成纯文字。</summary>
        private static void ApplyButtonMenuDim(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetBorder(e, 0f, Color.clear);
            InteractionStates.Attach(e, t, Color.clear, ColorUtil.WithAlpha(t.InkDark, 0.06f));
        }

        private static void ApplyMenu(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.SurfaceLight;
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.95f));
            SetRadius(e, 12);
            e.style.paddingTop = 8;
            e.style.paddingBottom = 8;
            e.style.paddingLeft = 8;
            e.style.paddingRight = 8;
        }

        private static void ApplyMenuItem(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            SetBorder(e, 0f, Color.clear);
            SetRadius(e, 10);
            e.style.height = 34;
            e.style.minHeight = 34;
            e.style.paddingLeft = 10;
            e.style.paddingRight = 10;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;
            e.style.marginBottom = 2;
        }

        private static void ApplyMenuIcon(VisualElement e, SkinTokens t)
        {
            e.style.width = 18;
            e.style.height = 18;
            e.style.marginRight = 10;
            e.style.unityBackgroundImageTintColor = t.InkDark;
        }

        private static void ApplyMenuSep(VisualElement e, SkinTokens t)
        {
            e.style.height = 1;
            e.style.marginLeft = 10;
            e.style.marginRight = 10;
            e.style.marginTop = 6;
            e.style.marginBottom = 6;
        }

        private static void ApplySearch(VisualElement e, SkinTokens t)
        {
            // 已经贴了素材底图就不要再画底色和描边，否则素材外面会多一圈
            if (e.ClassListContains("mm-search--art"))
            {
                e.style.backgroundColor = Color.clear;
                SetBorder(e, 0f, Color.clear);
                e.style.paddingLeft = 14;
                e.style.paddingRight = 12;
                return;
            }

            e.style.backgroundColor = ColorUtil.WithAlpha(t.SurfaceLight, 0.95f);
            // 样例图搜索框是圆角矩形 + 深色外描边，不是胶囊
            SetBorder(e, t.StrokeIcon, ColorUtil.WithAlpha(t.InkDark, 0.85f));
            SetRadius(e, t.RadiusButton);
            e.style.paddingLeft = 14;
            e.style.paddingRight = 12;
        }

        /// <summary>清掉 TextField 内部各层的底色与描边，只留外层的素材底图。</summary>
        private static void ClearFieldFrames(VisualElement field)
        {
            void Clear(VisualElement el)
            {
                el.style.backgroundImage = StyleKeyword.None;
                el.style.borderTopWidth = 0;
                el.style.borderBottomWidth = 0;
                el.style.borderLeftWidth = 0;
                el.style.borderRightWidth = 0;
            }

            foreach (var child in field.Query<VisualElement>().ToList())
            {
                Clear(child);
                if (child.style.backgroundColor != Color.clear)
                    child.style.backgroundColor = Color.clear;
            }

            field.schedule.Execute(() =>
            {
                foreach (var child in field.Query<VisualElement>().ToList())
                {
                    Clear(child);
                    child.style.backgroundColor = Color.clear;
                }
            }).ExecuteLater(0);
        }

        private static void ApplySearchInput(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            e.style.backgroundImage = StyleKeyword.None;
            SetBorder(e, 0f, Color.clear);
            ApplyFont(e, t.BodyFont, t.BodySize - 1, t.InkDark);
            e.style.marginLeft = 0;
            e.style.marginRight = 0;
            e.style.paddingLeft = 0;
            e.style.paddingRight = 0;
            e.style.paddingTop = 0;
            e.style.paddingBottom = 0;

            if (e is not TextField field) return;

            // 先清内部各层：后面按类名找 input 时可能找不到而提前 return，
            // 清理不能依赖那次查找成功
            ClearFieldFrames(field);

            var input = field.Q(className: "unity-text-field__input")
                        ?? field.Q(className: "unity-base-text-field__input")
                        ?? field.Q("unity-text-input");
            if (input == null) return;

            input.style.backgroundColor = Color.clear;
            input.style.backgroundImage = StyleKeyword.None;
            input.style.color = t.InkDark;
            input.style.borderTopWidth = 0;
            input.style.borderBottomWidth = 0;
            input.style.borderLeftWidth = 0;

            input.style.borderRightWidth = 0;
            input.style.paddingLeft = 0;
            input.style.paddingRight = 0;
            input.style.marginLeft = 0;
            input.style.marginRight = 0;
            if (t.BodyFont != null) input.style.unityFontDefinition = FontDefinition.FromFont(t.BodyFont);
        }

        private static void ApplyFoldHead(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = Color.clear;
            e.style.paddingTop = 6;
            e.style.paddingBottom = 6;
            e.style.paddingLeft = 2;
            e.style.paddingRight = 2;
            SetRadius(e, t.RadiusXs);
            InteractionStates.Attach(e, t, Color.clear, ColorUtil.WithAlpha(t.InkDark, 0.06f));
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
                var input = field.Q(className: "unity-text-field__input")
                            ?? field.Q(className: "unity-base-text-field__input")
                            ?? field.Q("unity-text-input");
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
            e.style.backgroundColor = ColorUtil.Mix(ColorUtil.Mix(t.BgCover, t.EnvTint, 0.1f), t.SurfaceLight, 0.15f);
            SetBorder(e, 1.25f, ColorUtil.WithAlpha(t.InkDark, 0.95f));
            // 轨道高 7：圆角取半高才是胶囊；999 会被引擎按轴各自钳制，压成两头尖的镜片形
            SetRadius(e, 3.5f);
        }

        private static void ApplyProgressFill(VisualElement e, SkinTokens t)
        {
            e.style.backgroundColor = t.Accent;
            SetRadius(e, 3.5f);
        }

        private static void ApplyScroll(VisualElement e, SkinTokens t)
        {
            if (e is not ScrollView sv) return;

            // 原生 Scroller 的轨道/滑块自带九宫格贴图且内边距不可控，统一隐藏，
            // 由 AppShell 用素材采样色自绘覆盖层（见 BuildScrollOverlay）。
            sv.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        }

        public static Color SampleCenter(string resourcePath, Color fallback)
        {
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return fallback;
            return tex.GetPixel(tex.width / 2, tex.height / 2);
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
            e.style.backgroundColor = ColorUtil.Mix(t.SurfaceLight, t.Accent, 0.16f);
            SetRadius(e, 10);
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

        /// <summary>「我的」区块的用户名：粗体字面 + 贴近下方版本号。</summary>
        private static void ApplyProfileName(VisualElement e, SkinTokens t)
        {
            // 用 DisplayFont（NotoSansSC-Bold）而不是 unityFontStyleAndWeight，
            // 后者对没有粗体面的字体不生效
            ApplyFont(e, t.DisplayFont, t.BodySize, t.InkDark);
            // 行盒高度显式给定：Noto Sans SC 的行高比字号大很多，
            // 只靠负 margin 拉不紧，固定盒高才可控
            e.style.height = 16;
            e.style.marginBottom = 0;
            e.style.marginTop = 0;
            e.style.unityTextAlign = TextAnchor.MiddleLeft;
        }

        /// <summary>版本号：小一号、淡一档，用负 margin 抵消字体自带的上下留白。</summary>
        private static void ApplyProfileVersion(VisualElement e, SkinTokens t)
        {
            ApplyFont(e, t.BodyFont, t.Caption - 1, ColorUtil.WithAlpha(t.InkDark, 0.55f));
            e.style.height = 12;
            e.style.marginTop = -1;
            e.style.marginBottom = 0;
            e.style.unityTextAlign = TextAnchor.MiddleLeft;
        }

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

            // 标题旁的行内代码徽记（如「支持哪些语法 [markdownn]」）
            if (e.ClassListContains("mm-md-hrow"))
            {
                e.style.marginTop = 6;
                e.style.marginBottom = 4;
            }
            if (e.ClassListContains("mm-md-badge"))
            {
                e.style.backgroundColor = t.SurfaceLight;
                SetBorder(e, t.StrokeHair, ColorUtil.WithAlpha(t.InkDark, 0.7f));
                SetRadius(e, 8);
                ApplyFont(e, t.BodyFont, t.Caption, t.InkDark);
                e.style.paddingLeft = 7;
                e.style.paddingRight = 7;
                e.style.paddingTop = 2;
                e.style.paddingBottom = 2;
                e.style.unityTextAlign = TextAnchor.MiddleCenter;
            }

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
                // 与表格表头同色（BgCover），但只给 20% 不透明度，让正文区底图透出来
                e.style.backgroundColor = ColorUtil.WithAlpha(t.BgCover, 0.2f);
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

            // 代码正文必须显式给字体：缺省字体走系统回退，中文的步进宽度在各机器上不一致；
            // 统一用内置 Noto Sans SC
            if (e.ClassListContains("mm-md-pre__code"))
                ApplyFont(e, t.BodyFont, t.CodeSize, t.InkDark);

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
            if (e.ClassListContains("mm-md-run"))
            {
                ApplyBody(e, t, t.LineHeight);
                e.style.marginTop = 0;
                e.style.marginBottom = 0;
            }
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
            // 包在徽记行里时外边距归行容器管，避免徽记垂直错位
            var inRow = e.parent != null && e.parent.ClassListContains("mm-md-hrow");
            e.style.marginTop = inRow ? 0 : size * 0.45f;
            e.style.marginBottom = inRow ? 0 : size * 0.25f;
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

        private static void SetBorderTop(VisualElement e, float width, Color color)
        {
            e.style.borderTopWidth = width;
            e.style.borderTopColor = color;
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

        private static void SetRadius(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = radius;
            e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius;
            e.style.borderBottomRightRadius = radius;
        }
    }
}
