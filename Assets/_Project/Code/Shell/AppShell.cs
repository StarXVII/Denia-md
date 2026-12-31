using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DeniaMd.Core;
using DeniaMd.Document;
using DeniaMd.EditorUI;
using DeniaMd.Markdown;
using DeniaMd.Platform;
using DeniaMd.Theme;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Shell
{
    /// <summary>
    /// 应用外壳：标题栏 / 菜单栏 / 格式工具栏 / 左侧栏 / 正文（含主视觉封套）/ 章节栏 / 状态栏。
    /// <para>
    /// 布局用 C# 构建而非 UXML：改一行比改 UXML + 重新导入快；等稳定后再迁。
    /// 所有颜色与贴图来自皮肤令牌，这里只负责结构与语义 class。
    /// </para>
    /// </summary>
    public sealed class AppShell
    {
        private const int LeftBarWidth = 266;
        private const int RightBarWidth = 248;

        /// <summary>左栏可拖拽范围（T2-04）。</summary>
        private const float LeftBarMin = 200;
        private const float LeftBarMax = 420;

        private float _leftWidth = LeftBarWidth;
        private bool _narrow;

        private readonly VisualElement _root;
        private readonly ThemeService _theme;

        private SkinTokens T => _theme.Tokens;

        // ---- 状态 ----
        // 多标签：真正的状态都在 DocumentTab 里，下面四个属性转发到「当前标签」，
        // 这样原来的调用点（约 70 处）一行都不用改。
        private readonly List<Document.DocumentTab> _tabs = new List<Document.DocumentTab>();
        private int _activeTab = -1;

        /// <summary>没有任何标签时的兜底模型，避免属性返回 null。</summary>
        private readonly EditorModel _noTabModel = new EditorModel();

        private Document.DocumentTab Active =>
            _activeTab >= 0 && _activeTab < _tabs.Count ? _tabs[_activeTab] : null;

        private string _currentPath
        {
            get => Active?.Model.FilePath ?? string.Empty;
            set { if (Active != null) Active.Model.Rebind(value); }
        }

        private string _currentText
        {
            // 文本由 Model.SetText 维护；这里的赋值点后面都紧跟 SetText，写回是冗余的
            get => Active?.Model.Text ?? string.Empty;
            set { }
        }

        private Encoding _currentEncoding
        {
            get => Active?.Model.Encoding ?? new UTF8Encoding(false);
            set { }
        }
        private MarkdownRenderResult _rendered;

        /// <summary>最近打开（T4-03）：条目自带标题/时间/进度，重启后从 recent.json 恢复。</summary>
        private readonly List<Document.RecentEntry> _recent = new List<Document.RecentEntry>();

        // ---- 引用 ----
        private VisualElement _content;
        private VisualElement _outlineHost;

        /// <summary>大纲滚动容器：滚轮由根层的定向处理驱动（见 OnOutlineWheel）。</summary>
        private ScrollView _outlineScroll;

        /// <summary>大纲行索引：滚动时用来定位并高亮当前章节（T2-05）。</summary>
        private readonly List<(VisualElement Row, VisualElement Dot, Label Text, string Anchor, int Depth)> _outlineRows
            = new List<(VisualElement, VisualElement, Label, string, int)>();

        private string _activeAnchor;

        /// <summary>块控件缓存：同一段内容第二次渲染直接复用（T3-08）。</summary>
        private readonly Markdown.BlockCache _blockCache = new Markdown.BlockCache();
        private VisualElement _fileListHost;
        private VisualElement _recentHost;

        /// <summary>左栏的列表滚动容器：文档多了以后「最近打开」要能滚，滚轮由根层定向驱动（见 OnLeftBarWheel）。</summary>
        private ScrollView _leftScroll;
        private VisualElement _leftScrollHost;
        private Label _statusInfo;
        private Label _statusPercent;

        // ---- 缩放唱片：工具条上的入口 + 弹出的唱片面板 ----
        private VisualElement _zoomButton;
        private VisualElement _zoomPopup;
        private VisualElement _recordDisc;
        private Label _zoomPercent;
        private bool _recordDragging;
        private float _recordAngle;        // 唱片累计旋转角（只影响观感）
        private float _lastRecordPointerAngle;

        private const float ZoomPopupSize = 300f;
        private const float ZoomRecordSize = 220f;
        // 唱片自转速度（度/秒，顺时针）：纯观赏特效，约 30 秒一圈
        private const float RecordAutoSpinSpeed = 12f;
        private Label _windowTitle;
        private VisualElement _progress;
        private VisualElement _ctxMenu;
        private VisualElement _ctxSubMenu;
        private IVisualElementScheduledItem _ctxSubHide;

        // ---- 阅读模式跨段选择 ----
        private readonly List<Label> _selectableLabels = new List<Label>();
        private readonly Dictionary<Label, string> _plainTexts = new Dictionary<Label, string>();
        private readonly Dictionary<Label, Vector2[]> _caretCache = new Dictionary<Label, Vector2[]>();
        private VisualElement _selLayer;
        private Label _selAnchorLabel;
        private Label _selFocusLabel;
        private int _selAnchorIndex;
        private int _selFocusIndex;
        private bool _selDragging;
        private bool _selValid;
        private readonly Dictionary<Label, List<PreviewLink>> _labelLinks =
            new Dictionary<Label, List<PreviewLink>>();

        private struct PreviewLink
        {
            public int Start;
            public int End;
            public string Url;
        }
        private readonly List<VisualElement> _menuButtons = new List<VisualElement>();
        private readonly List<(Ui.MenuEntry[] items, Ui.MenuArt art)> _menuDefs =
            new List<(Ui.MenuEntry[], Ui.MenuArt)>();
        private VisualElement _fileTab;
        private VisualElement _fileTabLabel;
        private float _zoom = 1f;
        private IVisualElementScheduledItem _zoomRender;
        private VisualElement _leftBar;

        // ---- 阅读进度提示（25% / 50% / 75%）----
        // 挂在右栏里、贴着滚动条那一条：预览区自己会裁内容，提示放不出去；
        // 右栏在预览之后绘制，正好能贴在滚动条右沿。显示哪一张、滑到哪里都只由
        // 阅读进度百分比决定（与状态栏百分比同源），与文档长度/视口高度无关。
        private readonly List<VisualElement> _milestones = new List<VisualElement>();
        private static readonly float[] MilestoneRatios = { 0.25f, 0.5f, 0.75f };
        private const float MilestoneWidth = 128f;

        private VisualElement _rightBar;
        private Ui.SegmentedControl _modeSwitch;

        private EditorModel _model => Active?.Model ?? _noTabModel;
        private MarkdownEditor _editor;

        /// <summary>大文档提示条：只在编辑/分栏模式下出现在编辑区顶部，可关闭。</summary>
        private VisualElement _largeHint;
        private Label _largeHintText;
        private int _largeHintLength = -1;
        private readonly System.Collections.Generic.HashSet<string> _largeHintDismissed =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>超过这个字符数就提示「打字可能跟不上」——实测 2 万字符约 180ms/键，3 万起明显。</summary>
        private const int LargeDocHintThreshold = 30000;
        private VisualElement _editorPane;
        // ---- 整页翻页 ----
        private readonly List<float> _pageStops = new List<float>();
        private string _pageKey;
        private float _pageWheelAccum;
        private float _pageLastTurnTime = -1f;
        private IVisualElementScheduledItem _pageAnim;
        private float _pageAnimFrom, _pageAnimTo, _pageAnimStart;
        private const float PageAnimDuration = 0.26f;
        private static readonly string[] PageModeKeys = { "scroll", "page" };

        private ScrollView _previewScroll;
        /// <summary>上一帧编辑器里的 TextField 是否持有焦点（Tab 键插空格的闸门）。</summary>
        private bool _editorHadFocus;

        private EditorUI.FindReplaceBar _findBar;
        private Document.DraftStore _draft;

        /// <summary>最近打开列表的仓库（T4-03）。没有存储目录时为 null，内存里照常工作。</summary>
        private Document.RecentStore _recentStore;

        /// <summary>会话仓库（T4-08）：窗口、布局、开着的文档与各自滚动位置。</summary>
        private Document.SessionStore _sessionStore;

        /// <summary>拖拽入窗——由 ShellBootstrap 决定是否装好（T4-01）。</summary>
        private bool _fileDropReady;
        private DateTime _lastEditUtc = DateTime.UtcNow;
        private string _lastDraftText;
        private VisualElement _profileRow;

        // ---- 个人资料 ----
        private Settings.SettingsStore _settings;
        private Settings.AppSettings _settingsFallback;   // 无存储目录时的内存兜底
        private Texture2D _avatarTexture;
        private Texture2D _heroTexture;          // 外观页自定义的主视觉封套底图；null 跟随皮肤
        private Texture2D _windowBgTexture;      // 外观页自定义窗格底图；null 跟随皮肤
        private Texture2D _paneDecoTexture;      // 外观页自定义正文区装饰图；null 跟随皮肤
        private Label _profileNameLabel;        // 侧栏
        private VisualElement _profileAvatar;   // 侧栏
        private VisualElement _panelAvatar;     // 「我的」卡片
        private Label _panelNameLabel;
        private Label _panelSignLabel;
        private VisualElement _myPanel;
        private VisualElement _previewHost;
        private VisualElement _scrollOverlay;
        private VisualElement _scrollTrack;
        private VisualElement _scrollThumb;
        private bool _scrollDragging;
        private float _lastScrollY = float.NaN;
        private float _scrollDragStartY;
        private float _scrollDragStartTop;
        private ScrollView _editorScroll;
        private VisualElement _editorScrollTrack;
        private VisualElement _editorScrollThumb;
        private float _lastEditorScrollY = float.NaN;
        private Vector2 _lastPointerPanelPos;
        private VisualElement _paneArtBox;
        private VisualElement _paneArtImage;
        private float _paneArtAspect = 1f;
        private VisualElement _centerHost;

        private enum AppMode { Read, Edit, Split }

        private AppMode _mode = AppMode.Read;

        public AppShell(VisualElement root, ThemeService theme)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _theme = theme ?? throw new ArgumentNullException(nameof(theme));
            _root.RegisterCallback<ClickEvent>(OnGlobalClickSound, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerDownEvent>(OnMiddleScrollDown, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerMoveEvent>(OnMiddleScrollMove, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerUpEvent>(OnMiddleScrollUp, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerCaptureOutEvent>(_ => StopMiddleScroll());
        }

        // ---- 鼠标中键拖拽快速滚动 ----
        private const float MiddleScrollDeadZone = 6f;        // 拖动小于这个距离不滚
        private const float MiddleScrollGain = 14f;           // 每拖 1px 增加的速度（px/s）
        private const float MiddleScrollMaxSpeed = 3200f;     // 速度上限（UI px/s）

        private bool _midScrollActive;
        private int _midScrollPointerId;
        private float _midScrollStartY;
        private float _midScrollPointerY;
        private ScrollView _midScrollView;
        private IVisualElementScheduledItem _midScrollTick;

        private void OnMiddleScrollDown(PointerDownEvent evt)
        {
            if (evt.button != 2 || _midScrollActive) return;

            // 指针落在哪个滚动容器里就滚哪个：优先沿祖先找 ScrollView，否则按预览/编辑区位置兜底
            ScrollView sv = null;
            for (var e = evt.target as VisualElement; e != null; e = e.parent)
            {
                if (e is ScrollView found)
                {
                    sv = found;
                    break;
                }
            }

            if (sv == null)
            {
                if (_previewScroll != null && _previewHost != null &&
                    _previewHost.worldBound.Contains(evt.position))
                    sv = _previewScroll;
                else if (_editorScroll != null && _editorPane != null && _editorPane.parent != null &&
                         _editorPane.worldBound.Contains(evt.position))
                    sv = _editorScroll;
            }

            if (sv == null || MiddleScrollMax(sv) <= 0.5f) return;

            _midScrollActive = true;
            _midScrollPointerId = evt.pointerId;
            _midScrollView = sv;
            _midScrollStartY = evt.position.y;
            _midScrollPointerY = evt.position.y;
            _root.CapturePointer(evt.pointerId);

            _midScrollTick?.Pause();
            _midScrollTick = _root.schedule.Execute(MiddleScrollTick).Every(16);
            evt.StopPropagation();
            evt.PreventDefault();
        }

        private void OnMiddleScrollMove(PointerMoveEvent evt)
        {
            if (!_midScrollActive || evt.pointerId != _midScrollPointerId) return;
            _midScrollPointerY = evt.position.y;
        }

        private void OnMiddleScrollUp(PointerUpEvent evt)
        {
            if (!_midScrollActive || evt.pointerId != _midScrollPointerId || evt.button != 2) return;
            StopMiddleScroll();
            evt.StopPropagation();
        }

        private void StopMiddleScroll()
        {
            if (!_midScrollActive) return;
            _midScrollActive = false;
            SetFastFlipActive(false);
            _midScrollTick?.Pause();
            _midScrollTick = null;
            if (_root.HasPointerCapture(_midScrollPointerId))
                _root.ReleasePointer(_midScrollPointerId);
            _midScrollView = null;
        }

        private void MiddleScrollTick()
        {
            if (!_midScrollActive || _midScrollView == null) return;

            var sv = _midScrollView;
            var max = MiddleScrollMax(sv);
            if (max <= 0.5f)
            {
                SetFastFlipActive(false);
                return;
            }

            // 离按下点越远滚得越快，速度封顶
            var dy = _midScrollPointerY - _midScrollStartY;
            var abs = Mathf.Abs(dy);
            if (abs <= MiddleScrollDeadZone)
            {
                SetFastFlipActive(false);
                return;
            }

            SetFastFlipActive(true);
            var speed = Mathf.Min((abs - MiddleScrollDeadZone) * MiddleScrollGain, MiddleScrollMaxSpeed);
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var y = Mathf.Clamp(sv.scrollOffset.y + Mathf.Sign(dy) * speed * dt, 0f, max);
            sv.scrollOffset = new Vector2(sv.scrollOffset.x, y);
        }

        private static float MiddleScrollMax(ScrollView sv)
        {
            if (sv == null) return 0f;
            var viewH = sv.contentViewport.layout.height;
            var contentH = sv.contentContainer.layout.height;
            var max = contentH - viewH;
            if (!(max > 0.5f) && !(max < -0.5f) && sv.verticalScroller != null)
                max = sv.verticalScroller.highValue;
            return float.IsNaN(max) ? 0f : Mathf.Max(0f, max);
        }

        /// <summary>全局「咔哒」点击音效：根层捕获阶段统一判定，按钮自身的 StopPropagation 不影响。</summary>
        private void OnGlobalClickSound(ClickEvent evt)
        {
            if (IsButtonLike(evt.target as VisualElement)) UiSound.PlayClick();
        }

        private bool IsButtonLike(VisualElement element)
        {
            for (var e = element; e != null; e = e.parent)
            {
                if (e is Button) return true;
                if (e.ClassListContains("mm-btn") || e.ClassListContains("mm-pill") ||
                    e.ClassListContains("mm-imgbtn") || e.ClassListContains("mm-clickable") ||
                    e.ClassListContains("mm-menu__item") || e.ClassListContains("mm-menu-art__item") ||
                    e.ClassListContains("mm-segment__item"))
                    return true;

                // 正文区里的点击（选字等）不算按钮
                if (ReferenceEquals(e, _content)) return false;
            }
            return false;
        }

        public string CurrentPath => _currentPath;

        /// <summary>调试用：把预览滚动到指定比例（0~1）。</summary>
        public void DebugScrollTo(float ratio)
        {
            // 布局就绪前 layout 全是 NaN，滚动算不出 max。
            // 每 100ms 轮询一次，等布局有效再执行，避免依赖固定延时。
            var attempts = 0;
            IVisualElementScheduledItem tick = null;

            tick = _root.schedule.Execute(() =>
            {
                attempts++;

                var contentH = _content.layout.height;
                var viewH = _previewScroll.contentViewport.layout.height;
                var ready = !float.IsNaN(contentH) && !float.IsNaN(viewH) && viewH > 0f;

                if (!ready)
                {
                    if (attempts > 40) tick.Pause();
                    return;
                }

                tick.Pause();
                SetScrollRatio(Mathf.Clamp01(ratio));
                UpdateScrollbar();
                SecureLog.Info($"[Scroll] DebugScrollTo ratio={ratio} → offset={_previewScroll.scrollOffset.y:F1} " +
                               $"content={contentH:F1} view={viewH:F1} attempts={attempts}");
            });

            tick.Every(100);
        }

        /// <summary>0=阅读 1=编辑 2=分栏。调试参数与外部调用用。</summary>
        public void SetMode(int index) => _modeSwitch?.Select(index);

        public void Build()
        {
            StopMiddleScroll();
            StopStickerWave();
            StopStickerFaint();
            _fastFlipActive = false;
            _stickerClickCount = 0;
            _stickerClickTimer?.Pause();
            _stickerClickTimer = null;
            _stickerEl = null;
            _root.Clear();
            _root.AddToClassList("mm-root");
            _root.style.flexDirection = FlexDirection.Column;
            _root.style.flexGrow = 1;
            _root.style.height = Length.Percent(100);

            // UI Toolkit 只在「有焦点元素」时派发键盘事件。
            // 根节点不可聚焦、启动后又没人拿焦点，结果就是所有快捷键（含 Ctrl+C/V）全哑。
            _root.focusable = true;
            _root.tabIndex = -1;

            // 设置要在建界面之前读：外观偏好（字号等）决定本次构建的初始值
            if (Core.Services.HasStorage)
            {
                _settings = new Settings.SettingsStore(Core.Services.Storage.ConfigDir);
                _settings.Load();
                _avatarTexture = _settings.LoadAvatarTexture();
                _heroTexture = _settings.LoadHeroTexture();
                _windowBgTexture = _settings.LoadWindowBgTexture();
                _paneDecoTexture = _settings.LoadPaneDecoTexture();
                _zoom = Mathf.Clamp(SettingsRoot.appearance.fontSize, 80, 150) / 100f;
                if (_editor != null) _editor.TabSpaces = _settings.Current.editor.tabWidth;

                _draft = new Document.DraftStore(Core.Services.Storage.CacheDir);
                _recentStore = new Document.RecentStore(Core.Services.Storage.ConfigDir);
                _sessionStore = new Document.SessionStore(Core.Services.Storage.ConfigDir);
                _recent.AddRange(_recentStore.Load());
                var recentLimit = Mathf.Clamp(FilePrefs.recentLimit, 1, 50);
                if (_recent.Count > recentLimit) _recent.RemoveRange(recentLimit, _recent.Count - recentLimit);
            }

            BuildTitleBar();
            BuildToolbar();
            BuildBody();
            BuildStatusBar();

            SkinBinder.Bind(_root, T);
            ApplyStickerIdle();
            _root.schedule.Execute(PreWarmStickerGroups).ExecuteLater(1800);
            ApplyWindowBackgroundOverride();
            _findBar?.Bind(T.BgCover, ColorUtil.WithAlpha(T.InkDark, 0.82f),
                ColorUtil.WithAlpha(T.InkDark, 0.18f), T.Caption, T.StrokeHair);

            RegisterShortcuts();
            UpdateTitle();

            // 资料要等 _settings 初始化完、侧栏标签建好之后再刷
            ApplyProfile();

            // 启动即把焦点给根，让快捷键立刻可用；点了可聚焦控件时不要抢
            void EnsureRootFocus()
            {
                if (_root.panel?.focusController?.focusedElement == null) _root.Focus();
            }

            _root.schedule.Execute(EnsureRootFocus).ExecuteLater(120);
            _root.RegisterCallback<PointerDownEvent>(_ => _root.schedule.Execute(EnsureRootFocus).ExecuteLater(0),
                TrickleDown.TrickleDown);

            _theme.Changed += OnThemeChanged;
            _root.schedule.Execute(() => _theme.CheckForChanges()).Every(1000);

            _root.schedule.Execute(AutoSaveTick).Every(1000);

            // 外部改动（T4-05）：watcher 回调只置位，统一在主线程这里处理
            _root.schedule.Execute(PollExternalChanges).Every(700);
            // 拖进窗口的文件（T4-01）
            _root.schedule.Execute(PollDroppedFiles).Every(200);
            // 会话（T4-08）每 5s 落一次盘，强杀也能大致回到原位
            _root.schedule.Execute(SaveSession).Every(5000);

            Application.focusChanged += OnApplicationFocusChanged;
            Application.quitting += OnApplicationQuitting;
        }

        // ==================== 标题栏 ====================

        private void BuildTitleBar()
        {
            var bar = Ui.Row("mm-titlebar");
            bar.style.height = 42;
            bar.style.minHeight = 42;
            bar.style.flexShrink = 0;
            bar.style.paddingLeft = T.SpacingM;
            bar.style.paddingRight = T.SpacingM;

            bar.Add(BuildTrafficLights());

            // 菜单直接进标题栏（样例图是单行：交通灯 + 菜单 + 标题 + 保存动作）
            var menus = Ui.Row();
            menus.style.marginRight = T.SpacingM;

            // 页签统一 56×28：两种按下态整图都是 198×100（2:1），只有 56×28 才能等比铺满，
            // 四个按钮点开后的胶囊尺寸才完全一致；「文件」的负外边距维持它在条上的原位
            var fileTab = MenuButton("UI/menu/label_file", new Ui.MenuEntry[]
            {
                new Ui.MenuEntry("打开…", OpenViaPicker,
                    artIcon: "UI/menu/icon_folder", artLabel: "UI/menu/label_open"),
                new Ui.MenuEntry("保存", Save,
                    artIcon: "UI/menu/icon_save", artLabel: "UI/menu/label_save"),
                new Ui.MenuEntry("另存为…", SaveAs,
                    artIcon: "UI/menu/icon_save_as", artLabel: "UI/menu/label_save_as"),
                new Ui.MenuEntry("重新载入", () => { if (!string.IsNullOrEmpty(_currentPath)) OpenDocument(_currentPath); },
                    artIcon: "UI/menu/icon_reload", artLabel: "UI/menu/label_reload"),
                Ui.MenuEntry.Separator,
                new Ui.MenuEntry("退出", Quit,
                    artIcon: "UI/menu/icon_exit", artLabel: "UI/menu/label_exit"),
            }, 56, -4, 2, Ui.MenuArt.File);
            _fileTab = fileTab;
            _fileTabLabel = fileTab[0];
            menus.Add(fileTab);

            menus.Add(MenuButton("UI/editor/label_menu_edit", new Ui.MenuEntry[]
            {
                new Ui.MenuEntry("撤销", Undo, artIcon: "UI/menu/icon_undo", artLabel: "UI/menu/label_undo"),
                new Ui.MenuEntry("重做", Redo, artIcon: "UI/menu/icon_redo", artLabel: "UI/menu/label_redo"),
                new Ui.MenuEntry("查找", () => OpenFind(),
                    artIcon: "UI/menu/icon_search", artLabel: "UI/menu/label_find"),
            }, art: Ui.MenuArt.Edit));
            menus.Add(MenuButton("UI/editor/label_view", new Ui.MenuEntry[]
            {
                new Ui.MenuEntry("切换左栏", () => ToggleBar(_leftBar),
                    artIcon: "UI/menu/icon_sidebar_left", artLabel: "UI/menu/label_toggle_left"),
                new Ui.MenuEntry("切换右栏", () => ToggleBar(_rightBar),
                    artIcon: "UI/menu/icon_sidebar_right", artLabel: "UI/menu/label_toggle_right"),
                new Ui.MenuEntry("切换皮肤（下一套）", CycleSkin,
                    artIcon: "UI/menu/icon_palette", artLabel: "UI/menu/label_switch_theme"),
            }, art: Ui.MenuArt.View));
            menus.Add(MenuButton("UI/editor/label_help", new Ui.MenuEntry[]
            {
                new Ui.MenuEntry("关于 Denia-md", () => Notify($"{AppInfo.ProductName} {AppInfo.Version} · 皮肤：{T.Meta?.name}"),
                    artIcon: "UI/menu/icon_info", artLabel: "UI/menu/label_about_denia_md"),
            }, art: Ui.MenuArt.About));
            bar.Add(menus);

            var center = Ui.Row();
            center.style.flexGrow = 1;
            center.style.justifyContent = Justify.Center;

            if (T.Avatar != null)
            {
                var mini = new VisualElement();
                mini.AddToClassList("mm-avatar");
                mini.style.width = 18;
                mini.style.height = 18;
                mini.style.marginRight = 6;
                mini.pickingMode = PickingMode.Ignore;
                center.Add(mini);
            }

            _windowTitle = Ui.Text(AppInfo.DisplayName, "mm-titlebar__title");
            center.Add(_windowTitle);
            bar.Add(center);

            var actions = Ui.Row();
            actions.style.marginLeft = T.SpacingM;

            var save = Ui.ImageButton("UI/editor/btn_rect_outlined", "UI/editor/label_save",
                40, 26, 14, "Ctrl+S", Save);
            actions.Add(save);

            // 另存为：粉色矩形底图 + 白字（素材里 active 是粉字，放粉底上会看不见，用白色变体）
            var saveAsWrap = new VisualElement();
            saveAsWrap.style.position = Position.Relative;
            saveAsWrap.style.flexShrink = 0;
            saveAsWrap.style.marginLeft = 9;

            var saveAs = Ui.ImageButton("UI/editor/btn_rect_active", "UI/editor/label_save_as_active_white",
                52, 26, 14, "Ctrl+Shift+S", SaveAs);
            saveAsWrap.Add(saveAs);

            var star = new VisualElement();
            star.AddToClassList("mm-badge-star");
            star.style.position = Position.Absolute;
            star.style.right = -5;
            star.style.top = -3;
            star.style.width = 18;
            star.style.height = 18;
            star.pickingMode = PickingMode.Ignore;
            saveAsWrap.Add(star);

            actions.Add(saveAsWrap);

            bar.Add(actions);

            // 无边框后由标题栏空白处拖动窗口（最大化时拖动会交还系统自动还原）。
            // 各子容器不参与命中，按钮自身的点击不受影响，空白处的事件落到 bar 上
            menus.pickingMode = PickingMode.Ignore;
            center.pickingMode = PickingMode.Ignore;
            actions.pickingMode = PickingMode.Ignore;
            _windowTitle.pickingMode = PickingMode.Ignore;
            bar.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || evt.target != bar) return;
                if (evt.clickCount >= 2) WindowControls.ToggleMaximize();
                else WindowControls.BeginDrag();
            });

            _root.Add(bar);
        }

        private VisualElement BuildTrafficLights()
        {
            var row = Ui.Row();
            row.style.flexShrink = 0;
            row.style.alignItems = Align.Center;
            row.style.marginRight = T.SpacingM;

            row.Add(WindowDot("btn_close_base", "glyph_close", "关闭", AnimateClose));
            row.Add(WindowDot("btn_minimize_base", "glyph_minimize", "最小化", AnimateMinimize));
            row.Add(WindowDot("btn_maximize_base", "glyph_maximize", "最大化 / 还原", AnimateMaximizeRestore));
            return row;
        }

        // ---- 窗口三键动画 ----
        private const int WindowAnimMs = 150;
        private bool _minimizedByButton;
        private bool _windowClosing;

        /// <summary>立刻设置根节点所有顶层子元素（界面内容）的透明度，不带动画。</summary>
        private void SetRootChildrenOpacityInstant(float opacity)
        {
            for (var i = 0; i < _root.childCount; i++)
            {
                var child = _root[i];
                child.style.transitionDuration = new System.Collections.Generic.List<TimeValue>
                {
                    new TimeValue(0, TimeUnit.Millisecond),
                };
                child.style.opacity = opacity;
            }
        }

        /// <summary>
        /// 只淡出/淡入界面内容（根节点的直接子元素），根节点自己的皮肤底图保持不透明，
        /// 这样动画期间不会露出相机底色，也不会出现空窗口。
        /// </summary>
        private void FadeRootChildren(float opacity, float seconds)
        {
            for (var i = 0; i < _root.childCount; i++)
            {
                var child = _root[i];
                child.style.transitionProperty = new System.Collections.Generic.List<StylePropertyName>
                {
                    new StylePropertyName("opacity"),
                };
                child.style.transitionDuration = new System.Collections.Generic.List<TimeValue>
                {
                    new TimeValue(seconds, TimeUnit.Second),
                };
                child.style.opacity = opacity;
            }
        }

        private void ResetRootChildrenOpacity()
        {
            for (var i = 0; i < _root.childCount; i++)
            {
                var child = _root[i];
                child.style.transitionDuration = new System.Collections.Generic.List<TimeValue>
                {
                    new TimeValue(0, TimeUnit.Millisecond),
                };
                child.style.opacity = 1f;
            }
        }

        /// <summary>最大化/还原：切换后内容轻微淡入。</summary>
        private void AnimateMaximizeRestore()
        {
            WindowControls.ToggleMaximize();
            if (ReduceMotion) return;

            SetRootChildrenOpacityInstant(0.78f);
            _root.schedule.Execute(() => FadeRootChildren(1f, 0.16f)).ExecuteLater(16);
            _root.schedule.Execute(ResetRootChildrenOpacity).ExecuteLater(260);
        }

        /// <summary>最小化：内容先淡出到窗口底图，再收进任务栏；还原聚焦时淡入。</summary>
        private void AnimateMinimize()
        {
            if (ReduceMotion)
            {
                WindowControls.Minimize();
                return;
            }

            _minimizedByButton = true;
            FadeRootChildren(0f, WindowAnimMs / 1000f);

            _root.schedule.Execute(() =>
            {
                WindowControls.Minimize();
                // 隐藏期间复位，等还原时从这里重新淡入
                _root.schedule.Execute(ResetRootChildrenOpacity).ExecuteLater(40);
            }).ExecuteLater(WindowAnimMs + 10);
        }

        /// <summary>关闭：内容淡出后立刻隐藏窗口并退出，窗口不会以空白框的形式继续停留。</summary>
        private void AnimateClose()
        {
            if (_windowClosing) return;
            _windowClosing = true;

            if (ReduceMotion)
            {
                WindowControls.Hide();
                Quit();
                return;
            }

            FadeRootChildren(0f, 110 / 1000f);
            _root.schedule.Execute(() =>
            {
                WindowControls.Hide();
                Quit();
            }).ExecuteLater(118);
        }

        /// <summary>
        /// 窗口控制按钮：圆形底板常显，图案只在指针悬停时出现。
        /// 素材的圆形本体是 446px，缩到 18px 时图案只剩 8px 左右，
        /// 常显会糊成一团，所以默认隐藏。
        /// </summary>
        /// <summary>调试用：<c>-denia-dot-glyph</c> 强制显示窗口按钮图案（悬停态无法截图）。</summary>
        private static readonly bool ShowDotGlyph =
            Array.Exists(Environment.GetCommandLineArgs(),
                a => string.Equals(a, "-denia-dot-glyph", StringComparison.OrdinalIgnoreCase));

        private VisualElement WindowDot(string basePath, string glyphPath, string tip, Action onClick)
        {
            const float size = 18f;
            const float inset = 4.5f;

            var dot = Ui.ImageButton("UI/window/" + basePath, null, size, size, 0f, tip, onClick);
            dot.style.marginRight = 7;
            dot.style.transitionProperty = new System.Collections.Generic.List<StylePropertyName>
            {
                new StylePropertyName("scale"),
            };
            dot.style.transitionDuration = new System.Collections.Generic.List<TimeValue>
            {
                new TimeValue(120, TimeUnit.Millisecond),
            };

            var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.style.position = Position.Absolute;
            glyph.style.left = inset;
            glyph.style.right = inset;
            glyph.style.top = inset;
            glyph.style.bottom = inset;
            Ui.SetBackground(glyph, "UI/window/" + glyphPath);
            glyph.style.display = ShowDotGlyph ? DisplayStyle.Flex : DisplayStyle.None;
            dot.Add(glyph);

            dot.RegisterCallback<PointerEnterEvent>(_ =>
            {
                glyph.style.display = DisplayStyle.Flex;
                if (!ReduceMotion) dot.style.scale = new Scale(new Vector3(1.1f, 1.1f, 1f));
            });
            dot.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                glyph.style.display = DisplayStyle.None;
                dot.style.scale = new Scale(Vector3.one);
            });
            dot.RegisterCallback<PointerDownEvent>(_ =>
            {
                if (!ReduceMotion) dot.style.scale = new Scale(new Vector3(0.82f, 0.82f, 1f));
            });
            dot.RegisterCallback<PointerUpEvent>(_ =>
            {
                if (!ReduceMotion) dot.style.scale = new Scale(new Vector3(1.1f, 1.1f, 1f));
            });

            return dot;
        }

        // ==================== 菜单与格式工具栏 ====================

        // 页签文字+三角的两种规格。
        // 收起态照 label_file（53 高的文字框里墨高 48、三角 16、间距 17）；
        // 按下态照 btn_file_pressed 烘图（100 高里墨高 47、三角 15、间距 17/198 宽），
        // 等比换算到 28 高的按钮，保证与「文件」按下时的文字一样大。
        private const float TabLabelIdleH = 12f;
        private const float TabArrowIdleH = TabLabelIdleH * 16f / 53f;
        private const float TabGapIdle = TabLabelIdleH * 17f / 53f;
        private const float TabLabelPressedH = 28f * 47f / 100f * 53f / 48f;
        private const float TabArrowPressedH = 28f * 15f / 100f * 25f / 20f;
        private const float TabGapPressed = 17f * 56f / 198f;
        private const float TabArrowAspect = 35f / 25f;

        private readonly List<VisualElement> _tabLabels = new List<VisualElement>();
        private readonly List<VisualElement> _tabArrows = new List<VisualElement>();
        private readonly List<float> _tabLabelAspects = new List<float>();

        private VisualElement MenuButton(string labelPath, Ui.MenuEntry[] items,
            float width = 56, float marginLeft = 0, float marginRight = 6, Ui.MenuArt art = default)
        {
            var index = _menuDefs.Count;
            _menuDefs.Add((items, art));

            // 页签 = 底图（btn_tab_outlined_N）+ 文字图（label_*），文字叠在按钮上。
            // 「文件」的按下态是整图（文字与三角烘在图里），其余页签由「居中行」叠文字+三角，
            // 开合时只改这一行的尺寸
            var tab = index % 4 + 1;
            var isFile = labelPath == "UI/menu/label_file";
            var button = Ui.ImageButton("UI/editor/btn_tab_outlined_" + tab, isFile ? labelPath : null,
                width, 28, 12, null, () => OpenMenu(index));
            // 不要再挂 mm-btn--menu：那套样式会再画一层白底 + 深描边，
            // 叠在贴图底板上就成了双层边框

            if (isFile)
            {
                _tabLabels.Add(null);
                _tabArrows.Add(null);
                _tabLabelAspects.Add(0f);
            }
            else
            {
                var group = new VisualElement { pickingMode = PickingMode.Ignore };
                group.style.position = Position.Absolute;
                group.style.left = 0;
                group.style.right = 0;
                group.style.top = 0;
                group.style.bottom = 0;
                group.style.flexDirection = FlexDirection.Row;
                group.style.alignItems = Align.Center;
                group.style.justifyContent = Justify.Center;

                var label = new VisualElement { pickingMode = PickingMode.Ignore };
                label.style.flexShrink = 0;
                Ui.SetBackground(label, labelPath);

                var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
                arrow.style.flexShrink = 0;
                Ui.SetBackground(arrow, "UI/menu/icon_arrow_down");

                group.Add(label);
                group.Add(arrow);
                button.Add(group);

                _tabLabels.Add(label);
                _tabArrows.Add(arrow);
                _tabLabelAspects.Add(Ui.TextureAspect(labelPath));
                ApplyTabText(index, pressed: false);
            }

            _menuButtons.Add(button);
            button.style.marginLeft = marginLeft;
            button.style.marginRight = marginRight;
            return button;
        }

        private void OpenMenu(int index)
        {
            var (items, art) = _menuDefs[index];
            Ui.ShowMenu(_root, _menuButtons[index], items, T, () => SetMenuOpenState(-1), art);
            SetMenuOpenState(index);
        }

        private void SetMenuOpenState(int openIndex)
        {
            // 展开项换粉色按下态底板，其余淡出；「文件」用整图（自带文字+箭头），
            // 其余页签按下时把文字与三角放大到整图比例
            for (var i = 0; i < _menuButtons.Count; i++)
            {
                var b = _menuButtons[i];
                var open = i == openIndex;
                b.style.opacity = openIndex >= 0 && !open ? 0.55f : 1f;
                Ui.SetBackground(b, open
                    ? (i == 0 ? "UI/menu/btn_file_pressed" : "UI/menu/btn_file_pressed_else")
                    : "UI/editor/btn_tab_outlined_" + (i % 4 + 1));
                ApplyTabText(i, open);
            }

            if (_fileTab == null) return;

            // 「文件」按下态整图自带文字与箭头，上层文字图要收起来避免重影
            _fileTabLabel.style.display = openIndex == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void ApplyTabText(int index, bool pressed)
        {
            var label = _tabLabels[index];
            if (label == null) return; // 「文件」：文字烘在按下态整图里

            var labelHeight = pressed ? TabLabelPressedH : TabLabelIdleH;
            label.style.height = labelHeight;
            label.style.width = labelHeight * _tabLabelAspects[index];

            var arrow = _tabArrows[index];
            var arrowHeight = pressed ? TabArrowPressedH : TabArrowIdleH;
            arrow.style.height = arrowHeight;
            arrow.style.width = arrowHeight * TabArrowAspect;
            arrow.style.marginLeft = pressed ? TabGapPressed : TabGapIdle;
        }

        /// <summary>调试用：<c>-denia-menu [序号]</c> 启动即展开指定菜单，供菜单回归截图。</summary>
        public void DebugOpenMenu(int index = 0) => OpenMenu(index);

        /// <summary>调试用：打开用户名输入框，截图用。</summary>
        public void DebugOpenNameInput()
        {
            OpenSettings();
            SelectSettingsTab(0);
            EditProfileText(false);
        }

        /// <summary>调试用：切到整页翻页，打印页首并跳到第 N 页。</summary>
        public void DebugPaging(int page)
        {
            EditorPrefs.pageMode = "page";
            _pageKey = null;

            _root.schedule.Execute(() =>
            {
                var stops = EnsurePageStops();
                var viewH = _previewScroll != null ? _previewScroll.contentViewport.layout.height : 0f;

                var sb = new System.Text.StringBuilder();
                for (var i = 0; i < stops.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(stops[i].ToString("F0"));
                }
                SecureLog.Info($"[Paging] 页数={stops.Count} 页首=[{sb}] 视口高={viewH:F0}");

                // 留白要等下一帧才进布局，所以隔一帧再校验「有没有块被页界切开」
                _root.schedule.Execute(() =>
                {
                    var blocks = CollectBlocks();
                    var cut = 0;
                    for (var i = 1; i < stops.Count; i++)
                    {
                        var stop = stops[i];
                        for (var b = 0; b < blocks.Count; b++)
                        {
                            if (blocks[b].top < stop - 1f && blocks[b].bottom > stop + 1f)
                            {
                                SecureLog.Warn($"[Paging] 块[{b}] 被页界 {stop:F0} 切开（{blocks[b].top:F0}~{blocks[b].bottom:F0}）");
                                cut++;
                                break;
                            }
                        }
                    }
                    var gapSum = 0f;
                    for (var g = 0; g < _gapAfter.Count; g++) gapSum += _gapAfter[g];
                    SecureLog.Info($"[Paging] 跨页块={cut}（0 表示没有块被切开） 内容高={_content.layout.height:F0} 留白={_gapEls.Count}个/{gapSum:F0}px");

                    // 动画有冷却，连翻多页会被挡；这里直接定位到目标页
                    if (page > 0 && page < stops.Count && _previewScroll != null)
                    {
                        var max = Mathf.Max(0f, _content.layout.height - viewH);
                        _previewScroll.scrollOffset = new Vector2(0f, Mathf.Min(stops[page], max));
                    }
                    SecureLog.Info($"[Paging] 定位第 {page} 页 → offset={(_previewScroll != null ? _previewScroll.scrollOffset.y : -1f):F0}");
                }).ExecuteLater(80);
            }).ExecuteLater(900);
        }

        /// <summary>调试用：点击第 N 个任务复选框，打印前后文本。</summary>
        public void DebugToggleTask(int index)
        {
            _root.schedule.Execute(() =>
            {
                var boxes = _content.Query<VisualElement>(name: "mm-md-task").ToList();
                SecureLog.Info($"[TaskDbg] 复选框数量={boxes.Count}");
                if (index < 0 || index >= boxes.Count) return;

                SecureLog.Info("[TaskDbg] 点击前: " + (_currentText ?? string.Empty).Replace("\n", " | "));
                using (var evt = new ClickEvent())
                {
                    evt.target = boxes[index];
                    boxes[index].SendEvent(evt);
                }
                _root.schedule.Execute(() =>
                    SecureLog.Info("[TaskDbg] 点击后: " + (_currentText ?? string.Empty).Replace("\n", " | ")))
                    .ExecuteLater(120);
            }).ExecuteLater(900);
        }

        /// <summary>调试用：<c>-denia-my-panel</c> 启动即展开「我的」卡片，供截图回归。</summary>
        public void DebugOpenMyPanel() => ToggleMyPanel();

        private VisualElement _settingsLayer;
        private VisualElement _settingsBody;
        private readonly List<VisualElement> _settingsTabPills = new List<VisualElement>();
        private readonly List<VisualElement> _settingsTabRoots = new List<VisualElement>();
        private readonly List<Label> _settingsTabLabels = new List<Label>();
        private readonly List<VisualElement> _settingsTabSparks = new List<VisualElement>();
        private Label _assocStatusLabel;
        private int _settingsTab;

        private const string SettingsArt = "UI/settings/";
        private const float SettingsCardH = 90f;
        private const float SettingsCardTallH = 132f;
        private static readonly string[] SettingsTabNames = { "个人资料", "外观", "编辑器", "文件", "关于" };
        private static readonly string[] SettingsTabIcons =
            { "icon_user", "icon_palette", "icon_edit", "icon_folder", "icon_info" };

        /// <summary>
        /// 设置面板：奶油底大窗 + 图标页签 + 卡片行，美术全部来自 <c>UI/settings/</c>。
        /// 文字仍是代码排版（素材只供壳），卡片高度固定，条目增减时不会错位堆叠。
        /// </summary>
        private void OpenSettings()
        {
            CloseSettings();

            var layer = new VisualElement { name = "mm-settings" };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            layer.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.34f);
            layer.style.alignItems = Align.Center;
            layer.style.justifyContent = Justify.Center;
            layer.RegisterCallback<ClickEvent>(_ => CloseSettings());

            var panel = new VisualElement { name = "mm-settings-panel" };
            panel.style.width = 700;
            panel.style.height = 640;
            panel.style.paddingTop = 24;
            panel.style.paddingBottom = 30;
            // 9-slice 边框切片 34px，左右内边距必须大于它，否则卡片/虚线会压到边框内沿
            panel.style.paddingLeft = 36;
            panel.style.paddingRight = 36;
            Ui.SetSlicedBackground(panel, SettingsArt + "panel_settings", 34, 34, 34, 34);
            panel.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());

            // 面板占窗口约 55% 宽 / 72% 高，居中留出四周背景
            layer.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var w = Mathf.Clamp(evt.newRect.width * 0.55f, 540f, 820f);
                var h = Mathf.Clamp(evt.newRect.height * 0.72f, 460f, 720f);
                panel.style.width = w;
                panel.style.height = h;
            });

            // 左下角 Q 版人物与星芒：先加进面板当底，内容空处透出来、有内容处自然盖住
            var chibi = new VisualElement { pickingMode = PickingMode.Ignore };
            chibi.style.position = Position.Absolute;
            chibi.style.left = 50;
            chibi.style.bottom = 22;
            chibi.style.width = 96;
            chibi.style.height = 77;
            Ui.SetBackground(chibi, SettingsArt + "char_chibi_bust");
            panel.Add(chibi);

            var footSpark = new VisualElement { pickingMode = PickingMode.Ignore };
            footSpark.style.position = Position.Absolute;
            footSpark.style.left = 56;
            footSpark.style.bottom = 106;
            footSpark.style.width = 13;
            footSpark.style.height = 13;
            Ui.SetBackground(footSpark, SettingsArt + "deco_sparkles_pink");
            panel.Add(footSpark);

            panel.Add(BuildSettingsHeader());
            panel.Add(BuildSettingsTabBar());

            // 内容区可滚动；原生滚动条藏掉，不画任何滚动条（与右侧边栏一致）
            var bodyWrap = new VisualElement { name = "mm-settings-body" };
            bodyWrap.style.flexGrow = 1;
            bodyWrap.style.minHeight = 0;
            panel.Add(bodyWrap);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("mm-scroll");
            scroll.style.flexGrow = 1;
            scroll.style.minHeight = 0;
            scroll.style.marginTop = 8;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;

            _settingsBody = scroll.contentContainer;
            // 底部留白垫高到角色头顶以上（角色顶 = 22+77，内容区底 = 30+34+8），
            // 滚到底时最后一张卡片不会压在角色上
            _settingsBody.style.paddingBottom = 30;
            bodyWrap.Add(scroll);

            var footer = Ui.Row();
            footer.style.flexShrink = 0;
            footer.style.justifyContent = Justify.FlexEnd;
            footer.style.marginTop = 8;
            footer.style.paddingRight = 2;
            footer.Add(ChipConfirm("确定", CloseSettings));
            var cancel = ChipCancel("取消", CloseSettings);
            cancel.style.marginLeft = 10;
            footer.Add(cancel);
            panel.Add(footer);

            // 角色与星芒压在滚动内容之上：全屏时内容区变矮需要滚动，
            // 内容从角色背后滑过而不是把角色盖掉一半
            chibi.BringToFront();
            footSpark.BringToFront();

            layer.Add(panel);
            _root.Add(layer);
            layer.BringToFront();
            _settingsLayer = layer;

            SelectSettingsTab(0);
        }

        private VisualElement BuildSettingsHeader()
        {
            var header = Ui.Row();
            header.style.flexShrink = 0;
            // 齿轮/标题与关闭按钮离圆角边框太近，往里收一点
            header.style.paddingLeft = 16;
            header.style.paddingRight = 16;

            header.Add(IconArt(SettingsArt + "icon_settings", 27));

            var title = Ui.Text("设置", "mm-text--strong");
            title.style.fontSize = 24;
            title.style.color = T.InkDark;
            title.style.marginLeft = 9;
            header.Add(title);

            var spark = IconArt(SettingsArt + "deco_sparkles_dark", 14);
            spark.style.marginLeft = 5;
            spark.style.marginTop = -10;
            spark.style.alignSelf = Align.FlexStart;
            header.Add(spark);

            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            header.Add(spacer);
            header.Add(BuildSettingsClose());

            return header;
        }

        private VisualElement BuildSettingsClose()
        {
            var ink = T.InkDark;
            var circle = new VisualElement();
            circle.style.width = 38;
            circle.style.height = 38;
            circle.style.borderTopLeftRadius = 999;
            circle.style.borderTopRightRadius = 999;
            circle.style.borderBottomLeftRadius = 999;
            circle.style.borderBottomRightRadius = 999;
            circle.style.borderTopWidth = 2;
            circle.style.borderBottomWidth = 2;
            circle.style.borderLeftWidth = 2;
            circle.style.borderRightWidth = 2;
            circle.style.borderTopColor = ink;
            circle.style.borderBottomColor = ink;
            circle.style.borderLeftColor = ink;
            circle.style.borderRightColor = ink;
            circle.style.backgroundColor = ColorUtil.Parse("#F6D3DF", Color.white);
            circle.style.alignItems = Align.Center;
            circle.style.justifyContent = Justify.Center;
            circle.Add(IconArt(SettingsArt + "icon_close", 15));

            circle.RegisterCallback<ClickEvent>(_ => CloseSettings());
            circle.AddToClassList("mm-clickable");
            circle.RegisterCallback<PointerEnterEvent>(_ => circle.style.opacity = 0.82f);
            circle.RegisterCallback<PointerLeaveEvent>(_ => circle.style.opacity = 1f);
            return circle;
        }

        /// <summary>贴图小件：方形占位、Contain 保比例，不参与点选。</summary>
        private static VisualElement IconArt(string resourcePath, float size)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = size;
            e.style.height = size;
            Ui.SetBackground(e, resourcePath);
            return e;
        }

        /// <summary>页签栏：图标 + 文字，选中时垫粉色胶囊贴图并在右侧点一颗粉色星芒。</summary>
        private VisualElement BuildSettingsTabBar()
        {
            _settingsTabPills.Clear();
            _settingsTabRoots.Clear();
            _settingsTabLabels.Clear();
            _settingsTabSparks.Clear();

            var bar = Ui.Column();
            bar.style.flexShrink = 0;

            var row = Ui.Row();
            row.style.marginTop = 10;

            for (var i = 0; i < SettingsTabNames.Length; i++)
            {
                var index = i;
                var tab = new VisualElement();
                tab.style.flexDirection = FlexDirection.Row;
                tab.style.alignItems = Align.Center;
                tab.style.height = 32;
                tab.style.paddingLeft = 10;
                tab.style.paddingRight = 10;
                tab.style.marginRight = 10;
                tab.AddToClassList("mm-clickable");
                tab.RegisterCallback<ClickEvent>(_ => SelectSettingsTab(index));
                tab.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (_settingsTab != index) tab.style.opacity = 0.72f;
                });
                tab.RegisterCallback<PointerLeaveEvent>(_ => tab.style.opacity = 1f);

                var pill = new VisualElement { pickingMode = PickingMode.Ignore };
                pill.style.position = Position.Absolute;
                pill.style.left = 0;
                pill.style.top = 0;
                pill.style.right = 0;
                pill.style.bottom = 0;
                Ui.SetSlicedBackground(pill, SettingsArt + "tab_pill", 15, 0, 15, 0);
                pill.style.display = DisplayStyle.None;
                tab.Add(pill);

                tab.Add(IconArt(SettingsArt + SettingsTabIcons[i], 17));

                var label = Ui.Text(SettingsTabNames[i]);
                label.style.fontSize = 14;
                label.style.marginLeft = 6;
                CenterControlText(label, 14);
                tab.Add(label);

                var spark = IconArt(SettingsArt + "deco_sparkles_pink", 12);
                spark.style.marginLeft = 3;
                spark.style.marginTop = -5;
                spark.style.alignSelf = Align.FlexStart;
                spark.style.display = DisplayStyle.None;
                tab.Add(spark);

                _settingsTabRoots.Add(tab);
                _settingsTabPills.Add(pill);
                _settingsTabLabels.Add(label);
                _settingsTabSparks.Add(spark);
                row.Add(tab);
            }
            bar.Add(row);

            var sep = new VisualElement { pickingMode = PickingMode.Ignore };
            sep.style.height = 3;
            sep.style.marginTop = 4;
            Ui.SetBackground(sep, SettingsArt + "panel_separator_dashed", stretch: true);
            bar.Add(sep);

            return bar;
        }

        private void SelectSettingsTab(int index)
        {
            if (index < 0 || index >= SettingsTabNames.Length) return;
            _settingsTab = index;

            for (var i = 0; i < _settingsTabLabels.Count; i++)
            {
                var active = i == index;
                _settingsTabPills[i].style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
                _settingsTabSparks[i].style.display = active ? DisplayStyle.Flex : DisplayStyle.None;

                // 点击后指针还压在该页签上，进入时的 hover 变暗不会收到 Leave，这里补回
                if (active) _settingsTabRoots[i].style.opacity = 1f;

                var label = _settingsTabLabels[i];
                label.style.color = active ? T.InkDark : ColorUtil.WithAlpha(T.InkDark, 0.72f);
                label.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            }

            _settingsBody.Clear();
            _assocStatusLabel = null;

            switch (index)
            {
                case 0: BuildProfilePage(); break;
                case 1: BuildAppearancePage(); break;
                case 2: BuildEditorPage(); break;
                case 3: BuildFilePage(); break;
                default: BuildAboutPage(); break;
            }
        }

        // ==================== 各页 ====================

        private void BuildProfilePage()
        {
            var profile = _settings?.Current?.profile;

            // 头像：右边显示当前头像 + 更换按钮
            var right = Ui.Row();

            var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.style.width = 48;
            thumb.style.height = 48;
            thumb.style.flexShrink = 0;
            ApplyAvatarTo(thumb);
            right.Add(thumb);

            var change = ChipPink("更换", PickAvatar, leadingIcon: "icon_camera");
            change.style.marginLeft = 10;
            right.Add(change);

            SettingsRow("头像", "点击更换，会自动复制到配置目录", right, "icon_user");

            SettingsRow("用户名", "显示在侧栏与「我的」卡片",
                ChipPink(string.IsNullOrWhiteSpace(profile?.displayName) ? "未命名" : profile.displayName,
                    () => EditProfileText(false), trailingIcon: "icon_pencil"), "icon_tag");

            SettingsRow("一句话签名", "卡片上的一行小字，可留空",
                ChipPink(string.IsNullOrWhiteSpace(profile?.signature) ? "未设置" : profile.signature,
                    () => EditProfileText(true), trailingIcon: "icon_pencil"), "icon_pen_nib");
        }

        private void BuildAppearancePage()
        {
            var appearance = SettingsRoot.appearance;

            SettingsRow("皮肤", $"当前：{T.Meta?.name ?? "默认"}；把皮肤压缩包（.zip）拖入窗口即可更换",
                ChipPink("切换", CycleSkin, leadingIcon: "icon_swap"), "icon_palette");

            SettingsRow("背景图", $"替换窗格底图，当前：{CustomStateLabel(appearance.windowBgFile)}",
                CustomImageChips(appearance.windowBgFile, PickWindowBg, ResetWindowBg), "icon_image");

            SettingsRow("正文区装饰图", "替换右侧立绘，随阅读进度上下平移",
                CustomImageChips(appearance.paneDecoFile, PickPaneDeco, ResetPaneDeco), "deco_sparkles_dark");

            SettingsRow("封面图", $"文档顶部主视觉底图，当前：{CustomStateLabel(appearance.heroFile)}",
                CustomImageChips(appearance.heroFile, PickHero, ResetHero), "icon_image");

            SettingsRow("正文字号", "80% – 150%", BuildFontSizeChip(), "icon_typography_aa");

            var motionOn = appearance.reduceMotion;
            SettingsRow("减少动效", "关掉切换与滚动的过渡动画",
                motionOn ? ChipPink("开", ToggleReduceMotion) : ChipGray("关", ToggleReduceMotion), "icon_lightning");
        }

        private static string CustomStateLabel(string file) =>
            string.IsNullOrEmpty(file) ? "跟随皮肤" : "自定义";

        /// <summary>自定义图片行的右侧胶囊：自定义时多一个「恢复默认」。</summary>
        private VisualElement CustomImageChips(string file, Action pick, Action reset)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            if (!string.IsNullOrEmpty(file))
            {
                var r = ChipCream("恢复默认", reset);
                r.style.marginRight = 8;
                row.Add(r);
            }
            row.Add(ChipPink("更换", pick, leadingIcon: "icon_camera"));
            return row;
        }

        private void ToggleReduceMotion()
        {
            var prefs = SettingsRoot.appearance;
            prefs.reduceMotion = !prefs.reduceMotion;
            _settings?.Save();
            SelectSettingsTab(_settingsTab);
            Notify(prefs.reduceMotion ? "已开启减少动效" : "已关闭减少动效");
        }

        private void BuildEditorPage()
        {
            SettingsRow("行高", "正文行距倍率", BuildLineSpacingChip(), "icon_sort_list");
            SettingsRow("自动保存草稿间隔", "编辑停顿多久后写草稿", BuildAutoSaveChip(), "icon_timer");
            SettingsRow("默认打开模式", "打开文档时进入阅读 / 编辑 / 分栏", BuildDefaultModeChip(), "icon_book");
            SettingsRow("Tab 宽度", "制表符按几个空格显示", BuildTabWidthChip(), "icon_indent");
            SettingsRow("翻页方式", "滚轮是自由滚动，还是整页往下翻", BuildPageModeChip(), "icon_swap");
        }

        // ---------- 编辑器偏好（读写 settings.json 的 editor 节） ----------

        private Settings.AppSettings SettingsRoot
        {
            get
            {
                if (_settings != null) return _settings.Current;
                return _settingsFallback ??= new Settings.AppSettings();
            }
        }

        private Settings.EditorSettings EditorPrefs => SettingsRoot.editor;
        private Settings.FileSettings FilePrefs => SettingsRoot.file;
        private bool ReduceMotion => SettingsRoot.appearance.reduceMotion;

        private static readonly string[] DefaultModeKeys = { "read", "edit", "split" };
        private static readonly string[] DefaultModeNames = { "阅读", "编辑", "分栏" };
        private static readonly int[] AutoSaveChoices = { 0, 10, 30, 60, 120 };
        private static readonly int[] TabWidthChoices = { 2, 4, 8 };

        private static string ModeName(string key)
        {
            var index = Array.IndexOf(DefaultModeKeys, key);
            return DefaultModeNames[index < 0 ? 0 : index];
        }

        private static string AutoSaveText(int seconds) => seconds <= 0 ? "关闭" : seconds + " 秒";

        /// <summary>带 +/− 的步进胶囊；两侧图标可点，值文本居中。</summary>
        private VisualElement BuildStepperChip(string text, Action onMinus, Action onPlus, float valueMinWidth = 26f)
        {
            var chip = ChipShell("chip_cream", 28, 15, 15, 9);
            chip.Add(StepperHit("icon_minus", 11, onMinus));
            var label = ChipText(chip, text, 11.5f, T.InkDark);
            label.style.marginLeft = 8;
            label.style.marginRight = 8;
            label.style.minWidth = valueMinWidth;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.Add(StepperHit("icon_plus", 12, onPlus));
            return chip;
        }

        private VisualElement StepperHit(string icon, float size, Action onClick)
        {
            var hit = new VisualElement();
            hit.style.width = 16;
            hit.style.height = 20;
            hit.style.alignItems = Align.Center;
            hit.style.justifyContent = Justify.Center;
            hit.Add(IconArt(SettingsArt + icon, size));
            MakeClickable(hit, onClick);
            return hit;
        }

        private VisualElement BuildLineSpacingChip()
        {
            var prefs = EditorPrefs;
            VisualElement chip = null;
            void Apply(float next)
            {
                next = Mathf.Clamp(Mathf.Round(next * 10f) / 10f, 1.3f, 2.2f);
                prefs.lineSpacing = next;
                _settings?.Save();
                _blockCache.Clear();
                if (Active != null) RenderDocument();

                var label = chip?.Q<Label>();
                if (label != null) label.text = next.ToString("0.0");
            }

            chip = BuildStepperChip(prefs.lineSpacing.ToString("0.0"),
                () => Apply(prefs.lineSpacing - 0.1f),
                () => Apply(prefs.lineSpacing + 0.1f));
            return chip;
        }

        private VisualElement BuildAutoSaveChip()
        {
            var prefs = EditorPrefs;
            Label valueLabel = null;

            void Cycle()
            {
                var index = Array.IndexOf(AutoSaveChoices, prefs.autoSaveSeconds);
                var next = AutoSaveChoices[(index + 1) % AutoSaveChoices.Length];
                prefs.autoSaveSeconds = next;
                _settings?.Save();
                if (valueLabel != null) valueLabel.text = AutoSaveText(next);
            }

            var chip = ChipPink(AutoSaveText(prefs.autoSaveSeconds), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        private VisualElement BuildDefaultModeChip()
        {
            var prefs = EditorPrefs;
            Label valueLabel = null;

            void Cycle()
            {
                var index = Array.IndexOf(DefaultModeKeys, prefs.defaultMode);
                var next = DefaultModeKeys[(index + 1) % DefaultModeKeys.Length];
                prefs.defaultMode = next;
                _settings?.Save();
                if (valueLabel != null) valueLabel.text = ModeName(next);
            }

            var chip = ChipPink(ModeName(prefs.defaultMode), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        private VisualElement BuildPageModeChip()
        {
            var prefs = EditorPrefs;
            Label valueLabel = null;

            void Cycle()
            {
                var index = Array.IndexOf(PageModeKeys, prefs.pageMode);
                var next = PageModeKeys[(index + 1) % PageModeKeys.Length];
                prefs.pageMode = next;
                _settings?.Save();
                if (valueLabel != null) valueLabel.text = PageModeName(next);

                _pageKey = null;   // 让分页缓存失效
                _pageAnim?.Pause();
                ApplyPageImageCap();
                if (next == "page") SnapToNearestPage();
                else ClearPageGaps();
            }

            var chip = ChipPink(PageModeName(prefs.pageMode), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        private static string PageModeName(string key) => key == "page" ? "整页翻页" : "滚动";

        private bool PageTurnEnabled => EditorPrefs.pageMode == "page";

        private bool _pageCapBusy;

        private const string PageGapName = "mm-page-gap";
        private readonly List<float> _gapAfter = new List<float>();
        private readonly List<VisualElement> _gapEls = new List<VisualElement>();
        private readonly List<VisualElement> _blockEls = new List<VisualElement>();

        /// <summary>
        /// 整页翻页时把图片最大高度压到「一页装得下」，
        /// 否则竖图会比视口还高，翻页时必然被切成两半。
        /// </summary>
        private void ApplyPageImageCap()
        {
            if (_pageCapBusy || _previewScroll == null) return;

            var viewH = _previewScroll.contentViewport.layout.height;
            if (viewH <= 1f) return;

            var cap = PageTurnEnabled ? Mathf.Clamp(viewH - 120f, 180f, 520f) : 520f;
            if (Mathf.Abs(MarkdownRenderer.MaxImageHeight - cap) < 2f) return;

            MarkdownRenderer.MaxImageHeight = cap;
            _pageKey = null;

            if (_mode == AppMode.Edit || string.IsNullOrEmpty(_currentPath)) return;

            _pageCapBusy = true;
            try { RenderDocument(keepScroll: true); }
            finally { _pageCapBusy = false; }
        }

        /// <summary>去掉页尾留白（退出整页模式时用）。</summary>
        private void ClearPageGaps()
        {
            for (var i = 0; i < _gapEls.Count; i++)
                if (_gapEls[i] != null) _gapEls[i].RemoveFromHierarchy();

            _gapEls.Clear();
            _gapAfter.Clear();
            _pageKey = null;
            _pageStops.Clear();
            _pageStops.Add(0f);
        }

        /// <summary>
        /// 计算「页首」位置：按块边界切页，绝不把一段文字切成两半。
        /// <para>
        /// 一页放不下下一个块时，整块挪到下一页开头，并在上一页末尾补一段留白
        /// （否则下一页的内容会从页底露出来，看起来像被切了一半）。
        /// 补白之后每页正好一个视口高。
        /// </para>
        /// <para>
        /// 只有单个块比整页还高时才被迫按视口高度继续切，否则会翻不动。
        /// </para>
        /// </summary>
        private List<float> EnsurePageStops()
        {
            var stops = _pageStops;
            if (_previewScroll == null || _content == null) return stops;

            var viewH = _previewScroll.contentViewport.layout.height;
            if (viewH <= 1f) return stops;

            // 位置里含旧留白：先量，再折算成无留白坐标
            var measured = CollectBlocks();
            if (measured.Count == 0) return stops;

            var naturalSum = 0f;
            for (var i = 0; i < measured.Count; i++) naturalSum += measured[i].bottom - measured[i].top;

            var key = $"{viewH:F1}|{measured.Count}|{naturalSum:F1}";
            if (key == _pageKey) return stops;
            _pageKey = key;

            var oldGapSum = 0f;
            for (var i = 0; i < _gapAfter.Count; i++) oldGapSum += _gapAfter[i];

            // 折算成没有留白时的坐标
            var gapFree = new List<(float top, float bottom)>(measured.Count);
            var shift = 0f;
            for (var i = 0; i < measured.Count; i++)
            {
                gapFree.Add((measured[i].top - shift, measured[i].bottom - shift));
                if (i < _gapAfter.Count) shift += _gapAfter[i];
            }

            var gaps = new float[measured.Count];
            stops.Clear();
            stops.Add(0f);

            var pageStart = 0f;
            var runningGap = 0f;

            for (var i = 0; i < gapFree.Count; i++)
            {
                var top = gapFree[i].top + runningGap;
                var bottom = gapFree[i].bottom + runningGap;

                if (bottom <= pageStart + viewH + 0.5f) continue;

                // 这一块放不进当前页：整块挪到下一页，并把上一页垫满
                if (top > pageStart + 1f)
                {
                    var gap = pageStart + viewH - top;
                    if (gap > 0.5f && i > 0)
                    {
                        gaps[i - 1] = gap;
                        runningGap += gap;
                        top += gap;
                        bottom += gap;
                    }

                    pageStart += viewH;
                    stops.Add(pageStart);
                }

                // 单块比一页还高：按视口高度补几个页首，不然这一块永远翻不过去
                while (pageStart + viewH < bottom - 1f)
                {
                    pageStart += viewH;
                    stops.Add(pageStart);
                }
            }

            // 最后一页如果内容不满一屏，滚动到它的页首会被 maxScroll 挡住 → 页首被切。
            // 在文末补一段留白，把内容撑到「最后一页页首 + 一屏」，这样每页都能对齐页首。
            var lastIndex = gapFree.Count - 1;
            var contentEnd = gapFree[lastIndex].bottom + runningGap;
            var trailing = pageStart + viewH - contentEnd;
            if (trailing > 0.5f) gaps[lastIndex] += trailing;

            ApplyPageGaps(gaps);
            return stops;
        }

        private void ApplyPageGaps(float[] gaps)
        {
            for (var i = 0; i < _gapEls.Count; i++)
                if (_gapEls[i] != null) _gapEls[i].RemoveFromHierarchy();
            _gapEls.Clear();

            _gapAfter.Clear();
            for (var i = 0; i < gaps.Length; i++) _gapAfter.Add(gaps[i]);

            for (var i = 0; i < gaps.Length && i < _blockEls.Count; i++)
            {
                var h = gaps[i];
                if (h <= 0.5f) continue;

                var el = _blockEls[i];
                var parent = el?.parent;
                if (parent == null) continue;

                var gap = new VisualElement { name = PageGapName, pickingMode = PickingMode.Ignore };
                gap.style.height = h;
                gap.style.flexShrink = 0;
                parent.Insert(parent.IndexOf(el) + 1, gap);
                _gapEls.Add(gap);
            }
        }

        /// <summary>把正文里的块逐个换算成内容区坐标的上下边界（跳过页尾留白）。</summary>
        private List<(float top, float bottom)> CollectBlocks()
        {
            var list = new List<(float, float)>();
            _blockEls.Clear();
            if (_content == null) return list;

            void AddBlock(VisualElement e)
            {
                if (e == null || e.name == PageGapName) return;
                if (e.resolvedStyle.display == DisplayStyle.None) return;
                if (e.resolvedStyle.position == Position.Absolute) return;   // 选区层等覆盖物不算正文块
                var h = e.resolvedStyle.height;
                if (float.IsNaN(h) || h <= 0.5f) return;

                var r = _content.WorldToLocal(e.worldBound);
                list.Add((r.yMin, r.yMax));
                _blockEls.Add(e);
            }

            foreach (var child in _content.Children())
            {
                if (child == _rendered?.Root)
                {
                    foreach (var block in child.Children()) AddBlock(block);
                }
                else
                {
                    AddBlock(child);
                }
            }

            return list;
        }

        private void SnapToNearestPage()
        {
            var stops = EnsurePageStops();
            if (stops.Count <= 1 || _previewScroll == null) return;

            var y = _previewScroll.scrollOffset.y;
            var best = 0f;
            var bestDist = float.MaxValue;
            foreach (var s in stops)
            {
                var d = Mathf.Abs(s - y);
                if (d < bestDist) { bestDist = d; best = s; }
            }

            AnimateScrollTo(best);
        }

        /// <summary>滚轮翻页：一次一格，动画期间忽略连击。</summary>
        private void OnPreviewWheel(WheelEvent evt)
        {
            if (!PageTurnEnabled || _mode == AppMode.Edit) return;
            if (_previewHost == null || !_previewHost.worldBound.Contains(evt.mousePosition)) return;

            evt.StopPropagation();   // 吃掉滚轮，不让 ScrollView 自由滚

            var dy = evt.delta.y;
            if (Mathf.Abs(dy) < 0.001f) return;

            _pageWheelAccum += dy;
            if (Mathf.Abs(_pageWheelAccum) < 0.5f) return;

            var now = Time.unscaledTime;
            if (_pageAnim != null && now - _pageAnimStart < PageAnimDuration) return;

            var dir = _pageWheelAccum > 0f ? 1 : -1;
            _pageWheelAccum = 0f;
            TurnPage(dir);
        }

        private void TurnPage(int dir)
        {
            var stops = EnsurePageStops();
            if (stops.Count <= 1 || _previewScroll == null) return;

            var viewH = _previewScroll.contentViewport.layout.height;
            var max = Mathf.Max(0f, _content.layout.height - viewH);
            var y = _previewScroll.scrollOffset.y;

            if (dir > 0 && y >= max - 1f) return;
            if (dir < 0 && y <= 1f) return;

            // 当前页：最后一个不大于当前偏移的页首
            var index = 0;
            for (var i = 0; i < stops.Count; i++)
            {
                if (stops[i] <= y + 2f) index = i;
            }

            var next = Mathf.Clamp(index + dir, 0, stops.Count - 1);
            var target = Mathf.Min(stops[next], max);
            if (Mathf.Abs(target - y) < 1f) return;

            AnimateScrollTo(target);
        }

        /// <summary>翻页动画：缓出三次，比直接跳自然。</summary>
        private void AnimateScrollTo(float target)
        {
            if (_previewScroll == null) return;

            _pageAnim?.Pause();

            var from = _previewScroll.scrollOffset.y;
            if (ReduceMotion || Mathf.Abs(target - from) < 0.5f)
            {
                _previewScroll.scrollOffset = new Vector2(0f, target);
                return;
            }

            _pageAnimFrom = from;
            _pageAnimTo = target;
            _pageAnimStart = Time.unscaledTime;

            _pageAnim = _previewScroll.schedule.Execute(() =>
            {
                if (_previewScroll == null) return;

                var t = Mathf.Clamp01((Time.unscaledTime - _pageAnimStart) / PageAnimDuration);
                var eased = 1f - Mathf.Pow(1f - t, 3f);
                _previewScroll.scrollOffset = new Vector2(0f, Mathf.Lerp(_pageAnimFrom, _pageAnimTo, eased));

                if (t >= 1f) _pageAnim?.Pause();
            }).Every(16);
        }

        private VisualElement BuildTabWidthChip()
        {
            var prefs = EditorPrefs;
            Label valueLabel = null;

            void Cycle()
            {
                var index = Array.IndexOf(TabWidthChoices, prefs.tabWidth);
                var next = TabWidthChoices[(index + 1) % TabWidthChoices.Length];
                prefs.tabWidth = next;
                _settings?.Save();
                if (_editor != null) _editor.TabSpaces = next;
                if (valueLabel != null) valueLabel.text = next.ToString();
            }

            var chip = ChipPink(prefs.tabWidth.ToString(), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        private void BuildFilePage()
        {
            var button = ChipMagenta("设为默认", () =>
            {
                var message = Platform.FileAssociation.StartSetup();
                SecureLog.Info("[Assoc] " + message);
                RefreshAssocStatus();
                Notify(message);
            });

            // 按钮放卡片右侧（与其它取值胶囊同一位置上），竖直居中
            var row = SettingsRow("默认打开方式", null, button, "icon_file", tall: true);

            _assocStatusLabel = Ui.Text(string.Empty, "mm-text--muted");
            _assocStatusLabel.style.whiteSpace = WhiteSpace.Normal;
            _assocStatusLabel.style.fontSize = 11.5f;
            _assocStatusLabel.style.marginTop = 4;
            _assocStatusLabel.style.marginLeft = 24;
            row.Add(_assocStatusLabel);

            var hint = Ui.Text("Windows 不允许程序把自己静默设为默认，点完还要在系统设置里选一次。",
                "mm-text--caption");
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.fontSize = 11;
            hint.style.color = ColorUtil.WithAlpha(T.InkDark, 0.5f);
            hint.style.marginTop = 2;
            hint.style.marginLeft = 24;
            row.Add(hint);

            RefreshAssocStatus();

            SettingsRow("启动时", "上次打开的文档 / 空白 / 指定文件", BuildStartupChip(), "icon_rocket");
            SettingsRow("最近打开条数", "侧栏历史记录最多显示几条", BuildRecentLimitChip(), "icon_history");
            SettingsRow("默认编码", "打开与保存时使用的编码", BuildEncodingChip(), "icon_code_file");
        }

        // ---------- 文件页偏好 ----------

        private static string StartupText(Settings.FileSettings prefs)
        {
            if (prefs.startup == "blank") return "空白";
            if (prefs.startup == "file")
            {
                if (string.IsNullOrEmpty(prefs.startupFile)) return "指定文件";
                var name = Path.GetFileName(prefs.startupFile);
                return name.Length <= 14 ? name : name.Substring(0, 12) + "…";
            }
            return "上次文档";
        }

        private VisualElement BuildStartupChip()
        {
            var prefs = FilePrefs;
            Label valueLabel = null;

            void Cycle()
            {
                prefs.startup = prefs.startup switch
                {
                    "last" => "blank",
                    "blank" => "file",
                    _ => "last",
                };

                if (prefs.startup == "file")
                {
                    var path = FilePickerFactory.Current.PickOpenFile("启动时打开的文档", "*.md;*.markdown;*.txt;*.epub");
                    if (!string.IsNullOrEmpty(path)) prefs.startupFile = path;
                    else prefs.startup = "last";   // 取消选择就回到「上次文档」
                }

                _settings?.Save();
                if (valueLabel != null) valueLabel.text = StartupText(prefs);
            }

            var chip = ChipPink(StartupText(prefs), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        private static readonly int[] RecentLimitChoices = { 4, 8, 12, 20 };

        private VisualElement BuildRecentLimitChip()
        {
            var prefs = FilePrefs;
            Label valueLabel = null;

            void Cycle()
            {
                var index = Array.IndexOf(RecentLimitChoices, prefs.recentLimit);
                var next = RecentLimitChoices[(index + 1) % RecentLimitChoices.Length];
                prefs.recentLimit = next;
                TrimRecent();
                _settings?.Save();
                if (valueLabel != null) valueLabel.text = next.ToString();
            }

            var chip = ChipPink(prefs.recentLimit.ToString(), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        private static readonly string[] EncodingKeys = { "auto", "utf-8", "gb18030", "utf-16" };
        private static readonly string[] EncodingNames = { "自动", "UTF-8", "GB18030", "UTF-16" };

        private static string EncodingName(string key)
        {
            var index = Array.IndexOf(EncodingKeys, key);
            return EncodingNames[index < 0 ? 0 : index];
        }

        /// <summary>GB18030 依赖 CodePages 提供程序，玩家包里可能没有，缺了就跳过该选项。</summary>
        private static bool EncodingAvailable(string key)
            => key != "gb18030" || Document.TextFileReader.Gb18030 != null;

        private VisualElement BuildEncodingChip()
        {
            var prefs = FilePrefs;
            Label valueLabel = null;

            void Cycle()
            {
                var index = Array.IndexOf(EncodingKeys, prefs.defaultEncoding);
                if (index < 0) index = 0;

                for (var step = 1; step <= EncodingKeys.Length; step++)
                {
                    var next = (index + step) % EncodingKeys.Length;
                    if (!EncodingAvailable(EncodingKeys[next])) continue;

                    prefs.defaultEncoding = EncodingKeys[next];
                    _settings?.Save();
                    if (valueLabel != null) valueLabel.text = EncodingName(prefs.defaultEncoding);
                    break;
                }
            }

            var chip = ChipPink(EncodingName(prefs.defaultEncoding), Cycle);
            valueLabel = chip.Q<Label>();
            chip.tooltip = "点击切换";
            return chip;
        }

        /// <summary>强制编码；auto 返回 null 表示按 BOM/UTF-8/GB18030 探测。</summary>
        private System.Text.Encoding ForcedEncoding()
        {
            switch (FilePrefs.defaultEncoding)
            {
                case "utf-8": return new System.Text.UTF8Encoding(false);
                case "gb18030": return Document.TextFileReader.Gb18030;
                case "utf-16": return System.Text.Encoding.Unicode;
                default: return null;
            }
        }

        /// <summary>写盘编码：设了强制编码就用它，否则沿用文档打开时探测到的编码。</summary>
        private System.Text.Encoding EncodingForWrite(System.Text.Encoding detected)
            => ForcedEncoding() ?? detected ?? new System.Text.UTF8Encoding(false);

        private void TrimRecent()
        {
            var limit = Mathf.Clamp(FilePrefs.recentLimit, 1, 50);
            if (_recent.Count > limit) _recent.RemoveRange(limit, _recent.Count - limit);
            SaveRecent();
            RebuildFileList();
        }

        /// <summary>
        /// 没有命令行文档时的启动流程，按「文件 → 启动时」决定：
        /// 空白 → 什么都不开；指定文件 → 打开它（失效则回落）；上次文档 → 会话/草稿/示例。
        /// </summary>
        public void OpenFallbackDocument()
        {
            var prefs = FilePrefs;
            if (prefs.startup == "blank") return;

            if (prefs.startup == "file" &&
                !string.IsNullOrEmpty(prefs.startupFile) &&
                OpenDocument(prefs.startupFile))
                return;

            if (TryRestoreSession()) return;
            if (TryRestoreDraft()) return;

            var sample = Path.Combine(Application.streamingAssetsPath, "samples/welcome.md");
            if (File.Exists(sample)) OpenDocument(sample);
        }

        private void BuildAboutPage()
        {
            SettingsRow("版本", $"{AppInfo.ProductName} {AppInfo.Version}",
                ChipPink(AppInfo.Version, null), "icon_info");
            SettingsRow("皮肤", T.Meta?.name ?? "默认",
                ChipPink(T.Meta?.name ?? "默认", null), "icon_palette");
            SettingsRow("许可证", "MIT", ChipPink("MIT", null), "icon_certificate");
            SettingsRow("第三方", "Markdig / Unity UI Toolkit",
                ChipPink("Markdig / Unity UI Toolkit", null), "icon_plugin");
        }

        // ==================== 行与控件 ====================

        /// <summary>
        /// 一条设置卡片。右侧 <paramref name="right"/> 是取值胶囊/头像组；
        /// 返回左列，方便「文件」页继续往下追加状态与按钮。
        /// </summary>
        private VisualElement SettingsRow(string title, string description, VisualElement right,
            string icon, bool tall = false)
        {
            var card = new VisualElement();
            card.style.height = tall ? SettingsCardTallH : SettingsCardH;
            card.style.flexShrink = 0;
            card.style.marginBottom = 5;
            card.style.paddingLeft = 18;
            card.style.paddingRight = 14;
            card.style.paddingTop = 10;
            card.style.paddingBottom = 8;
            Ui.SetSlicedBackground(card, SettingsArt + (tall ? "card_tall" : "card_slim"), 28, 0, 28, 0);

            var row = Ui.Row();
            row.style.flexGrow = 1;
            row.style.alignItems = Align.Center;

            var left = Ui.Column();
            left.style.flexGrow = 1;
            left.style.minWidth = 0;

            var head = Ui.Row();
            if (!string.IsNullOrEmpty(icon))
            {
                var ic = IconArt(SettingsArt + icon, 18);
                ic.style.marginRight = 6;
                head.Add(ic);
            }

            var label = Ui.Text(title, "mm-text--strong");
            label.style.fontSize = 15;
            label.style.color = T.InkDark;
            head.Add(label);
            left.Add(head);

            if (!string.IsNullOrEmpty(description))
            {
                var desc = Ui.Text(description, "mm-text--caption");
                desc.style.whiteSpace = WhiteSpace.Normal;
                desc.style.fontSize = 11.5f;
                desc.style.color = ColorUtil.WithAlpha(T.InkDark, 0.55f);
                desc.style.marginTop = 2;
                if (!string.IsNullOrEmpty(icon)) desc.style.marginLeft = 24;
                left.Add(desc);
            }

            row.Add(left);

            if (right != null)
            {
                right.style.marginLeft = 10;
                row.Add(right);
            }

            card.Add(row);
            _settingsBody.Add(card);
            return left;
        }

        /// <summary>胶囊壳：高度与左右切片按素材给定，内容水平居中。</summary>
        private static VisualElement ChipShell(string art, float height, float sliceL, float sliceR, float padX)
        {
            var chip = new VisualElement();
            chip.style.height = height;
            chip.style.flexDirection = FlexDirection.Row;
            chip.style.alignItems = Align.Center;
            chip.style.justifyContent = Justify.Center;
            chip.style.paddingLeft = padX;
            chip.style.paddingRight = padX;
            chip.style.flexShrink = 0;
            Ui.SetSlicedBackground(chip, SettingsArt + art, sliceL, 0, sliceR, 0);
            return chip;
        }

        private static void MakeClickable(VisualElement chip, Action onClick)
        {
            chip.AddToClassList("mm-clickable");
            chip.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                onClick?.Invoke();
            });
            if (onClick == null) return;
            chip.RegisterCallback<PointerEnterEvent>(_ => chip.style.opacity = 0.85f);
            chip.RegisterCallback<PointerLeaveEvent>(_ => chip.style.opacity = 1f);
        }

        private static Label ChipText(VisualElement chip, string text, float fontSize, Color color)
        {
            var label = Ui.Text(text);
            label.style.fontSize = fontSize;
            label.style.color = color;
            CenterControlText(label, fontSize);
            chip.Add(label);
            return label;
        }

        /// <summary>
        /// Unity 默认 Label 带不对称的上下外边距（约 4.2 / 1.7），在居中的行容器里会把文字整体往下推；
        /// 另外 Noto Sans SC 字形在行盒里略偏下。这里清掉上下外边距并做一点点光学补偿，让单行按钮文字真正居中。
        /// </summary>
        private static void CenterControlText(Label label, float fontSize)
        {
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.top = -fontSize * 0.085f;
        }

        private static void AddChipIcon(VisualElement chip, string icon, float size, bool leading, float gap = 5f)
        {
            if (string.IsNullOrEmpty(icon)) return;
            var e = IconArt(SettingsArt + icon, size);
            e.style.marginLeft = leading ? 0 : gap;
            e.style.marginRight = leading ? gap : 0;
            chip.Add(e);
        }

        // ==================== 个人资料 ====================

        /// <summary>把资料刷到三处：侧栏、我的卡片、（设置页靠重画刷新）。</summary>
        private void ApplyProfile()
        {
            var profile = _settings?.Current?.profile;
            var name = string.IsNullOrWhiteSpace(profile?.displayName) ? T.AppName : profile.displayName.Trim();
            var sign = profile?.signature ?? string.Empty;

            if (_profileNameLabel != null) _profileNameLabel.text = name;
            if (_panelNameLabel != null) _panelNameLabel.text = name;
            if (_panelSignLabel != null) _panelSignLabel.text = sign;

            ApplyAvatarTo(_profileAvatar);
            ApplyAvatarTo(_panelAvatar);
        }

        /// <summary>把当前头像贴到指定元素上；没设过就回退到应用自带那张。</summary>
        private void ApplyAvatarTo(VisualElement avatar)
        {
            if (avatar == null) return;

            // 三处头像统一裁成圆形（侧栏、我的卡片、设置页缩略图）
            avatar.style.borderTopLeftRadius = 999;
            avatar.style.borderTopRightRadius = 999;
            avatar.style.borderBottomLeftRadius = 999;
            avatar.style.borderBottomRightRadius = 999;
            avatar.style.overflow = Overflow.Hidden;

            if (_avatarTexture != null)
            {
                avatar.style.backgroundImage = new StyleBackground(_avatarTexture);
                avatar.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Cover));
                return;
            }

            Ui.SetBackground(avatar, "UI/my-panel/avatar_my_circle");
        }

        /// <summary>选头像：弹图片对话框 → 复制进配置目录 → 落盘 → 全局刷新。</summary>
        private void PickAvatar()
        {
            if (_settings == null)
            {
                Notify("设置还没就绪");
                return;
            }

            var path = FilePickerFactory.Current.PickOpenFile("选择头像", "*.png;*.jpg;*.jpeg;*.webp;*.bmp");
            if (string.IsNullOrEmpty(path)) return;

            var relative = _settings.ImportAvatar(path);
            if (string.IsNullOrEmpty(relative))
            {
                Notify("这个文件不是可用的图片");
                return;
            }

            _settings.Current.profile.avatarFile = relative;
            _settings.Save();

            _avatarTexture = _settings.LoadAvatarTexture();
            ApplyProfile();
            SelectSettingsTab(_settingsTab);
            Notify("头像已更新");
        }

        /// <summary>选封面图：弹图片对话框 → 复制进配置目录 → 落盘 → 重渲染预览。</summary>
        private void PickHero()
        {
            if (_settings == null)
            {
                Notify("设置还没就绪");
                return;
            }

            var path = FilePickerFactory.Current.PickOpenFile("选择封面图", "*.png;*.jpg;*.jpeg;*.webp;*.bmp");
            if (string.IsNullOrEmpty(path)) return;

            var relative = _settings.ImportHeroImage(path);
            if (string.IsNullOrEmpty(relative))
            {
                Notify("这个文件不是可用的图片");
                return;
            }

            _settings.Current.appearance.heroFile = relative;
            _settings.Save();

            _heroTexture = _settings.LoadHeroTexture();
            if (Active != null) RenderDocument(true);
            SelectSettingsTab(_settingsTab);
            Notify("封面图已更新");
        }

        /// <summary>封面图恢复跟随皮肤。</summary>
        private void ResetHero()
        {
            if (_settings == null) return;

            _settings.Current.appearance.heroFile = "";
            _settings.Save();

            _heroTexture = null;
            if (Active != null) RenderDocument(true);
            SelectSettingsTab(_settingsTab);
            Notify("封面图已恢复跟随皮肤");
        }

        /// <summary>选窗格底图：复制进配置目录 → 落盘 → 立即覆盖根节点底图。</summary>
        private void PickWindowBg()
        {
            if (_settings == null)
            {
                Notify("设置还没就绪");
                return;
            }

            var path = FilePickerFactory.Current.PickOpenFile("选择背景图", "*.png;*.jpg;*.jpeg;*.webp;*.bmp");
            if (string.IsNullOrEmpty(path)) return;

            var relative = _settings.ImportWindowBgImage(path);
            if (string.IsNullOrEmpty(relative))
            {
                Notify("这个文件不是可用的图片");
                return;
            }

            _settings.Current.appearance.windowBgFile = relative;
            _settings.Save();

            _windowBgTexture = _settings.LoadWindowBgTexture();
            ApplyWindowBackgroundOverride();
            SelectSettingsTab(_settingsTab);
            Notify("背景图已更新");
        }

        private void ResetWindowBg()
        {
            if (_settings == null) return;

            _settings.Current.appearance.windowBgFile = "";
            _settings.Save();

            _windowBgTexture = null;
            ApplyWindowBackgroundOverride();
            SelectSettingsTab(_settingsTab);
            Notify("背景图已恢复跟随皮肤");
        }

        /// <summary>选正文区装饰图：复制进配置目录 → 落盘 → 立即替换装饰立绘。</summary>
        private void PickPaneDeco()
        {
            if (_settings == null)
            {
                Notify("设置还没就绪");
                return;
            }

            var path = FilePickerFactory.Current.PickOpenFile("选择装饰图", "*.png;*.jpg;*.jpeg;*.webp;*.bmp");
            if (string.IsNullOrEmpty(path)) return;

            var relative = _settings.ImportPaneDecoImage(path);
            if (string.IsNullOrEmpty(relative))
            {
                Notify("这个文件不是可用的图片");
                return;
            }

            _settings.Current.appearance.paneDecoFile = relative;
            _settings.Save();

            _paneDecoTexture = _settings.LoadPaneDecoTexture();
            ApplyPaneDecoTexture();
            SelectSettingsTab(_settingsTab);
            Notify("正文区装饰图已更新");
        }

        private void ResetPaneDeco()
        {
            if (_settings == null) return;

            _settings.Current.appearance.paneDecoFile = "";
            _settings.Save();

            _paneDecoTexture = null;
            ApplyPaneDecoTexture();
            SelectSettingsTab(_settingsTab);
            Notify("正文区装饰图已恢复跟随皮肤");
        }

        /// <summary>改用户名 / 签名：弹输入框，确认后落盘并刷新。</summary>
        private void EditProfileText(bool signature)
        {
            if (_settings == null) return;

            var profile = _settings.Current.profile;
            var initial = signature ? profile.signature : profile.displayName;

            ShowTextInput(
                signature ? "一句话签名" : "用户名",
                signature ? "留空则不显示" : "显示在侧栏与「我的」卡片",
                initial,
                signature ? 40 : 20,
                value =>
                {
                    if (signature) profile.signature = value;
                    else profile.displayName = value;

                    _settings.Save();
                    ApplyProfile();
                    SelectSettingsTab(_settingsTab);
                });
        }

        /// <summary>单行文本输入弹窗，复用确认弹窗那层遮罩。</summary>
        private void ShowTextInput(string title, string hint, string initial, int maxLength, Action<string> onCommit)
        {
            CloseConfirm();

            var layer = new VisualElement { name = "mm-input" };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            layer.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.34f);
            layer.style.alignItems = Align.Center;
            layer.style.justifyContent = Justify.Center;
            layer.RegisterCallback<ClickEvent>(_ => CloseConfirm());

            var card = new VisualElement();
            card.style.width = 400;
            card.style.paddingTop = 18;
            card.style.paddingBottom = 14;
            card.style.paddingLeft = 20;
            card.style.paddingRight = 20;
            card.style.backgroundColor = T.SurfaceLight;
            card.style.borderTopLeftRadius = 14;
            card.style.borderTopRightRadius = 14;
            card.style.borderBottomLeftRadius = 14;
            card.style.borderBottomRightRadius = 14;
            card.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());

            var heading = Ui.Text(title, "mm-text--strong");
            heading.style.fontSize = 16;
            heading.style.color = T.InkDark;
            heading.style.marginBottom = 3;
            card.Add(heading);

            var desc = Ui.Text(hint, "mm-text--caption");
            desc.style.fontSize = 11.5f;
            desc.style.color = ColorUtil.WithAlpha(T.InkDark, 0.5f);
            desc.style.marginBottom = 10;
            card.Add(desc);

            var field = new TextField { maxLength = maxLength, value = initial ?? string.Empty };
            field.style.marginBottom = 14;
            card.Add(field);

            var row = Ui.Row();
            row.style.justifyContent = Justify.FlexEnd;

            var cancel = new Button(() => CloseConfirm()) { text = "取消" };
            StyleDialogButton(cancel, false);
            cancel.style.marginRight = 8;
            row.Add(cancel);

            var ok = new Button(() =>
            {
                var value = field.value?.Trim() ?? string.Empty;
                CloseConfirm();
                onCommit?.Invoke(value);
            })
            { text = "确定" };
            StyleDialogButton(ok, true);
            row.Add(ok);

            card.Add(row);
            layer.Add(card);
            _root.Add(layer);
            layer.BringToFront();
            _confirmLayer = layer;

            // 直接 Enter 提交
            field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                var value = field.value?.Trim() ?? string.Empty;
                CloseConfirm();
                onCommit?.Invoke(value);
                evt.StopPropagation();
            });

            field.schedule.Execute(() => field.Focus()).ExecuteLater(30);
        }

        private void StyleDialogButton(Button button, bool primary)
        {
            button.style.height = 30;
            button.style.paddingLeft = 16;
            button.style.paddingRight = 16;
            button.style.borderTopLeftRadius = 8;
            button.style.borderTopRightRadius = 8;
            button.style.borderBottomLeftRadius = 8;
            button.style.borderBottomRightRadius = 8;
            button.style.fontSize = 12;
            button.style.backgroundColor = primary ? T.Accent : ColorUtil.WithAlpha(T.InkDark, 0.06f);
            button.style.color = primary ? Color.white : T.InkDark;
        }

        private VisualElement ChipPink(string text, Action onClick,
            string leadingIcon = null, string trailingIcon = null)
        {
            var chip = ChipShell("chip_pink", 26, 13, 13, 13);
            AddChipIcon(chip, leadingIcon, 12, leading: true);
            ChipText(chip, text, 11.5f, T.InkDark);
            AddChipIcon(chip, trailingIcon, 11, leading: false);
            MakeClickable(chip, onClick);
            return chip;
        }

        private VisualElement ChipCream(string text, Action onClick)
        {
            var chip = ChipShell("chip_cream", 28, 15, 15, 12);
            ChipText(chip, text, 11.5f, ColorUtil.WithAlpha(T.InkDark, 0.8f));
            MakeClickable(chip, onClick);
            return chip;
        }

        private VisualElement ChipGray(string text, Action onClick)
        {
            var chip = ChipShell("chip_gray", 26, 13, 13, 13);
            ChipText(chip, text, 11.5f, ColorUtil.WithAlpha(T.InkDark, 0.65f));
            MakeClickable(chip, onClick);
            return chip;
        }

        private VisualElement ChipMagenta(string text, Action onClick)
        {
            var chip = ChipShell("chip_magenta", 28, 13, 13, 14);
            ChipText(chip, text, 12, Color.white);
            MakeClickable(chip, onClick);
            return chip;
        }

        /// <summary>确定：右段是烘在素材上的星芒，文字略向左让位。</summary>
        private VisualElement ChipConfirm(string text, Action onClick)
        {
            var chip = ChipShell("btn_confirm", 34, 15, 38, 0);
            chip.style.width = 112;
            chip.style.paddingRight = 22;
            var label = ChipText(chip, text, 15, T.InkDark);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            MakeClickable(chip, onClick);
            return chip;
        }

        private VisualElement ChipCancel(string text, Action onClick)
        {
            var chip = ChipShell("btn_cancel", 34, 15, 15, 0);
            chip.style.width = 90;
            var label = ChipText(chip, text, 15, T.InkDark);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            MakeClickable(chip, onClick);
            return chip;
        }

        private VisualElement BuildFontSizeChip()
        {
            var prefs = SettingsRoot.appearance;
            VisualElement chip = null;

            void Apply(int next)
            {
                next = Mathf.Clamp(Mathf.RoundToInt(next / 10f) * 10, 80, 150);
                prefs.fontSize = next;
                _zoom = next / 100f;
                _settings?.Save();
                UpdateZoomWidgets();
                if (Active != null) RenderDocument(true);

                var label = chip?.Q<Label>();
                if (label != null) label.text = next + "%";
            }

            chip = BuildStepperChip(Mathf.Clamp(prefs.fontSize, 80, 150) + "%",
                () => Apply(prefs.fontSize - 10),
                () => Apply(prefs.fontSize + 10), 36f);
            return chip;
        }

        private void RefreshAssocStatus()
        {
            if (_assocStatusLabel == null) return;

            var status = Platform.FileAssociation.GetStatus();
            _assocStatusLabel.text = Platform.FileAssociation.Describe(status);
            _assocStatusLabel.style.color = status == Platform.FileAssociation.Status.Default
                ? T.Accent
                : ColorUtil.WithAlpha(T.InkDark, 0.6f);
        }

        private void CloseSettings()
        {
            if (_settingsLayer == null) return;
            _settingsLayer.RemoveFromHierarchy();
            _settingsLayer = null;
            _settingsBody = null;
            _settingsTabPills.Clear();
            _settingsTabRoots.Clear();
            _settingsTabLabels.Clear();
            _settingsTabSparks.Clear();
            _assocStatusLabel = null;
        }

        /// <summary>
        /// 登记 .md 关联并打开系统设置页。
        /// </summary>
        /// <summary>调试用：直接打开设置面板，截图用。</summary>
        public void DebugOpenSettings(int tab = 0)
        {
            OpenSettings();
            SelectSettingsTab(Mathf.Clamp(tab, 0, SettingsTabNames.Length - 1));
        }

        /// <summary>调试用：把当前标签改脏再触发关闭，截弹窗用。</summary>
        public void DebugCloseActiveTab()
        {
            if (Active == null) return;
            _model.SetText(_model.Text + "\n\n(未保存的改动)", coalesce: false);
            CloseTab(_activeTab);
        }

        /// <summary>调试用：<c>-denia-render-twice</c> 连续渲染两次，量缓存效果。</summary>
        public void DebugRenderTwice()
        {
            RenderDocument();
            RenderDocument();
        }

        /// <summary>调试用：<c>-denia-find [词]</c> 打开查找条并预填查询，供截图回归。</summary>
        public void DebugOpenFind(string query)
        {
            OpenFind();
            _findBar.SetQuery(query);
            RefreshFindHits(jumpToFirst: true);
        }

        private void OnModeChanged(int index)
        {
            // epub 是从压缩包生成的文本，写回去会毁掉原书 —— 锁死在阅读模式
            if (index != 0 && Document.DocumentFormats.IsEpub(_currentPath))
            {
                Notify("epub 不支持编辑");
                _modeSwitch?.Select(0, false);
                return;
            }

            _mode = index switch
            {
                1 => AppMode.Edit,
                2 => AppMode.Split,
                _ => AppMode.Read,
            };

            // 选中 class 是 Select 时才挂上的，重绑一次才能拿到白字样式
            SkinBinder.Bind(_modeSwitch, T);
            ApplyModeLayout();
            RenderDocument();

            if (_mode != AppMode.Read)
            {
                _editor?.Focus();
                _editor?.SetCursor(Math.Min(_model.Cursor, _model.Text.Length));
            }
        }

        /// <summary>侧栏开关：裸图标 + 悬停底色，不带底板（素材本身就是线稿）。</summary>
        private VisualElement SidebarToggle(string iconPath, string tip, Action onClick)
        {
            var btn = new VisualElement { pickingMode = PickingMode.Position };
            btn.style.width = 26;
            btn.style.height = 26;
            btn.style.marginRight = 4;
            btn.style.justifyContent = Justify.Center;
            btn.style.alignItems = Align.Center;
            btn.style.borderTopLeftRadius = 7;
            btn.style.borderTopRightRadius = 7;
            btn.style.borderBottomLeftRadius = 7;
            btn.style.borderBottomRightRadius = 7;
            btn.tooltip = tip;

            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.style.width = 18;
            icon.style.height = 18;
            Ui.SetBackground(icon, iconPath);
            btn.Add(icon);

            btn.RegisterCallback<ClickEvent>(_ => onClick());
            btn.RegisterCallback<PointerEnterEvent>(_ =>
                btn.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.07f));
            btn.RegisterCallback<PointerLeaveEvent>(_ => btn.style.backgroundColor = Color.clear);

            return btn;
        }

        /// <summary>
        /// 大文档提示条。UI Toolkit 的 <c>TextField</c> 每次改动都会把整篇重新排版并生成字形网格，
        /// 实测 2 万字符约 180ms/键、10 万字符约 550ms/键，已经跟不上手速；
        /// 与其让用户以为「软件卡死了」，不如在这里说清楚，并提示阅读模式不受影响。
        /// </summary>
        private void BuildLargeDocHint()
        {
            _largeHint = Ui.Row();
            _largeHint.name = "mm-large-hint";
            _largeHint.style.display = DisplayStyle.None;
            _largeHint.style.marginLeft = T.SpacingS;
            _largeHint.style.marginRight = T.SpacingS;
            _largeHint.style.marginTop = 6;
            _largeHint.style.marginBottom = 2;
            _largeHint.style.paddingLeft = T.SpacingM;
            _largeHint.style.paddingRight = T.SpacingS;
            _largeHint.style.paddingTop = 6;
            _largeHint.style.paddingBottom = 6;
            _largeHint.style.backgroundColor = ColorUtil.WithAlpha(T.Accent, 0.16f);
            _largeHint.style.borderTopLeftRadius = T.RadiusInput;
            _largeHint.style.borderTopRightRadius = T.RadiusInput;
            _largeHint.style.borderBottomLeftRadius = T.RadiusInput;
            _largeHint.style.borderBottomRightRadius = T.RadiusInput;

            _largeHintText = Ui.Text(string.Empty, "mm-text--caption");
            _largeHintText.style.flexGrow = 1;
            _largeHintText.style.whiteSpace = WhiteSpace.Normal;
            _largeHint.Add(_largeHintText);

            var dismiss = Ui.Text("知道了", "mm-text--caption");
            dismiss.tooltip = "本次运行不再提示这个文件";
            dismiss.style.marginLeft = T.SpacingS;
            dismiss.style.unityFontStyleAndWeight = FontStyle.Bold;
            dismiss.RegisterCallback<ClickEvent>(_ =>
            {
                _largeHint.style.display = DisplayStyle.None;
                _largeHintDismissed.Add(_currentPath ?? string.Empty);
            });
            _largeHint.Add(dismiss);

            _editorPane.Insert(0, _largeHint);
        }

        /// <summary>按当前文档长度与被关闭的记录，决定提示条显不显示。</summary>
        private void RefreshLargeDocHint()
        {
            if (_largeHint == null) return;

            var length = _model?.Text?.Length ?? 0;
            var show = _mode != AppMode.Read
                       && length > LargeDocHintThreshold
                       && !_largeHintDismissed.Contains(_currentPath ?? string.Empty);

            _largeHint.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            if (_largeHintLength == length) return;   // 长度没变就不用重排这段文字

            _largeHintLength = length;
            _largeHintText.text = $"本文档较大（{length:N0} 字符），打字可能跟不上手；阅读模式不受影响。";
        }

        /// <summary>查找条：贴在编辑区上方，Ctrl+F 打开。</summary>
        private void BuildFindBar()
        {
            _findBar = new EditorUI.FindReplaceBar();
            _findBar.Bind(T.BgCover, ColorUtil.WithAlpha(T.InkDark, 0.82f),
                ColorUtil.WithAlpha(T.InkDark, 0.18f), T.Caption, T.StrokeHair);
            // 边打边算命中，但**不跳转**：跳转要让编辑器 SelectRange 抢焦点（它靠聚焦把命中
            // 滚进视口），每敲一个字抢一次焦点，输入法的合成会被反复打断，中文就再也打不进去。
            // 跳转交给 Enter / Shift+Enter 和 ‹ › 按钮。
            _findBar.QueryChanged += _ =>
            {
                _editor.HideHitBand();   // 查询词变了，上一次命中的位置不再可信
                RefreshFindHits(jumpToFirst: false);
            };
            _findBar.OptionsChanged += () => RefreshFindHits(jumpToFirst: false);
            _findBar.NavigateRequested += (start, length) =>
            {
                // 先选中：命中段落进入选区（顺手可复制/接着改）
                _editor.SelectRange(start, length);
                _findBar.SetCurrent(start);

                // 再亮位置并滚过去：编辑器外面是外层 ScrollView，
                // TextField 自己「聚焦即滚到光标」在这里不管用，得自己驱动
                RevealHit(start, length);

                // SelectRange 会把焦点丢给正文，跳完立刻还给输入框
                _findBar.RefocusQuery();
            };
            _findBar.Closed += () =>
            {
                _editor.HideHitBand();
                _editor.Focus();
                _editor.SetCursor(_model.Cursor);
            };

            _editorPane.Insert(0, _findBar);
        }

        /// <summary>Ctrl+F：阅读模式下先切到编辑，否则查找条没地方显示。</summary>
        private void OpenFind()
        {
            if (_mode == AppMode.Read) _modeSwitch?.Select(1);

            _findBar.Open();
            RefreshFindHits(jumpToFirst: true);
        }

        private void RefreshFindHits(bool jumpToFirst)
        {
            if (_findBar == null) return;
            var hits = EditorUI.FindMatcher.FindAll(_editor.Text, _findBar.Query, _findBar.CaseSensitive);
            _findBar.SetHits(hits, _findBar.Query.Length, jumpToFirst);
            if (hits.Count == 0) _editor.HideHitBand();   // 没命中就把提示带收掉
        }

        /// <summary>
        /// 把编辑器的外层 ScrollView 滚到指定内容位置（命中行偏上一点，留出上下文）。
        /// 位置由 <see cref="EditorUI.MarkdownEditor.RevealRange"/> 按实际排版算出来。
        /// </summary>
        private void ScrollEditorToContentY(float contentY)
        {
            if (_editorScroll == null || contentY < 0f) return;

            var viewH = _editorScroll.contentViewport.layout.height;
            if (!(viewH > 0f)) return;

            var contentH = _editor.layout.height;
            var max = Mathf.Max(0f, contentH - viewH);
            var target = Mathf.Clamp(contentY - viewH * 0.35f, 0f, max);
            _editorScroll.scrollOffset = new Vector2(0f, target);
        }

        /// <summary>命中位置高亮 + 滚动到可见处。</summary>
        private void RevealHit(int start, int length, int attempt = 0)
        {
            var color = ColorUtil.WithAlpha(T.Accent, 0.26f);
            var y = _editor.RevealRange(start, length, color);
            if (y >= 0f)
            {
                ScrollEditorToContentY(y);
                return;
            }

            // 刚启动、或刚从阅读模式切到编辑时排版还没跑完，算不出位置：隔一帧再来
            if (attempt >= 3) return;
            _root.schedule.Execute(() => RevealHit(start, length, attempt + 1)).ExecuteLater(60);
        }

        private void BuildToolbar()
        {
            var bar = Ui.Row("mm-toolbar");
            bar.style.height = 42;
            bar.style.minHeight = 42;
            bar.style.flexShrink = 0;
            bar.style.paddingLeft = T.SpacingL;
            bar.style.paddingRight = T.SpacingL;

            void Group(params (string glyph, string tip, MarkdownFormat fmt)[] items)
            {
                foreach (var (glyph, tip, fmt) in items)
                {
                    var captured = fmt;
                    var b = Ui.ImageButton("UI/editor/btn_square_outlined", "UI/editor/glyph_" + glyph,
                        30, 30, 16, tip, () => ApplyFormat(captured));
                    b.style.marginRight = 6;
                    bar.Add(b);
                }

                var sep = new VisualElement();
                sep.style.width = 1;
                sep.style.height = 18;
                sep.style.marginLeft = 6;
                sep.style.marginRight = 12;
                sep.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.18f);
                bar.Add(sep);
            }

            Group(("bold", "加粗", MarkdownFormat.Bold),
                  ("italic", "斜体", MarkdownFormat.Italic),
                  ("lines", "高亮", MarkdownFormat.Highlight),
                  ("strikethrough", "删除线", MarkdownFormat.Strike),
                  ("code", "行内代码", MarkdownFormat.InlineCode));

            Group(("h1", "一级标题", MarkdownFormat.Heading1),
                  ("bullet", "无序列表", MarkdownFormat.BulletList),
                  ("ordered_list", "有序列表", MarkdownFormat.OrderedList),
                  ("quote", "引用", MarkdownFormat.Quote));

            Group(("link", "插入链接", MarkdownFormat.Link),
                  ("image", "插入图片", MarkdownFormat.Image),
                  ("table", "插入表格", MarkdownFormat.Table),
                  ("hr", "分割线", MarkdownFormat.Divider));

            bar.Add(Ui.Spacer());

            // 缩放唱片：侧栏按钮左边。点开是唱片面板，转唱片调字号
            _zoomButton = Ui.ImageButton("UI/zoom/icon_record", null, 26f, 26f, 0f,
                "缩放（转唱片调字号）", ToggleZoomPopup);
            _zoomButton.style.marginRight = T.SpacingS;
            bar.Add(_zoomButton);

            // 左右侧栏开关（T2-04 / T2-05）：素材是线稿图标，不要底板
            bar.Add(SidebarToggle("UI/menu/icon_sidebar_left", "切换左栏（Ctrl+Shift+[）",
                () => ToggleBar(_leftBar)));
            var rightToggle = SidebarToggle("UI/menu/icon_sidebar_right", "切换右栏（Ctrl+Shift+]）",
                () => ToggleBar(_rightBar));
            rightToggle.style.marginRight = T.SpacingS;
            bar.Add(rightToggle);

            _modeSwitch = new Ui.SegmentedControl();
            _modeSwitch.AddSegment("阅读", "UI/editor/label_read_active", "UI/editor/label_read_active_white");
            _modeSwitch.AddSegment("编辑", "UI/editor/label_edit", "UI/editor/label_edit_white");
            _modeSwitch.AddSegment("分栏", "UI/editor/label_split", "UI/editor/label_split_white");

            // 容器底与选中胶囊都换成素材；胶囊尺寸跟着选中项走，所以用 Contain 自适应
            // 分段容器要跟着内容宽度走，等比缩放会短于内容、把最后一项切掉
            // 容器底图不用素材：btn_split_toggle 铺上去会在分段项之间渲染出一条
            // 3px 的竖条（对照实验确认过，去掉即消失），而容器本身的白底 + 细描边
            // 已经由 SkinBinder.ApplySegment 画好，视觉上不需要这张图。
            Ui.SetBackground(_modeSwitch.Indicator, "UI/editor/btn_pill_active");
            _modeSwitch.SelectionChanged += OnModeChanged;
            _modeSwitch.Select(0, false);
            bar.Add(_modeSwitch);

            _root.Add(bar);

            // 面板开着时，点到唱片/面板以外就收起（按钮自己负责开关，跳过它）
            _root.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (!ZoomPopupOpen) return;

                var target = evt.target as VisualElement;
                if (IsInside(target, _zoomPopup) || IsInside(target, _zoomButton)) return;
                CloseZoomPopup();
            }, TrickleDown.TrickleDown);
        }

        /// <summary>应用格式：自动切到编辑模式并聚焦，避免「点了没反应」。</summary>
        private void ApplyFormat(MarkdownFormat format)
        {
            if (_mode == AppMode.Read)
            {
                _modeSwitch?.Select(1);
                _mode = AppMode.Edit;
                ApplyModeLayout();
                RenderDocument();
            }

            _editor.Focus();
            _editor.ApplyFormat(format);
        }

        // ==================== 主体 ====================

        private void BuildBody()
        {
            var body = Ui.Row();
            body.style.flexGrow = 1;
            body.style.alignItems = Align.Stretch;
            body.style.minHeight = 0;

            _leftBar = BuildLeftSidebar();
            body.Add(_leftBar);
            body.Add(BuildCenter());
            _rightBar = BuildRightSidebar();
            body.Add(_rightBar);

            _root.Add(body);

            // 预览滚动条覆盖层要盖在右栏之上（立绘贴在栏边时由它压住），
            // 但它是建中间区时挂到 _root 的、早于 body，这里再挂一次把它移到最上
            if (_scrollOverlay != null) _root.Add(_scrollOverlay);

            // 窄屏（<900px）时右栏收起、左栏改浮层（T2-01）
            _root.RegisterCallback<GeometryChangedEvent>(_ => ApplyResponsive());

            // 浮层状态下点内容区收起左栏
            _centerHost?.RegisterCallback<PointerDownEvent>(_ =>
            {
                if (_narrow && _leftBar.style.display.value == DisplayStyle.Flex)
                    _leftBar.style.display = DisplayStyle.None;
            });
        }

        /// <summary>
        /// 响应式：宽度 < 900 时右栏收起、左栏变成覆盖在内容上的抽屉。
        /// 桌面端最小宽度是 1280，正常用不到；分屏/小屏笔记本才触发。
        /// </summary>
        private void ApplyResponsive()
        {
            var width = _root.resolvedStyle.width;
            if (width <= 0) return;

            var narrow = width < 900;
            if (narrow == _narrow) return;
            _narrow = narrow;

            if (_leftBar == null || _rightBar == null) return;

            if (narrow)
            {
                _rightBar.style.display = DisplayStyle.None;
                _leftBar.style.display = DisplayStyle.None;
                _leftBar.style.position = Position.Absolute;
                _leftBar.style.left = 0;
                _leftBar.style.top = 0;
                _leftBar.style.bottom = 0;
            }
            else
            {
                _rightBar.style.display = DisplayStyle.Flex;
                _leftBar.style.display = DisplayStyle.Flex;
                _leftBar.style.position = Position.Relative;
                _leftBar.style.left = StyleKeyword.Null;
                _leftBar.style.top = StyleKeyword.Null;
                _leftBar.style.bottom = StyleKeyword.Null;
            }

            SecureLog.Info($"[Layout] 宽度 {width:F0} → {(narrow ? "窄屏" : "三栏")}");
        }

        private VisualElement BuildLeftSidebar()
        {
            var side = Ui.Column("mm-sidebar", "mm-sidebar--left");
            side.style.width = _leftWidth;
            side.style.minWidth = _leftWidth;
            side.style.flexShrink = 0;
            side.style.position = Position.Relative;
            side.style.paddingLeft = T.SpacingM;
            side.style.paddingRight = T.SpacingM;
            side.style.paddingTop = T.SpacingM;

            side.Add(SidebarOverlay());

            var search = new Ui.SearchBox("搜索文档", FilterFileList);
            search.style.marginBottom = T.SpacingM;
            side.Add(search);

            // 列表区滚动：文档堆多以后原来会直接顶出栏底，最后几条只剩半行字。
            // 搜索框与底部资料位固定在两头，只让中间的列表滚。
            _leftScroll = new ScrollView(ScrollViewMode.Vertical);
            _leftScroll.AddToClassList("mm-scroll");
            _leftScroll.style.flexGrow = 1;
            // 弹性项必须能被压到视口高度，否则它按内容长高 = 永远没有可滚动余量
            _leftScroll.style.minHeight = 0;

            _leftScrollHost = Ui.Column();
            _leftScrollHost.style.flexShrink = 0;
            _leftScroll.Add(_leftScrollHost);
            side.Add(_leftScroll);

            var recentFold = new Ui.Fold("最近打开", true, Ui.FolderIcon());
            _recentHost = Ui.Column();
            recentFold.Body.Add(_recentHost);
            _leftScrollHost.Add(recentFold);

            var dirFold = new Ui.Fold("当前目录");
            _fileListHost = Ui.Column();
            dirFold.Body.Add(_fileListHost);
            _leftScrollHost.Add(dirFold);

            var favFold = new Ui.Fold("收藏");
            _leftScrollHost.Add(favFold);

            // 滚轮：UITK 自己派发会命中过期缓存（大纲那段踩过），在根层按指针位置定向驱动
            _root.RegisterCallback<WheelEvent>(OnLeftBarWheel, TrickleDown.TrickleDown);

            side.Add(BuildProfile());
            side.Add(LeftResizeHandle(side));
            return side;
        }

        /// <summary>
        /// 左栏右缘的拖拽条：抓取指针后按位移改宽度，夹在 200–420 之间。
        /// 手柄挂在栏外 3px，命中区 6px，太窄不好抓、太宽会挡住内容。
        /// </summary>
        private VisualElement LeftResizeHandle(VisualElement side)
        {
            var handle = new VisualElement { name = "left-resize" };
            handle.style.position = Position.Absolute;
            handle.style.right = -3;
            handle.style.top = 0;
            handle.style.bottom = 0;
            handle.style.width = 6;
            handle.pickingMode = PickingMode.Position;

            var dragging = false;
            var startX = 0f;
            var startWidth = 0f;

            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                dragging = true;
                startX = evt.position.x;
                startWidth = side.resolvedStyle.width;
                handle.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });

            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!dragging) return;

                var width = Mathf.Clamp(startWidth + (evt.position.x - startX), LeftBarMin, LeftBarMax);
                _leftWidth = width;
                side.style.width = width;
                side.style.minWidth = width;
            });

            void End(PointerUpEvent evt)
            {
                if (!dragging) return;
                dragging = false;
                handle.ReleasePointer(evt.pointerId);
            }

            handle.RegisterCallback<PointerUpEvent>(End);
            handle.RegisterCallback<PointerCaptureOutEvent>(_ => dragging = false);

            // 悬停给一条可见的细线，否则用户不知道这里能拖
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.style.position = Position.Absolute;
            line.style.left = 2;
            line.style.top = 0;
            line.style.bottom = 0;
            line.style.width = 2;
            line.style.backgroundColor = Color.clear;
            handle.Add(line);

            handle.RegisterCallback<PointerEnterEvent>(_ =>
                line.style.backgroundColor = ColorUtil.WithAlpha(T.Accent, 0.45f));
            handle.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (!dragging) line.style.backgroundColor = Color.clear;
            });

            return handle;
        }

        /// <summary>侧栏底图上的蒙版，铺满且不拦截点击。</summary>
        private static VisualElement SidebarOverlay()
        {
            var overlay = new VisualElement();
            overlay.AddToClassList("mm-sidebar__overlay");
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.top = 0;
            overlay.style.right = 0;
            overlay.style.bottom = 0;
            overlay.pickingMode = PickingMode.Ignore;
            return overlay;
        }

        private VisualElement BuildProfile()
        {
            var row = Ui.Row();
            row.style.paddingTop = T.SpacingS;
            row.style.paddingBottom = T.SpacingM;

            var avatar = new VisualElement();
            avatar.AddToClassList("mm-avatar");
            avatar.style.width = 34;
            avatar.style.height = 34;
            avatar.style.flexShrink = 0;
            avatar.style.marginRight = T.SpacingS;
            row.Add(avatar);
            _profileAvatar = avatar;

            var texts = Ui.Column();
            texts.style.justifyContent = Justify.Center;

            // 名字用真正的 Bold 字面（NotoSansSC-Bold）；FontStyle.Bold 在没有粗体面的
            // 字体上不生效，只会渲染成常规体
            _profileNameLabel = Ui.Text(T.AppName, "mm-profile__name");
            texts.Add(_profileNameLabel);
            texts.Add(Ui.Text(T.VersionLabel, "mm-profile__version"));

            row.Add(texts);

            // 点击头像 / 名字 → 从底部升起「我的」卡片
            _profileRow = row;
            row.pickingMode = PickingMode.Position;
            row.RegisterCallback<ClickEvent>(_ => ToggleMyPanel());
            return row;
        }

        /// <summary>
        /// 「我的」卡片：贴着左下角用户块从底部升起。
        /// 素材：panel_my_with_shadow 作底（自带标题条与投影），
        /// 标题、用户名、版本号、两个按钮都是切好的图片。
        /// </summary>
        private void ToggleMyPanel()
        {
            if (_myPanel != null)
            {
                CloseMyPanel();
                return;
            }

            if (_profileRow == null) return;

            var host = _root;
            var card = new VisualElement { name = "mm-my-panel" };
            card.style.position = Position.Absolute;
            card.style.width = 264;
            card.style.height = 150;
            Ui.SetBackground(card, "UI/my-panel/panel_my_with_shadow", stretch: true);

            // 标题「我的」已经烘在 panel_my_with_shadow 的标题条里，不要再叠 label_my，
            // 否则会和底图上的字重影。标题条占素材高度的 18%（分隔线在 85/474）。

            // 头像 + 名字 / 版本
            var body = Ui.Row();
            body.style.position = Position.Absolute;
            body.style.left = 16;
            body.style.right = 16;
            body.style.top = 31;
            body.style.height = 62;
            body.style.alignItems = Align.Center;

            var avatar = new VisualElement { pickingMode = PickingMode.Ignore };
            avatar.style.width = 54;
            avatar.style.height = 54;
            avatar.style.flexShrink = 0;
            avatar.style.marginRight = 12;
            Ui.SetBackground(avatar, "UI/my-panel/avatar_my_circle");
            body.Add(avatar);
            _panelAvatar = avatar;

            var texts = Ui.Column();
            texts.style.justifyContent = Justify.Center;

            // 用户名原来是烘死在 label_username 图里的，改不了；
            // 换成真文字才能跟着设置走
            _panelNameLabel = Ui.Text(T.AppName, "mm-profile__name");
            texts.Add(_panelNameLabel);

            _panelSignLabel = Ui.Text(string.Empty, "mm-profile__version");
            _panelSignLabel.style.marginTop = 2;
            _panelSignLabel.style.whiteSpace = WhiteSpace.NoWrap;
            _panelSignLabel.style.overflow = Overflow.Hidden;
            _panelSignLabel.style.textOverflow = TextOverflow.Ellipsis;
            texts.Add(_panelSignLabel);

            body.Add(texts);

            card.Add(body);

            // 两个胶囊按钮：素材本身已含图标 + 文字
            var actions = Ui.Row();
            actions.style.position = Position.Absolute;
            actions.style.left = 16;
            actions.style.right = 16;
            actions.style.bottom = 17;
            actions.style.height = 22;

            var settings = Ui.ImageButton("UI/my-panel/btn_settings_full", null, 110, 22, 0,
                "设置", () => { CloseMyPanel(); OpenSettings(); });
            settings.style.marginRight = 8;
            actions.Add(settings);

            // 「收起窗口」收起的是这张「我的」卡片，不是最小化整个程序
            var collapse = Ui.ImageButton("UI/my-panel/btn_collapse_full", null, 110, 22, 0,
                "收起窗口", CloseMyPanel);
            actions.Add(collapse);

            card.Add(actions);

            // 浮层：点外部关闭
            var overlay = new VisualElement { name = "mm-my-overlay" };
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.right = 0;
            overlay.style.top = 0;
            overlay.style.bottom = 0;
            overlay.Add(card);

            void Dismiss(PointerDownEvent evt)
            {
                if (card.worldBound.Contains(evt.position)) return;
                CloseMyPanel();
            }

            overlay.RegisterCallback<PointerDownEvent>(Dismiss);
            host.Add(overlay);
            _myPanel = overlay;

            // 卡片是懒建的，错过了 Build 时那次 SkinBinder.Bind(_root)，
            // 名字的粗体字面要靠它才生效，所以这里补绑一次
            SkinBinder.Bind(card, T);

            // 标签刚创建完，把当前资料填进去
            ApplyProfile();

            // 落位：贴在用户块上方，越界时往回收
            void Place()
            {
                var pb = _profileRow.worldBound;
                var hb = host.worldBound;
                if (pb.height <= 0) return;

                var left = pb.x - hb.x;
                var maxLeft = hb.width - card.style.width.value.value - 8;
                card.style.left = Mathf.Max(8, Mathf.Min(left, maxLeft));
                card.style.bottom = (hb.yMax - pb.yMin) + 10;
            }

            Place();
            card.RegisterCallback<GeometryChangedEvent>(_ => Place());

            // 从下方升起 + 淡入（减少动效时直接出现）
            if (ReduceMotion)
            {
                card.style.translate = new Translate(0, 0);
                card.style.opacity = 1;
                return;
            }

            card.style.transitionProperty = new System.Collections.Generic.List<StylePropertyName>
            {
                new StylePropertyName("translate"), new StylePropertyName("opacity"),
            };
            card.style.transitionDuration = new System.Collections.Generic.List<TimeValue>
            {
                new TimeValue(190, TimeUnit.Millisecond), new TimeValue(190, TimeUnit.Millisecond),
            };
            card.style.translate = new Translate(0, 14);
            card.style.opacity = 0;
            card.schedule.Execute(() =>
            {
                card.style.translate = new Translate(0, 0);
                card.style.opacity = 1;
            }).ExecuteLater(20);
        }

        private void CloseMyPanel()
        {
            var panel = _myPanel;
            if (panel == null) return;

            // 先置空，避免动画期间重复点击又叠一层
            _myPanel = null;

            var card = panel.Q("mm-my-panel");
            if (card == null)
            {
                panel.RemoveFromHierarchy();
                return;
            }

            // 与升起对称：往下落 + 淡出，动画结束再摘掉（减少动效时直接摘掉）
            if (ReduceMotion)
            {
                panel.RemoveFromHierarchy();
                return;
            }

            card.style.transitionProperty = new System.Collections.Generic.List<StylePropertyName>
            {
                new StylePropertyName("translate"), new StylePropertyName("opacity"),
            };
            card.style.transitionDuration = new System.Collections.Generic.List<TimeValue>
            {
                new TimeValue(140, TimeUnit.Millisecond), new TimeValue(140, TimeUnit.Millisecond),
            };
            card.style.translate = new Translate(0, 14);
            card.style.opacity = 0;

            panel.schedule.Execute(() => panel.RemoveFromHierarchy()).ExecuteLater(150);
        }

        /// <summary>按高度等比铺一张贴图的小元素（面板里的标题/文字）。</summary>
        private static VisualElement PanelImage(string path, float height)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.height = height;
            e.style.width = height * Ui.TextureAspect(path);
            e.style.flexShrink = 0;
            Ui.SetBackground(e, path);
            return e;
        }

        // 正文区装饰立绘：图片高度相对正文区的倍数、整体不透明度
        private const float PaneArtHeightScale = 1.35f;
        private const float PaneArtOpacity = 0.2f;

        /// <summary>按阅读进度把立绘从上沿平移到下沿（只平移，不缩放）。</summary>
        private void UpdatePaneArtOffset()
        {
            if (_paneArtBox == null || _paneArtImage == null || _previewScroll == null) return;

            var boxH = _paneArtBox.layout.height;
            var paneW = (_paneArtBox.parent as VisualElement)?.layout.width ?? 0f;
            if (boxH <= 0f || paneW <= 0f) return;

            // 外框与正文区等高，宽度取图片比例（不横向裁剪，也不超出正文区）；
            // 图片比外框高出的部分就是可平移的行程，头部从头栏下方自然滑出
            var imgH = boxH * PaneArtHeightScale;
            var imgW = imgH * _paneArtAspect;
            if (imgW > paneW)
            {
                imgW = paneW;
                imgH = imgW / _paneArtAspect;
            }
            var travel = Mathf.Max(0f, imgH - boxH);

            var viewH = _previewScroll.contentViewport.layout.height;
            var contentH = _content.layout.height;
            var max = Mathf.Max(0f, contentH - viewH);
            var progress = max <= 0f ? 0f : Mathf.Clamp01(_previewScroll.scrollOffset.y / max);

            _paneArtBox.style.width = imgW;
            _paneArtImage.style.width = imgW;
            _paneArtImage.style.height = imgH;
            _paneArtImage.style.left = 0;
            _paneArtImage.style.top = -progress * travel;
        }

        private VisualElement BuildCenter()
        {
            var center = Ui.Column("mm-main");
            center.style.flexGrow = 1;
            center.style.flexShrink = 1;
            center.style.minWidth = 0;

            // 正文区装饰立绘：先于内容加入，画在正文区底色之上、文字之下。
            // 外框贴右、与正文区等高（宽度在 UpdatePaneArtOffset 里按图片比例定），
            // 图片比外框高出的部分随阅读进度从上沿平移到下沿——
            // 开头只看得到上半身，读到 100% 时下半身完整露出，头部从头栏下方滑出
            var artBox = new VisualElement { pickingMode = PickingMode.Ignore };
            artBox.style.position = Position.Absolute;
            artBox.style.right = 0;
            artBox.style.top = 0;
            artBox.style.bottom = 0;
            artBox.style.overflow = Overflow.Hidden;
            artBox.style.opacity = PaneArtOpacity;

            var artImage = new VisualElement { pickingMode = PickingMode.Ignore };
            artImage.style.position = Position.Absolute;
            artBox.Add(artImage);
            center.Add(artBox);

            _paneArtBox = artBox;
            _paneArtImage = artImage;
            ApplyPaneDecoTexture();
            artBox.RegisterCallback<GeometryChangedEvent>(_ => UpdatePaneArtOffset());

            _centerHost = Ui.Column();
            _centerHost.style.flexGrow = 1;
            _centerHost.style.minHeight = 0;
            center.Add(_centerHost);

            // 阅读预览：外面包一层宿主，滚动条覆盖层挂在宿主上。
            // 关键：ScrollView.Add() 会把元素放进 contentContainer（随内容滚动），
            // 那样滚动条会被拉成内容总高、并且跟着内容滚走 —— 必须挂在宿主上。
            _previewHost = Ui.Column();
            _previewHost.style.flexGrow = 1;
            _previewHost.style.minWidth = 0;
            _previewHost.style.minHeight = 0;

            _previewScroll = new ScrollView(ScrollViewMode.Vertical);
            _previewScroll.AddToClassList("mm-scroll");
            _previewScroll.style.flexGrow = 1;
            _previewScroll.verticalScroller.valueChanged += _ =>
            {
                UpdateProgress();
                UpdateProgressMilestones();
                UpdateOutlineActive();
                UpdatePaneArtOffset();
            };

            // 首次布局完成时视口才有真实高度，靠事件而不是定时器补这一次
            _previewScroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                UpdateOutlineActive();
                ApplyPageImageCap();
            });
            _previewHost.Add(_previewScroll);

            _content = Ui.Column();
            _content.style.flexGrow = 1;
            _content.style.paddingLeft = 72;
            _content.style.paddingRight = 72;
            _previewScroll.Add(_content);
            _content.RegisterCallback<GeometryChangedEvent>(_ => UpdatePaneArtOffset());
            BuildScrollOverlay();

            // 阅读模式的文本右选 + 右键菜单（复制等）
            _previewHost.RegisterCallback<PointerDownEvent>(OnPreviewPointerDown, TrickleDown.TrickleDown);
            _previewHost.RegisterCallback<PointerMoveEvent>(OnPreviewPointerMove, TrickleDown.TrickleDown);
            _previewHost.RegisterCallback<PointerUpEvent>(OnPreviewPointerUp, TrickleDown.TrickleDown);

            // 编辑器（只创建一次，切换模式时搬来搬去，避免丢失光标与撤销栈）
            _editorPane = Ui.Column();
            _editorPane.style.flexGrow = 1;
            _editorPane.style.minWidth = 0;

            _editor = new MarkdownEditor();
            _editor.TextChanged += OnEditorTextChanged;
            // 行号槽与当前行高亮的配色：EditorUI 不依赖 Theme，颜色由壳层按皮肤令牌传进去
            _editor.SetChrome(
                ColorUtil.WithAlpha(T.InkDark, 0.42f),
                ColorUtil.WithAlpha(T.InkDark, 0.12f),
                ColorUtil.WithAlpha(T.Accent, 0.17f));

            // 编辑器自己不带滚动容器，包一层与阅读模式相同的 ScrollView
            _editorScroll = new ScrollView(ScrollViewMode.Vertical);
            _editorScroll.AddToClassList("mm-scroll");
            // 原生滚动条由自绘覆盖层代替（与阅读模式一致）
            _editorScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _editorScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _editorScroll.style.flexGrow = 1;
            _editorScroll.Add(_editor);
            _editorPane.Add(_editorScroll);
            BuildEditorScrollOverlay();

            // 聚焦时不要整篇选中：右键与格式化都会因它把选区顶掉
            if (_editor.Field?.textSelection != null) _editor.Field.textSelection.selectAllOnFocus = false;

            // ---- Tab 键：插空格而不是切焦点 ----
            // UITK 的 Tab 焦点导航可能在事件派发前就发生，单靠编辑器的回调不够稳：
            // 在根层拦截（祖先必然先于目标收到 TrickleDown），并用「上一帧编辑器是否持焦」
            // 做闸门，避免吞掉按钮/弹窗里的正常 Tab 导航。
            _editor.Field.schedule.Execute(() =>
            {
                var focused = _root.panel?.focusController?.focusedElement;
                _editorHadFocus = focused != null &&
                                  (focused == _editor.Field || _editor.Field.Contains(focused as VisualElement));
            }).Every(16);

            _root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Tab || evt.shiftKey || evt.ctrlKey || evt.altKey) return;
                if (!_editorHadFocus || _editor == null || _editor.TabSpaces <= 0) return;

                evt.StopPropagation();
                evt.PreventDefault();

                var caret = _editor.InsertTabSpaces();
                if (caret < 0) return;

                // 若焦点导航已经抢先切走，下一帧把焦点与光标抢回来
                _root.schedule.Execute(() =>
                {
                    _editor.Field.Focus();
                    _editor.SetCursor(caret);
                }).ExecuteLater(0);
            }, TrickleDown.TrickleDown);

            // 编辑模式下的右键菜单（与阅读模式同一套美术）
            _editorPane.RegisterCallback<PointerDownEvent>(OnEditorPointerDown, TrickleDown.TrickleDown);

            // 自己接管滚轮：文本框会把滚轮事件带走（分栏模式下甚至落到预览），
            // 这里按编辑器内容高度直接驱动 _editorScroll
            // 自己接管滚轮：UITK 的滚轮目标可能命中缓存过期（分栏下偶发落到预览）。
            // 按「最后鼠标位置」判断指针是否在编辑器栏内，在根层拦截，定向滚动
            _root.RegisterCallback<PointerMoveEvent>(e => _lastPointerPanelPos = e.position, TrickleDown.TrickleDown);
            _root.RegisterCallback<WheelEvent>(evt =>
            {
                if (_mode == AppMode.Read || _editorPane.parent == null) return;
                if (!_editorPane.worldBound.Contains(_lastPointerPanelPos)) return;

                var viewH = _editorScroll.contentViewport.layout.height;
                var contentH = _editor.layout.height;
                var max = Mathf.Max(0f, contentH - viewH);
                if (max <= 0.1f) return;

                // UITK 的 delta.y 向下为正，与 scrollOffset 同向
                var y = Mathf.Clamp(_editorScroll.scrollOffset.y + evt.delta.y * 20f, 0f, max);
                _editorScroll.scrollOffset = new Vector2(0f, y);
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);

            // 整页翻页：滚轮在预览区里被接管，改走翻页
            _root.RegisterCallback<WheelEvent>(OnPreviewWheel, TrickleDown.TrickleDown);

            BuildLargeDocHint();
            BuildFindBar();

            ApplyModeLayout();
            return center;
        }

        /// <summary>
        /// 自绘滚动条覆盖层：轨道/滑块/分隔线颜色取自 scrollbar 美术素材中心像素，
        /// 几何用代码胶囊绘制（原生 Scroller 的九宫格贴图与内边距不可控）。
        /// </summary>
        private static (VisualElement overlay, VisualElement track, VisualElement thumb) CreateScrollbarVisual(VisualElement host)
        {
            var trackColor = Theme.SkinBinder.SampleCenter("UI/scrollbar_track", ColorUtil.Parse("#E4E6EA", Color.gray));
            var thumbColor = Theme.SkinBinder.SampleCenter("UI/scrollbar_thumb", ColorUtil.Parse("#9599A1", Color.gray));
            var dividerColor = Theme.SkinBinder.SampleCenter("UI/scrollbar_divider", ColorUtil.Parse("#424C53", Color.gray));

            var overlay = new VisualElement { name = "mm-scroll-overlay", pickingMode = PickingMode.Ignore };
            overlay.style.position = Position.Absolute;
            overlay.style.right = 0;
            overlay.style.top = 0;
            overlay.style.bottom = 0;
            overlay.style.width = 12;

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.position = Position.Absolute;
            track.style.left = 0;
            track.style.top = 0;
            track.style.bottom = 0;
            track.style.width = 10;
            track.style.backgroundColor = trackColor;
            track.style.borderTopLeftRadius = 5;
            track.style.borderTopRightRadius = 5;
            track.style.borderBottomLeftRadius = 5;
            track.style.borderBottomRightRadius = 5;
            overlay.Add(track);

            var divider = new VisualElement { pickingMode = PickingMode.Ignore };
            divider.style.position = Position.Absolute;
            divider.style.left = 10;
            divider.style.top = 0;
            divider.style.bottom = 0;
            divider.style.width = 2;
            divider.style.backgroundColor = dividerColor;
            overlay.Add(divider);

            var thumb = new VisualElement();
            thumb.style.position = Position.Absolute;
            thumb.style.left = 1;
            thumb.style.width = 8;
            thumb.style.top = 0;
            thumb.style.height = 24;
            thumb.style.backgroundColor = thumbColor;
            thumb.style.borderTopLeftRadius = 4;
            thumb.style.borderTopRightRadius = 4;
            thumb.style.borderBottomLeftRadius = 4;
            thumb.style.borderBottomRightRadius = 4;
            overlay.Add(thumb);

            host.Add(overlay);
            return (overlay, track, thumb);
        }

        private void BuildEditorScrollOverlay()
        {
            var (_, track, thumb) = CreateScrollbarVisual(_editorPane);
            _editorScrollTrack = track;
            _editorScrollThumb = thumb;

            var dragging = false;
            var dragStartY = 0f;
            var dragStartTop = 0f;

            thumb.RegisterCallback<PointerDownEvent>(e =>
            {
                dragging = true;
                dragStartY = e.position.y;
                dragStartTop = thumb.layout.y;
                thumb.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            thumb.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragging || !thumb.HasPointerCapture(e.pointerId)) return;

                var trackH = _editorPane.layout.height;
                var range = trackH - thumb.layout.height;
                if (range <= 0) return;

                var top = Mathf.Clamp(dragStartTop + (e.position.y - dragStartY), 0, range);
                SetEditorScrollRatio(top / range);
            });
            thumb.RegisterCallback<PointerUpEvent>(e =>
            {
                dragging = false;
                thumb.ReleasePointer(e.pointerId);
            });

            _editorScroll.verticalScroller.valueChanged += _ => UpdateEditorScrollbar();
            _editorScroll.RegisterCallback<GeometryChangedEvent>(_ => UpdateEditorScrollbar());
            _editor.RegisterCallback<GeometryChangedEvent>(_ => UpdateEditorScrollbar());

            _root.schedule.Execute(() =>
            {
                var y = _editorScroll.scrollOffset.y;
                if (Mathf.Approximately(y, _lastEditorScrollY)) return;
                _lastEditorScrollY = y;
                UpdateEditorScrollbar();
            }).Every(1);   // 每帧补一批：40 块/16ms 时 1MB 要 5 秒才补完
        }

        private void SetEditorScrollRatio(float ratio)
        {
            var viewH = _editorScroll.contentViewport.layout.height;
            var contentH = _editor.layout.height;
            var max = Mathf.Max(0, contentH - viewH);
            _editorScroll.scrollOffset = new Vector2(_editorScroll.scrollOffset.x, max * ratio);
        }

        private void UpdateEditorScrollbar()
        {
            if (_editorScrollTrack == null || _editorScrollThumb == null) return;

            var viewH = _editorScroll.contentViewport.layout.height;
            if (!(viewH > 0f)) viewH = _editorScroll.layout.height;
            var contentH = _editor.layout.height;

            var trackH = _editorPane.layout.height;
            if (!(trackH > 0f)) trackH = viewH;

            var valid = trackH > 0f && viewH > 0f && !float.IsNaN(contentH) && !float.IsNaN(viewH);
            var overflow = valid && contentH > viewH + 1f;

            _editorScrollTrack.style.display = overflow ? DisplayStyle.Flex : DisplayStyle.None;
            _editorScrollThumb.style.display = overflow ? DisplayStyle.Flex : DisplayStyle.None;
            if (!overflow) return;

            var thumbH = Mathf.Clamp(trackH * viewH / contentH, 24f, trackH);
            var range = Mathf.Max(0f, trackH - thumbH);
            var maxScroll = Mathf.Max(1f, contentH - viewH);
            var ratio = Mathf.Clamp01(_editorScroll.scrollOffset.y / maxScroll);

            _editorScrollThumb.style.height = thumbH;
            _editorScrollThumb.style.top = ratio * range;
        }

        private void BuildScrollOverlay()
        {
            // 挂在 _root：要和右栏比层级。预览区自己的 subtree 在右栏之前绘制，
            // 放里面就会被立绘盖住；挂根上、再在 BuildBody 末尾提到最前，才是「滚动条压立绘」
            var (overlay, track, thumb) = CreateScrollbarVisual(_root);
            _scrollOverlay = overlay;
            _scrollTrack = track;
            _scrollThumb = thumb;

            _scrollThumb.RegisterCallback<PointerDownEvent>(e =>
            {
                _scrollDragging = true;
                _scrollDragStartY = e.position.y;
                _scrollDragStartTop = _scrollThumb.layout.y;
                _scrollThumb.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            _scrollThumb.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_scrollDragging || !_scrollThumb.HasPointerCapture(e.pointerId)) return;

                var trackH = _previewHost.layout.height;
                var range = trackH - _scrollThumb.layout.height;
                if (range <= 0) return;

                var top = Mathf.Clamp(_scrollDragStartTop + (e.position.y - _scrollDragStartY), 0, range);
                SetScrollRatio(top / range);
            });
            _scrollThumb.RegisterCallback<PointerUpEvent>(e =>
            {
                _scrollDragging = false;
                _scrollThumb.ReleasePointer(e.pointerId);
            });

            _previewScroll.verticalScroller.valueChanged += _ => UpdateScrollbar();
            _previewScroll.RegisterCallback<GeometryChangedEvent>(_ => UpdateScrollbar());
            _content.RegisterCallback<GeometryChangedEvent>(_ => UpdateScrollbar());

            // 兜底：滚轮/拖拽/程序化滚动最终都会改 scrollOffset，
            // 每帧比对一次即可保证滑块跟手，不依赖 Scroller 事件是否被吞。
            // 只在数值变化时才重排，正常阅读时开销可忽略。
            _root.schedule.Execute(() =>
            {
                var y = _previewScroll.scrollOffset.y;
                if (Mathf.Approximately(y, _lastScrollY)) return;
                _lastScrollY = y;
                UpdateScrollbar();
            }).Every(1);   // 每帧补一批：40 块/16ms 时 1MB 要 5 秒才补完
        }

        private void SetScrollRatio(float ratio)
        {
            var viewH = _previewScroll.contentViewport.layout.height;
            var contentH = _content.layout.height;
            var max = Mathf.Max(0, contentH - viewH);
            _previewScroll.scrollOffset = new Vector2(_previewScroll.scrollOffset.x, max * ratio);
        }

        /// <summary>
        /// 把根上的滚动条覆盖层摆到预览右沿：宽度 12、贴着预览顶/底。
        /// 预览不在树上（编辑模式）或没尺寸时整条收起。
        /// </summary>
        private void LayoutScrollOverlay()
        {
            if (_scrollOverlay == null || _previewHost == null) return;

            var host = _previewHost.worldBound;
            var show = _previewHost.parent != null &&
                       host.height > 1f && host.width > 1f && !float.IsNaN(host.height);

            _scrollOverlay.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;

            var root = _root.worldBound;
            _scrollOverlay.style.right = StyleKeyword.Auto;
            _scrollOverlay.style.bottom = StyleKeyword.Auto;
            _scrollOverlay.style.left = host.xMax - root.xMin - 12f;
            _scrollOverlay.style.top = host.yMin - root.yMin;
            _scrollOverlay.style.height = host.height;
        }

        private void UpdateScrollbar()
        {
            if (_scrollTrack == null || _scrollThumb == null || _previewHost == null) return;

            LayoutScrollOverlay();

            // 视口高：优先取 ScrollView 的 contentViewport（真正裁剪内容的元素）
            var viewH = _previewScroll.contentViewport.layout.height;
            if (!(viewH > 0f)) viewH = _previewScroll.layout.height;

            var contentH = _content.layout.height;

            // 轨道高必须取「宿主」的高度，不能取 _scrollTrack 自己的 layout：
            // 轨道一旦 display=None 就没有布局，高度恒为 0，overflow 永远算不出来，
            // 于是再也显示不回来 —— 这是个自锁。
            var trackH = _previewHost.layout.height;
            if (!(trackH > 0f)) trackH = viewH;

            var valid = trackH > 0f && viewH > 0f && !float.IsNaN(contentH) && !float.IsNaN(viewH);
            var overflow = valid && contentH > viewH + 1f;

            _scrollTrack.style.display = overflow ? DisplayStyle.Flex : DisplayStyle.None;
            _scrollThumb.style.display = overflow ? DisplayStyle.Flex : DisplayStyle.None;

            if (ScrollDebug && _scrollDebugCount++ < 12)
                SecureLog.Info($"[Scroll] view={viewH:F1} content={contentH:F1} track={trackH:F1} " +
                               $"overflow={overflow} offset={_previewScroll.scrollOffset.y:F1}");

            if (!overflow) return;

            var thumbH = Mathf.Clamp(trackH * viewH / contentH, 24f, trackH);
            var range = Mathf.Max(0f, trackH - thumbH);
            var maxScroll = Mathf.Max(1f, contentH - viewH);
            var ratio = Mathf.Clamp01(_previewScroll.scrollOffset.y / maxScroll);

            _scrollThumb.style.height = thumbH;
            _scrollThumb.style.top = ratio * range;
        }

        private int _scrollDebugCount;

        private static readonly bool ScrollDebug =
            Array.Exists(Environment.GetCommandLineArgs(),
                a => string.Equals(a, "-denia-scroll-debug", StringComparison.OrdinalIgnoreCase));

        /// <summary>按当前模式重排中间区域。</summary>
        private void ApplyModeLayout()
        {
            if (_centerHost == null) return;

            _centerHost.Clear();
            _editorPane.style.width = StyleKeyword.Auto;
            _editorPane.style.borderRightWidth = 0;

            switch (_mode)
            {
                case AppMode.Edit:
                    _centerHost.Add(_editorPane);
                    break;

                case AppMode.Split:
                {
                    var row = Ui.Row();
                    row.style.flexGrow = 1;
                    row.style.alignItems = Align.Stretch;
                    row.style.minHeight = 0;

                    _editorPane.style.width = Length.Percent(50);
                    _editorPane.style.borderRightWidth = T.StrokeHair;
                    _editorPane.style.borderRightColor = ColorUtil.WithAlpha(T.InkDark, 0.16f);
                    _previewHost.style.flexGrow = 1;

                    row.Add(_editorPane);
                    row.Add(_previewHost);
                    _centerHost.Add(row);
                    break;
                }

                default:
                    _centerHost.Add(_previewHost);
                    break;
            }

            RefreshLargeDocHint();
        }

        private VisualElement BuildRightSidebar()
        {
            var side = Ui.Column("mm-sidebar", "mm-sidebar--right");
            side.style.width = RightBarWidth;
            side.style.minWidth = RightBarWidth;
            side.style.flexShrink = 0;
            side.style.paddingLeft = T.SpacingM;
            side.style.paddingRight = T.SpacingM;
            side.style.paddingTop = T.SpacingM;

            side.Add(SidebarOverlay());

            var outlineFold = new Ui.Fold("章节导航");
            outlineFold.style.flexGrow = 1;
            // 折叠面板本身就是弹性项，不给 minHeight:0 的话它会按内容长高，
            // 子级滚动容器跟着长高，「内容比视口高」这个前提就不成立了
            outlineFold.style.minHeight = 0;
            outlineFold.Body.style.flexGrow = 1;
            outlineFold.Body.style.minHeight = 0;

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("mm-scroll");
            scroll.style.flexGrow = 1;
            // 同上：滚动容器必须能被压到视口高度，否则内部直接撑开、没有可滚动余量
            scroll.style.minHeight = 0;

            _outlineHost = Ui.Column();
            scroll.Add(_outlineHost);
            outlineFold.Body.Add(scroll);

            _outlineScroll = scroll;
            // UITK 自己派发滚轮并不可靠（命中缓存过期，见下方编辑器那段注释），
            // 嵌在折叠面板里的这一层尤其容易漏给正文，这里在根层按指针位置定向驱动
            _root.RegisterCallback<WheelEvent>(OnOutlineWheel, TrickleDown.TrickleDown);

            side.Add(outlineFold);
            side.Add(BuildSticker());

            // 进度提示压在最上层（但只占右栏，不盖滚动条本身）
            BuildMilestoneLayer(side);
            return side;
        }

        /// <summary>
        /// 右栏左侧的进度提示：三张立绘各占一层，同一时刻只显示当前进度档位对应的那张。
        /// 左沿往滚动条底下探 6px（滚动条覆盖层挂在 _root 最上层会压住它），
        /// 看起来像从侧栏和滚动条之间夹出来。
        /// 外层包一个铺满右栏、overflow:hidden 的宿主，贴图上滑越过顶栏下沿就被裁掉，
        /// 和正文滚进顶栏一样消失，不会盖住顶栏。
        /// </summary>
        private void BuildMilestoneLayer(VisualElement side)
        {
            var host = new VisualElement
            {
                name = "mm-milestone-host",
                pickingMode = PickingMode.Ignore,
            };
            host.style.position = Position.Absolute;
            // 绝对定位以父级外沿为基准：top 0 就是右栏顶边（顶栏下沿），超出的贴图在此被裁掉
            host.style.top = 0;
            host.style.bottom = 0;
            host.style.left = -T.SpacingM - 6f;
            host.style.width = MilestoneWidth;
            host.style.overflow = Overflow.Hidden;
            side.Add(host);

            for (var i = 0; i < MilestoneRatios.Length; i++)
            {
                var ratio = Mathf.RoundToInt(MilestoneRatios[i] * 100f);
                var art = new VisualElement
                {
                    name = "mm-milestone-" + ratio,
                    pickingMode = PickingMode.Ignore,
                };
                art.style.position = Position.Absolute;
                art.style.left = 0;
                art.style.width = MilestoneWidth;
                art.style.display = DisplayStyle.None;

                var path = "UI/progress/" + ratio;
                var aspect = Ui.TextureAspect(path);
                art.style.height = MilestoneWidth / Mathf.Max(0.15f, aspect);
                Ui.SetBackground(art, path, true);

                host.Add(art);
                _milestones.Add(art);
            }

            UpdateProgressMilestones();
        }

        /// <summary>
        /// 贴图完全由进度百分比驱动：先取与状态栏同一来源的进度比例并四舍五入成显示的
        /// 整数百分比，落在哪一档就只显示那一张（25–49 → 25%，50–74 → 50%，75–99 → 75%，
        /// 未到 25% 或已到 100% 都不显示）。位置同样只按该档位内的百分比线性上移：
        /// 进档时从视口 80% 处露出，到下一档时恰好滑出顶部，不再受正文长度影响。
        /// </summary>
        private void UpdateProgressMilestones()
        {
            if (_milestones.Count == 0) return;

            var scroller = _previewScroll?.verticalScroller;
            var viewH = _previewScroll?.contentViewport.layout.height ?? 0f;
            var show = _mode == AppMode.Read && scroller != null && viewH > 1f && scroller.highValue > 1f;

            if (!show)
            {
                foreach (var art in _milestones) art.style.display = DisplayStyle.None;
                return;
            }

            var ratio = ReadProgressRatio();
            var percent = Mathf.RoundToInt(ratio * 100f);

            var active = -1;
            for (var i = 0; i < _milestones.Count; i++)
            {
                var lo = Mathf.RoundToInt(MilestoneRatios[i] * 100f);
                var hi = i + 1 < MilestoneRatios.Length
                    ? Mathf.RoundToInt(MilestoneRatios[i + 1] * 100f)
                    : 100;
                if (percent >= lo && percent < hi)
                {
                    active = i;
                    break;
                }
            }

            for (var i = 0; i < _milestones.Count; i++)
            {
                var art = _milestones[i];
                if (i != active)
                {
                    art.style.display = DisplayStyle.None;
                    continue;
                }

                var height = art.resolvedStyle.height;
                if (float.IsNaN(height) || height <= 1f) height = MilestoneWidth * 4f / 3f;

                var loRatio = MilestoneRatios[i];
                var hiRatio = i + 1 < MilestoneRatios.Length ? MilestoneRatios[i + 1] : 1f;
                var band = Mathf.Clamp01((ratio - loRatio) / (hiRatio - loRatio));
                var y = Mathf.Lerp(viewH * 0.8f, -height, band);

                art.style.display = DisplayStyle.Flex;
                art.style.top = y;
            }
        }

        /// <summary>当前阅读进度（0–1）：状态栏百分比与进度贴图共用这一份，保证同档。</summary>
        private float ReadProgressRatio()
        {
            var scroller = _previewScroll?.verticalScroller;
            if (scroller == null) return 0f;
            return scroller.highValue <= 0.001f
                ? 1f
                : Mathf.Clamp01((float)(scroller.value / scroller.highValue));
        }

        /// <summary>右栏底部的角色贴纸。</summary>
        private const float StickerWidth = 130f;
        // 点一下贴纸后的招手逐帧动画：24fps 正向播到第 21 帧后再逆序播回第 1 帧，首尾都停在 idle 帧
        private const float StickerWaveFps = 24f;
        private const string StickerWaveResourcePrefix = "UI/sticker/wave_";
        private const int StickerWaveMaxFrames = 64;
        // 中键快速翻阅时的晕倒逐帧动画：24fps
        // 00→67 顺序进场，随后在 50..67 往返循环；停止翻阅后播到 67 尾帧，再继续顺序播到最后一帧收尾结束
        private const float StickerFaintFps = 24f;
        private const string StickerFaintResourcePrefix = "UI/sticker/faint_";
        private const int StickerFaintMaxFrames = 256;
        private const int StickerFaintLoopStart = 50;
        private const int StickerFaintLoopEnd = 67;
        // 连续点击贴纸达到次数（每次间隔不超过窗口）也会触发晕倒，直接 00→131 完整播一遍
        private const int StickerFaintClickCount = 5;

        /// <summary>连点窗口（相邻两次点击的间隔上限，秒）：单击/不足 5 次停手超过这个时间就播一次招手。</summary>
        private const float StickerClickChainWindow = 0.5f;

        private enum StickerFaintState { Off, Intro, Loop, Outro }

        private VisualElement _stickerEl;
        private Texture2D _stickerIdleTexture;
        private bool _stickerIdleResolved;

        // ---- 立绘序列帧：源文件是原尺寸 WebP（full_q95），解码放到后台线程 ----
        // Unity 原生 LoadImage 不支持 WebP，统一走 WebPDecoder（libwebp）。
        // 原始 1512×2688 直接展开成贴图一张要 16MB（132 帧约 2GB），这里解码后缩到高 768（432×768，
        // 显示宽只有 130px，仍有 2.4 倍超采样），并且全程只复用 1 张纹理对象往里灌像素。
        private const string StickerWebPDir = "UI/sticker_webp/";
        private const int StickerFrameMaxHeight = 768;

        private sealed class StickerFrame
        {
            public int Width;
            public int Height;
            public byte[] Rgba;              // 已翻转成 Unity 自底向上行序
            public Texture2D LegacyTexture;  // 非 WebP 兜底时直接持有旧贴图
        }

        // 进程级缓存：换肤重建 UI 不重新解码；静态缓存不占 GPU
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, StickerFrame[]>
            WebPGroupCache = new System.Collections.Concurrent.ConcurrentDictionary<string, StickerFrame[]>(
                StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, System.Threading.Tasks.Task<StickerFrame[]>> _webPGroupTasks =
            new Dictionary<string, System.Threading.Tasks.Task<StickerFrame[]>>(StringComparer.OrdinalIgnoreCase);

        private IVisualElementScheduledItem _webPLoadWatch;
        private static bool _stickerWebPPreWarmed;
        private bool _waveStartPending;
        private bool _faintStartPending;
        private bool _faintPendingInitialStop;
        private Texture2D _stickerCurrentTexture;   // 当前铺在贴纸上的贴图，避免每帧重复写样式

        private Texture2D _stickerAnimTexture;       // 播放全程复用的唯一纹理对象
        private StickerFrame[] _stickerWaveFrames;
        private int _stickerWaveFrame;
        private bool _stickerWaveReversing;
        private float _stickerWaveElapsed;
        private IVisualElementScheduledItem _stickerWaveTick;
        private int _stickerClickCount;
        private IVisualElementScheduledItem _stickerClickTimer;
        private StickerFrame[] _stickerFaintFrames;
        private StickerFaintState _stickerFaintState = StickerFaintState.Off;
        private int _stickerFaintFrame;
        private int _stickerFaintDir = 1;
        private float _stickerFaintElapsed;
        private bool _stickerFaintStopRequested;
        private IVisualElementScheduledItem _stickerFaintTick;
        private bool _fastFlipActive;

        private VisualElement BuildSticker()
        {
            var wrap = Ui.Column();
            wrap.style.alignItems = Align.Center;
            wrap.style.paddingBottom = T.SpacingS;
            wrap.style.flexShrink = 0;

            // 未点击时直接用招手序列的第 1 帧：和动画帧同一张画布、同一个构图，切换时不会跳尺寸
            var idle = StickerIdleTexture() ?? T.Sticker;
            if (idle != null)
            {
                var sticker = new VisualElement();
                sticker.AddToClassList("mm-sticker");
                sticker.AddToClassList("mm-clickable");
                sticker.style.width = StickerWidth;
                // 高度按贴图实际比例算：换一张立绘不用再回来改数字，也不会被 Contain 磨出上下空白
                sticker.style.height = StickerWidth * idle.height / Mathf.Max(1f, idle.width);
                sticker.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    OnStickerClicked();
                });
                _stickerEl = sticker;
                wrap.Add(sticker);
            }

            // 「Denia v4.0」椭圆形铭牌已去掉：贴纸就是一张立绘，不再挂字
            return wrap;
        }

        /// <summary>静止立绘读招手序列第 1 帧（WebP 只解一张，毫秒级）；解码器不可用时退回旧 PNG / 皮肤立绘。</summary>
        private Texture2D StickerIdleTexture()
        {
            if (_stickerIdleResolved) return _stickerIdleTexture;
            _stickerIdleResolved = true;

            if (WebPDecoder.IsSupported)
            {
                var bytes = WebPDecoder.LoadWebPBytes(StickerWebPDir + "wave_01");
                if (bytes != null && WebPDecoder.DecodeForTexture(bytes, StickerFrameMaxHeight,
                        out var w, out var h, out var rgba))
                {
                    var tex = WebPDecoder.CreateTexture(w, h);
                    WebPDecoder.Upload(tex, rgba);
                    _stickerIdleTexture = tex;
                    SecureLog.Info($"[Sticker] WebP idle 已就绪（libwebp {WebPDecoder.VersionText}，{w}x{h}）");
                    return _stickerIdleTexture;
                }
            }

            _stickerIdleTexture = Resources.Load<Texture2D>(StickerWaveResourcePrefix + "01");
            return _stickerIdleTexture;
        }

        /// <summary>SkinBinder 会先把皮肤贴纸写进 backgroundImage，这里替换成招手序列的 idle 帧。</summary>
        private void ApplyStickerIdle()
        {
            if (_stickerEl == null) return;
            var idle = StickerIdleTexture() ?? T.Sticker;
            if (idle != null && !ReferenceEquals(_stickerCurrentTexture, idle))
            {
                _stickerEl.style.backgroundImage = new StyleBackground(Background.FromTexture2D(idle));
                _stickerCurrentTexture = idle;
            }
        }

        /// <summary>点击贴纸：连点达到次数触发完整晕倒动画，否则播放招手动画。</summary>
        /// <summary>
        /// 点击贴纸：先攒点击再决定播什么——点满 5 次立刻播完整晕倒；没满 5 次就等这一串点击停手
        /// （间隔超过 <see cref="StickerClickChainWindow"/> 没有再来点）后只播一次招手。
        /// 连点途中不反复重播招手，避免每次点击都跳回初始帧。
        /// </summary>
        private void OnStickerClicked()
        {
            if (_stickerEl == null || ReduceMotion) return;
            if (_stickerFaintState != StickerFaintState.Off) return;  // 晕倒期间不响应点击

            _stickerClickCount++;

            if (_stickerClickCount >= StickerFaintClickCount)
            {
                _stickerClickTimer?.Pause();
                _stickerClickTimer = null;
                _stickerClickCount = 0;
                StopStickerWave();          // 停掉之前残留的招手，晕倒开场时姿势干净
                PlayStickerFaintOnce();
                return;
            }

            // 计数中保持静止立绘，不播招手
            StopStickerWave();
            _stickerClickTimer?.Pause();
            _stickerClickTimer = _root.schedule.Execute(FinishClickBatch);
            _stickerClickTimer.ExecuteLater(Mathf.RoundToInt(StickerClickChainWindow * 1000f));
        }

        /// <summary>连点窗口结束（用户停手且没攒满 5 次）：统一播一次招手。</summary>
        private void FinishClickBatch()
        {
            _stickerClickCount = 0;
            _stickerClickTimer = null;
            if (_stickerEl == null || ReduceMotion) return;
            if (_stickerFaintState != StickerFaintState.Off) return;

            PlayStickerWave();
        }

        /// <summary>连点触发：不循环，直接 00→131 完整播一遍后恢复静止立绘。</summary>
        private void PlayStickerFaintOnce()
        {
            if (_stickerEl == null || ReduceMotion) return;
            if (_stickerFaintState != StickerFaintState.Off) return;
            StartStickerFaint(stopRequested: true);
        }

        /// <summary>点击贴纸：以 24fps 正向播到最后一帧，再逆序播回第 1 帧（idle）。</summary>
        private void PlayStickerWave()
        {
            if (_stickerEl == null || ReduceMotion) return;
            if (_stickerFaintState != StickerFaintState.Off) return;  // 晕倒动画优先

            var frames = EnsureStickerWaveFrames();
            if (frames == null)
            {
                // 后台还在解码：登记待播请求，解码完成后自动开播
                _waveStartPending = true;
                return;
            }
            if (frames.Length == 0) return;
            _waveStartPending = false;

            _stickerWaveFrame = 0;
            _stickerWaveReversing = false;
            _stickerWaveElapsed = 0f;
            ApplyStickerFrame(frames[0]);

            if (_stickerWaveTick == null)
                _stickerWaveTick = _root.schedule.Execute(StickerWaveTick).Every(16);
            else
                _stickerWaveTick.Resume();
        }

        /// <summary>加载招手帧组；未就绪时已在后台开解并返回 null（主线程不阻塞）。</summary>
        private StickerFrame[] EnsureStickerWaveFrames()
        {
            if (_stickerWaveFrames != null) return _stickerWaveFrames;
            if (WebPGroupCache.TryGetValue("wave", out var cached))
            {
                _stickerWaveFrames = cached;
                return cached;
            }

            StartGroupDecode("wave", StickerWaveMaxFrames);
            return null;
        }

        private void StickerWaveTick()
        {
            if (_stickerEl == null || _stickerWaveFrames == null || _stickerWaveFrames.Length == 0)
            {
                StopStickerWave();
                return;
            }

            var frameTime = 1f / StickerWaveFps;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _stickerWaveElapsed += dt;
            while (_stickerWaveElapsed >= frameTime)
            {
                _stickerWaveElapsed -= frameTime;
                if (!_stickerWaveReversing)
                {
                    _stickerWaveFrame++;
                    if (_stickerWaveFrame >= _stickerWaveFrames.Length)
                    {
                        // 正向播到最后一帧后折返：从第 21 帧开始逆序往回播
                        _stickerWaveReversing = true;
                        _stickerWaveFrame = _stickerWaveFrames.Length - 1;
                    }
                }
                else
                {
                    _stickerWaveFrame--;
                    if (_stickerWaveFrame < 0)
                    {
                        StopStickerWave();
                        return;
                    }
                }
                ApplyStickerFrame(_stickerWaveFrames[_stickerWaveFrame]);
            }
        }

        private void ApplyStickerFrame(StickerFrame frame)
        {
            if (_stickerEl == null || frame == null) return;

            if (frame.LegacyTexture != null)
            {
                if (!ReferenceEquals(_stickerCurrentTexture, frame.LegacyTexture))
                {
                    _stickerEl.style.backgroundImage =
                        new StyleBackground(Background.FromTexture2D(frame.LegacyTexture));
                    _stickerCurrentTexture = frame.LegacyTexture;
                }
                return;
            }

            if (_stickerAnimTexture == null ||
                _stickerAnimTexture.width != frame.Width || _stickerAnimTexture.height != frame.Height)
            {
                if (_stickerAnimTexture != null) DestroyTextureSafe(_stickerAnimTexture);
                _stickerAnimTexture = WebPDecoder.CreateTexture(frame.Width, frame.Height);
            }

            WebPDecoder.Upload(_stickerAnimTexture, frame.Rgba);
            if (!ReferenceEquals(_stickerCurrentTexture, _stickerAnimTexture))
            {
                _stickerEl.style.backgroundImage =
                    new StyleBackground(Background.FromTexture2D(_stickerAnimTexture));
                _stickerCurrentTexture = _stickerAnimTexture;
            }
        }

        private static void DestroyTextureSafe(Texture2D tex)
        {
            if (tex == null) return;
            UnityEngine.Object.Destroy(tex);
        }

        private void StopStickerWave()
        {
            _stickerWaveTick?.Pause();
            _stickerWaveFrame = 0;
            _stickerWaveReversing = false;
            _stickerWaveElapsed = 0f;
            ApplyStickerIdle();
        }

        // ---- 中键快速翻阅触发的晕倒动画 ----

        /// <summary>中键快速翻阅的开关信号：开始翻阅时触发晕倒动画，停止后让动画收尾播完。</summary>
        private void SetFastFlipActive(bool active)
        {
            if (_fastFlipActive == active) return;
            _fastFlipActive = active;

            if (active)
            {
                OnFastFlipStarted();
            }
            else
            {
                // 也覆盖「还在后台解码、尚未开播」的窗口，解完就会直接收尾
                _stickerFaintStopRequested = true;
            }
        }

        private void OnFastFlipStarted()
        {
            if (_stickerEl == null || ReduceMotion) return;

            if (_stickerFaintState == StickerFaintState.Off)
            {
                StartStickerFaint();
            }
            else
            {
                // 收尾途中再次快速翻阅：收尾播完后会自动从 00 重新进场（见 AdvanceStickerFaint）
                _stickerFaintStopRequested = false;
            }
        }

        private void StartStickerFaint(bool stopRequested = false)
        {
            if (_stickerEl == null || ReduceMotion) return;

            var frames = EnsureStickerFaintFrames();
            if (frames == null)
            {
                // 解码中：只记一次待播标记，不反复重置「用户是否已松开翻阅」的最新状态
                _faintStartPending = true;
                _faintPendingInitialStop = _faintPendingInitialStop || stopRequested;
                return;
            }
            if (frames.Length == 0) return;
            _faintStartPending = false;

            StopStickerWave();  // 招手动画让位
            _stickerFaintState = StickerFaintState.Intro;
            _stickerFaintStopRequested = stopRequested || _faintPendingInitialStop;
            _faintPendingInitialStop = false;
            _stickerFaintDir = 1;
            _stickerFaintFrame = 0;
            _stickerFaintElapsed = 0f;
            ApplyStickerFrame(frames[0]);

            if (_stickerFaintTick == null)
                _stickerFaintTick = _root.schedule.Execute(StickerFaintTick).Every(16);
            else
                _stickerFaintTick.Resume();
        }

        /// <summary>加载晕倒帧组；未就绪时已在后台开解并返回 null（主线程不阻塞）。</summary>
        private StickerFrame[] EnsureStickerFaintFrames()
        {
            if (_stickerFaintFrames != null) return _stickerFaintFrames;
            if (WebPGroupCache.TryGetValue("faint", out var cached))
            {
                _stickerFaintFrames = cached;
                return cached;
            }

            StartGroupDecode("faint", StickerFaintMaxFrames);
            return null;
        }

        /// <summary>
        /// 主线程只负责按名字取 TextAsset 字节引用，真正的 libwebp 解码与缩放放到后台线程并行跑。
        /// 若平台没有 libwebp 或没有 WebP 资源，直接退回旧 PNG / 空组，不让立绘空白。
        /// </summary>
        private void StartGroupDecode(string kind, int maxFrames)
        {
            if (_webPGroupTasks.ContainsKey(kind)) return;

            if (!WebPDecoder.IsSupported)
            {
                var legacy = LoadLegacyFrames(kind, maxFrames);
                WebPGroupCache[kind] = legacy;
                if (kind == "wave") _stickerWaveFrames = legacy; else _stickerFaintFrames = legacy;
                return;
            }

            // 先按编号探测资源（文件名是 wave_01.webp.bytes → TextAsset 名是 wave_01.webp）
            var webps = new List<byte[]>();
            for (var i = 1; i <= maxFrames; i++)
            {
                var asset = Resources.Load<TextAsset>(
                    StickerWebPDir + kind + "_" + i.ToString("00") + ".webp");
                if (asset == null) break;
                webps.Add(asset.bytes);
            }

            if (webps.Count == 0)
            {
                var legacy = LoadLegacyFrames(kind, maxFrames);
                WebPGroupCache[kind] = legacy;
                if (kind == "wave") _stickerWaveFrames = legacy; else _stickerFaintFrames = legacy;
                return;
            }

            var task = System.Threading.Tasks.Task.Run(() =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var frames = new StickerFrame[webps.Count];
                System.Threading.Tasks.Parallel.For(0, webps.Count,
                    new System.Threading.Tasks.ParallelOptions
                    {
                        MaxDegreeOfParallelism = Math.Max(2, Math.Min(8, Environment.ProcessorCount / 2)),
                    },
                    idx =>
                    {
                        if (WebPDecoder.DecodeForTexture(webps[idx], StickerFrameMaxHeight,
                                out var w, out var h, out var rgba))
                        {
                            frames[idx] = new StickerFrame { Width = w, Height = h, Rgba = rgba };
                        }
                    });
                sw.Stop();

                // 清掉原始 WebP 字节引用，让这一份临时内存尽早回收
                for (var i = 0; i < webps.Count; i++) webps[i] = null;

                // 若有某帧解码失败，用上一帧顶替，不留 null 洞
                StickerFrame lastGood = null;
                for (var i = 0; i < frames.Length; i++)
                {
                    if (frames[i] != null) lastGood = frames[i];
                    else frames[i] = lastGood;
                }
                return frames;
            });

            _webPGroupTasks[kind] = task;
            EnsureLoadWatchRunning();
        }

        private static StickerFrame[] LoadLegacyFrames(string kind, int maxFrames)
        {
            var prefix = kind == "wave" ? StickerWaveResourcePrefix : StickerFaintResourcePrefix;
            var frames = new List<Texture2D>();
            for (var i = 1; i <= maxFrames; i++)
            {
                var tex = Resources.Load<Texture2D>(prefix + i.ToString("00"));
                if (tex == null) break;
                frames.Add(tex);
            }
            var result = new StickerFrame[frames.Count];
            for (var i = 0; i < result.Length; i++)
                result[i] = new StickerFrame { Width = frames[i].width, Height = frames[i].height, LegacyTexture = frames[i] };
            return result;
        }

        private void EnsureLoadWatchRunning()
        {
            if (_webPLoadWatch == null)
                _webPLoadWatch = _root.schedule.Execute(PollGroupLoads).Every(60);
            else
                _webPLoadWatch.Resume();
        }

        private void PollGroupLoads()
        {
            if (_webPGroupTasks.Count == 0)
            {
                _webPLoadWatch?.Pause();
                return;
            }

            var doneKeys = new List<string>();
            foreach (var kv in _webPGroupTasks)
                if (kv.Value.IsCompleted) doneKeys.Add(kv.Key);

            foreach (var key in doneKeys)
            {
                var task = _webPGroupTasks[key];
                _webPGroupTasks.Remove(key);

                if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && task.Result != null)
                    WebPGroupCache[key] = task.Result;
                else
                    SecureLog.Warn($"[Sticker] {key} 序列帧解码异常: " + task.Exception);

                if (!WebPGroupCache.TryGetValue(key, out var frames)) continue;

                if (key == "wave")
                {
                    _stickerWaveFrames = frames;
                    SecureLog.Info($"[Sticker] wave 序列帧就绪（{frames.Length} 帧）");
                    if (_waveStartPending)
                    {
                        _waveStartPending = false;
                        PlayStickerWave();
                    }
                }
                else if (key == "faint")
                {
                    _stickerFaintFrames = frames;
                    SecureLog.Info($"[Sticker] faint 序列帧就绪（{frames.Length} 帧）");
                    if (_faintStartPending)
                    {
                        _faintStartPending = false;
                        if (_stickerEl != null && !ReduceMotion)
                            StartStickerFaint(_faintPendingInitialStop || _stickerFaintStopRequested);
                        _faintPendingInitialStop = false;
                    }
                }
            }
        }

        /// <summary>启动空闲期（1.8s 后）后台预热两组序列帧，用户第一次点/翻阅时就已经解好。</summary>
        private void PreWarmStickerGroups()
        {
            if (_stickerWebPPreWarmed || !WebPDecoder.IsSupported) return;
            _stickerWebPPreWarmed = true;
            EnsureStickerWaveFrames();
            EnsureStickerFaintFrames();
        }

        private void StickerFaintTick()
        {
            if (_stickerEl == null || _stickerFaintState == StickerFaintState.Off ||
                _stickerFaintFrames == null || _stickerFaintFrames.Length == 0)
            {
                StopStickerFaint();
                return;
            }

            var frameTime = 1f / StickerFaintFps;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _stickerFaintElapsed += dt;
            while (_stickerFaintElapsed >= frameTime)
            {
                _stickerFaintElapsed -= frameTime;
                AdvanceStickerFaint();
                if (_stickerFaintState == StickerFaintState.Off) return;
                ApplyStickerFrame(_stickerFaintFrames[_stickerFaintFrame]);
            }
        }

        private void AdvanceStickerFaint()
        {
            var last = _stickerFaintFrames.Length - 1;
            var loopStart = Mathf.Min(StickerFaintLoopStart, last);
            var loopEnd = Mathf.Min(StickerFaintLoopEnd, last);

            switch (_stickerFaintState)
            {
                case StickerFaintState.Intro:
                    if (_stickerFaintFrame >= loopEnd)
                    {
                        // 00→67 播完：已停止翻阅则直接收尾，否则进入 50..67 往返循环
                        if (_stickerFaintStopRequested)
                        {
                            _stickerFaintState = StickerFaintState.Outro;
                            _stickerFaintFrame = loopEnd + 1;
                        }
                        else
                        {
                            _stickerFaintState = StickerFaintState.Loop;
                            _stickerFaintDir = -1;
                            _stickerFaintFrame = Mathf.Max(0, loopEnd - 1);
                        }
                    }
                    else
                    {
                        _stickerFaintFrame++;
                    }
                    break;

                case StickerFaintState.Loop:
                    if (_stickerFaintDir > 0)
                    {
                        if (_stickerFaintFrame >= loopEnd)
                        {
                            if (_stickerFaintStopRequested)
                            {
                                // 循环到 67 尾帧后继续顺序播放收尾段
                                _stickerFaintState = StickerFaintState.Outro;
                                _stickerFaintFrame = loopEnd + 1;
                            }
                            else
                            {
                                _stickerFaintDir = -1;
                                _stickerFaintFrame = Mathf.Max(loopStart, loopEnd - 1);
                            }
                        }
                        else
                        {
                            _stickerFaintFrame++;
                        }
                    }
                    else
                    {
                        if (_stickerFaintFrame <= loopStart)
                        {
                            _stickerFaintDir = 1;
                            _stickerFaintFrame = Mathf.Min(loopEnd, loopStart + 1);
                        }
                        else
                        {
                            _stickerFaintFrame--;
                        }
                    }
                    break;

                case StickerFaintState.Outro:
                    // 收尾段：从 68 顺序播到最后一帧
                    if (_stickerFaintFrame >= last)
                    {
                        if (_fastFlipActive)
                        {
                            // 收尾期间用户仍在快速翻阅：收尾播完立刻从 00 重新进场
                            StartStickerFaint();
                        }
                        else
                        {
                            StopStickerFaint();
                        }
                        return;
                    }
                    _stickerFaintFrame++;
                    break;
            }
        }

        private void StopStickerFaint()
        {
            _stickerFaintTick?.Pause();
            _stickerFaintState = StickerFaintState.Off;
            _stickerFaintStopRequested = false;
            _stickerFaintElapsed = 0f;
            _stickerFaintFrame = 0;
            _stickerFaintDir = 1;
            ApplyStickerIdle();
        }

        private void BuildStatusBar()
        {
            var bar = Ui.Row("mm-statusbar");
            bar.style.height = 26;
            bar.style.minHeight = 26;
            bar.style.flexShrink = 0;
            bar.style.paddingLeft = T.SpacingL;
            bar.style.paddingRight = T.SpacingL;

            _statusInfo = Ui.Text("就绪", "mm-text--caption mm-text--stat");
            // Label 自带不对称的上下外边距会把文字往下顶；清零并做一点光学补偿让文字在底栏垂直居中
            _statusInfo.style.marginTop = 0;
            _statusInfo.style.marginBottom = 0;
            _statusInfo.style.unityTextAlign = TextAnchor.MiddleLeft;
            _statusInfo.style.top = -T.Caption * 0.085f;
            bar.Add(_statusInfo);
            bar.Add(Ui.Spacer());

            _statusPercent = Ui.Text("0%", "mm-text--caption mm-text--stat");
            _statusPercent.style.minWidth = 34;
            _statusPercent.style.unityTextAlign = TextAnchor.MiddleRight;
            _statusPercent.style.marginLeft = T.SpacingS;
            _statusPercent.style.marginTop = 0;
            _statusPercent.style.marginBottom = 0;
            _statusPercent.style.top = -T.Caption * 0.085f;

            // 缩放滑块已搬进「唱片」弹窗（缩放唱片 → 右下角），状态栏只留阅读进度
            bar.Add(_statusPercent);
            _root.Add(bar);
        }

        // ==================== 缩放 ====================

        private float ZoomRatio => Mathf.Clamp01((_zoom - 0.5f) / 2.5f);

        /// <summary>
        /// 缩放面板：粉底方形容器 + 唱片 + 右下角的滑块与百分比。
        /// 拖唱片顺时针放大、逆时针缩小；面板只建一次，之后只切显示。
        /// </summary>
        private void EnsureZoomPopup()
        {
            if (_zoomPopup != null) return;

            _zoomPopup = new VisualElement { name = "mm-zoom-popup" };
            _zoomPopup.style.position = Position.Absolute;
            _zoomPopup.style.width = ZoomPopupSize;
            _zoomPopup.style.height = ZoomPopupSize;
            _zoomPopup.style.display = DisplayStyle.None;
            // 素材是 142px 的方钮（描边 9px、大圆角），拉成 300 会变成粗黑框；
            // 走九宫格：四角/描边保持原样，只有中间那圈粉色被拉伸
            Ui.SetSlicedBackground(_zoomPopup, "UI/search/btn_square_pink", 46, 46, 46, 46);

            var inset = (ZoomPopupSize - ZoomRecordSize) * 0.5f;

            _recordDisc = new VisualElement { name = "mm-zoom-record", pickingMode = PickingMode.Position };
            _recordDisc.style.position = Position.Absolute;
            _recordDisc.style.left = inset;
            _recordDisc.style.top = 22;
            _recordDisc.style.width = ZoomRecordSize;
            _recordDisc.style.height = ZoomRecordSize;
            Ui.SetBackground(_recordDisc, "UI/zoom/record", true);
            _recordDisc.tooltip = "顺时针拖动放大 · 逆时针缩小";
            _recordDisc.RegisterCallback<PointerDownEvent>(OnRecordPointerDown);
            _recordDisc.RegisterCallback<PointerMoveEvent>(OnRecordPointerMove);
            _recordDisc.RegisterCallback<PointerUpEvent>(OnRecordPointerUp);
            // 打开时让唱片自己缓缓顺时针转（纯视觉特效，不改缩放）；拖动时暂停由指针接管
            _recordDisc.schedule.Execute(() =>
            {
                if (!ZoomPopupOpen || _recordDragging || ReduceMotion) return;
                _recordAngle += RecordAutoSpinSpeed * Time.unscaledDeltaTime;
                ApplyRecordRotation();
            }).Every(16);
            _zoomPopup.Add(_recordDisc);

            // 右下角：旧滑块挪过来 + 当前缩放百分比
            var footer = Ui.Row();
            footer.style.position = Position.Absolute;
            footer.style.left = inset;
            footer.style.right = inset - 8;
            footer.style.bottom = 16;
            footer.style.justifyContent = Justify.FlexEnd;
            footer.style.alignItems = Align.Center;

            _progress = Ui.ProgressBar();
            _progress.style.width = 108;
            _progress.tooltip = "拖动调整字号（50%–300%）";
            Ui.SetProgress(_progress, ZoomRatio);
            _progress.RegisterCallback<PointerDownEvent>(OnZoomPointerDown);
            _progress.RegisterCallback<PointerMoveEvent>(OnZoomPointerMove);
            _progress.RegisterCallback<PointerUpEvent>(OnZoomPointerUp);
            footer.Add(_progress);

            _zoomPercent = Ui.Text("100%", "mm-text--caption");
            _zoomPercent.style.minWidth = 42;
            _zoomPercent.style.marginLeft = T.SpacingS;
            _zoomPercent.style.unityTextAlign = TextAnchor.MiddleRight;
            _zoomPercent.style.color = T.InkDark;
            footer.Add(_zoomPercent);

            _zoomPopup.Add(footer);
            _root.Add(_zoomPopup);

            // 面板是懒建的（晚于全局那一次 Bind），内部的滑块轨道/手柄样式要补绑，
            // 否则轨道和手柄都是透明色，看起来像只剩一个百分比
            SkinBinder.Bind(_zoomPopup, T);
            UpdateZoomWidgets();
        }

        private bool ZoomPopupOpen => _zoomPopup != null && _zoomPopup.style.display.value == DisplayStyle.Flex;

        private void ToggleZoomPopup()
        {
            if (ZoomPopupOpen) CloseZoomPopup();
            else OpenZoomPopup();
        }

        private void OpenZoomPopup()
        {
            EnsureZoomPopup();
            UpdateZoomWidgets();

            // 贴在按钮正下方、水平居中，再夹回窗口内（窄窗口时不会跑出屏幕）
            var button = _root.WorldToLocal(_zoomButton.worldBound);
            var left = Mathf.Clamp(button.center.x - ZoomPopupSize * 0.5f, 8f,
                Mathf.Max(8f, _root.layout.width - ZoomPopupSize - 8f));
            var top = Mathf.Clamp(button.yMax + 8f, 8f,
                Mathf.Max(8f, _root.layout.height - ZoomPopupSize - 8f));

            _zoomPopup.style.left = left;
            _zoomPopup.style.top = top;
            _zoomPopup.style.display = DisplayStyle.Flex;
            _zoomPopup.BringToFront();
        }

        /// <summary>调试用：启动后把缩放面板打开（<c>-denia-zoom</c>，<c>-denia-zoom=1.5</c> 可指定倍率）。</summary>
        public void DebugOpenZoom(float zoom = 0f) => _root.schedule.Execute(() =>
        {
            if (zoom > 0f) SetZoom(zoom);
            OpenZoomPopup();
        }).ExecuteLater(600);

        private void CloseZoomPopup()
        {
            if (_zoomPopup != null) _zoomPopup.style.display = DisplayStyle.None;
        }

        private void UpdateZoomWidgets()
        {
            if (_progress != null) Ui.SetProgress(_progress, ZoomRatio);
            if (_zoomPercent != null) _zoomPercent.text = Mathf.RoundToInt(_zoom * 100f) + "%";
        }

        /// <summary>转唱片：一圈 100% 字号，顺时针放大。拖动过程只动滑块，停手再重排。</summary>
        private void OnRecordPointerDown(PointerDownEvent evt)
        {
            _recordDragging = true;
            _recordDisc.CapturePointer(evt.pointerId);
            _lastRecordPointerAngle = AngleAroundRecord(evt.position);
            evt.StopPropagation();
        }

        private void OnRecordPointerMove(PointerMoveEvent evt)
        {
            if (!_recordDragging || !_recordDisc.HasPointerCapture(evt.pointerId)) return;

            var angle = AngleAroundRecord(evt.position);
            var delta = Mathf.DeltaAngle(_lastRecordPointerAngle, angle);   // -180..180，自动过零点
            _lastRecordPointerAngle = angle;

            // 唱片跟着指针一起转，手感才对得上
            _recordAngle += delta;
            ApplyRecordRotation();

            SetZoom(_zoom + delta / 360f, rerender: false);
            ScheduleZoomRender();
            evt.StopPropagation();
        }

        private void ApplyRecordRotation()
        {
            if (_recordDisc != null)
                _recordDisc.style.rotate = new Rotate(new Angle(_recordAngle, AngleUnit.Degree));
        }

        private void OnRecordPointerUp(PointerUpEvent evt)
        {
            if (!_recordDragging) return;

            _recordDragging = false;
            if (_recordDisc.HasPointerCapture(evt.pointerId)) _recordDisc.ReleasePointer(evt.pointerId);
            RenderDocument(true);
            evt.StopPropagation();
        }

        private float AngleAroundRecord(Vector2 panelPos)
        {
            var centre = _recordDisc.worldBound.center;
            var d = panelPos - centre;
            return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        }

        private void ScheduleZoomRender()
        {
            _zoomRender?.Pause();
            _zoomRender = _root.schedule.Execute(() => RenderDocument(true));
            _zoomRender.ExecuteLater(140);
        }

        /// <summary>指针是否落在 <paramref name="ancestor"/> 里（含自身）。</summary>
        private static bool IsInside(VisualElement element, VisualElement ancestor)
        {
            for (var e = element; e != null; e = e.parent)
                if (e == ancestor) return true;
            return false;
        }

        /// <summary>设定预览缩放（0.5–3）：同步滑块/百分比；<paramref name="rerender"/> 为 false 时交给调用方节流。</summary>
        public void SetZoom(float zoom, bool rerender = true)
        {
            _zoom = Mathf.Clamp(zoom, 0.5f, 3f);
            UpdateZoomWidgets();
            if (rerender) RenderDocument(true);
        }

        private void OnZoomPointerDown(PointerDownEvent evt)
        {
            _progress.CapturePointer(evt.pointerId);
            ApplyZoomFromPointer(evt);
        }

        private void OnZoomPointerMove(PointerMoveEvent evt)
        {
            if (_progress.HasPointerCapture(evt.pointerId)) ApplyZoomFromPointer(evt);
        }

        private void OnZoomPointerUp(PointerUpEvent evt)
        {
            if (_progress.HasPointerCapture(evt.pointerId)) _progress.ReleasePointer(evt.pointerId);
        }

        private void ApplyZoomFromPointer(IPointerEvent evt)
        {
            var width = _progress.layout.width;
            if (width <= 0) return;

            var ratio = Mathf.Clamp01(evt.localPosition.x / width);
            _zoom = 0.5f + ratio * 2.5f;

            // 拖动过程只动滑块与百分比，停手后再重排预览，避免每帧重建整篇文档
            UpdateZoomWidgets();
            ScheduleZoomRender();
        }

        // ==================== 文档 ====================

        /// <summary>
        /// 打开文档：已经在标签里就切过去，否则新建一个标签。
        /// 多标签下这里不会再覆盖当前文档，所以不需要脏检查（关闭标签时才需要）。
        /// </summary>
        public bool OpenDocument(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    Notify("文件不存在：" + Path.GetFileName(path));
                    return false;
                }

                // 已经开着同一个文件 → 直接切过去，不重复加载
                for (var i = 0; i < _tabs.Count; i++)
                {
                    if (!_tabs[i].Matches(path)) continue;
                    SwitchToTab(i);
                    return true;
                }

                // 一律经 IDocumentSource 读：路径只是桌面端的一种实现
                var source = new Platform.FileDocumentSource(path);
                string text;
                Encoding encoding;
                string assetDir = null;

                if (Document.DocumentFormats.IsEpub(path))
                {
                    // epub 是压缩包：解包出章节文本与图片，文本是生成的，不能写回原书
                    var cacheRoot = Core.Services.HasStorage ? Core.Services.Storage.CacheDir : Path.GetTempPath();
                    var book = Document.EpubReader.Read(path, cacheRoot, out var epubError);
                    if (book == null)
                    {
                        Notify("epub 打开失败：" + epubError);
                        return false;
                    }

                    text = book.Markdown;
                    encoding = new UTF8Encoding(false);
                    assetDir = book.AssetDirectory;
                }
                else
                {
                    using (var stream = source.OpenRead())
                        text = Document.TextFileReader.ReadAll(stream, ForcedEncoding(), out encoding);
                }

                // 先把当前标签的滚动位置存下来，切回来才能回到原处
                RememberScroll();

                var tab = new Document.DocumentTab();
                tab.Model.Load(path, text, encoding);
                tab.BindSource(source);
                tab.AssetDirectory = assetDir;
                // watcher 在后台线程回调，这里只置位，主线程轮询时再动 UI
                source.Changed += _ => tab.NoteExternalChange();

                _tabs.Add(tab);
                _activeTab = _tabs.Count - 1;

                // 先切激活项再设文本：否则 _model 还指向旧标签
                _editor.Text = text;
                _editor.SetCursor(0);

                PushRecent(path, tab.Title);
                RebuildFileList();
                RenderDocument();
                SaveSession();
                ApplyDefaultOpenMode();
                if (Document.DocumentFormats.IsEpub(path) && _mode != AppMode.Read)
                    _modeSwitch?.Select(0);

                SecureLog.Info($"[Shell] 打开文档 {path}（{encoding.WebName}，{text.Length} 字符，共 {_tabs.Count} 个标签）");
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Error("[Shell] 打开文档失败: " + path, e);
                Notify("打开失败：" + e.Message);
                return false;
            }
        }

        /// <summary>按设置把打开文档后的模式切到 阅读 / 编辑 / 分栏。</summary>
        private void ApplyDefaultOpenMode()
        {
            if (_modeSwitch == null) return;
            var index = EditorPrefs.defaultMode switch
            {
                "edit" => 1,
                "split" => 2,
                _ => 0,
            };
            _modeSwitch.Select(index);
        }

        /// <summary>切到指定标签：存旧滚动 → 换文本 → 重渲染 → 恢复滚动。</summary>
        public void SwitchToTab(int index)
        {
            if (index < 0 || index >= _tabs.Count) return;
            if (index == _activeTab) return;

            RememberScroll();
            _activeTab = index;

            var tab = _tabs[index];
            _editor.Text = tab.Model.Text;
            _editor.SetCursor(tab.Model.Cursor);

            RebuildFileList();
            RenderDocument();
            UpdateTitle();
            UpdateStatus();

            var y = tab.ScrollY;
            if (y > 0f && _previewScroll != null)
                _previewScroll.schedule.Execute(() => _previewScroll.scrollOffset = new Vector2(0, y)).ExecuteLater(0);

            SecureLog.Info($"[Tab] 切到 {tab.Title}（{index + 1}/{_tabs.Count}）");
        }

        private void RememberScroll()
        {
            if (Active != null && _previewScroll != null)
                Active.ScrollY = _previewScroll.scrollOffset.y;
        }

        /// <summary>关闭标签：有未保存修改先问一句，关了最后一个就回到空状态。</summary>
        public void CloseTab(int index)
        {
            if (index < 0 || index >= _tabs.Count) return;

            var tab = _tabs[index];

            // 有未保存内容 → 三选弹窗，用户选完再真正关
            if (tab.IsDirty)
            {
                ShowCloseConfirm(index);
                return;
            }

            DoCloseTab(index, keepDraft: false);
        }

        /// <summary>真正执行关闭。keepDraft 为真表示「不保存」——先落草稿再关，回头还能恢复。</summary>
        private void DoCloseTab(int index, bool keepDraft)
        {
            if (index < 0 || index >= _tabs.Count) return;

            var tab = _tabs[index];

            if (keepDraft) SaveDraft(tab);
            else _draft?.Clear(tab.Path);

            // 关掉就把 watcher 也放掉，否则标签关了还在监听得不到处理
            tab.Source?.Dispose();
            tab.Source = null;

            _tabs.RemoveAt(index);

            if (_tabs.Count == 0)
            {
                _activeTab = -1;
                _editor.Text = string.Empty;
                RebuildFileList();
                RenderDocument();
                UpdateTitle();
                UpdateStatus();
                SecureLog.Info("[Tab] 已关闭最后一个标签");
                return;
            }

            // 关的是当前标签 → 落到相邻的一个；关的是别的 → 保持当前不变
            if (index < _activeTab) _activeTab--;
            else if (index == _activeTab) _activeTab = Mathf.Min(_activeTab, _tabs.Count - 1);

            var target = _tabs[_activeTab];
            _editor.Text = target.Model.Text;
            _editor.SetCursor(target.Model.Cursor);

            RebuildFileList();
            RenderDocument();
            UpdateTitle();
            UpdateStatus();
        }

        private VisualElement _confirmLayer;

        /// <summary>
        /// 通用确认弹窗：一层遮罩 + 居中卡片 + 若干按钮。
        /// 按钮从右往左排，最后一个参数为 true 的是主按钮（强调色填充）。
        /// </summary>
        private void ShowConfirm(string title, string message,
            (string label, Action action, bool primary)[] buttons)
        {
            CloseConfirm();

            var layer = new VisualElement { name = "mm-confirm" };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            layer.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.34f);
            layer.style.alignItems = Align.Center;
            layer.style.justifyContent = Justify.Center;

            // 点遮罩等于取消（约定第一个按钮就是取消）
            layer.RegisterCallback<ClickEvent>(_ =>
            {
                CloseConfirm();
                if (buttons.Length > 0) buttons[0].action?.Invoke();
            });

            var card = new VisualElement();
            card.style.width = 380;
            card.style.paddingTop = T.SpacingL;
            card.style.paddingBottom = T.SpacingM;
            card.style.paddingLeft = T.SpacingL;
            card.style.paddingRight = T.SpacingL;
            card.style.backgroundColor = T.SurfaceLight;
            card.style.borderTopLeftRadius = 14;
            card.style.borderTopRightRadius = 14;
            card.style.borderBottomLeftRadius = 14;
            card.style.borderBottomRightRadius = 14;
            card.style.borderTopWidth = 1;
            card.style.borderBottomWidth = 1;
            card.style.borderLeftWidth = 1;
            card.style.borderRightWidth = 1;
            var border = ColorUtil.WithAlpha(T.InkDark, 0.16f);
            card.style.borderTopColor = border;
            card.style.borderBottomColor = border;
            card.style.borderLeftColor = border;
            card.style.borderRightColor = border;
            // 吃掉卡片上的点击，否则会冒泡到遮罩被当成取消
            card.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());

            var heading = Ui.Text(title, "mm-text--strong");
            heading.style.fontSize = T.BodySize + 2;
            heading.style.color = T.InkDark;
            heading.style.marginBottom = T.SpacingS;
            card.Add(heading);

            var body = Ui.Text(message, "mm-text--muted");
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.fontSize = T.BodySize - 1;
            body.style.marginBottom = T.SpacingL;
            card.Add(body);

            var row = Ui.Row();
            row.style.justifyContent = Justify.FlexEnd;
            row.style.alignItems = Align.Center;

            foreach (var (label, action, primary) in buttons)
            {
                var btn = new Button(() =>
                {
                    CloseConfirm();
                    action?.Invoke();
                })
                { text = label };

                btn.style.height = 30;
                btn.style.paddingLeft = T.SpacingM;
                btn.style.paddingRight = T.SpacingM;
                btn.style.marginLeft = T.SpacingS;
                btn.style.borderTopLeftRadius = 8;
                btn.style.borderTopRightRadius = 8;
                btn.style.borderBottomLeftRadius = 8;
                btn.style.borderBottomRightRadius = 8;
                btn.style.fontSize = T.BodySize - 1;

                if (primary)
                {
                    btn.style.backgroundColor = T.Accent;
                    btn.style.color = Color.white;
                }
                else
                {
                    btn.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.06f);
                    btn.style.color = T.InkDark;
                }

                row.Add(btn);
            }

            card.Add(row);
            layer.Add(card);
            _root.Add(layer);
            layer.BringToFront();
            _confirmLayer = layer;
        }

        private void CloseConfirm()
        {
            if (_confirmLayer == null) return;
            _confirmLayer.RemoveFromHierarchy();
            _confirmLayer = null;
        }

        /// <summary>关闭未保存标签时的三选：保存 / 不保存 / 取消。</summary>
        private void ShowCloseConfirm(int index)
        {
            var tab = _tabs[index];

            ShowConfirm(
                "还没保存",
                $"「{tab.Title}」有未保存的修改。",
                new[]
                {
                    ("取消", (Action)(() => Notify("已取消关闭")), false),
                    ("不保存", (Action)(() => DoCloseTab(index, keepDraft: true)), false),
                    ("保存并关闭", (Action)(() =>
                    {
                        if (!SaveTab(tab))
                        {
                            Notify("保存失败，标签未关闭");
                            return;
                        }
                        DoCloseTab(index, keepDraft: false);
                    }), true),
                });
        }

        /// <summary>把某个标签的内容写成草稿（「不保存」时用，保证还能找回来）。</summary>
        private void SaveDraft(Document.DocumentTab tab)
        {
            if (_draft == null || tab == null) return;

            _draft.Save(new Document.DraftRecord
            {
                originalPath = tab.Path,
                text = tab.Model.Text,
                encodingName = tab.Model.Encoding?.WebName,
                cursor = tab.Model.Cursor,
            });
        }

        /// <summary>保存指定标签；成功返回 true。</summary>
        private bool SaveTab(Document.DocumentTab tab)
        {
            if (tab == null || string.IsNullOrEmpty(tab.Path)) return false;

            if (!Document.DocumentFormats.IsEditable(tab.Path))
            {
                Notify("epub 不支持保存");
                return false;
            }

            try
            {
                TextFileReader.WriteAllText(tab.Path, tab.Model.Text, EncodingForWrite(tab.Model.Encoding));
                tab.Model.MarkSaved();
                _draft?.Clear(tab.Path);
                UpdateStatus();
                Notify("已保存 " + tab.Title);
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Error("[Shell] 保存标签失败", e);
                return false;
            }
        }

        private void RenderDocument(bool keepScroll = false)
        {
            var scroller = _previewScroll?.verticalScroller;
            var keepRatio = keepScroll && scroller != null && scroller.highValue > 0.001f
                ? Mathf.Clamp01((float)(scroller.value / scroller.highValue))
                : 0f;

            _content.Clear();
            // 内容重建了，旧的页尾留白引用全部作废
            _gapEls.Clear();
            _gapAfter.Clear();
            _pageKey = null;
            if (!keepScroll) _previewScroll.scrollOffset = Vector2.zero;

            if (string.IsNullOrEmpty(_currentPath))
            {
                ShowEmptyState();
                RebuildOutline();
                UpdateStatus();
                UpdateProgress();
                return;
            }

            if (_mode == AppMode.Edit)
            {
                // 纯编辑模式不渲染预览，省开销；切回阅读/分栏时会重新渲染
                RebuildOutline();
                UpdateStatus();
                return;
            }

            // 首个 H1 渲染成主视觉封套，正文里跳过避免重复
            var rt = Mathf.Approximately(_zoom, 1f) ? T : T.Scaled(_zoom);
            var baseDir = Active?.AssetDirectory
                          ?? (string.IsNullOrEmpty(_currentPath) ? null : Path.GetDirectoryName(_currentPath));
            var renderer = new MarkdownRenderer(rt, new MarkdownRenderOptions
            {
                SkipFirstHeading = true,
                BaseDirectory = baseDir,
                Cache = _blockCache,
                // 代码块右上角的「复制」：只把这一段原文放进系统剪贴板
                CopyCode = text => GUIUtility.systemCopyBuffer = text,
                // 任务清单勾选：直接改源文本里的 [ ] / [x]
                ToggleTask = ToggleTask,
            })
            {
                LineSpacingScale = EditorPrefs.lineSpacing / 1.75f,
            };

            _blockCache.ResetStats();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // txt 不能直接当 Markdown 解析，先转成转义过的段落
            var renderSource = Document.DocumentFormats.IsPlainText(_currentPath)
                ? Document.PlainTextConverter.ToMarkdown(_currentText)
                : _currentText;

            _rendered = renderer.Render(renderSource);
            watch.Stop();

            SecureLog.Info($"[Render] 首屏 {_rendered.BlockCount} 块 / {_rendered.CharCount} 字符 / " +
                           $"缓存命中 {_blockCache.Hits} 未命中 {_blockCache.Misses} / {watch.ElapsedMilliseconds}ms" +
                           (_rendered.HasPending ? " / 余下分帧补" : ""));

            // 首屏之后的块是分帧补的，晚于下面那次统一 Bind；每补一块就地补绑，
            // 否则它们带着默认样式（NoWrap、默认字色），长句会被右边裁掉
            _rendered.OnFilled = element => SkinBinder.Bind(element, rt);
            ScheduleProgressiveFill(_rendered, watch);

            VisualElement heroEl = null;
            if (!string.IsNullOrEmpty(_rendered.Title))
            {
                heroEl = BuildHero(_rendered.Title, _rendered.Subtitle);
                _content.Add(heroEl);
            }

            _rendered.Root.style.flexShrink = 0;
            _content.Add(_rendered.Root);

            // 读到末尾才露出的「阅读完成」贴图：正文最后一项，随翻阅滚上来；
            // 滚动上限因此覆盖整张图，图片完全显示后滚轮才到底
            _content.Add(BuildReadCompleteSticker());

            // 封套与正文都是渲染时新建的，初始绑定没覆盖到，这里统一补绑
            SkinBinder.Bind(_content, rt);
            ApplyCustomHero(heroEl);
            EnablePreviewTextSelection();

            RebuildOutline();
            UpdateStatus();

            _root.schedule.Execute(() =>
            {
                UpdateProgress();
                UpdateProgressMilestones();
            }).ExecuteLater(16);

            if (keepScroll)
                _root.schedule.Execute(() =>
                {
                    var s = _previewScroll?.verticalScroller;
                    if (s != null) s.value = keepRatio * s.highValue;
                    UpdateProgress();
                }).ExecuteLater(32);
        }

        /// <summary>用户在外观页设过封面图时覆盖皮肤底图（须在 SkinBinder.Bind 之后调用）。</summary>
        private void ApplyCustomHero(VisualElement hero)
        {
            if (hero == null || _heroTexture == null) return;

            hero.style.backgroundImage = new StyleBackground(Background.FromTexture2D(_heroTexture));
            hero.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Cover));
        }

        /// <summary>窗格底图：自定义优先，否则回退皮肤令牌（须在 SkinBinder.Bind 之后调用）。</summary>
        private void ApplyWindowBackgroundOverride()
        {
            var tex = _windowBgTexture ?? T.WindowBackground;
            if (tex == null)
            {
                if (_windowBgTexture == null) _root.style.backgroundImage = StyleKeyword.None;
                return;
            }

            _root.style.backgroundImage = new StyleBackground(Background.FromTexture2D(tex));
            _root.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Cover));
        }

        /// <summary>正文区装饰图：自定义图优先，其次皮肤包里的 paneDeco，最后回退内置贴图。</summary>
        private void ApplyPaneDecoTexture()
        {
            if (_paneArtImage == null) return;

            var tex = _paneDecoTexture ?? T.PaneDecoImage ?? Resources.Load<Texture2D>("Skins/pane_deco");
            if (tex == null) return;

            _paneArtImage.style.backgroundImage = new StyleBackground(Background.FromTexture2D(tex));
            _paneArtImage.style.backgroundSize = new StyleBackgroundSize(
                new BackgroundSize(Length.Percent(100), Length.Percent(100)));
            _paneArtAspect = tex.height <= 0 ? 1f : (float)tex.width / tex.height;
            UpdatePaneArtOffset();
        }

        /// <summary>
        /// 正文末尾的「阅读完成」贴图：保持原图比例、在文档框内水平居中。
        /// 贴图为不压缩的原始导入资源（见 read_complete.png.meta）。
        /// </summary>
        private static VisualElement BuildReadCompleteSticker()
        {
            const float width = 300f;
            var tex = Resources.Load<Texture2D>("UI/read_complete");

            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.style.alignSelf = Align.Center;
            wrap.style.flexShrink = 0;
            wrap.style.marginTop = 28;
            wrap.style.marginBottom = 44;
            wrap.style.width = width;
            wrap.style.height = Mathf.Round(width * (tex != null && tex.width > 0 ? (float)tex.height / tex.width : 4f / 3f));

            if (tex != null)
            {
                wrap.style.backgroundImage = new StyleBackground(Background.FromTexture2D(tex));
                wrap.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
            }
            return wrap;
        }

        /// <summary>
        /// 主视觉封套：圆角方形，底图为皮肤 hero，右侧压标题与副标题。
        /// 对应 UI 规范第四章「圆角方形主视觉封套」。
        /// </summary>
        private VisualElement BuildHero(string title, string subtitle)
        {
            var hero = new VisualElement();
            hero.AddToClassList("mm-hero");
            hero.style.marginTop = 38;
            hero.style.marginBottom = 4;
            hero.style.maxWidth = 820;
            hero.style.alignSelf = Align.Center;
            hero.style.width = Length.Percent(100);
            hero.style.flexShrink = 0;      // 否则会被后续正文挤压到 0 高
            hero.style.minHeight = T.HeroHeight;

            var scrim = new VisualElement();
            scrim.AddToClassList("mm-hero__scrim");
            scrim.style.position = Position.Absolute;
            scrim.style.left = 0;
            scrim.style.top = 0;
            scrim.style.right = 0;
            scrim.style.bottom = 0;
            scrim.pickingMode = PickingMode.Ignore;
            hero.Add(scrim);

            // 文字带钉在卡片右半区：左边界用百分比定死，右侧贴边。
            // 之前只给了 right 没给 left，绝对定位元素的宽度会按「内容」撑开 ——
            // 长标题一行排到底、直接向左溢出盖住立绘，也就永远不折行。
            // left + right 同时给出后宽度变成确定值，标题才会在这条带内自动换行。
            // 46% 是立绘（含笔尖）的右沿，再往左就会压到人物。
            var texts = Ui.Column();
            texts.style.position = Position.Absolute;
            texts.style.left = Length.Percent(46);
            texts.style.right = 0;
            texts.style.top = 0;
            texts.style.bottom = 0;
            texts.style.justifyContent = Justify.Center;
            // 交叉轴改成 Stretch：标题横向撑满文字带，换行后的每一行再由
            // text-align 右对齐。用 FlexEnd 时宽度仍是内容宽，等于没定宽。
            texts.style.alignItems = Align.Stretch;
            texts.style.paddingRight = 56;
            texts.style.paddingLeft = 26;
            texts.pickingMode = PickingMode.Ignore;

            var titleLabel = Ui.Text(title, "mm-hero__title");
            titleLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            titleLabel.style.whiteSpace = WhiteSpace.Normal;
            titleLabel.style.flexShrink = 0;
            texts.Add(titleLabel);

            VisualElement box = null;
            if (!string.IsNullOrEmpty(subtitle))
            {
                // 底色放在容器上、文字放在 Label 上：
                // 直接给 Label 上底色时，换行后的高度计算会漏掉最后一行，导致文字溢出框外
                box = new VisualElement();
                box.AddToClassList("mm-hero__subtitle");
                box.style.marginTop = T.SpacingS;
                // 文字带是 Stretch 的，副标题框要靠右就得自己声明 alignSelf
                box.style.alignSelf = Align.FlexEnd;
                // 必须给确定宽度：只给 maxWidth 时，UI Toolkit 会按「未换行」的高度测量，
                // 换行后的最后一行会被裁掉
                box.style.width = 360;
                box.style.paddingLeft = T.SpacingM;
                box.style.paddingRight = T.SpacingM;
                box.style.paddingTop = T.SpacingS;
                box.style.paddingBottom = T.SpacingS;
                box.style.flexShrink = 0;

                var sub = Ui.Text(subtitle, "mm-hero__subtitle-text");
                sub.style.whiteSpace = WhiteSpace.Normal;
                sub.style.unityTextAlign = TextAnchor.MiddleLeft;
                // 同样要给确定宽度，否则测量阶段按不换行算高度
                sub.style.width = 360 - T.SpacingM * 2;
                box.Add(sub);

                texts.Add(box);
            }

            // 标题折行后可能比卡片高（窗口窄、标题又长时），让卡片跟着文字长高：
            // 否则最后一行会被卡片下沿裁掉，或者压到副标题框上。
            // 只能在布局完成后按实际高度调，测量阶段还拿不到折行后的行数。
            void SyncHeroHeight()
            {
                var need = titleLabel.layout.height;
                if (box != null && box.layout.height > 0) need += T.SpacingS + box.layout.height;
                need += T.SpacingL;   // 上下各留 8，别贴着卡片边
                var target = Mathf.Max(T.HeroHeight, Mathf.Ceil(need));

                if (Mathf.Abs(hero.resolvedStyle.height - target) < 1f) return;
                hero.style.height = target;
            }

            titleLabel.RegisterCallback<GeometryChangedEvent>(_ => SyncHeroHeight());
            if (box != null) box.RegisterCallback<GeometryChangedEvent>(_ => SyncHeroHeight());

            hero.Add(texts);
            return hero;
        }

        private IVisualElementScheduledItem _previewDebounce;

        private void OnEditorTextChanged(string text)
        {
            var perf = PerfProbe.Enabled ? System.Diagnostics.Stopwatch.StartNew() : null;

            _lastEditUtc = DateTime.UtcNow;
            _model.SetText(text);
            _currentText = text;
            UpdateTitle();
            UpdateStatus();

            if (perf != null)
                PerfProbe.LogEdit(perf.Elapsed.TotalMilliseconds, text.Length);

            // 分栏模式下延迟重渲染，避免每敲一个字就整篇重排
            if (_mode != AppMode.Split) return;

            _previewDebounce?.Pause();
            _previewDebounce = _root.schedule.Execute(() =>
            {
                _rendered = null;
                RenderDocument();
            });
            _previewDebounce.ExecuteLater(180);
        }

        private void UpdateTitle()
        {
            if (_windowTitle == null) return;

            var name = string.IsNullOrEmpty(_currentPath) ? AppInfo.DisplayName : Path.GetFileName(_currentPath);
            var mark = _model.IsDirty ? " •" : string.Empty;
            _windowTitle.text = name + mark + " - " + AppInfo.DisplayName;
        }

        /// <summary>用系统对话框打开文档。Android 没有系统对话框，改弹应用内文件浏览器。</summary>
        private void OpenViaPicker()
        {
            if (Application.platform == RuntimePlatform.Android)
            {
                ShowAndroidFileBrowser(null);
                return;
            }

            var picker = FilePickerFactory.Current;
            if (!picker.IsSupported)
            {
                Notify("当前平台暂不支持文件对话框，可直接点击左侧文档列表");
                return;
            }

            var path = picker.PickOpenFile("打开文档", "*.md;*.markdown;*.mdown;*.mkd;*.mdx;*.txt;*.epub");
            if (string.IsNullOrEmpty(path)) return;   // 用户取消

            OpenDocument(path);
        }

        // ==================== Android 文件浏览器 ====================

        private VisualElement _androidBrowser;

        /// <summary>
        /// Android 上用应用内浏览器代替系统文件对话框（系统对话框要 onActivityResult，
        /// 没有原生插件接不到结果）。直接列目录，点文件即打开。
        /// </summary>
        private void ShowAndroidFileBrowser(string directory)
        {
            if (_androidBrowser != null)
            {
                _androidBrowser.RemoveFromHierarchy();
                _androidBrowser = null;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            // Android 10 及以下需要运行时申请读存储；11+ 的「所有文件访问」要去系统设置里开。
            // 这里不用 UnityEngine.Android.Permission（依赖未启用的 AndroidJNI 模块），直接调 Activity。
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    activity.Call("requestPermissions",
                        new string[] { "android.permission.READ_EXTERNAL_STORAGE" }, 1001);
                }
            }
            catch { /* 申请失败不挡流程，下面列目录失败会给提示 */ }
#endif

            var dir = directory;
            if (string.IsNullOrEmpty(dir))
            {
                var candidates = new[]
                {
                    "/storage/emulated/0/Download",
                    "/storage/emulated/0/Documents",
                    "/storage/emulated/0",
                    Application.persistentDataPath,
                };
                foreach (var c in candidates)
                {
                    if (Directory.Exists(c)) { dir = c; break; }
                }
                if (string.IsNullOrEmpty(dir)) dir = Application.persistentDataPath;
            }

            var layer = new VisualElement();
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            layer.style.backgroundColor = ColorUtil.WithAlpha(T.InkDark, 0.4f);
            layer.style.alignItems = Align.Center;
            layer.style.justifyContent = Justify.Center;
            layer.RegisterCallback<ClickEvent>(_ => CloseAndroidBrowser());

            var card = new VisualElement();
            card.style.width = Length.Percent(86);
            card.style.height = Length.Percent(80);
            card.style.backgroundColor = T.SurfaceLight;
            card.style.borderTopLeftRadius = 14;
            card.style.borderTopRightRadius = 14;
            card.style.borderBottomLeftRadius = 14;
            card.style.borderBottomRightRadius = 14;
            card.style.paddingTop = 14;
            card.style.paddingBottom = 14;
            card.style.paddingLeft = 16;
            card.style.paddingRight = 16;
            card.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());

            var header = Ui.Row();
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 8;

            var title = Ui.Text("打开文档", "mm-text--strong");
            title.style.fontSize = 16;
            title.style.color = T.InkDark;
            title.style.flexGrow = 1;
            header.Add(title);

            var up = Ui.Text("上一级", "mm-text--caption");
            up.style.color = T.Accent;
            up.style.marginRight = 14;
            up.style.paddingTop = 4;
            up.style.paddingBottom = 4;
            up.RegisterCallback<ClickEvent>(_ =>
            {
                var parent = Path.GetDirectoryName(dir);
                if (!string.IsNullOrEmpty(parent)) ShowAndroidFileBrowser(parent);
            });
            header.Add(up);

            var close = Ui.Text("关闭", "mm-text--caption");
            close.style.color = ColorUtil.WithAlpha(T.InkDark, 0.6f);
            close.style.paddingTop = 4;
            close.style.paddingBottom = 4;
            close.RegisterCallback<ClickEvent>(_ => CloseAndroidBrowser());
            header.Add(close);
            card.Add(header);

            var pathLabel = Ui.Text(dir, "mm-text--caption");
            pathLabel.style.fontSize = 11;
            pathLabel.style.color = ColorUtil.WithAlpha(T.InkDark, 0.5f);
            pathLabel.style.marginBottom = 8;
            pathLabel.style.whiteSpace = WhiteSpace.Normal;
            card.Add(pathLabel);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            card.Add(scroll);

            var list = Ui.Column();
            scroll.Add(list);

            try
            {
                var dirs = new List<string>();
                var files = new List<string>();

                foreach (var d in Directory.GetDirectories(dir))
                {
                    var name = Path.GetFileName(d);
                    if (string.IsNullOrEmpty(name) || name.StartsWith(".")) continue;
                    dirs.Add(d);
                }
                foreach (var f in Directory.GetFiles(dir))
                {
                    if (!Document.DocumentFormats.IsSupported(f)) continue;
                    files.Add(f);
                }

                dirs.Sort(StringComparer.OrdinalIgnoreCase);
                files.Sort(StringComparer.OrdinalIgnoreCase);

                void AddRow(string label, string sub, Action onClick)
                {
                    var row = Ui.Row();
                    row.style.paddingTop = 10;
                    row.style.paddingBottom = 10;
                    row.style.paddingLeft = 6;
                    row.style.paddingRight = 6;
                    row.style.alignItems = Align.Center;

                    var text = Ui.Text(label, "mm-text");
                    text.style.fontSize = 14;
                    text.style.color = T.InkDark;
                    text.style.flexGrow = 1;
                    text.style.whiteSpace = WhiteSpace.NoWrap;
                    text.style.overflow = Overflow.Hidden;
                    text.style.textOverflow = TextOverflow.Ellipsis;
                    row.Add(text);

                    if (!string.IsNullOrEmpty(sub))
                    {
                        var s2 = Ui.Text(sub, "mm-text--caption");
                        s2.style.fontSize = 11;
                        s2.style.color = ColorUtil.WithAlpha(T.InkDark, 0.45f);
                        row.Add(s2);
                    }

                    row.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());
                    list.Add(row);
                }

                foreach (var d in dirs) AddRow("📁  " + Path.GetFileName(d), null, () => ShowAndroidFileBrowser(d));
                foreach (var f in files) AddRow(Path.GetFileName(f), null, () => { CloseAndroidBrowser(); OpenDocument(f); });

                if (dirs.Count == 0 && files.Count == 0)
                {
                    var empty = Ui.Text("这个目录里没有可打开的文档", "mm-text--caption");
                    empty.style.color = ColorUtil.WithAlpha(T.InkDark, 0.5f);
                    empty.style.paddingTop = 12;
                    list.Add(empty);
                }
            }
            catch (Exception e)
            {
                var err = Ui.Text("无法读取该目录：" + e.Message, "mm-text--caption");
                err.style.color = ColorUtil.WithAlpha(T.InkDark, 0.6f);
                err.style.whiteSpace = WhiteSpace.Normal;
                err.style.paddingTop = 12;
                list.Add(err);
            }

            layer.Add(card);
            _root.Add(layer);
            layer.BringToFront();
            _androidBrowser = layer;
        }

        private void CloseAndroidBrowser()
        {
            if (_androidBrowser == null) return;
            _androidBrowser.RemoveFromHierarchy();
            _androidBrowser = null;
        }

        /// <summary>另存为：写盘后把当前文档切到新路径，脏标记归零。</summary>
        private void SaveAs()
        {
            var picker = FilePickerFactory.Current;
            if (!picker.IsSupported)
            {
                Notify("当前平台暂不支持文件对话框");
                return;
            }

            var suggested = string.IsNullOrEmpty(_currentPath)
                ? "未命名.md"
                : Path.GetFileName(_currentPath);

            var target = picker.PickSaveFile("另存为", suggested, "md");
            if (string.IsNullOrEmpty(target)) return;   // 用户取消

            try
            {
                // 写到新位置：用的是一次性文档源，写完就放掉 watcher
                var targetSource = new Platform.FileDocumentSource(target, watch: false);
                using (var stream = targetSource.OpenWrite())
                    Document.TextFileReader.WriteAll(stream, _model.Text, EncodingForWrite(_model.Encoding));
                targetSource.Dispose();

                // 切到新文件：Load 会重置撤销栈，语义上正确（换文件了）
                var previous = _currentPath;
                var tab = Active;
                tab?.Source?.Dispose();
                if (tab != null) tab.Source = null;

                _currentPath = target;
                _model.Load(target, _model.Text, _model.Encoding);
                if (tab != null)
                {
                    EnsureSource(tab);          // 重新挂到新路径上监听
                    tab.MarkSavedToDisk();
                }

                _draft?.Clear(target);
                if (!string.IsNullOrEmpty(previous)) _draft?.Clear(previous);
                _lastDraftText = null;

                if (_windowTitle != null)
                    _windowTitle.text = Path.GetFileName(target) + " - " + AppInfo.DisplayName;

                PushRecent(target, tab?.Title);
                RebuildFileList();
                UpdateTitle();
                UpdateStatus();
                SaveSession();
                Notify("已另存为 " + Path.GetFileName(target));
            }
            catch (Exception e)
            {
                SecureLog.Error("[Shell] 另存为失败: " + target, e);
                Notify("另存为失败：" + e.Message);
            }
        }

        /// <summary>每秒检查一次：脏 + 空闲够久 + 内容有变化才写草稿。</summary>
        private void AutoSaveTick()
        {
            if (_draft == null || !_model.IsDirty) return;
            if (string.IsNullOrEmpty(_model.Text)) return;

            var interval = EditorPrefs.autoSaveSeconds;
            if (interval <= 0) return;
            if ((DateTime.UtcNow - _lastEditUtc).TotalSeconds < interval) return;
            if (string.Equals(_model.Text, _lastDraftText, StringComparison.Ordinal)) return;

            var record = new Document.DraftRecord
            {
                originalPath = _currentPath,
                text = _model.Text,
                encodingName = _model.Encoding?.WebName,
                cursor = _model.Cursor,
            };

            if (_draft.Save(record)) _lastDraftText = _model.Text;
        }

        /// <summary>
        /// 启动时恢复未保存的草稿：直接把草稿内容顶到编辑器里（按用户选择不做询问），
        /// 并把当前文件指回原路径，这样 Ctrl+S 就是「写回原文件」。
        /// </summary>
        public bool TryRestoreDraft()
        {
            if (_draft == null) return false;

            var record = _draft.TryLoadNewest();
            if (record == null) return false;

            if (Document.DraftStore.IsStale(record))
            {
                // 原文件在草稿之后被改过，说明用户已在别处保存，草稿作废
                _draft.Clear(record.originalPath);
                SecureLog.Info("[Draft] 草稿已过期，丢弃");
                return false;
            }

            var path = record.originalPath ?? string.Empty;
            var encoding = ResolveEncoding(record.encodingName);

            // 先按磁盘现状铺底（决定「脏」的基线），再把草稿顶上去 —— 这样标题的 ● 是亮的，
            // 用户一眼能看出「这些内容还没保存」
            var onDisk = string.Empty;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try
                {
                    using (var source = new FileDocumentSource(path, watch: false))
                    using (var stream = source.OpenRead())
                        onDisk = Document.TextFileReader.ReadAll(stream, ForcedEncoding() ?? encoding, out _);
                }
                catch { /* 读不出来就当空文件，草稿照样恢复 */ }
            }

            // 多标签之后必须落成一个真标签：否则 _model 指向的是兜底模型，
            // 侧栏没有条目、Ctrl+S 也认不出路径
            var tab = new Document.DocumentTab();
            tab.Model.Load(path, onDisk, encoding);
            tab.Model.SetText(record.text, record.cursor, coalesce: false);
            _tabs.Add(tab);
            _activeTab = _tabs.Count - 1;
            EnsureSource(tab);

            _editor.Text = record.text;
            _editor.SetCursor(record.cursor);

            _lastDraftText = record.text;
            _lastEditUtc = DateTime.UtcNow;

            RebuildFileList();
            RenderDocument();
            UpdateTitle();
            UpdateStatus();

            SecureLog.Info($"[Draft] 已恢复草稿（{record.text.Length} 字符，原文件 {path}）");
            Notify("已恢复上次未保存的内容");
            return true;
        }

        /// <summary>编码名 → Encoding；不认识就退回 UTF-8（无 BOM）。</summary>
        private static Encoding ResolveEncoding(string name)
        {
            if (string.IsNullOrEmpty(name)) return new UTF8Encoding(false);

            try { return Encoding.GetEncoding(name); }
            catch { return new UTF8Encoding(false); }
        }

        // ==================== 文档源与外部变更（T4-05） ====================

        /// <summary>给标签挂上带监听的文档源；已挂过就复用，没有路径返回 null。</summary>
        private IDocumentSource EnsureSource(Document.DocumentTab tab)
        {
            if (tab == null || string.IsNullOrEmpty(tab.Path)) return null;
            if (tab.Source != null) return tab.Source;

            var source = new FileDocumentSource(tab.Path);
            // 回调在后台线程：只置位，绝不碰 VisualElement
            source.Changed += _ => tab.NoteExternalChange();
            tab.BindSource(source);
            return source;
        }

        /// <summary>
        /// 700ms 一次的巡检：watcher 报过，或者磁盘指纹变了，就处理。
        /// 指纹比对是兜底 —— macOS FSEvents 会丢事件、Linux inotify 有 watch 上限。
        /// </summary>
        private void PollExternalChanges()
        {
            if (_tabs.Count == 0) return;

            foreach (var tab in _tabs)
            {
                if (tab.Source == null || string.IsNullOrEmpty(tab.Path)) continue;

                var flagged = tab.TakeExternalChange();
                var stamp = Document.DocumentTab.StampOf(tab.Path);

                if (!flagged && stamp == tab.DiskStamp) continue;

                HandleExternalChange(tab, stamp);
            }
        }

        private void HandleExternalChange(Document.DocumentTab tab, long stamp)
        {
            if (stamp == 0)
            {
                // 文件没了：保留内容，只提示一次
                if (tab.DiskStamp != 0)
                {
                    tab.DiskStamp = 0;
                    Notify($"{tab.Title} 已在磁盘上被删除，编辑内容仍保留");
                }
                return;
            }

            tab.DiskStamp = stamp;

            if (tab.IsDirty)
            {
                // 有未保存内容 → 绝不覆盖，提示用户自己决定
                Notify($"{tab.Title} 被外部修改，你的未保存内容已保留");
                return;
            }

            try
            {
                var isActive = tab == Active;
                var scroll = isActive && _previewScroll != null ? _previewScroll.scrollOffset.y : tab.ScrollY;

                using (var stream = tab.Source.OpenRead())
                {
                    var text = Document.TextFileReader.ReadAll(stream, ForcedEncoding(), out var encoding);
                    tab.Model.Load(tab.Path, text, encoding);
                }

                // 重载后再对一次指纹：写入方可能还没关闭文件，mtime 会再变一次
                tab.DiskStamp = Document.DocumentTab.StampOf(tab.Path);

                if (isActive)
                {
                    _editor.Text = tab.Model.Text;
                    _editor.SetCursor(tab.Model.Cursor);
                    RenderDocument();
                    if (scroll > 0f && _previewScroll != null)
                        _previewScroll.schedule
                            .Execute(() => _previewScroll.scrollOffset = new Vector2(0, scroll))
                            .ExecuteLater(0);
                }

                RebuildFileList();
                UpdateTitle();
                UpdateStatus();
                SecureLog.Info($"[Watch] 外部修改已重载: {tab.Path}");
                Notify($"{tab.Title} 已更新（外部修改）");
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Watch] 重载外部修改失败: " + e.Message);
            }
        }

        /// <summary>窗口重新获得焦点时补一次指纹校验（watcher 漏事件时唯一的兜底）。</summary>
        private void OnApplicationFocusChanged(bool focused)
        {
            if (!focused)
            {
                StopMiddleScroll();
                return;
            }

            // 从最小化还原：内容轻淡入
            if (_minimizedByButton)
            {
                _minimizedByButton = false;
                if (!ReduceMotion)
                {
                    SetRootChildrenOpacityInstant(0f);
                    _root.schedule.Execute(() => FadeRootChildren(1f, 0.2f)).ExecuteLater(16);
                    _root.schedule.Execute(ResetRootChildrenOpacity).ExecuteLater(300);
                }
            }

            // 刚切回来文件可能还在写，稍等一下再比
            _root.schedule.Execute(PollExternalChanges).ExecuteLater(400);
            _root.schedule.Execute(PollDroppedFiles).ExecuteLater(50);
        }

        // ==================== 拖拽入窗（T4-01） ====================

        /// <summary>由启动流程调用：Windows 上装好 WM_DROPFILES 钩子。</summary>
        public void EnableFileDrop()
        {
            _fileDropReady = FileDrop.Install();
            SecureLog.Info(_fileDropReady ? "[Drop] 拖拽入窗已启用" : "[Drop] 拖拽入窗不可用（平台不支持或装钩子失败）");
        }

        private void PollDroppedFiles()
        {
            if (!_fileDropReady) return;

            var paths = FileDrop.TakePending();
            if (paths == null || paths.Count == 0) return;

            AcceptDroppedPaths(paths);
        }

        /// <summary>
        /// 处理拖进来的路径：目录展开成其中的 Markdown，文件按扩展名过滤；
        /// 皮肤压缩包（.zip）直接安装并切换皮肤。
        /// 一次最多开 12 个标签，避免手滑拖进一个几百文件的目录。
        /// </summary>
        public void AcceptDroppedPaths(IEnumerable<string> paths)
        {
            if (paths == null) return;

            var files = new List<string>();
            var skinZips = new List<string>();
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;

                try
                {
                    if (Directory.Exists(raw))
                    {
                        foreach (var file in MarkdownFileScanner.Scan(raw))
                            if (files.Count < 12) files.Add(file);
                    }
                    else if (Document.DocumentFormats.IsSupported(raw))
                    {
                        files.Add(raw);
                    }
                    else if (Theme.SkinPackage.IsArchive(raw))
                    {
                        skinZips.Add(raw);
                    }
                }
                catch (Exception e)
                {
                    SecureLog.Warn("[Drop] 处理拖入路径失败: " + e.Message);
                }

                if (files.Count >= 12 && skinZips.Count >= 4) break;
            }

            var hadSettings = _settingsLayer != null;
            var appliedSkins = 0;
            foreach (var zip in skinZips)
            {
                var result = Theme.SkinPackage.Install(zip);
                if (!result.Success)
                {
                    Notify(result.Message);
                    continue;
                }

                _theme.Apply(result.SkinId);
                var prefs = SettingsRoot.appearance;
                prefs.skinId = _theme.CurrentSkinId;
                _settings?.Save();
                appliedSkins++;
                Notify("已应用皮肤：" + result.SkinName);
            }

            if (appliedSkins > 0 && hadSettings)
            {
                OpenSettings();
                SelectSettingsTab(1);
            }

            if (files.Count == 0)
            {
                if (appliedSkins == 0) Notify("拖入的文件里没有 Markdown 文档或皮肤压缩包");
                return;
            }

            var opened = 0;
            foreach (var file in files)
                if (OpenDocument(file)) opened++;

            if (opened > 0 && appliedSkins == 0) Notify($"已打开拖入的 {opened} 个文档");
        }

        // ==================== 最近打开（T4-03） ====================

        private void PushRecent(string path, string title = null)
        {
            if (string.IsNullOrEmpty(path)) return;

            Document.RecentStore.Touch(_recent, path, title, DateTime.UtcNow.Ticks);

            var limit = Mathf.Clamp(FilePrefs.recentLimit, 1, 50);
            if (_recent.Count > limit) _recent.RemoveRange(limit, _recent.Count - limit);

            SaveRecent();
        }

        private void SaveRecent()
        {
            UpdateRecentProgress();
            _recentStore?.Save(_recent);
        }

        /// <summary>把当前阅读进度写回最近列表（0–1）。</summary>
        private void UpdateRecentProgress()
        {
            if (_recent.Count == 0 || _previewScroll == null || string.IsNullOrEmpty(_currentPath)) return;

            var view = _previewScroll.contentViewport.layout.height;
            var content = _previewScroll.contentContainer.layout.height;
            var max = content - view;
            var ratio = max > 1f ? Mathf.Clamp01(_previewScroll.scrollOffset.y / max) : 0f;

            Document.RecentStore.SetProgress(_recent, _currentPath, ratio);
        }

        // ==================== 会话恢复（T4-08） ====================

        /// <summary>
        /// 写会话快照。切标签、开关文档、退出、以及每 5s 都会调一次，
        /// 所以这里必须足够便宜（没有做任何 IO 之外的重复计算）。
        /// </summary>
        public void SaveSession()
        {
            if (_sessionStore == null) return;

            RememberScroll();
            UpdateRecentProgress();

            var record = new Document.SessionRecord
            {
                leftBarWidth = _leftWidth,
                mode = (int)_mode,
                zoom = _zoom,
                activeIndex = 0,
            };

            // 窗口
            if (WindowControls.TryGetRect(out var rect))
            {
                record.maximized = WindowControls.IsMaximized();
                record.windowX = rect.X;
                record.windowY = rect.Y;
                record.windowWidth = rect.Width;
                record.windowHeight = rect.Height;
            }

            // 只记有路径的标签：未命名的草稿由 DraftStore 负责
            var paths = new List<string>();
            var scrolls = new List<float>();
            for (var i = 0; i < _tabs.Count; i++)
            {
                var tab = _tabs[i];
                if (string.IsNullOrEmpty(tab.Path)) continue;

                if (i == _activeTab) record.activeIndex = paths.Count;
                paths.Add(tab.Path);
                scrolls.Add(tab.ScrollY);
            }

            record.paths = paths.ToArray();
            record.scrolls = scrolls.ToArray();

            _sessionStore.Save(record);
        }

        /// <summary>
        /// 按上次会话恢复：窗口、左栏宽度、缩放、开着的文档、激活项、滚动位置、模式。
        /// 一个文档都恢复不出来就返回 false，交给启动流程走兜底路径。
        /// </summary>
        public bool TryRestoreSession()
        {
            var record = _sessionStore?.Load();
            if (record == null) return false;

            ApplySessionWindow(record);
            ApplySessionLayout(record);

            var restored = 0;
            for (var i = 0; i < record.paths.Length; i++)
            {
                var path = record.paths[i];
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                if (!OpenDocument(path)) continue;

                var tab = _tabs[_tabs.Count - 1];
                if (i < record.scrolls.Length) tab.ScrollY = record.scrolls[i];

                // 这个文档上次有未保存内容 → 顶回草稿（标题的 ● 会亮）
                ApplyDraftToTab(tab);
                restored++;
            }

            if (restored == 0)
            {
                // 记录里的文件全没了：清掉会话，别每次启动都白跑一遍
                _sessionStore?.Clear();
                SecureLog.Info("[Session] 上次的文档都不在了，按无会话处理");
                return false;
            }

            if (record.activeIndex > 0 && record.activeIndex < _tabs.Count)
                SwitchToTab(record.activeIndex);

            var active = Active;
            if (active != null && active.ScrollY > 0f && _previewScroll != null)
            {
                var y = active.ScrollY;
                _previewScroll.schedule
                    .Execute(() => _previewScroll.scrollOffset = new Vector2(0, y))
                    .ExecuteLater(0);
            }

            if (record.mode >= 0 && record.mode <= 2) _modeSwitch?.Select(record.mode);

            RebuildFileList();
            UpdateTitle();
            UpdateStatus();

            SecureLog.Info($"[Session] 已恢复 {restored} 个文档，激活第 {record.activeIndex + 1} 个，模式 {record.mode}");
            return true;
        }

        private void ApplySessionWindow(Document.SessionRecord record)
        {
            if (record.windowWidth <= 0 || record.windowHeight <= 0) return;

            // 拔掉副屏后不能把窗口恢复到看不见的地方
            var displays = new List<DisplayInfo>();
            Screen.GetDisplayLayout(displays);
            if (displays.Count == 0) return;

            var onScreen = Document.SessionStore.IsOnScreen(
                record.windowX, record.windowY, record.windowWidth, record.windowHeight,
                displays.Count, i =>
                {
                    var area = displays[i].workArea;   // 工作区已扣掉任务栏
                    return (area.x, area.y, area.width, area.height);
                });

            if (!onScreen)
            {
                SecureLog.Info("[Session] 上次的窗口位置已不在任何屏幕内，保持默认");
                return;
            }

            WindowControls.TrySetRect(record.windowX, record.windowY, record.windowWidth, record.windowHeight);
            if (record.maximized) _root.schedule.Execute(() => WindowControls.SetMaximized(true)).ExecuteLater(80);
        }

        /// <summary>设置左栏宽度（会话恢复用），夹在允许范围内。</summary>
        private void SetLeftBarWidth(float width)
        {
            _leftWidth = Mathf.Clamp(width, LeftBarMin, LeftBarMax);
            if (_leftBar == null) return;

            _leftBar.style.width = _leftWidth;
            _leftBar.style.minWidth = _leftWidth;
        }

        private void ApplySessionLayout(Document.SessionRecord record)
        {
            if (record.leftBarWidth >= LeftBarMin && record.leftBarWidth <= LeftBarMax)
                SetLeftBarWidth(record.leftBarWidth);

            if (record.zoom > 0.4f && record.zoom < 3f) SetZoom(record.zoom);
        }

        /// <summary>把某个标签的草稿顶上去（不动激活项也没问题，切回来自然会显示）。</summary>
        private bool ApplyDraftToTab(Document.DocumentTab tab)
        {
            if (tab == null || _draft == null || string.IsNullOrEmpty(tab.Path)) return false;

            var record = _draft.TryLoad(tab.Path);
            if (record == null || Document.DraftStore.IsStale(record)) return false;

            tab.Model.SetText(record.text, record.cursor, coalesce: false);
            if (tab == Active)
            {
                _editor.Text = record.text;
                _editor.SetCursor(record.cursor);
                RenderDocument();
            }

            _lastDraftText = record.text;
            SecureLog.Info($"[Draft] 标签 {tab.Title} 恢复未保存内容（{record.text.Length} 字符）");
            return true;
        }

        private void OnApplicationQuitting()
        {
            // 未保存的内容先落草稿，再记会话 —— 顺序不能反，否则恢复的是旧内容
            foreach (var tab in _tabs)
                if (tab.IsDirty) SaveDraft(tab);

            SaveRecent();
            SaveSession();

            foreach (var tab in _tabs) tab.Source?.Dispose();
            FileDrop.Uninstall();
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(_currentPath))
            {
                Notify("没有可保存的文件");
                return;
            }

            try
            {
                var tab = Active;
                var source = EnsureSource(tab);
                using (var stream = source.OpenWrite())
                    Document.TextFileReader.WriteAll(stream, _model.Text, EncodingForWrite(_model.Encoding));

                _model.MarkSaved();
                tab?.MarkSavedToDisk();     // 自己写的：把指纹对齐，别让 watcher 当成外部修改
                _draft?.Clear(_currentPath);
                _lastDraftText = null;
                UpdateTitle();
                UpdateStatus();
                Notify("已保存 " + Path.GetFileName(_currentPath));
            }
            catch (Exception e)
            {
                SecureLog.Error("[Shell] 保存失败: " + _currentPath, e);
                Notify("保存失败：" + e.Message);
            }
        }

        private void Undo()
        {
            if (_model.Undo())
            {
                _editor.Text = _model.Text;
                _editor.SetCursor(_model.Cursor);
                UpdateTitle();
            }
        }

        private void Redo()
        {
            if (_model.Redo())
            {
                _editor.Text = _model.Text;
                _editor.SetCursor(_model.Cursor);
                UpdateTitle();
            }
        }

        private void RegisterShortcuts()
        {
            // Esc 单独处理：关查找条 / 关「我的」卡片，不要求修饰键
            _root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;

                if (_androidBrowser != null) { CloseAndroidBrowser(); evt.StopPropagation(); return; }
                if (_settingsLayer != null) { CloseSettings(); evt.StopPropagation(); return; }
                if (_confirmLayer != null) { CloseConfirm(); evt.StopPropagation(); return; }
                if (_myPanel != null) { CloseMyPanel(); evt.StopPropagation(); return; }
                if (ZoomPopupOpen) { CloseZoomPopup(); evt.StopPropagation(); return; }
                if (_findBar != null && _findBar.IsOpen) { _findBar.Close(); evt.StopPropagation(); }
            }, TrickleDown.TrickleDown);

            _root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (!evt.ctrlKey && !evt.commandKey) return;

                switch (evt.keyCode)
                {
                    case KeyCode.S:
                        if (evt.shiftKey) SaveAs(); else Save();
                        evt.StopPropagation();
                        break;
                    case KeyCode.O:
                        OpenViaPicker();
                        evt.StopPropagation();
                        break;
                    case KeyCode.B:
                        ApplyFormat(MarkdownFormat.Bold);
                        evt.StopPropagation();
                        break;
                    case KeyCode.I:
                        ApplyFormat(MarkdownFormat.Italic);
                        evt.StopPropagation();
                        break;
                    case KeyCode.Alpha1:
                    case KeyCode.Keypad1:
                        _modeSwitch?.Select(0);
                        evt.StopPropagation();
                        break;
                    case KeyCode.Alpha2:
                    case KeyCode.Keypad2:
                        _modeSwitch?.Select(1);
                        evt.StopPropagation();
                        break;
                    case KeyCode.Alpha3:
                    case KeyCode.Keypad3:
                        _modeSwitch?.Select(2);
                        evt.StopPropagation();
                        break;
                    case KeyCode.Z:
                        if (evt.shiftKey) Redo(); else Undo();
                        evt.StopPropagation();
                        break;
                    case KeyCode.Y:
                        Redo();
                        evt.StopPropagation();
                        break;
                    case KeyCode.LeftBracket:
                        ToggleBar(_leftBar);
                        evt.StopPropagation();
                        break;
                    case KeyCode.RightBracket:
                        ToggleBar(_rightBar);
                        evt.StopPropagation();
                        break;
                    case KeyCode.C:
                        // 焦点在文本框里时归文本框自己（原生 Ctrl+C 复制它的选区）；
                        // 阅读/分栏预览的选区是自绘的、没有 TextField 选区，得我们把拼好的文本写进剪贴板
                        if (IsTextFieldFocused()) return;

                        if (TryGetPreviewSelection(out var previewSelection))
                        {
                            GUIUtility.systemCopyBuffer = previewSelection;
                            ClosePreviewContextMenu();
                            Notify("已复制");
                            evt.StopPropagation();
                        }
                        break;
                    case KeyCode.F:
                        OpenFind();
                        evt.StopPropagation();
                        break;
                    case KeyCode.H:
                        // 替换行已移除：Ctrl+H 与 Ctrl+F 等价
                        OpenFind();
                        evt.StopPropagation();
                        break;
                }
            }, TrickleDown.TrickleDown);
        }

        /// <summary>当前焦点是否落在任意文本输入框里（正文编辑器、查找框、搜索框等）。</summary>
        private bool IsTextFieldFocused()
        {
            var focused = _root?.panel?.focusController?.focusedElement as VisualElement;
            for (var e = focused; e != null; e = e.parent)
                if (e is TextField) return true;
            return false;
        }

        private void ShowModePlaceholder()
        {
            var wrap = Ui.Column();
            wrap.style.flexGrow = 1;
            wrap.style.alignItems = Align.Center;
            wrap.style.justifyContent = Justify.Center;
            wrap.style.paddingTop = 120;

            var title = Ui.Text(_mode == AppMode.Edit ? "编辑模式" : "分栏模式", "mm-text--title");
            title.style.marginBottom = T.SpacingS;
            wrap.Add(title);

            var hint = Ui.Text("将于 M2 开放：编辑态、格式工具栏、保存与撤销重做", "mm-text--muted");
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            wrap.Add(hint);

            var back = Ui.Btn("返回阅读", "mm-btn--small", () => _modeSwitch?.Select(0));
            back.style.marginTop = T.SpacingL;
            wrap.Add(back);

            _content.Add(wrap);
        }

        private void ShowEmptyState()
        {
            var wrap = Ui.Column();
            wrap.style.flexGrow = 1;
            wrap.style.alignItems = Align.Center;
            wrap.style.justifyContent = Justify.Center;
            wrap.style.paddingTop = 80;

            var title = Ui.Text("还没有打开文档", "mm-text--title");
            title.style.marginBottom = T.SpacingS;
            wrap.Add(title);

            var hint = Ui.Text("从左侧「当前目录」选一个 Markdown 文件", "mm-text--muted");
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            wrap.Add(hint);

            _content.Add(wrap);
        }

        /// <summary>
        /// 大纲栏的滚轮：指针落在大纲视口里就由这里直接改 scrollOffset。
        /// <para>
        /// 不交给 ScrollView 自带的滚轮处理，是因为它的派发目标会命中过期缓存
        /// （编辑器那段注释里已经踩过一次：分栏下滚轮偶发落到预览），
        /// 大纲外面还套了一层折叠面板，更容易被正文抢走，表现就是「滚轮滚不动」。
        /// </para>
        /// </summary>
        private void OnOutlineWheel(WheelEvent evt)
        {
            if (_outlineScroll == null || _outlineHost == null) return;

            // 指针是否落在大纲视口里：用事件自带的 mousePosition（一定带着事件发生时的真实坐标），
            // 不用自己跟踪的 _lastPointerPanelPos —— 后者只在 PointerMove 时更新，指针没动过就是 0
            if (!_outlineScroll.worldBound.Contains(evt.mousePosition)) return;   // 不在大纲里就不拦，预览与编辑器各走各的

            var viewH = _outlineScroll.contentViewport.layout.height;
            var contentH = _outlineHost.layout.height;
            var max = Mathf.Max(0f, contentH - viewH);
            if (max <= 0.1f) return;    // 没溢出就不吃事件

            // UITK 的 delta.y 向下为正，与 scrollOffset 同向
            var y = Mathf.Clamp(_outlineScroll.scrollOffset.y + evt.delta.y * 20f, 0f, max);
            _outlineScroll.scrollOffset = new Vector2(0f, y);
            evt.StopPropagation();
        }

        /// <summary>
        /// 左栏列表滚轮：指针落在列表视口里才驱动，其余情况原样放行（正文、大纲各走各的）。
        /// 滚轮量乘 20，与大纲栏一致。
        /// </summary>
        private void OnLeftBarWheel(WheelEvent evt)
        {
            if (_leftScroll == null || _leftScrollHost == null) return;
            if (!_leftScroll.worldBound.Contains(evt.mousePosition)) return;

            var viewH = _leftScroll.contentViewport.layout.height;
            var max = Mathf.Max(0f, _leftScrollHost.layout.height - viewH);
            if (max <= 0.1f) return;    // 没溢出就不吃事件

            var y = Mathf.Clamp(_leftScroll.scrollOffset.y + evt.delta.y * 20f, 0f, max);
            _leftScroll.scrollOffset = new Vector2(0f, y);
            evt.StopPropagation();
        }

        private void RebuildOutline()
        {
            _outlineHost.Clear();
            _outlineRows.Clear();
            _activeAnchor = null;

            var outline = _rendered?.Outline;
            if (outline == null || outline.Count == 0)
            {
                var empty = Ui.Text("本文档没有标题", "mm-text--caption");
                empty.style.paddingTop = T.SpacingS;
                _outlineHost.Add(empty);
                return;
            }

            foreach (var node in outline) AddOutlineNode(node, 0);

            // 建完先定一次高亮；构建期视口高度还是 0，布局完成后再补一次，
            // 否则首屏那一条要等用户滚动才会上色
            UpdateOutlineActive();
        }

        private void AddOutlineNode(MarkdownOutlineNode node, int depth)
        {
            var row = Ui.Row();
            row.style.marginBottom = 1;
            row.style.paddingTop = 2;
            row.style.paddingBottom = 2;
            row.style.paddingRight = T.SpacingS;

            var dot = new VisualElement();
            dot.style.width = 5;
            dot.style.height = 5;
            dot.style.borderTopLeftRadius = 999;
            dot.style.borderTopRightRadius = 999;
            dot.style.borderBottomLeftRadius = 999;
            dot.style.borderBottomRightRadius = 999;
            dot.style.flexShrink = 0;
            dot.style.marginLeft = T.SpacingXs + depth * T.SpacingM;
            dot.style.marginRight = T.SpacingS;
            dot.style.backgroundColor = depth == 0 ? T.Accent : ColorUtil.WithAlpha(T.InkDark, 0.32f);
            row.Add(dot);

            var item = Ui.Text(node.Text, "mm-listitem");
            // 宽度先归零再由 flexGrow 撑满：否则文字的未折行宽度会顶宽滚动内容列，
            // 折行点落到面板之外，右侧字符被视口裁掉
            item.style.width = 0;
            item.style.flexGrow = 1;
            item.style.paddingLeft = 0;
            item.style.whiteSpace = WhiteSpace.Normal;
            item.style.unityFontStyleAndWeight = depth == 0 ? FontStyle.Bold : FontStyle.Normal;
            if (depth > 0) item.style.opacity = 0.85f;
            row.Add(item);

            row.RegisterCallback<ClickEvent>(_ => ScrollToAnchor(node.AnchorId));
            _outlineHost.Add(row);
            _outlineRows.Add((row, dot, item, node.AnchorId, depth));

            foreach (var child in node.Children) AddOutlineNode(child, depth + 1);
        }

        /// <summary>
        /// 滚动时高亮当前章节：取「最后一个已滚过视口顶部的标题」。
        /// 用 worldBound 比较，锚点元素在滚动内容里，坐标已经是面板坐标。
        /// </summary>
        /// <summary>
        /// 把首屏预算之外的块分帧补齐（T3-07）。
        /// 每帧最多 40 块，填完把总耗时打进日志，方便量「1MB 首屏」。
        /// </summary>
        private void ScheduleProgressiveFill(Markdown.MarkdownRenderResult result, System.Diagnostics.Stopwatch watch)
        {
            if (result == null || !result.HasPending) return;

            var total = result.PendingCount;
            IVisualElementScheduledItem item = null;

            item = _root.schedule.Execute(() =>
            {
                try
                {
                    result.FillNext(200);
                }
                catch (Exception e)
                {
                    SecureLog.Error("[Fill] 补齐失败", e);
                    item?.Pause();
                    return;
                }

                if (!result.HasPending)
                {
                    item?.Pause();
                    SecureLog.Info($"[Render] 补齐 {total} 块，总计 {watch.ElapsedMilliseconds}ms");
                }
            }).Every(1);   // 每帧补一批：40 块/16ms 时 1MB 要 5 秒才补完
        }

        private void UpdateOutlineActive()
        {
            if (_outlineRows.Count == 0 || _rendered == null || _previewScroll == null) return;

            var viewport = _previewScroll.contentViewport;
            if (viewport == null || viewport.layout.height <= 0) return;

            // 顶部留 60px 提前量：标题刚露头就算进入该章节
            var top = viewport.worldBound.yMin + 60;
            var active = _outlineRows[0].Anchor;

            foreach (var entry in _outlineRows)
            {
                if (!_rendered.Anchors.TryGetValue(entry.Anchor, out var element)) continue;
                if (element.worldBound.yMin > top) break;
                active = entry.Anchor;
            }

            if (active == _activeAnchor) return;
            _activeAnchor = active;

            foreach (var entry in _outlineRows)
            {
                var on = entry.Anchor == active;
                entry.Text.style.color = on
                    ? T.Accent
                    : ColorUtil.WithAlpha(T.InkDark, 0.82f);
                entry.Text.style.unityFontStyleAndWeight =
                    on || entry.Depth == 0 ? FontStyle.Bold : FontStyle.Normal;
                entry.Dot.style.backgroundColor = on
                    ? T.Accent
                    : ColorUtil.WithAlpha(T.InkDark, entry.Depth == 0 ? 0.32f : 0.22f);
                entry.Dot.style.width = on ? 7 : 5;
                entry.Dot.style.height = on ? 7 : 5;
            }
        }

        private void ScrollToAnchor(string anchorId)
        {
            if (_rendered == null) return;
            if (!_rendered.Anchors.TryGetValue(anchorId, out var element)) return;
            _previewScroll.ScrollTo(element);
        }

        // ==================== 左栏列表 ====================

        private void RebuildFileList()
        {
            _fileListHost.Clear();
            _recentHost.Clear();

            // 打开的标签置顶（粉点），历史记录在后（灰点）。
            // 只显示 _recent.Take(6) 会把排在后面的已开标签漏掉，所以两段分开算。
            for (var i = 0; i < _tabs.Count; i++) _recentHost.Add(TabRow(i));

            var history = 0;
            foreach (var entry in _recent)
            {
                if (history >= Mathf.Clamp(FilePrefs.recentLimit, 1, 50)) break;
                if (entry == null || string.IsNullOrEmpty(entry.path)) continue;
                if (_tabs.Exists(t => t.Matches(entry.path))) continue;   // 已开的不重复列出

                _recentHost.Add(FileRow(entry.path, true, Document.RecentStore.Describe(entry)));
                history++;
            }

            if (_tabs.Count == 0 && history == 0)
            {
                var empty = Ui.Text("暂无记录", "mm-text--caption");
                empty.style.paddingTop = 4;
                _recentHost.Add(empty);
            }

            if (string.IsNullOrEmpty(_currentPath))
            {
                var hint = Ui.Text("打开文档后显示同目录文件", "mm-text--caption");
                hint.style.paddingTop = 4;
                hint.style.whiteSpace = WhiteSpace.Normal;
                _fileListHost.Add(hint);
                return;
            }

            var dir = Path.GetDirectoryName(_currentPath);
            var files = MarkdownFileScanner.Scan(dir);

            if (files.Count == 0)
            {
                _fileListHost.Add(Ui.Text("该目录没有 Markdown 文件", "mm-text--caption"));
                return;
            }

            foreach (var file in files)
            {
                _fileListHost.Add(FileRow(file, false));
            }
        }

        /// <summary>
        /// 标签行：左边一颗粉点，指针移上来时换成关闭按钮。
        /// 点行切换标签，点按钮关闭 —— 两件事共用一个 16px 槽位。
        /// </summary>
        private VisualElement TabRow(int index)
        {
            var tab = _tabs[index];
            var isActive = index == _activeTab;

            var row = Ui.Row();
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;
            row.style.paddingLeft = T.SpacingS;
            row.style.paddingRight = T.SpacingS;
            row.style.marginBottom = 2;
            row.AddToClassList("mm-listitem");
            if (isActive) row.AddToClassList("mm-listitem--active");

            var slot = new VisualElement { pickingMode = PickingMode.Position };
            slot.style.width = 16;
            slot.style.height = 16;
            slot.style.flexShrink = 0;
            slot.style.marginRight = T.SpacingXs;
            slot.style.justifyContent = Justify.Center;
            slot.style.alignItems = Align.Center;

            // 常态：粉点（未保存的标签点旁边加个小圆环也说不清，先不加）
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.width = 6;
            dot.style.height = 6;
            dot.style.borderTopLeftRadius = 999;
            dot.style.borderTopRightRadius = 999;
            dot.style.borderBottomLeftRadius = 999;
            dot.style.borderBottomRightRadius = 999;
            dot.style.backgroundColor = T.Accent;
            slot.Add(dot);

            // 悬停：换成关闭按钮
            var close = new VisualElement { pickingMode = PickingMode.Ignore };
            close.style.width = 10;
            close.style.height = 10;
            close.style.display = DisplayStyle.None;
            Ui.SetBackground(close, "UI/window/glyph_close");
            close.style.unityBackgroundImageTintColor = T.Accent;
            slot.Add(close);

            row.RegisterCallback<PointerEnterEvent>(_ =>
            {
                dot.style.display = DisplayStyle.None;
                close.style.display = DisplayStyle.Flex;
            });

            row.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                dot.style.display = DisplayStyle.Flex;
                close.style.display = DisplayStyle.None;
            });

            slot.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();   // 别让行上的「切换」也跟着触发
                CloseTab(index);
            });

            row.Add(slot);   // ← 槽位必须先挂进行里

            var name = Ui.Text(tab.Title, "mm-listitem");
            name.style.flexGrow = 1;
            name.style.whiteSpace = WhiteSpace.NoWrap;
            name.style.overflow = Overflow.Hidden;
            name.style.textOverflow = TextOverflow.Ellipsis;
            // 当前标签用强调色加粗：皮肤底图很花，只靠 mm-listitem--active 的底色看不出来
            if (isActive)
            {
                name.style.color = T.Accent;
                name.style.unityFontStyleAndWeight = FontStyle.Bold;
            }
            row.Add(name);

            if (tab.IsDirty)
            {
                var mark = Ui.Text("●", "mm-listitem");
                mark.style.marginLeft = 2;
                mark.style.color = T.Accent;
                row.Add(mark);
            }

            row.RegisterCallback<ClickEvent>(_ => SwitchToTab(index));
            row.tooltip = tab.Path;

            return row;
        }

        /// <summary>
        /// 把一条记录移出「最近打开」：只删记录，不动磁盘上的文件。
        /// 记录列表是整份落盘的（{ConfigDir}/recent.json），删完立刻写回去。
        /// </summary>
        private void ForgetRecent(string path)
        {
            if (!Document.RecentStore.Forget(_recent, path)) return;

            _recentStore?.Save(_recent);
            RebuildFileList();
            Notify("已移出最近打开：" + Path.GetFileName(path));
        }

        private VisualElement FileRow(string path, bool withDot, string tip = null)
        {
            var row = Ui.Row();
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;
            row.style.paddingLeft = T.SpacingS;
            row.style.paddingRight = T.SpacingS;
            row.style.marginBottom = 2;
            row.AddToClassList("mm-listitem");
            if (string.Equals(path, _currentPath, StringComparison.OrdinalIgnoreCase))
                row.AddToClassList("mm-listitem--active");

            // 失效项灰显（T4-03）：文件被删/改名后仍然留在列表里，但一眼看得出点不动
            var missing = !File.Exists(path);
            if (missing)
            {
                row.style.opacity = 0.45f;
                row.tooltip = path + "\n（文件已不存在）";
            }
            else
            {
                row.tooltip = string.IsNullOrEmpty(tip) ? path : path + "\n" + tip;
            }

            if (withDot)
            {
                // 圆点兼「移出最近打开」按钮：16px 槽位（与标签行同宽，两段文字才对齐），
                // 指针进来时小点换成 ×，点一下只删记录、不动文件
                var slot = new VisualElement { name = "mm-recent-slot", pickingMode = PickingMode.Position };
                slot.style.width = 16;
                slot.style.height = 16;
                slot.style.flexShrink = 0;
                slot.style.marginRight = T.SpacingXs;
                slot.style.justifyContent = Justify.Center;
                slot.style.alignItems = Align.Center;

                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.style.width = 6;
                dot.style.height = 6;
                dot.style.borderTopLeftRadius = 999;
                dot.style.borderTopRightRadius = 999;
                dot.style.borderBottomLeftRadius = 999;
                dot.style.borderBottomRightRadius = 999;
                dot.style.backgroundColor = string.Equals(path, _currentPath, StringComparison.OrdinalIgnoreCase)
                    ? T.Accent
                    : ColorUtil.WithAlpha(T.InkDark, 0.28f);
                slot.Add(dot);

                var forget = new VisualElement { pickingMode = PickingMode.Ignore };
                forget.style.width = 11;
                forget.style.height = 11;
                forget.style.display = DisplayStyle.None;
                Ui.SetBackground(forget, "UI/window/glyph_close");
                slot.Add(forget);

                slot.tooltip = "点 × 移出最近打开";

                // 悬停判定放在整行上（与标签行一致）：16px 的圆点太难瞄，
                // 指针落在这一行的任何位置都让 × 现出来，点哪儿都还是打开文档
                row.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    dot.style.display = DisplayStyle.None;
                    forget.style.display = DisplayStyle.Flex;
                });
                row.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    dot.style.display = DisplayStyle.Flex;
                    forget.style.display = DisplayStyle.None;
                });

                slot.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();    // 别把行上的「打开文档」也带出来
                    ForgetRecent(path);
                });

                row.Add(slot);
            }
            else
            {
                row.style.paddingLeft = T.SpacingL;
            }

            var name = Ui.Text(Path.GetFileName(path), "mm-text");
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.overflow = Overflow.Hidden;
            name.style.whiteSpace = WhiteSpace.NoWrap;
            name.style.textOverflow = TextOverflow.Ellipsis;
            name.style.unityTextAlign = TextAnchor.MiddleLeft;
            // 行盒显式给定并留足余量：字号 16 的文件名靠字体自带行高撑盒时，
            // 基线以下（下划线、句点、降部）会被 overflow:hidden 裁掉
            name.style.height = T.BodySize + 10;
            name.style.fontSize = T.BodySize - 1;
            row.Add(name);

            row.RegisterCallback<ClickEvent>(_ => OpenDocument(path));
            SkinBinder.Bind(row, T);
            return row;
        }

        private void FilterFileList(string keyword)
        {
            var normalized = (keyword ?? string.Empty).Trim();

            foreach (var child in _fileListHost.Children())
            {
                var text = child.Q<Label>()?.text ?? string.Empty;
                child.style.display = normalized.Length == 0 ||
                                      text.IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;
            }
        }

        // ==================== 状态栏与进度 ====================

        private void UpdateStatus()
        {
            if (_statusInfo == null) return;

            if (string.IsNullOrEmpty(_currentPath))
            {
                _statusInfo.text = "就绪";
                return;
            }

            var chars = _mode == AppMode.Read
                ? (_rendered?.CharCount ?? 0)
                : MarkdownRenderer.CountChars(_model.Text);
            var lines = string.IsNullOrEmpty(_currentText) ? 0 : _currentText.Count(c => c == '\n') + 1;
            var enc = _currentEncoding?.WebName?.ToUpperInvariant() ?? "UTF-8";
            var headings = _rendered?.HeadingCount ?? 0;

            var dirty = _model.IsDirty ? " · 未保存" : string.Empty;
            _statusInfo.text = $"{Path.GetFileName(_currentPath)} · {chars:N0} 字 · {lines:N0} 行 · {headings} 个标题 · {enc}{dirty}";

            // 状态栏在打开/切标签/每次编辑后都会走一遍，顺带把大文档提示对齐到当前文档
            RefreshLargeDocHint();
        }

        private void UpdateProgress()
        {
            if (_previewScroll?.verticalScroller == null || _statusPercent == null) return;

            _statusPercent.text = Mathf.RoundToInt(ReadProgressRatio() * 100f) + "%";
        }

        // ==================== 主题 ====================

        private void OnThemeChanged(SkinTokens tokens)
        {
            _theme.Changed -= OnThemeChanged;

            // 块里的颜色是内联样式，换肤后复用会留下旧色
            _blockCache.Clear();

            Build();
            RenderDocument();
            RebuildFileList();
        }

        private void CycleSkin()
        {
            var skins = _theme.AvailableSkins();
            if (skins.Count <= 1)
            {
                Notify("只找到一套皮肤，把皮肤压缩包（.zip）拖入窗口即可添加");
                return;
            }

            var index = 0;
            for (var i = 0; i < skins.Count; i++)
                if (string.Equals(skins[i].Id, _theme.CurrentSkinId, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }

            var next = skins[(index + 1) % skins.Count];
            SwitchSkin(next.Id);
        }

        /// <summary>切换皮肤并记住选择；之前在设置面板里的话换完仍停在外观页。</summary>
        private void SwitchSkin(string id)
        {
            if (string.IsNullOrEmpty(id)) return;

            var hadSettings = _settingsLayer != null;
            if (!string.Equals(id, _theme.CurrentSkinId, StringComparison.OrdinalIgnoreCase))
                _theme.Apply(id);   // 触发 OnThemeChanged：整棵树重建 + 预览重渲染

            var prefs = SettingsRoot.appearance;
            if (!string.Equals(prefs.skinId, _theme.CurrentSkinId, StringComparison.OrdinalIgnoreCase))
            {
                prefs.skinId = _theme.CurrentSkinId;
                _settings?.Save();
            }

            if (hadSettings)
            {
                OpenSettings();
                SelectSettingsTab(1);
            }

            Notify("已切换到皮肤：" + (_theme.Tokens.Meta?.name ?? id));
        }

        // ==================== 杂项 ====================

        private void ToggleBar(VisualElement bar)
        {
            if (bar == null) return;

            var show = bar.style.display.value == DisplayStyle.None;
            bar.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

            // 窄屏时左栏是绝对定位的浮层，展开后必须提到最前，
            // 否则会被中间内容盖住（UI Toolkit 没有 zIndex）
            if (show && _narrow && bar == _leftBar) bar.BringToFront();
        }

        private void Notify(string message)
        {
            if (_statusInfo != null) _statusInfo.text = message;
            SecureLog.Info("[Shell] " + message);
        }

        // ==================== 阅读模式选择与右键菜单 ====================

        private static readonly Regex RichTagPattern = new Regex(
            @"</?(?:color|b|i|s|u|size|mspace|align|sup|sub|mark|nobr)(?:=[^>]*)?\s*>|<a\b[^>]*>|</a>|<br\s*/?>",
            RegexOptions.Compiled);

        /// <summary>
        /// 渲染树每次重建后调用：关掉原生选择（只能在单个 TextElement 内生效且多元素互相抢占），
        /// 记录全部文字标签与纯文本，跨段选择由自绘高亮层 + 选择模型完成。
        /// </summary>
        private void EnablePreviewTextSelection()
        {
            _selectableLabels.Clear();
            _plainTexts.Clear();
            _caretCache.Clear();
            _selDragging = false;
            _selValid = false;
            _selAnchorLabel = null;
            _selFocusLabel = null;
            _selLayer = null;
            _labelLinks.Clear();

            if (_rendered?.Root == null) return;

            _selLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            _selLayer.style.position = Position.Absolute;
            _selLayer.style.left = 0;
            _selLayer.style.top = 0;
            _selLayer.style.right = 0;
            _selLayer.style.bottom = 0;

            foreach (var label in _rendered.Root.Query<Label>().Build())
            {
                label.selection.isSelectable = false;
                // 代码块左上角的语言名（csharp 之类）只是标签不是正文，
                // 进了可选列表会把跨块选择的文本塞一行语言名进去
                if (label.ClassListContains("mm-md-pre__lang")) continue;

                _selectableLabels.Add(label);
                var plain = ParsePreviewLinks(label.text ?? string.Empty, out var links);
                _plainTexts[label] = plain;
                if (links.Count > 0) _labelLinks[label] = links;
            }

            _content.Add(_selLayer);
        }

        private void OnPreviewPointerDown(PointerDownEvent evt)
        {
            // 代码块的复制按钮自己处理点击：别在这里把它当成拖选起点，
            // 否则点一下复制会顺带把选区清掉 / 拖出一条选择
            if (IsInsideCodeCopy(evt.target as VisualElement)) return;

            if (evt.button == 1)
            {
                evt.StopPropagation();
                ShowPreviewContextMenu(_root.WorldToLocal(evt.position));
                return;
            }

            if (evt.button != 0) return;

            var label = FindSelectableLabel(evt.target as VisualElement);

            // 点在超链接上：直接打开链接，不进入自定义选字
            if (label != null && TryHitPreviewLink(label, evt.position, out var linkUrl))
            {
                OpenExternalLink(linkUrl);
                evt.StopPropagation();
                return;
            }

            if (label == null)
            {
                ClearPreviewSelection();
                return;
            }

            evt.StopPropagation();
            _selDragging = true;
            _selAnchorLabel = label;
            _selFocusLabel = label;
            _selAnchorIndex = _selFocusIndex = IndexFromPosition(label, evt.position);
            _selValid = false;
            _caretCache.Clear();
            _selLayer?.Clear();
        }

        private void OnPreviewPointerMove(PointerMoveEvent evt)
        {
            if (!_selDragging) return;
            evt.StopPropagation();

            var focus = PickOrNearestLabel(evt.position) ?? _selAnchorLabel;
            _selFocusLabel = focus;
            _selFocusIndex = IndexFromPosition(focus, evt.position);

            _selValid = TryOrderSelection(out var from, out var fromIdx, out var to, out var toIdx) &&
                        (from != to || fromIdx != toIdx);
            UpdateSelectionVisual();
        }

        private void OnPreviewPointerUp(PointerUpEvent evt)
        {
            if (evt.button != 0 || !_selDragging) return;
            _selDragging = false;
            evt.StopPropagation();
        }

        // ---- 阅读模式超链接 ----

        /// <summary>
        /// 从 Label 的富文本里解析出纯文本和其中的 &lt;a href&gt; 链接区间（索引与纯文本一致），
        /// 用于按字符光标位置做点击命中。
        /// </summary>
        private static string ParsePreviewLinks(string raw, out List<PreviewLink> links)
        {
            links = new List<PreviewLink>();
            if (string.IsNullOrEmpty(raw)) return raw ?? string.Empty;

            var sb = new StringBuilder(raw.Length);
            var openStart = -1;
            string openUrl = null;
            var i = 0;
            while (i < raw.Length)
            {
                if (raw[i] == '<')
                {
                    var m = RichTagPattern.Match(raw, i);
                    if (m.Success && m.Index == i)
                    {
                        var tag = m.Value;
                        if (tag.StartsWith("<a", StringComparison.OrdinalIgnoreCase))
                        {
                            if (openUrl == null)
                            {
                                openUrl = ExtractHref(tag);
                                openStart = sb.Length;
                            }
                        }
                        else if (tag.StartsWith("</a>", StringComparison.OrdinalIgnoreCase))
                        {
                            if (openUrl != null && sb.Length > openStart)
                                links.Add(new PreviewLink { Start = openStart, End = sb.Length, Url = openUrl });
                            openUrl = null;
                            openStart = -1;
                        }

                        i += m.Length;
                        continue;
                    }
                }

                sb.Append(raw[i]);
                i++;
            }

            return sb.ToString();
        }

        private static string ExtractHref(string tag)
        {
            const string key = "href=\"";
            var idx = tag.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return string.Empty;
            var start = idx + key.Length;
            var end = tag.IndexOf('"', start);
            return end < 0 ? tag.Substring(start) : tag.Substring(start, end - start);
        }

        /// <summary>指针位置是否落在某个链接的文字区间上；字符矩形用现成的光标位置表估算。</summary>
        private bool TryHitPreviewLink(Label label, Vector2 panelPos, out string url)
        {
            url = null;
            if (label == null || !_labelLinks.TryGetValue(label, out var links) || links.Count == 0) return false;

            var carets = Carets(label);
            if (carets.Length == 0) return false;

            var local = label.WorldToLocal(panelPos);
            var lineH = Mathf.Max(12f, label.resolvedStyle.fontSize * 1.6f);
            foreach (var link in links)
            {
                var from = Mathf.Clamp(link.Start, 0, carets.Length - 1);
                var to = Mathf.Min(link.End - 1, carets.Length - 2);
                for (var i = from; i <= to; i++)
                {
                    var p0 = carets[i];
                    var p1 = carets[i + 1];
                    var x0 = Mathf.Min(p0.x, p1.x) - 1f;
                    var x1 = Mathf.Max(p0.x, p1.x) + 1f;
                    var bottom = Mathf.Max(p0.y, p1.y) + 1f;
                    if (local.x < x0 || local.x > x1 || local.y < bottom - lineH || local.y > bottom) continue;
                    url = link.Url;
                    return true;
                }
            }
            return false;
        }

        /// <summary>点击链接：网页/邮件用默认浏览器打开；相对路径的本地文件在应用内或系统默认程序打开。</summary>
        private void OpenExternalLink(string href)
        {
            if (string.IsNullOrWhiteSpace(href)) return;
            var url = href.Trim();

            if (url.StartsWith("#", StringComparison.Ordinal))
            {
                ScrollToAnchor(url.Substring(1));
                return;
            }

            if (url.StartsWith("//", StringComparison.Ordinal))
            {
                url = "https:" + url;
            }
            else if (url.IndexOf("://", StringComparison.Ordinal) < 0 &&
                     !url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                // 先按相对路径找本地文件
                var baseDir = string.IsNullOrEmpty(_currentPath) ? null : Path.GetDirectoryName(_currentPath);
                if (!string.IsNullOrEmpty(baseDir))
                {
                    try
                    {
                        var candidate = Path.GetFullPath(Path.Combine(baseDir, Uri.UnescapeDataString(url)));
                        if (File.Exists(candidate))
                        {
                            if (Document.MarkdownFileScanner.IsMarkdownFile(candidate))
                            {
                                OpenDocument(candidate);
                                return;
                            }

                            Application.OpenURL(new Uri(candidate).AbsoluteUri);
                            Notify("已打开：" + Path.GetFileName(candidate));
                            return;
                        }
                    }
                    catch
                    {
                        // 路径解析失败按网址处理
                    }
                }

                if (url.IndexOf('.') > 0 && url.IndexOf(' ') < 0) url = "https://" + url;
            }

            var isWeb = url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                        url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
            if (!isWeb)
            {
                Notify("不支持的链接：" + url);
                return;
            }

            try
            {
                Application.OpenURL(url);
                SecureLog.Info("[Link] 已在浏览器打开: " + url);
                Notify("已在浏览器打开：" + url);
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Link] 打开链接失败: " + url + " / " + e.Message);
                Notify("无法打开链接：" + url);
            }
        }

        /// <summary>指针是否落在代码块的复制按钮里（含按钮内部的图标/文字）。</summary>
        private static bool IsInsideCodeCopy(VisualElement picked)
        {
            for (var e = picked; e != null; e = e.parent)
            {
                if (e.ClassListContains("mm-md-pre__copy")) return true;
                if (e.ClassListContains("mm-md-pre")) return false;   // 到代码块就停，别一路走到顶
            }
            return false;
        }

        private Label FindSelectableLabel(VisualElement picked)
        {
            for (var e = picked; e != null && e != _previewHost; e = e.parent)
                if (e is Label l && _plainTexts.ContainsKey(l)) return l;
            return null;
        }

        private Label PickOrNearestLabel(Vector2 panelPos)
        {
            var hit = FindSelectableLabel(_root.panel?.Pick(panelPos));
            if (hit != null) return hit;

            // 拖到段落之间的空白时吸附到最近的一行
            Label best = null;
            var bestScore = float.MaxValue;
            foreach (var l in _selectableLabels)
            {
                if (l.panel == null) continue;
                var b = l.worldBound;
                var dy = panelPos.y < b.yMin ? b.yMin - panelPos.y : panelPos.y > b.yMax ? panelPos.y - b.yMax : 0f;
                var dx = panelPos.x < b.xMin ? b.xMin - panelPos.x : panelPos.x > b.xMax ? panelPos.x - b.xMax : 0f;
                var score = dy * 1000f + dx;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = l;
                }
            }
            return best;
        }

        /// <summary>鼠标位置 → 字符索引：用光标位置表按「先对齐行、再对齐列」找最近点。</summary>
        private int IndexFromPosition(Label label, Vector2 panelPos)
        {
            var carets = Carets(label);
            if (carets.Length == 0) return 0;

            var local = label.WorldToLocal(panelPos);
            var best = 0;
            var bestScore = float.MaxValue;
            for (var i = 0; i < carets.Length; i++)
            {
                var c = carets[i];
                var score = Mathf.Abs(c.y - local.y) * 1000f + Mathf.Abs(c.x - local.x);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }
            return best;
        }

        private Vector2[] Carets(Label label)
        {
            if (_caretCache.TryGetValue(label, out var carets)) return carets;

            var len = PlainLength(label);
            carets = new Vector2[len + 1];
            for (var i = 0; i <= len; i++)
                carets[i] = label.selection.GetCursorPositionFromStringIndex(i);
            _caretCache[label] = carets;
            return carets;
        }

        private int PlainLength(Label label) =>
            _plainTexts.TryGetValue(label, out var plain) ? plain.Length : 0;

        private bool TryOrderSelection(out int from, out int fromIdx, out int to, out int toIdx)
        {
            from = to = -1;
            fromIdx = toIdx = 0;
            if (_selAnchorLabel == null || _selFocusLabel == null) return false;

            var ia = _selectableLabels.IndexOf(_selAnchorLabel);
            var ib = _selectableLabels.IndexOf(_selFocusLabel);
            if (ia < 0 || ib < 0) return false;

            if (ia > ib || (ia == ib && _selAnchorIndex > _selFocusIndex))
            {
                from = ib;
                fromIdx = _selFocusIndex;
                to = ia;
                toIdx = _selAnchorIndex;
            }
            else
            {
                from = ia;
                fromIdx = _selAnchorIndex;
                to = ib;
                toIdx = _selFocusIndex;
            }
            return true;
        }

        /// <summary>按选择模型重绘高亮层（每个标签内按行合并成矩形）。</summary>
        private void UpdateSelectionVisual()
        {
            if (_selLayer == null) return;
            _selLayer.Clear();
            if (!_selValid) return;
            if (!TryOrderSelection(out var from, out var fromIdx, out var to, out var toIdx)) return;

            var origin = _content.worldBound.position;
            var color = ColorUtil.WithAlpha(T.Accent, 0.26f);

            for (var i = from; i <= to; i++)
            {
                var label = _selectableLabels[i];
                var len = PlainLength(label);
                var s = i == from ? Mathf.Clamp(fromIdx, 0, len) : 0;
                var e = i == to ? Mathf.Clamp(toIdx, 0, len) : len;
                if (e <= s || label.panel == null) continue;

                var carets = Carets(label);
                if (carets.Length <= 1) continue;

                var lineH = Mathf.Max(10f, label.resolvedStyle.fontSize * 1.45f);
                var labelTopLeft = label.worldBound.position - origin;

                var k = s;
                while (k < e)
                {
                    var y = carets[k].y;
                    var j = k;
                    while (j + 1 <= e && Mathf.Abs(carets[j + 1].y - y) < 0.6f) j++;

                    var x1 = carets[k].x;
                    var x2 = carets[j].x;
                    if (x2 - x1 < 1f) x2 = Mathf.Max(x2, label.resolvedStyle.width);

                    var rect = new VisualElement { pickingMode = PickingMode.Ignore };
                    rect.style.position = Position.Absolute;
                    rect.style.left = labelTopLeft.x + Mathf.Max(0f, x1);
                    // 光标 y 在行底部（基线附近），整行色带向上补一个行高
                    rect.style.top = labelTopLeft.y + y - lineH;
                    rect.style.width = Mathf.Max(2f, x2 - x1);
                    rect.style.height = lineH;
                    rect.style.backgroundColor = color;
                    rect.style.borderTopLeftRadius = 2;
                    rect.style.borderTopRightRadius = 2;
                    rect.style.borderBottomLeftRadius = 2;
                    rect.style.borderBottomRightRadius = 2;
                    _selLayer.Add(rect);

                    k = j + 1;
                }
            }
        }

        private void ClearPreviewSelection()
        {
            _selDragging = false;
            _selValid = false;
            _selAnchorLabel = null;
            _selFocusLabel = null;
            _selLayer?.Clear();
        }

        // ---- 右键菜单美术（Logs/context_menu_assets）：容器 312×440，面板 280×409 居左偏上 ----
        private const string CtxArt = "UI/context/";
        private const float CtxW = 156f;
        private const float CtxH = 220f;
        private const float CtxPanelX = 4.5f;
        private const float CtxPanelY = 4.5f;
        private const float CtxPanelW = 140f;
        private const float CtxPanelH = 204.5f;
        private const float CtxPadX = 4f;
        private const float CtxPadY = 4f;
        private const float CtxItemH = 25.3f;   // 悬停胶囊 590×113 等比后的高度
        private const float CtxItemPadL = 8f;
        private const float CtxItemPadR = 8f;
        private const float CtxIconH = 16f;
        private const float CtxIconGap = 8f;
        private const float CtxLabelH = 13f;
        private const float CtxArrowH = 11f;
        private const float CtxSepH = 2f;

        private sealed class CtxItem
        {
            public string Icon;
            public string Label;
            public string Text;      // 没有文字图时用字体渲染
            public bool Arrow;
            public bool Enabled = true;
            public Action OnClick;
        }

        private void ShowPreviewContextMenu(Vector2 localPos)
        {
            ClosePreviewContextMenu();

            TryGetPreviewSelection(out var selected);
            var hasSelection = !string.IsNullOrEmpty(selected);

            var items = new List<CtxItem>
            {
                new CtxItem { Icon = CtxArt + "icon_copy", Label = CtxArt + "label_copy", Enabled = hasSelection, OnClick = () => CopyPreviewSelection(selected) },
                new CtxItem { Icon = CtxArt + "icon_paste", Label = CtxArt + "label_paste", OnClick = PasteIntoPreview },
                new CtxItem { Icon = CtxArt + "icon_cut", Label = CtxArt + "label_cut", Enabled = hasSelection, OnClick = CutPreviewSelection },
                new CtxItem { Icon = CtxArt + "icon_delete", Label = CtxArt + "label_delete", Enabled = hasSelection, OnClick = DeletePreviewSelection },
                new CtxItem { Icon = CtxArt + "icon_insert", Label = CtxArt + "label_insert", Arrow = true },
            };

            var wrap = BuildCtxMenu(items, separatorAfter: 3, out var itemElements);
            _root.Add(wrap);

            var insertItem = itemElements[4];
            insertItem.RegisterCallback<PointerEnterEvent>(_ => ShowCtxSubMenu(insertItem));
            insertItem.RegisterCallback<PointerLeaveEvent>(_ => ScheduleHideCtxSubMenu());
            insertItem.RegisterCallback<ClickEvent>(_ => ShowCtxSubMenu(insertItem));

            var maxX = Mathf.Max(6f, _root.resolvedStyle.width - CtxW - 6f);
            var maxY = Mathf.Max(6f, _root.resolvedStyle.height - CtxH - 6f);
            wrap.style.left = Mathf.Clamp(localPos.x, 6f, maxX);
            wrap.style.top = Mathf.Clamp(localPos.y, 6f, maxY);

            _ctxMenu = wrap;
            _root.RegisterCallback<PointerDownEvent>(DismissPreviewContextMenu, TrickleDown.TrickleDown);
        }

        /// <summary>「插入」的次级菜单：往源码里插入对应的 md 片段并重新渲染。</summary>
        private void ShowCtxSubMenu(VisualElement anchorItem, Action<string, string> insert = null)
        {
            CancelHideCtxSubMenu();
            CloseCtxSubMenu();
            if (_ctxMenu == null) return;

            insert ??= InsertSnippet;
            var items = new List<CtxItem>
            {
                new CtxItem { Text = "图片", OnClick = () => insert("![图片描述](图片地址)", "图片") },
                new CtxItem { Text = "链接", OnClick = () => insert("[链接文字](https://)", "链接") },
                new CtxItem { Text = "代码块", OnClick = () => insert("```csharp\n// 代码\n```", "代码块") },
                new CtxItem { Text = "表格", OnClick = () => insert("| 列 1 | 列 2 |\n| --- | --- |\n| 内容 | 内容 |", "表格") },
                new CtxItem { Text = "分割线", OnClick = () => insert("---", "分割线") },
            };

            var wrap = BuildCtxMenu(items, separatorAfter: -1, out _);
            _root.Add(wrap);

            var rootPos = _root.worldBound.position;
            var b = anchorItem.worldBound;
            var maxX = Mathf.Max(6f, _root.resolvedStyle.width - CtxW - 6f);
            var maxY = Mathf.Max(6f, _root.resolvedStyle.height - CtxH - 6f);
            wrap.style.left = Mathf.Clamp(b.xMax - rootPos.x + 6f, 6f, maxX);
            wrap.style.top = Mathf.Clamp(b.yMin - rootPos.y - CtxPadY, 6f, maxY);

            wrap.RegisterCallback<PointerEnterEvent>(_ => CancelHideCtxSubMenu());
            wrap.RegisterCallback<PointerLeaveEvent>(_ => ScheduleHideCtxSubMenu());
            _ctxSubMenu = wrap;
        }

        /// <summary>用美术资源搭一个右键菜单：容器整图 + 逐行绝对定位（行高按胶囊比例，间隙按内容自动摊平）。</summary>
        private VisualElement BuildCtxMenu(IReadOnlyList<CtxItem> items, int separatorAfter, out List<VisualElement> itemElements)
        {
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.style.position = Position.Absolute;
            wrap.style.width = CtxW;
            wrap.style.height = CtxH;
            Ui.SetBackground(wrap, CtxArt + "context_menu_with_shadow", stretch: true);

            var n = items.Count;
            var hasSep = separatorAfter >= 0 && separatorAfter < n - 1;
            var itemW = CtxPanelW - 2f * CtxPadX;
            var slots = (n - 1) + (hasSep ? 2 : 0);
            var contentH = CtxPanelH - 2f * CtxPadY;
            var gap = slots > 0 ? (contentH - n * CtxItemH - (hasSep ? CtxSepH : 0f)) / slots : 0f;

            itemElements = new List<VisualElement>(n);
            var y = CtxPanelY + CtxPadY;

            for (var i = 0; i < n; i++)
            {
                var it = items[i];

                var item = new VisualElement();
                item.style.position = Position.Absolute;
                item.style.left = CtxPanelX + CtxPadX;
                item.style.top = y;
                item.style.width = itemW;
                item.style.height = CtxItemH;
                item.style.flexDirection = FlexDirection.Row;
                item.style.alignItems = Align.Center;
                item.style.paddingLeft = CtxItemPadL;
                item.style.paddingRight = CtxItemPadR;

                // 悬停底图先加进来：按 DOM 顺序绘制，它在图标与文字之下
                var hover = new VisualElement { pickingMode = PickingMode.Ignore };
                hover.style.position = Position.Absolute;
                hover.style.left = 0;
                hover.style.right = 0;
                hover.style.top = 0;
                hover.style.bottom = 0;
                hover.style.display = DisplayStyle.None;
                Ui.SetBackground(hover, CtxArt + "item_active_bg", stretch: true);
                item.Add(hover);

                if (!string.IsNullOrEmpty(it.Icon))
                {
                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.style.height = CtxIconH;
                    icon.style.width = CtxIconH * Ui.TextureAspect(it.Icon);
                    icon.style.marginRight = CtxIconGap;
                    icon.style.flexShrink = 0;
                    Ui.SetBackground(icon, it.Icon);
                    item.Add(icon);
                }

                if (!string.IsNullOrEmpty(it.Label))
                {
                    var label = new VisualElement { pickingMode = PickingMode.Ignore };
                    label.style.height = CtxLabelH;
                    label.style.width = CtxLabelH * Ui.TextureAspect(it.Label);
                    label.style.flexShrink = 0;
                    Ui.SetBackground(label, it.Label);
                    item.Add(label);
                }
                else
                {
                    var text = new Label(it.Text) { pickingMode = PickingMode.Ignore };
                    text.style.fontSize = CtxLabelH;
                    if (T.BodyFont != null) text.style.unityFontDefinition = FontDefinition.FromFont(T.BodyFont);
                    text.style.color = T.InkDark;
                    item.Add(text);
                }

                if (it.Arrow)
                {
                    var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
                    arrow.style.position = Position.Absolute;
                    arrow.style.right = CtxItemPadR;
                    arrow.style.top = (CtxItemH - CtxArrowH) * 0.5f;
                    arrow.style.height = CtxArrowH;
                    arrow.style.width = CtxArrowH * Ui.TextureAspect(CtxArt + "icon_submenu_arrow");
                    Ui.SetBackground(arrow, CtxArt + "icon_submenu_arrow");
                    item.Add(arrow);
                }

                if (!it.Enabled)
                {
                    item.pickingMode = PickingMode.Ignore;
                    item.style.opacity = 0.38f;
                }
                else
                {
                    item.RegisterCallback<PointerEnterEvent>(_ => hover.style.display = DisplayStyle.Flex);
                    item.RegisterCallback<PointerLeaveEvent>(_ => hover.style.display = DisplayStyle.None);
                    if (it.OnClick != null) item.RegisterCallback<ClickEvent>(_ => it.OnClick());
                }

                wrap.Add(item);
                itemElements.Add(item);
                y += CtxItemH;

                if (hasSep && i == separatorAfter)
                {
                    y += gap;
                    var sep = new VisualElement { pickingMode = PickingMode.Ignore };
                    sep.style.position = Position.Absolute;
                    sep.style.left = CtxPanelX + CtxPadX;
                    sep.style.top = y;
                    sep.style.width = itemW;
                    sep.style.height = CtxSepH;
                    Ui.SetBackground(sep, CtxArt + "menu_separator", stretch: true);
                    wrap.Add(sep);
                    y += CtxSepH + gap;
                }
                else if (i < n - 1)
                {
                    y += gap;
                }
            }

            return wrap;
        }

        private void ScheduleHideCtxSubMenu()
        {
            _ctxSubHide?.Pause();
            _ctxSubHide = _root.schedule.Execute(CloseCtxSubMenu);
            _ctxSubHide.ExecuteLater(220);
        }

        private void CancelHideCtxSubMenu()
        {
            _ctxSubHide?.Pause();
            _ctxSubHide = null;
        }

        private void CloseCtxSubMenu()
        {
            CancelHideCtxSubMenu();
            if (_ctxSubMenu == null) return;
            _ctxSubMenu.RemoveFromHierarchy();
            _ctxSubMenu = null;
        }

        private void DismissPreviewContextMenu(PointerDownEvent evt)
        {
            if (_ctxMenu == null) return;
            if (_ctxMenu.worldBound.Contains(evt.position)) return;
            if (_ctxSubMenu != null && _ctxSubMenu.worldBound.Contains(evt.position)) return;
            ClosePreviewContextMenu();
        }

        private void ClosePreviewContextMenu()
        {
            CloseCtxSubMenu();
            if (_ctxMenu == null) return;
            _ctxMenu.RemoveFromHierarchy();
            _ctxMenu = null;
            _root.UnregisterCallback<PointerDownEvent>(DismissPreviewContextMenu, TrickleDown.TrickleDown);
        }

        /// <summary>
        /// 把选择模型拼成纯文本。
        /// <para>
        /// 渲染时含行内代码/高亮的段落会被拆成一排 <c>mm-md-run</c> Label（连单个空格也是独立 run），
        /// 只有跨「块」才该换行；块内的 run 要原样拼回去，否则复制一句话会变成好几行、还夹空行。
        /// </para>
        /// </summary>
        private bool TryGetPreviewSelection(out string text)
        {
            text = null;
            if (!TryOrderSelection(out var from, out var fromIdx, out var to, out var toIdx)) return false;

            var sb = new StringBuilder();
            for (var i = from; i <= to; i++)
            {
                if (_plainTexts.TryGetValue(_selectableLabels[i], out var plain))
                {
                    var s = i == from ? Mathf.Clamp(fromIdx, 0, plain.Length) : 0;
                    var e = i == to ? Mathf.Clamp(toIdx, 0, plain.Length) : plain.Length;
                    if (e > s) sb.Append(plain, s, e - s);
                }

                if (i < to) sb.Append(SeparatorBetweenLabels(_selectableLabels[i], _selectableLabels[i + 1]));
            }

            var result = sb.ToString().Replace("\u200B", string.Empty);
            if (result.Trim().Length == 0) return false;

            text = result;
            return true;
        }

        /// <summary>从 <paramref name="start"/> 往上走能否到达 <paramref name="ancestor"/>（不含自身也算）。</summary>
        private static bool IsUnderElement(VisualElement start, VisualElement ancestor)
        {
            if (ancestor == null) return false;
            for (var e = start; e != null; e = e.parent)
                if (e == ancestor) return true;
            return false;
        }

        /// <summary>表格里的「单元格 + 所在行」：单元格带 mm-md-td / mm-md-th 类，可能是 Label 也可能是 run 容器。</summary>
        private static VisualElement TableCellOf(Label label, out VisualElement rowElement)
        {
            rowElement = null;
            for (VisualElement e = label; e != null; e = e.parent)
            {
                if (!e.ClassListContains("mm-md-td") && !e.ClassListContains("mm-md-th")) continue;

                var row = e.parent;
                if (row == null || row.ClassListContains("mm-md-table")) return null;   // 保险：父级该是行

                // 真正的表格行里会有 ≥1 个兄弟单元格；单单元格的行也接受
                rowElement = row;
                return e;
            }
            return null;
        }

        /// <summary>
        /// 相邻两个选中标签之间该插什么分隔符。
        /// 行内 run 之间直接拼；列表序号与正文之间补空格；表格同一行不同列之间用制表符；其余块级之间换行。
        /// </summary>
        private static string SeparatorBetweenLabels(Label a, Label b)
        {
            // 1) 同一段被拆开的行内片段（文字、空格、代码片、高亮片）：它们本来就是连续的一串文字
            if (a.ClassListContains("mm-md-run") && b.ClassListContains("mm-md-run") &&
                a.parent != null && a.parent == b.parent)
                return string.Empty;

            // 2) 有序列表的「1.」序号 Label：与正文在同一个条目行时补一个空格，跨条目才换行
            if (a.ClassListContains("mm-md-li__num") && IsUnderElement(b, a.parent))
                return " ";

            // 3) 表格：同一行内不同单元格用 Tab 分隔（粘进表格/Excel 仍是一行多列），跨行换行
            var cellA = TableCellOf(a, out var rowA);
            var cellB = TableCellOf(b, out var rowB);
            if (cellA != null && rowA != null && rowA == rowB)
                return ReferenceEquals(cellA, cellB) ? string.Empty : "\t";

            // 4) 标题文字与标题里的代码徽记在同一标题行里：补一个空格
            if (IsHeadingLabel(a) && IsHeadingLabel(b) && IsUnderElement(b, a.parent))
                return " ";

            return "\n";
        }

        private static bool IsHeadingLabel(VisualElement e) =>
            e != null && (e.ClassListContains("mm-md-badge") || e.ClassListContains("mm-md-h1") ||
                          e.ClassListContains("mm-md-h2") || e.ClassListContains("mm-md-h3") ||
                          e.ClassListContains("mm-md-h4"));

        private void CopyPreviewSelection(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUIUtility.systemCopyBuffer = text;
            ClosePreviewContextMenu();
            Notify("已复制");
        }

        private void CutPreviewSelection()
        {
            if (!TryGetPreviewSelection(out var text)) return;
            if (!TryGetSelectionSourceRange(out var start, out var end)) return;

            GUIUtility.systemCopyBuffer = text;
            ReplaceSourceRange(start, end, string.Empty, "已剪切");
        }

        private void DeletePreviewSelection()
        {
            if (!TryGetSelectionSourceRange(out var start, out var end)) return;
            ReplaceSourceRange(start, end, string.Empty, "已删除");
        }

        private void PasteIntoPreview()
        {
            var clip = GUIUtility.systemCopyBuffer ?? string.Empty;
            if (clip.Length == 0)
            {
                Notify("剪贴板为空");
                return;
            }

            if (TryGetSelectionSourceRange(out var start, out var end))
                ReplaceSourceRange(start, end, clip, "已粘贴");
            else
                InsertAtEnd(clip, "已粘贴");
        }

        private void InsertSnippet(string markdown, string what)
        {
            if (TryGetSelectionSourceRange(out var start, out var end))
                ReplaceSourceRange(start, end, "\n\n" + markdown + "\n\n", "已插入" + what);
            else
                InsertAtEnd(markdown, "已插入" + what);
        }

        private void InsertAtEnd(string content, string notify)
        {
            var text = _currentText ?? string.Empty;
            var prefix = text.Length == 0 || text.EndsWith("\n\n") ? string.Empty : text.EndsWith("\n") ? "\n" : "\n\n";
            ReplaceSourceRange(text.Length, text.Length, prefix + content + "\n\n", notify);
        }

        /// <summary>把当前选择换算成 md 源码区间（锚点标签 → 焦点标签，首尾按逐字符偏移）。</summary>
        private bool TryGetSelectionSourceRange(out int start, out int end)
        {
            start = end = -1;
            if (!_selValid) return false;
            if (!TryOrderSelection(out var from, out var fromIdx, out var to, out var toIdx)) return false;

            start = SourceOffsetOf(_selectableLabels[from], fromIdx);
            end = SourceOffsetOf(_selectableLabels[to], toIdx);
            return start >= 0 && end >= start;
        }

        private int SourceOffsetOf(Label label, int plainIdx)
        {
            if (label.userData is not MarkdownRenderer.SourceSpan span) return -1;

            var len = PlainLength(label);
            if (span.Offsets != null && span.Offsets.Length == len)
            {
                if (plainIdx <= 0) return len > 0 ? span.Offsets[0] : span.Start;
                if (plainIdx >= len) return span.End;
                return span.Offsets[plainIdx];
            }

            // 逐字符映射不可用（行内图片、标题裁剪等）时退到块级定位
            return Mathf.Clamp(span.Start + plainIdx, span.Start, span.End);
        }

        /// <summary>
        /// 勾选 / 取消任务清单：把原文里那处 <c>[ ]</c> 改成 <c>[x]</c>（或反过来）。
        /// 和 ReplaceSourceRange 同一条写入链，只是保留滚动位置，别让勾一下跳回顶部。
        /// </summary>
        private void ToggleTask(int start, int end, bool wasChecked)
        {
            var text = _currentText ?? string.Empty;
            if (text.Length == 0) return;

            // Markdig 的 TaskList span 只覆盖 "[x"（不含右括号），所以只改方括号里那个字符
            var mark = Mathf.Clamp(start + 1, 0, text.Length - 1);
            var c = text[mark];
            if (c != ' ' && c != 'x' && c != 'X') return;

            var replacement = wasChecked ? ' ' : 'x';
            var updated = text.Substring(0, mark) + replacement + text.Substring(mark + 1);
            var cursor = mark + 1;

            _model.SetText(updated, cursor, coalesce: false);
            _currentText = updated;
            _lastDraftText = updated;
            _lastEditUtc = DateTime.UtcNow;
            _editor.Text = updated;
            _editor.SetCursor(cursor);

            RenderDocument(keepScroll: true);
            UpdateTitle();
            UpdateStatus();
        }

        private void ReplaceSourceRange(int start, int end, string replacement, string notify)
        {
            var text = _currentText ?? string.Empty;
            start = Mathf.Clamp(start, 0, text.Length);
            end = Mathf.Clamp(end, start, text.Length);

            var updated = text.Substring(0, start) + replacement + text.Substring(end);
            var cursor = start + replacement.Length;

            _model.SetText(updated, cursor, coalesce: false);
            _currentText = updated;
            _lastDraftText = updated;
            _lastEditUtc = DateTime.UtcNow;
            _editor.Text = updated;
            _editor.SetCursor(cursor);

            ClosePreviewContextMenu();
            RenderDocument();
            UpdateTitle();
            UpdateStatus();
            Notify(notify);
        }

        // ==================== 编辑模式右键菜单 ====================

        private void OnEditorPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 1) return;
            evt.StopPropagation();

            var pos = _root.WorldToLocal(evt.position);
            // 选区在右键那一刻取好：文本框随后会把光标挪到右键位置
            TryGetEditorSelection(out var selected, out var start, out var end);

            _root.schedule.Execute(() =>
            {
                if (end > start) _editor.SelectRange(start, end - start);
                ShowEditorContextMenu(pos, selected, start, end);
            });
        }

        private void ShowEditorContextMenu(Vector2 localPos, string selected, int start, int end)
        {
            ClosePreviewContextMenu();

            var hasSelection = !string.IsNullOrEmpty(selected);

            var items = new List<CtxItem>
            {
                new CtxItem
                {
                    Icon = CtxArt + "icon_copy", Label = CtxArt + "label_copy", Enabled = hasSelection,
                    OnClick = () =>
                    {
                        GUIUtility.systemCopyBuffer = selected;
                        ClosePreviewContextMenu();
                        // 点菜单项会让文本框失焦并清掉选区，复制完把选区还回去
                        _editor.Focus();
                        if (end > start) _editor.SelectRange(start, end - start);
                        Notify("已复制");
                    },
                },
                new CtxItem
                {
                    Icon = CtxArt + "icon_paste", Label = CtxArt + "label_paste",
                    OnClick = () =>
                    {
                        var clip = GUIUtility.systemCopyBuffer ?? string.Empty;
                        if (clip.Length == 0) { Notify("剪贴板为空"); return; }
                        EditorReplaceRange(start, end, clip, "已粘贴");
                    },
                },
                new CtxItem
                {
                    Icon = CtxArt + "icon_cut", Label = CtxArt + "label_cut", Enabled = hasSelection,
                    OnClick = () =>
                    {
                        GUIUtility.systemCopyBuffer = selected;
                        EditorReplaceRange(start, end, string.Empty, "已剪切");
                    },
                },
                new CtxItem
                {
                    Icon = CtxArt + "icon_delete", Label = CtxArt + "label_delete", Enabled = hasSelection,
                    OnClick = () => EditorReplaceRange(start, end, string.Empty, "已删除"),
                },
                new CtxItem { Icon = CtxArt + "icon_insert", Label = CtxArt + "label_insert", Arrow = true },
            };

            var wrap = BuildCtxMenu(items, separatorAfter: 3, out var itemElements);
            _root.Add(wrap);

            var insertItem = itemElements[4];
            insertItem.RegisterCallback<PointerEnterEvent>(_ => ShowCtxSubMenu(insertItem, EditorInsertSnippet));
            insertItem.RegisterCallback<PointerLeaveEvent>(_ => ScheduleHideCtxSubMenu());
            insertItem.RegisterCallback<ClickEvent>(_ => ShowCtxSubMenu(insertItem, EditorInsertSnippet));

            var maxX = Mathf.Max(6f, _root.resolvedStyle.width - CtxW - 6f);
            var maxY = Mathf.Max(6f, _root.resolvedStyle.height - CtxH - 6f);
            wrap.style.left = Mathf.Clamp(localPos.x, 6f, maxX);
            wrap.style.top = Mathf.Clamp(localPos.y, 6f, maxY);

            _ctxMenu = wrap;
            _root.RegisterCallback<PointerDownEvent>(DismissPreviewContextMenu, TrickleDown.TrickleDown);
        }

        private bool TryGetEditorSelection(out string text, out int start, out int end)
        {
            text = null;
            start = end = 0;

            var selection = _editor?.Field?.textSelection;
            var raw = _editor?.Text ?? string.Empty;
            if (selection == null) return false;

            start = Mathf.Clamp(Mathf.Min(selection.cursorIndex, selection.selectIndex), 0, raw.Length);
            end = Mathf.Clamp(Mathf.Max(selection.cursorIndex, selection.selectIndex), 0, raw.Length);
            if (end > start) text = raw.Substring(start, end - start);
            return true;
        }

        private void EditorReplaceRange(int start, int end, string replacement, string notify)
        {
            var text = _editor.Text ?? string.Empty;
            start = Mathf.Clamp(start, 0, text.Length);
            end = Mathf.Clamp(end, start, text.Length);

            var updated = text.Substring(0, start) + replacement + text.Substring(end);
            var cursor = start + replacement.Length;

            _model.SetText(updated, cursor, coalesce: false);
            _currentText = updated;
            _lastDraftText = updated;
            _lastEditUtc = DateTime.UtcNow;
            _editor.Text = updated;
            _editor.Focus();
            _editor.SetCursor(cursor);   // 先聚焦再设光标：聚焦会把全文选中

            ClosePreviewContextMenu();
            RenderDocument();
            UpdateTitle();
            UpdateStatus();
            Notify(notify);
        }

        private void EditorInsertSnippet(string markdown, string what)
        {
            TryGetEditorSelection(out _, out var start, out var end);
            EditorReplaceRange(start, end, "\n\n" + markdown + "\n\n", "已插入" + what);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
