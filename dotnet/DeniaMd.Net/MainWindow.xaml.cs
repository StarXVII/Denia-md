using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeniaMd.Core;
using DeniaMd.Document;
using DeniaMd.Markdown;
using DeniaMd.Platform;
using DeniaMd.Settings;
using DeniaMd.Theme;
using DeniaMd.EditorUI;

namespace DeniaMd.Net
{
    public enum AppMode { Read = 0, Edit = 1, Split = 2 }

    public partial class MainWindow : Window
    {
        // ---- 服务 ----
        private SettingsStore _settings;
        private ThemeService _theme;
        private DraftStore _draft;
        private RecentStore _recentStore;
        private SessionStore _sessionStore;
        private readonly List<RecentEntry> _recent = new List<RecentEntry>();
        private SkinTokens T => _theme.Tokens;

        // ---- 文档状态 ----
        private readonly List<DocumentTab> _tabs = new List<DocumentTab>();
        private int _activeIndex = -1;
        private DocumentTab Active => _activeIndex >= 0 && _activeIndex < _tabs.Count ? _tabs[_activeIndex] : null;
        private AppMode _mode = AppMode.Read;
        private AppMode? _cliMode;
        private double _zoom = 1;
        private double _scrollRatio;
        private WpfRenderResult _rendered;
        private string _currentPath;
        private string _baseDir;
        private DateTime _lastEditUtc = DateTime.MinValue;
        private DispatcherTimer _autosaveTimer;
        private DispatcherTimer _zoomRenderTimer;
        private DispatcherTimer _watchTimer;

        // ---- 自定义外观贴图 ----
        private BitmapSource _avatarTex;
        private BitmapSource _heroTex;
        private BitmapSource _windowBgTex;
        private BitmapSource _paneDecoTex;
        private ImageSource _avatarImage;
        private BitmapSource _heroImage;
        private ImageSource _windowBgImage;
        private ImageSource _paneDecoImage;

        // ---- 界面元素 ----
        private Grid _bgLayer;
        private Grid _contentLayer;
        private Border _titleBar;
        private Border _toolBar;
        private Border _statusBar;
        private Grid _bodyGrid;
        private Border _leftBar;
        private Border _centerArea;
        private Grid _centerHost;
        private Border _rightBar;
        private StackPanel _leftListPanel;
        private StackPanel _outlinePanel;
        private Canvas _milestoneCanvas;
        private Image _paneDecoEl;
        private TranslateTransform _paneDecoTransform;
        private TextBox _searchBox;
        private string _fileFilter = string.Empty;
        private Label _statusInfo;
        private Label _statusPercent;
        private TextBlock _titleLabel;
        private RichTextBox _previewBox;
        private ScrollViewer _previewScroll;
        private TextBox _editorBox;
        private ScrollViewer _editorScroll;
        private StackPanel _tabsPanel;
        private TextBlock _lineNumbers;
        private Border _findBar;
        private TextBox _findInput;
        private TextBox _replaceInput;
        private Grid _centerGrid;
        private readonly List<(Image img, double ratio)> _milestones = new List<(Image, double)>();
        private readonly List<(Button btn, TextBlock text, string anchor)> _outlineRows = new List<(Button, TextBlock, string)>();

        // ---- 弹层 ----
        private Grid _zoomPopup;
        private Image _recordImage;
        private RotateTransform _recordRotate;
        private TextBlock _zoomPercentText;
        private Slider _zoomSlider;
        private double _recordAngle;
        private bool _recordDragging;
        private double _lastRecordAngle;
        private bool _zoomPopupOpen;
        private DispatcherTimer _recordTimer;
        private Grid _settingsOverlay;
        private int _settingsTab;
        private TextBlock _assocLabel;

        // ---- 中键快速滚动 ----
        private bool _midScrollActive;
        private DateTime _midScrollStart;
        private double _midStartY;
        private double _midPointerY;
        private ScrollViewer _midScrollTarget;
        private DispatcherTimer _midTimer;
        private const double MiddleDeadZone = 6, MiddleGain = 14, MiddleMaxSpeed = 3200;

        // ---- 会话/调试 ----
        private readonly HashSet<string> _args = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _shotPath;
        private int _startupSettingsTab = -1;
        private bool _startupZoomPopup;
        private string _startupSkinArg;
        private bool _windowClosing;
        private bool _minimizedByButton;

        public MainWindow()
        {
            InitializeComponent();
            ParseArgs();
            InitServices();
            InitThemeAndStores();
            BuildShell();
            SourceInitialized += (_, _) =>
            {
                var helper = new System.Windows.Interop.WindowInteropHelper(this);
                WindowControls.RegisterHandle(helper.Handle);
            };
            Drop += (_, e) => AcceptDroppedPaths(e.Data.GetData(DataFormats.FileDrop) as string[]);
            DragOver += (_, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            Loaded += OnLoaded;
            Closing += (_, e) =>
            {
                SaveSessionSafe();
            };
            StateChanged += OnWindowStateChanged;
            PreviewMouseDown += OnPreviewMouseDown;
            PreviewMouseMove += OnPreviewMouseMove;
            PreviewMouseUp += OnPreviewMouseUp;
            PreviewMouseWheel += OnPreviewMouseWheel;
            PreviewKeyDown += (_, e) =>
            {
                var mods = Keyboard.Modifiers;
                if (mods == ModifierKeys.Control && e.Key == Key.S) { SaveDoc(); e.Handled = true; }
                else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S) { SaveAs(); e.Handled = true; }
                else if (mods == ModifierKeys.Control && e.Key == Key.F) { OpenFindBar(); e.Handled = true; }
                else if (mods == ModifierKeys.Control && e.Key == Key.O) { OpenViaPicker(); e.Handled = true; }
            };
            SizeChanged += (_, _) => UpdateMilestones();
        }

        // ==================== 启动 ====================

        private void ParseArgs()
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 1; i < args.Length; i++)
            {
                var a = args[i];
                if (string.Equals(a, "-denia-shot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    _shotPath = args[++i];
                else if (a.StartsWith("-denia-settings", StringComparison.OrdinalIgnoreCase))
                {
                    _startupSettingsTab = 0;
                    var eq = a.IndexOf('=');
                    if (eq > 0 && int.TryParse(a.Substring(eq + 1), out var tab)) _startupSettingsTab = tab;
                }
                else if (string.Equals(a, "-denia-zoom", StringComparison.OrdinalIgnoreCase) ||
                         a.StartsWith("-denia-zoom=", StringComparison.OrdinalIgnoreCase))
                {
                    _startupZoomPopup = true;
                    var eq = a.IndexOf('=');
                    if (eq > 0 && double.TryParse(a.Substring(eq + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z))
                        _zoom = Math.Clamp(z, 0.5, 3);
                }
                else if (string.Equals(a, "-denia-mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    var m = args[++i].ToLowerInvariant();
                    _cliMode = m == "edit" ? AppMode.Edit : m == "split" ? AppMode.Split : AppMode.Read;
                }
                else if (string.Equals(a, "-denia-skin", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    _startupSkinArg = args[++i];
                else if (!a.StartsWith("-")) _args.Add(a);
            }
        }

        private void InitServices()
        {
            if (!Services.HasStorage) return;
            var storage = Services.Storage;
            _settings = new SettingsStore(storage.ConfigDir);
            _settings.Load();
            _draft = new DraftStore(storage.CacheDir);
            _recentStore = new RecentStore(storage.ConfigDir);
            _sessionStore = new SessionStore(storage.ConfigDir);
            _recent.AddRange(_recentStore.Load());
            var limit = Math.Clamp(_settings.Current.file.recentLimit, 1, 50);
            if (_recent.Count > limit) _recent.RemoveRange(limit, _recent.Count - limit);
        }

        private void InitThemeAndStores()
        {
            _theme = new ThemeService();
            var skinId = _startupSkinArg;
            if (string.IsNullOrEmpty(skinId) && _settings != null)
                skinId = _settings.Current.appearance.skinId;
            if (string.IsNullOrEmpty(skinId) || SkinLoader.Find(skinId) == null)
                skinId = SkinLoader.DefaultSkinId;
            _theme.Apply(skinId);
            _theme.Changed += OnThemeChanged;

            if (_settings != null && _startupZoomPopup == false)
                _zoom = Math.Clamp(_settings.Current.appearance.fontSize, 80, 150) / 100.0;
            if (_startupZoomPopup)
            {
                var eq = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("-denia-zoom=", StringComparison.OrdinalIgnoreCase));
                if (eq != null && double.TryParse(eq.Substring(12), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zz))
                    _zoom = Math.Clamp(zz, 0.5, 3);
            }

            ReloadAppearanceImages();
        }

        private void ReloadAppearanceImages()
        {
            var a = _settings?.Current?.appearance;
            _avatarTex = _settings?.LoadAvatarTexture()?.Bitmap;
            _heroTex = _settings?.LoadHeroTexture()?.Bitmap;
            _windowBgTex = _settings?.LoadWindowBgTexture()?.Bitmap;
            _paneDecoTex = _settings?.LoadPaneDecoTexture()?.Bitmap;
            _avatarImage = _avatarTex ?? Kit.Img("UI/my-panel/avatar_my_circle");
            _heroImage = _heroTex;
            _windowBgImage = _windowBgTex ?? Kit.Img(T.WindowBackground);
            _paneDecoImage = _paneDecoTex ?? Kit.Img(T.PaneDecoImage) ?? Kit.Img("Skins/pane_deco");
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            OpeningDocs();
            if (_startupSettingsTab >= 0) OpenSettings(Math.Clamp(_startupSettingsTab, 0, 4));
            if (_startupZoomPopup) OpenZoomPopup();
            _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _autosaveTimer.Tick += (_, _) => AutoSaveTick();
            _autosaveTimer.Start();
            _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _watchTimer.Tick += (_, _) => PollExternalChanges();
            _watchTimer.Start();
            if (!string.IsNullOrEmpty(_shotPath))
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    CaptureShot(_shotPath);
                    Application.Current.Shutdown();
                };
                timer.Start();
            }
        }

        private void OpeningDocs()
        {
            var docs = new List<string>();
            foreach (var a in _args)
            {
                try
                {
                    if (File.Exists(a) && DocumentFormats.IsSupported(a)) docs.Add(Path.GetFullPath(a));
                }
                catch { }
            }
            if (docs.Count > 0)
            {
                foreach (var d in docs) OpenDocument(d);
                ApplyMode(_mode);
                return;
            }

            SessionRecord session = null;
            try { session = _sessionStore?.Load(); } catch { }
            var prefs = _settings?.Current?.file;
            if (prefs != null && prefs.startup == "blank")
            {
                ApplyMode(_mode);
                return;
            }
            if (prefs != null && prefs.startup == "file" && !string.IsNullOrEmpty(prefs.startupFile) && File.Exists(prefs.startupFile))
            {
                OpenDocument(prefs.startupFile);
                ApplyMode(_mode);
                return;
            }

            if (session != null && session.paths != null)
            {
                foreach (var p in session.paths)
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) OpenDocument(p);
                if (!string.IsNullOrEmpty(session.paths.Length > 0 ? session.paths[session.activeIndex] : null) &&
                    session.mode >= 0 && session.mode <= 2)
                    _mode = (AppMode)session.mode;
            }
            if (_tabs.Count == 0)
            {
                var sample = Path.Combine(AppContext.BaseDirectory, "StreamingAssets", "samples", "welcome.md");
                if (File.Exists(sample)) OpenDocument(sample);
            }
            ApplyMode(_mode);
        }

        // ==================== 渲染外壳 ====================

        private void OnThemeChanged(SkinTokens tokens)
        {
            ReloadAppearanceImages();
            var hadSettings = _settingsOverlay != null;
            var tab = _settingsTab;
            BuildShell();
            if (hadSettings)
            {
                OpenSettings(1);
            }
        }

        private void BuildShell()
        {
            var dark = T.InkDark;
            _settingsOverlay = null;
            _zoomPopup = null;
            _zoomPopupOpen = false;
            _recordTimer?.Stop();
            ShellRoot.Children.Clear();
            Kit.CurrentBodyFont = Kit.BodyFont(T);

            // 根背景：皮肤窗格底图（或自定义背景图）
            _bgLayer = new Grid();
            ShellRoot.Children.Add(_bgLayer);
            _bgLayer.Children.Add(new Border { Background = Kit.Br(T.BgMain) });
            var winBg = _windowBgImage ?? Kit.Img(T.WindowBackground);
            if (winBg != null)
                _bgLayer.Children.Add(new Border
                {
                    Background = new ImageBrush(winBg) { Stretch = Stretch.UniformToFill },
                });

            _contentLayer = new Grid();
            _contentLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            _contentLayer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _contentLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _contentLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            ShellRoot.Children.Add(_contentLayer);

            BuildTitleBar();
            BuildToolBar();
            BuildBody();
            BuildStatusBar();
            if (_tabs.Count > 0) RenderActive();
            UpdateStatus();
        }

        private void BuildTitleBar()
        {
            _titleBar = new Border
            {
                Background = Kit.Br(ColorUtil.Mix(T.BgCover, T.SurfaceLight, 0.3f)),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.14f)),
                BorderThickness = new Thickness(0, 0, 0, 1),
            };
            Grid.SetRow(_titleBar, 0);
            _contentLayer.Children.Add(_titleBar);
            var grid = new Grid();
            _titleBar.Child = grid;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // 红绿灯
            var lights = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
            lights.Children.Add(WindowDot("btn_close_base", "glyph_close", "关闭", AnimateClose));
            lights.Children.Add(WindowDot("btn_minimize_base", "glyph_minimize", "最小化", AnimateMinimize));
            lights.Children.Add(WindowDot("btn_maximize_base", "glyph_maximize", "最大化 / 还原", AnimateMaximizeRestore));
            grid.Children.Add(lights);

            // 菜单 + 居中标题 + 保存按钮
            var mid = new Grid();
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);
            var menus = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            mid.Children.Add(menus);
            menus.Children.Add(MenuButton("文件", new (string, Action)[]
            {
                ("打开…", OpenViaPicker), ("保存", SaveDoc), ("另存为…", SaveAs), ("重新载入", () => { if (!string.IsNullOrEmpty(_currentPath)) OpenDocument(_currentPath); }),
                ("退出", AnimateClose),
            }));
            menus.Children.Add(MenuButton("编辑", new (string, Action)[]
            {
                ("撤销", () => { if (_editorBox != null) { if (_editorBox.CanUndo) _editorBox.Undo(); } }),
                ("重做", () => { if (_editorBox != null) { if (_editorBox.CanRedo) _editorBox.Redo(); } }),
                ("查找替换", OpenFindBar),
            }));
            menus.Children.Add(MenuButton("视图", new (string, Action)[]
            {
                ("切换左栏", () => { if (_leftBar != null) _leftBar.Visibility = _leftBar.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; }),
                ("切换右栏", () => { if (_rightBar != null) _rightBar.Visibility = _rightBar.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; }),
                ("切换皮肤（下一套）", CycleSkin),
            }));
            menus.Children.Add(MenuButton("帮助", new (string, Action)[]
            {
                ("关于 Denia-md", () => Notify($"Denia-md {AppInfo.Version} · .NET 版 · 皮肤：{T.Meta?.name}")),
            }));

            _titleLabel = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = Kit.BodyFont(T),
                FontSize = T.Caption + 1,
                Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.78f)),
                IsHitTestVisible = false,
            };
            mid.Children.Add(_titleLabel);

            // 右：保存 / 另存为
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);
            actions.Children.Add(ArtButton("UI/editor/btn_rect_outlined", "UI/editor/label_save", 40, 26, 14, "保存 Ctrl+S", SaveDoc));
            var saveAs = ArtButton("UI/editor/btn_rect_active", "UI/editor/label_save_as_active_white", 52, 26, 14, "另存为 Ctrl+Shift+S", SaveAs);
            saveAs.Margin = new Thickness(9, 0, 0, 0);
            actions.Children.Add(saveAs);

            // 拖动窗口 / 双击最大化
            _titleBar.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { AnimateMaximizeRestore(); return; }
                try { DragMove(); } catch { }
            };
            UpdateTitle();
        }

        private Button WindowDot(string basePath, string glyphPath, string tip, Action onClick)
        {
            var container = new Grid { Width = 18, Height = 18, Margin = new Thickness(0, 0, 7, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = tip };
            var baseImg = Kit.MakeImage("UI/window/" + basePath, 18, 18);
            var glyph = Kit.MakeImage("UI/window/" + glyphPath, 9, 9);
            glyph.Opacity = 0;
            container.Children.Add(baseImg);
            container.Children.Add(glyph);
            container.MouseEnter += (_, _) => { glyph.Opacity = 1; AnimateScale(container, 1.1); };
            container.MouseLeave += (_, _) => { glyph.Opacity = 0; AnimateScale(container, 1.0); };
            container.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                Kit.PlayClick();
                AnimateScale(container, 0.82, 80, () => AnimateScale(container, 1.0, 100));
                onClick();
            };
            return new Button { Content = container, Width = 18, Height = 18, Template = FlatButtonTemplate(), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 7, 0), Focusable = false, ToolTip = tip };
        }

        private static ControlTemplate FlatButtonTemplate()
        {
            var t = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            border.AppendChild(presenter);
            t.VisualTree = border;
            return t;
        }

        private Button ArtButton(string basePath, string fgPath, double w, double h, double fgH, string tip, Action onClick)
        {
            var grid = new Grid { Width = w, Height = h };
            var bg = Kit.MakeImage(basePath, w, h);
            grid.Children.Add(bg);
            if (!string.IsNullOrEmpty(fgPath))
            {
                var fg = Kit.MakeImage(fgPath, double.NaN, fgH);
                grid.Children.Add(fg);
            }
            var btn = new Button { Content = grid, Width = w, Height = h, Template = FlatButtonTemplate(), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, ToolTip = tip, Focusable = false };
            btn.Click += (_, _) => { Kit.PlayClick(); onClick(); };
            btn.MouseEnter += (_, _) => btn.Opacity = 0.82;
            btn.MouseLeave += (_, _) => btn.Opacity = 1;
            return btn;
        }

        private Button MenuButton(string text, (string label, Action action)[] items)
        {
            var btn = Kit.NewFlatButton(48, 28, null, playSound: false);
            btn.Content = new TextBlock
            {
                Text = text,
                FontSize = T.Caption + 1,
                FontWeight = FontWeights.Bold,
                Foreground = Kit.Br(T.InkDark),
                FontFamily = Kit.BodyFont(T),
            };
            btn.Margin = new Thickness(2, 0, 2, 0);
            btn.Click += (_, _) =>
            {
                Kit.PlayClick();
                var menu = new ContextMenu
                {
                    PlacementTarget = btn,
                    Placement = PlacementMode.Bottom,
                    Background = Kit.Br(T.SurfaceLight),
                    BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.5f)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4),
                };
                foreach (var (label, action) in items)
                {
                    var mi = new MenuItem
                    {
                        Header = label,
                        Foreground = Kit.Br(T.InkDark),
                        FontFamily = Kit.BodyFont(T),
                        FontSize = T.BodySize - 1,
                        Background = Brushes.Transparent,
                    };
                    mi.Click += (_, _) => action();
                    menu.Items.Add(mi);
                }
                menu.IsOpen = true;
            };
            return btn;
        }

        private void BuildToolBar()
        {
            _toolBar = new Border
            {
                Background = Kit.Br(ColorUtil.Mix(T.BgCover, T.SurfaceLight, 0.3f)),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.14f)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 4, 10, 4),
            };
            Grid.SetRow(_toolBar, 1);
            _contentLayer.Children.Add(_toolBar);
            var grid = new Grid();
            _toolBar.Child = grid;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            grid.Children.Add(left);
            void Fmt(string glyph, string tip, Func<string, (int selStart, int selLen), (string text, int caret)> apply)
            {
                var b = Kit.ImageButton("UI/editor/" + glyph, 26, 26, tip, () => ApplyFormat(apply));
                b.Margin = new Thickness(1, 0, 1, 0);
                left.Children.Add(b);
            }
            Fmt("glyph_bold", "粗体", (t, s) => WrapSelection(t, s, "**", "**"));
            Fmt("glyph_italic", "斜体", (t, s) => WrapSelection(t, s, "*", "*"));
            Fmt("glyph_strikethrough", "删除线", (t, s) => WrapSelection(t, s, "~~", "~~"));
            Fmt("glyph_code", "行内代码", (t, s) => WrapSelection(t, s, "`", "`"));
            Fmt("glyph_h1", "标题", (t, s) => PrependLine(t, s, "## "));
            Fmt("glyph_bullet", "无序列表", (t, s) => PrependLine(t, s, "- "));
            Fmt("glyph_ordered_list", "有序列表", (t, s) => PrependLine(t, s, "1. "));
            Fmt("glyph_quote", "引用", (t, s) => PrependLine(t, s, "> "));
            Fmt("glyph_link", "链接", (t, s) => WrapSelection(t, s, "[", "](https://)"));
            Fmt("glyph_image", "图片", (t, s) => InsertAtCaret(t, s, "\n![图片](path)\n", 10));
            Fmt("glyph_table", "表格", (t, s) => InsertAtCaret(t, s, "\n| 列1 | 列2 |\n| --- | --- |\n|  |  |\n", 0));
            Fmt("glyph_hr", "分割线", (t, s) => InsertAtCaret(t, s, "\n---\n", 0));

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            // 缩放唱片入口
            var zoomBtn = Kit.ImageButton("UI/zoom/icon_record", 26, 26, "缩放（转唱片调字号）", ToggleZoomPopup);
            zoomBtn.Margin = new Thickness(4, 0, 8, 0);
            right.Children.Add(zoomBtn);

            // 模式切换
            var modes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(modes);
            AddModeButton(modes, "阅读", AppMode.Read);
            AddModeButton(modes, "编辑", AppMode.Edit);
            AddModeButton(modes, "分栏", AppMode.Split);
        }

        private void AddModeButton(StackPanel host, string text, AppMode mode)
        {
            var active = _mode == mode;
            var btn = new Button
            {
                Content = new TextBlock
                {
                    Text = text,
                    FontFamily = Kit.BodyFont(T),
                    FontSize = T.BodySize - 1,
                    FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = active ? Brushes.White : Kit.Br(T.InkDark),
                    Margin = new Thickness(12, 3, 12, 3),
                },
                Background = active ? Kit.Br(T.Accent) : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false,
                Template = FlatButtonTemplate(),
                Margin = new Thickness(2, 0, 2, 0),
            };
            btn.Click += (_, _) => { Kit.PlayClick(); ApplyMode(mode); };
            host.Children.Add(btn);
        }

        private (string text, int caret) WrapSelection(string text, (int selStart, int selLen) sel, string pre, string post)
        {
            var start = Math.Clamp(sel.selStart, 0, text.Length);
            var len = Math.Clamp(sel.selLen, 0, text.Length - start);
            var body = text.Substring(start, len);
            if (string.IsNullOrEmpty(body)) body = "文本";
            var insert = pre + body + post;
            var next = text.Remove(start, len).Insert(start, insert);
            return (next, start + pre.Length + body.Length + post.Length);
        }

        private (string text, int caret) PrependLine(string text, (int selStart, int selLen) sel, string prefix)
        {
            var start = Math.Clamp(sel.selStart, 0, text.Length);
            var lineStart = text.LastIndexOf('\n', Math.Max(0, start - 1)) + 1;
            if (start == 0) lineStart = 0;
            var next = text.Insert(lineStart, prefix);
            return (next, start + prefix.Length);
        }

        private static (string text, int caret) InsertAtCaret(string text, (int selStart, int selLen) sel, string insert, int caretOffset)
        {
            var at = Math.Clamp(sel.selStart + sel.selLen, 0, text.Length);
            return (text.Insert(at, insert), Math.Min(text.Length + insert.Length, at + caretOffset));
        }

        private void ApplyFormat(Func<string, (int selStart, int selLen), (string text, int caret)> apply)
        {
            if (_editorBox == null)
            {
                if (_mode == AppMode.Read) { ApplyMode(AppMode.Edit); if (_editorBox == null) return; }
                else return;
            }
            var (next, caret) = apply(_editorBox.Text ?? string.Empty, (_editorBox.SelectionStart, _editorBox.SelectionLength));
            _editorBox.Text = next;
            _editorBox.CaretIndex = Math.Clamp(caret, 0, next.Length);
            _editorBox.Focus();
        }

        private void BuildBody()
        {
            _bodyGrid = new Grid();
            Grid.SetRow(_bodyGrid, 2);
            _contentLayer.Children.Add(_bodyGrid);
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(248) });
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });

            BuildLeftSidebar();
            BuildCenterArea();
            BuildRightSidebar();
        }

        private void BuildLeftSidebar()
        {
            _leftBar = new Border
            {
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.16f)),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(10, 10, 10, 8),
                Background = Brushes.Transparent,
            };
            Grid.SetColumn(_leftBar, 0);
            _bodyGrid.Children.Add(_leftBar);
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _leftBar.Child = grid;

            // 搜索框
            var searchBorder = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(16),
                Background = Kit.Br(T.SurfaceLight),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.55f)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8),
            };
            var searchGrid = new Grid();
            searchBorder.Child = searchGrid;
            searchGrid.Children.Add(new Image { Source = Kit.Img("UI/editor/icon_search"), Width = 15, Height = 15, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsHitTestVisible = false });
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Kit.Br(T.InkDark),
                FontFamily = Kit.BodyFont(T),
                FontSize = T.BodySize - 1,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(14, 0, 34, 0),
                CaretBrush = Kit.Br(T.InkDark),
            };
            _searchBox.TextChanged += (_, _) => { _fileFilter = _searchBox.Text ?? string.Empty; RebuildFileList(); };
            searchGrid.Children.Add(_searchBox);
            grid.Children.Add(searchBorder);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetRow(scroll, 1);
            grid.Children.Add(scroll);
            _leftListPanel = new StackPanel();
            scroll.Content = _leftListPanel;
            RebuildFileList();

            // 底部资料
            var profile = new Border
            {
                Margin = new Thickness(0, 6, 0, 0),
                Padding = new Thickness(4, 4, 4, 2),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "设置 / 个人资料",
            };
            profile.MouseLeftButtonDown += (_, e) => { e.Handled = true; Kit.PlayClick(); OpenSettings(0); };
            var pgrid = new Grid();
            profile.Child = pgrid;
            pgrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pgrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var av = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.25f)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0),
                ClipToBounds = true,
            };
            if (_avatarImage != null)
                av.Child = new Image { Source = _avatarImage, Stretch = Stretch.UniformToFill };
            pgrid.Children.Add(av);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(texts, 1);
            pgrid.Children.Add(texts);
            var name = string.IsNullOrWhiteSpace(_settings?.Current?.profile?.displayName)
                ? _settings?.Current?.profile?.displayName
                : _settings?.Current?.profile?.displayName;
            var profileName = _settings?.Current?.profile?.displayName;
            texts.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(profileName) ? "未命名" : profileName,
                FontFamily = Kit.DisplayFont(T),
                FontSize = T.BodySize - 1,
                Foreground = Kit.Br(T.InkDark),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var sign = _settings?.Current?.profile?.signature;
            texts.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(sign) ? AppInfo.Version : sign,
                FontFamily = Kit.BodyFont(T),
                FontSize = T.Caption - 1,
                Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.55f)),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            Grid.SetRow(profile, 2);
            grid.Children.Add(profile);
        }

        private void RebuildFileList()
        {
            if (_leftListPanel == null) return;
            _leftListPanel.Children.Clear();
            var filter = _fileFilter.Trim();

            AddFold("最近打开", true, () =>
            {
                foreach (var e in _recent)
                {
                    if (!string.IsNullOrEmpty(filter) && (e.title ?? e.path ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var entry = e;
                    AddFileRow(entry.title ?? Path.GetFileName(entry.path ?? ""), string.Equals(entry.path, _currentPath, StringComparison.OrdinalIgnoreCase), () => OpenDocument(entry.path));
                }
            });

            AddFold("当前目录", true, () =>
            {
                if (string.IsNullOrEmpty(_currentPath)) return;
                var dir = Path.GetDirectoryName(_currentPath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                List<string> files;
                try { files = MarkdownFileScanner.Scan(dir); } catch { files = new List<string>(); }
                foreach (var f in files)
                {
                    var name = Path.GetFileName(f);
                    if (!string.IsNullOrEmpty(filter) && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    AddFileRow(name, string.Equals(f, _currentPath, StringComparison.OrdinalIgnoreCase), () => OpenDocument(f));
                }
            });

            _leftListPanel.Children.Add(new Border { Height = 8 });

            void AddFold(string title, bool expanded, Action fill)
            {
                var head = new Button
                {
                    Content = new TextBlock
                    {
                        Text = "▾ " + title,
                        FontFamily = Kit.BodyFont(T),
                        FontSize = T.BodySize - 1,
                        FontWeight = FontWeights.Bold,
                        Foreground = Kit.Br(T.InkDark),
                    },
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Cursor = Cursors.Hand,
                    Template = FlatButtonTemplate(),
                    Padding = new Thickness(6, 4, 6, 4),
                };
                _leftListPanel.Children.Add(head);
                fill();
            }
        }

        private void AddFileRow(string text, bool active, Action onClick)
        {
            var btn = new Button
            {
                Content = new TextBlock
                {
                    Text = (active ? "● " : "   ") + text,
                    FontFamily = Kit.BodyFont(T),
                    FontSize = T.BodySize - 1,
                    Foreground = active ? Kit.Br(T.Accent) : Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.85f)),
                    FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                Background = active ? Kit.Br(ColorUtil.WithAlpha(T.Accent, 0.12f)) : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 4, 6, 4),
                Cursor = Cursors.Hand,
                Template = FlatButtonTemplate(),
                ToolTip = text,
            };
            btn.Click += (_, _) => { Kit.PlayClick(); onClick(); };
            btn.MouseEnter += (_, _) => { if (!active) btn.Background = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.06f)); };
            btn.MouseLeave += (_, _) => { if (!active) btn.Background = Brushes.Transparent; };
            _leftListPanel.Children.Add(btn);
        }

        private void BuildCenterArea()
        {
            _centerArea = new Border
            {
                Background = Kit.Br(ColorUtil.Mix(T.BgMain, T.SurfaceLight, 0.5f)),
                ClipToBounds = true,
            };
            Grid.SetColumn(_centerArea, 1);
            _bodyGrid.Children.Add(_centerArea);
            _centerGrid = new Grid();
            _centerArea.Child = _centerGrid;

            // 正文区装饰立绘（随进度上下平移）
            _paneDecoEl = new Image
            {
                Source = _paneDecoImage,
                Opacity = 0.2,
                IsHitTestVisible = false,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            _paneDecoTransform = new TranslateTransform();
            _paneDecoEl.RenderTransform = _paneDecoTransform;
            _centerGrid.Children.Add(_paneDecoEl);

            _centerHost = new Grid();
            _centerGrid.Children.Add(_centerHost);
            RebuildCenterMode();
        }

        private void RebuildCenterMode()
        {
            if (_centerHost == null) return;
            _centerHost.Children.Clear();
            _previewBox = null; _previewScroll = null; _editorBox = null; _editorScroll = null; _lineNumbers = null; _tabsPanel = null; _findBar = null;

            if (_mode == AppMode.Edit)
            {
                _centerHost.Children.Add(BuildEditorPane());
            }
            else if (_mode == AppMode.Split)
            {
                var split = new Grid();
                split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var left = BuildEditorPane();
                var right = BuildPreviewPane();
                Grid.SetColumn(right, 1);
                split.Children.Add(left);
                split.Children.Add(right);
                _centerHost.Children.Add(split);
            }
            else
            {
                _centerHost.Children.Add(BuildPreviewPane());
            }
            if (Active != null) RenderActive(keepScroll: true);
        }

        private FrameworkElement BuildPreviewPane()
        {
            var root = new Grid();
            _previewBox = new RichTextBox
            {
                IsReadOnly = true,
                IsDocumentEnabled = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                AcceptsReturn = false,
                Focusable = true,
                IsReadOnlyCaretVisible = false,
                SelectionBrush = Kit.Br(ColorUtil.WithAlpha(T.Accent, 0.26f)),
                CaretBrush = Brushes.Transparent,
            };
            root.Children.Add(_previewBox);
            var menu = new ContextMenu { Background = Kit.Br(T.SurfaceLight), BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.5f)), BorderThickness = new Thickness(1) };
            var copy = new MenuItem { Header = "复制", Foreground = Kit.Br(T.InkDark), FontFamily = Kit.BodyFont(T) };
            copy.Click += (_, _) => { try { ApplicationCommands.Copy.Execute(null, _previewBox); } catch { } };
            var selAll = new MenuItem { Header = "全选", Foreground = Kit.Br(T.InkDark), FontFamily = Kit.BodyFont(T) };
            selAll.Click += (_, _) => { try { ApplicationCommands.SelectAll.Execute(null, _previewBox); } catch { } };
            menu.Items.Add(copy);
            menu.Items.Add(selAll);
            _previewBox.ContextMenu = menu;
            _previewBox.Loaded += (_, _) =>
            {
                _previewScroll = FindChild<ScrollViewer>(_previewBox);
                if (_previewScroll != null)
                {
                    _previewScroll.ScrollChanged += (_, _) => OnPreviewScrolled();
                    _previewScroll.SizeChanged += (_, _) => UpdatePaneDeco();
                }
                UpdateProgress();
                UpdatePaneDeco();
            };
            return root;
        }

        private static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) return t;
                var found = FindChild<T>(child);
                if (found != null) return found;
            }
            return null;
        }

        private FrameworkElement BuildEditorPane()
        {
            var root = new Grid { Background = Kit.Br(ColorUtil.WithAlpha(T.BgMain, 0.94f)) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 标签栏
            _tabsPanel = new StackPanel { Orientation = Orientation.Horizontal, Background = Kit.Br(ColorUtil.WithAlpha(T.BgCover, 0.5f)), MinHeight = 26 };
            var tabScroll = new ScrollViewer { Content = _tabsPanel, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            root.Children.Add(tabScroll);
            RebuildTabs();

            // 查找替换条（默认隐藏）
            _findBar = BuildFindBar();
            Grid.SetRow(_findBar, 1);
            root.Children.Add(_findBar);

            var editorGrid = new Grid();
            Grid.SetRow(editorGrid, 2);
            root.Children.Add(editorGrid);
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _lineNumbers = new TextBlock
            {
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = (T.BodySize - 1) * _zoom,
                Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.42f)),
                Background = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.04f)),
                Padding = new Thickness(8, 10, 8, 10),
                TextAlignment = TextAlignment.Right,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Top,
            };
            editorGrid.Children.Add(_lineNumbers);

            _editorBox = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                TextWrapping = TextWrapping.NoWrap,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Kit.Br(T.InkDark),
                CaretBrush = Kit.Br(T.InkDark),
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = (T.BodySize - 1) * _zoom,
                Padding = new Thickness(10, 8, 10, 8),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                SelectionBrush = Kit.Br(ColorUtil.WithAlpha(T.Accent, 0.3f)),
                FontWeight = FontWeights.Normal,
            };
            var em = new ContextMenu { Background = Kit.Br(T.SurfaceLight), BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.5f)), BorderThickness = new Thickness(1) };
            foreach (var (label, cmd) in new (string, RoutedUICommand)[]
                     { ("剪切", ApplicationCommands.Cut), ("复制", ApplicationCommands.Copy), ("粘贴", ApplicationCommands.Paste), ("全选", ApplicationCommands.SelectAll) })
            {
                var mi = new MenuItem { Header = label, Foreground = Kit.Br(T.InkDark), FontFamily = Kit.BodyFont(T), Command = cmd, CommandTarget = _editorBox };
                em.Items.Add(mi);
            }
            _editorBox.ContextMenu = em;
            Grid.SetColumn(_editorBox, 1);
            editorGrid.Children.Add(_editorBox);

            _editorBox.TextChanged += OnEditorTextChangedHandler;
            _editorBox.SelectionChanged += (_, _) => UpdateLineNumbers();
            
            _editorBox.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Tab)
                {
                    var spaces = new string(' ', Math.Max(1, _settings?.Current?.editor?.tabWidth ?? 4));
                    var start = _editorBox.SelectionStart;
                    var len = _editorBox.SelectionLength;
                    var text = _editorBox.Text ?? string.Empty;
                    _editorBox.Text = text.Remove(start, len).Insert(start, spaces);
                    _editorBox.CaretIndex = start + spaces.Length;
                    e.Handled = true;
                }
            };
            if (Active != null)
            {
                _editorBox.Text = Active.Model.Text ?? string.Empty;
                UpdateLineNumbers();
            }
            _editorBox.Loaded += (_, _) => _editorScroll = FindChild<ScrollViewer>(_editorBox);
            return root;
        }

        private void RebuildTabs()
        {
            if (_tabsPanel == null) return;
            _tabsPanel.Children.Clear();
            for (var i = 0; i < _tabs.Count; i++)
            {
                var idx = i;
                var tab = _tabs[i];
                var title = (tab.IsDirty ? "● " : "") + tab.Title;
                var btn = new Button
                {
                    Content = new TextBlock
                    {
                        Text = title + (title.Length > 12 ? "" : "") + "  ×",
                        FontFamily = Kit.BodyFont(T),
                        FontSize = T.Caption,
                        Foreground = idx == _activeIndex ? Kit.Br(T.InkDark) : Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.65f)),
                        FontWeight = idx == _activeIndex ? FontWeights.Bold : FontWeights.Normal,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 150,
                    },
                    Background = idx == _activeIndex ? Kit.Br(ColorUtil.WithAlpha(T.SurfaceLight, 0.9f)) : Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(10, 5, 10, 5),
                    Cursor = Cursors.Hand,
                    Template = FlatButtonTemplate(),
                    ToolTip = tab.Path,
                };
                btn.Click += (_, _) =>
                {
                    if (idx == _activeIndex)
                    {
                        CloseTab(idx);
                    }
                    else
                    {
                        _activeIndex = idx;
                        RebuildTabs();
                        SyncEditorFromActive();
                        RenderActive(keepScroll: false);
                        UpdateTitle();
                        UpdateStatus();
                        RebuildFileList();
                        RebuildOutline();
                    }
                };
                _tabsPanel.Children.Add(btn);
            }
        }

        private Border BuildFindBar()
        {
            var bar = new Border
            {
                Background = Kit.Br(ColorUtil.Mix(T.BgCover, T.SurfaceLight, 0.4f)),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.18f)),
                BorderThickness = new Thickness(0, 1, 0, 1),
                Padding = new Thickness(8, 4, 8, 4),
                Visibility = Visibility.Collapsed,
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bar.Child = row;
            _findInput = new TextBox { Width = 150, Height = 24, VerticalContentAlignment = VerticalAlignment.Center, FontFamily = Kit.BodyFont(T), FontSize = T.Caption, Background = Kit.Br(T.SurfaceLight), Foreground = Kit.Br(T.InkDark), BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.3f)), Margin = new Thickness(0, 0, 6, 0), ToolTip = "查找" };
            _replaceInput = new TextBox { Width = 150, Height = 24, VerticalContentAlignment = VerticalAlignment.Center, FontFamily = Kit.BodyFont(T), FontSize = T.Caption, Background = Kit.Br(T.SurfaceLight), Foreground = Kit.Br(T.InkDark), BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.3f)), Margin = new Thickness(0, 0, 6, 0), ToolTip = "替换为" };
            row.Children.Add(_findInput);
            row.Children.Add(_replaceInput);
            row.Children.Add(SmallTextButton("上一个", () => FindNext(-1)));
            row.Children.Add(SmallTextButton("下一个", () => FindNext(1)));
            row.Children.Add(SmallTextButton("替换", ReplaceOne));
            row.Children.Add(SmallTextButton("全部替换", ReplaceAll));
            row.Children.Add(SmallTextButton("关闭", () => { if (_findBar != null) _findBar.Visibility = Visibility.Collapsed; }));
            return bar;
        }

        private Button SmallTextButton(string text, Action onClick, string icon = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (icon != null) row.Children.Add(new Image { Source = Kit.Img(icon), Width = 12, Height = 12, Margin = new Thickness(0, 0, 4, 0) });
            row.Children.Add(new TextBlock { Text = text, FontFamily = Kit.BodyFont(T), FontSize = T.Caption, Foreground = Kit.Br(T.InkDark), VerticalAlignment = VerticalAlignment.Center });
            var btn = new Button
            {
                Content = row,
                Background = Kit.Br(ColorUtil.WithAlpha(T.SurfaceLight, 0.7f)),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.25f)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 0, 5, 0),
                Cursor = Cursors.Hand,
                Focusable = false,
                Template = FlatButtonTemplate(),
            };
            btn.Click += (_, _) => { Kit.PlayClick(); onClick(); };
            return btn;
        }

        private void BuildRightSidebar()
        {
            _rightBar = new Border
            {
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.16f)),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                ClipToBounds = true,
            };
            Grid.SetColumn(_rightBar, 2);
            _bodyGrid.Children.Add(_rightBar);
            var grid = new Grid();
            _rightBar.Child = grid;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var navHead = new TextBlock
            {
                Text = "▾  章节导航",
                FontFamily = Kit.BodyFont(T),
                FontSize = T.BodySize - 1,
                FontWeight = FontWeights.Bold,
                Foreground = Kit.Br(T.InkDark),
                Margin = new Thickness(14, 10, 10, 4),
            };
            grid.Children.Add(navHead);

            var outlineScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetRow(outlineScroll, 1);
            grid.Children.Add(outlineScroll);
            _outlinePanel = new StackPanel { Margin = new Thickness(4, 0, 4, 4) };
            outlineScroll.Content = _outlinePanel;
            RebuildOutline();

            // 底部角色贴纸
            var sticker = new Image
            {
                Source = Kit.Img(T.Sticker) ?? Kit.Img("Skins/sticker"),
                Width = 130,
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
            };
            Grid.SetRow(sticker, 2);
            grid.Children.Add(sticker);

            // 里程碑进度贴图层
            _milestoneCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            Grid.SetRowSpan(_milestoneCanvas, 3);
            grid.Children.Add(_milestoneCanvas);
            _milestones.Clear();
            foreach (var ratio in new[] { 0.25, 0.5, 0.75 })
            {
                var pct = (int)Math.Round(ratio * 100);
                var img = new Image
                {
                    Source = Kit.Img("UI/progress/" + pct),
                    Width = 128,
                    Height = 128 * 427.0 / 320.0,
                    Visibility = Visibility.Collapsed,
                };
                Canvas.SetLeft(img, -14);
                _milestoneCanvas.Children.Add(img);
                _milestones.Add((img, ratio));
            }
        }

        private void RebuildOutline()
        {
            if (_outlinePanel == null) return;
            _outlinePanel.Children.Clear();
            _outlineRows.Clear();
            var outline = _rendered?.Outline;
            if (outline == null || outline.Count == 0)
            {
                _outlinePanel.Children.Add(new TextBlock
                {
                    Text = "本文档没有标题",
                    Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.55f)),
                    FontSize = T.Caption,
                    Margin = new Thickness(10, 6, 6, 6),
                });
                return;
            }
            void Add(IReadOnlyList<MarkdownOutlineNode> nodes, int depth)
            {
                foreach (var n in nodes)
                {
                    var text = new TextBlock
                    {
                        Text = (depth == 0 ? "● " : "  · ") + n.Text,
                        FontFamily = Kit.BodyFont(T),
                        FontSize = T.BodySize - 1,
                        Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.85f)),
                        FontWeight = depth == 0 ? FontWeights.Bold : FontWeights.Normal,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(8 + depth * 10, 0, 4, 0),
                    };
                    var btn = new Button
                    {
                        Content = text,
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Padding = new Thickness(0, 4, 0, 4),
                        Cursor = Cursors.Hand,
                        Template = FlatButtonTemplate(),
                    };
                    var anchor = n.AnchorId;
                    btn.Click += (_, _) => { Kit.PlayClick(); ScrollToAnchor(anchor); };
                    _outlinePanel.Children.Add(btn);
                    _outlineRows.Add((btn, text, anchor));
                    Add(n.Children, depth + 1);
                }
            }
            Add(outline, 0);
        }

        private void BuildStatusBar()
        {
            _statusBar = new Border
            {
                Background = Kit.Br(ColorUtil.Mix(T.BgCover, T.SurfaceLight, 0.3f)),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.7f)),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 0, 16, 0),
            };
            Grid.SetRow(_statusBar, 3);
            _contentLayer.Children.Add(_statusBar);
            var grid = new Grid();
            _statusBar.Child = grid;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _statusInfo = new Label
            {
                Content = "就绪",
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = Kit.BodyFont(T),
                FontSize = T.Caption,
                Foreground = Kit.Br(T.InkDark),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, -1),
            };
            grid.Children.Add(_statusInfo);
            _statusPercent = new Label
            {
                Content = "0%",
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                FontFamily = Kit.BodyFont(T),
                FontSize = T.Caption,
                Foreground = Kit.Br(T.InkDark),
                Padding = new Thickness(0),
                Margin = new Thickness(8, 0, 0, -1),
                MinWidth = 34,
                HorizontalContentAlignment = HorizontalAlignment.Right,
            };
            Grid.SetColumn(_statusPercent, 1);
            grid.Children.Add(_statusPercent);
        }

        // ==================== 文档打开 / 保存 ====================

        public bool OpenDocument(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full;
            try { full = Path.GetFullPath(path); } catch { return false; }
            var existing = _tabs.FirstOrDefault(t => t.Matches(full));
            if (existing != null)
            {
                _activeIndex = _tabs.IndexOf(existing);
                SyncEditorFromActive();
                RebuildTabs();
                RenderActive(keepScroll: false);
                UpdateTitle(); UpdateStatus(); RebuildFileList();
                return true;
            }

            try
            {
                string text;
                Encoding enc = new UTF8Encoding(false);
                string assetDir = null;
                if (DocumentFormats.IsEpub(full))
                {
                    var book = EpubReader.Read(full, Services.HasStorage ? Services.Storage.CacheDir : Path.GetTempPath(), out var error);
                    if (book == null)
                    {
                        Notify("无法打开 EPUB：" + error);
                        return false;
                    }
                    text = book.Markdown;
                    assetDir = book.AssetDirectory;
                }
                else
                {
                    text = TextFileReader.ReadAllText(full, ForcedEncoding(), out enc);
                    if (DocumentFormats.IsPlainText(full)) text = PlainTextConverter.ToMarkdown(text);
                }

                var tab = new DocumentTab { AssetDirectory = assetDir };
                tab.Model.Load(full, text, enc);
                try { tab.Source = new FileDocumentSource(full, watch: false); tab.BindSource(tab.Source); } catch { }
                _tabs.Add(tab);
                _activeIndex = _tabs.Count - 1;
                _currentPath = full;
                PushRecent(full, Path.GetFileName(full));
                SyncEditorFromActive();
                RebuildTabs();
                RebuildFileList();
                RebuildOutline();
                RenderActive(keepScroll: false);
                UpdateTitle();
                UpdateStatus();
                ApplyDefaultOpenModeIfNeeded(tab);
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Open] 打开失败 " + path + " : " + e.Message);
                Notify("打开失败：" + e.Message);
                return false;
            }
        }

        private void ApplyDefaultOpenModeIfNeeded(DocumentTab tab)
        {
            if (_cliMode.HasValue)
            {
                _mode = _cliMode.Value;
                RebuildCenterMode();
                return;
            }
            var mode = _settings?.Current?.editor?.defaultMode ?? "read";
            _mode = mode == "edit" ? AppMode.Edit : mode == "split" ? AppMode.Split : AppMode.Read;
            RebuildCenterMode();
        }

        private void SyncEditorFromActive()
        {
            var tab = Active;
            if (_editorBox != null)
            {
                _editorBox.TextChanged -= OnEditorTextChangedHandler;
                _editorBox.Text = tab?.Model.Text ?? string.Empty;
                _editorBox.TextChanged += OnEditorTextChangedHandler;
                UpdateLineNumbers();
            }
            _currentPath = string.IsNullOrEmpty(tab?.Path) ? null : tab.Path;
            _baseDir = string.IsNullOrEmpty(tab?.AssetDirectory) ? (string.IsNullOrEmpty(tab?.Path) ? null : Path.GetDirectoryName(tab.Path)) : tab.AssetDirectory;
        }

        private void CloseTab(int index)
        {
            if (index < 0 || index >= _tabs.Count) return;
            _tabs.RemoveAt(index);
            if (_tabs.Count == 0)
            {
                _activeIndex = -1;
                _currentPath = null;
                _rendered = null;
                RebuildTabs();
                RebuildCenterMode();
                RebuildOutline();
                UpdateTitle();
                UpdateStatus();
                UpdateProgress();
                return;
            }
            _activeIndex = Math.Clamp(index >= _tabs.Count ? _tabs.Count - 1 : index, 0, _tabs.Count - 1);
            _currentPath = Active.Path;
            SyncEditorFromActive();
            RebuildTabs();
            RebuildFileList();
            RebuildOutline();
            RenderActive(keepScroll: false);
            UpdateTitle();
            UpdateStatus();
        }

        private void OpenViaPicker()
        {
            var path = FilePickerFactory.Current.PickOpenFile("打开 Markdown 文档", "md");
            if (!string.IsNullOrEmpty(path)) OpenDocument(path);
        }

        private void SaveDoc()
        {
            var tab = Active;
            if (tab == null || string.IsNullOrEmpty(tab.Path))
            {
                SaveAs();
                return;
            }
            if (!DocumentFormats.IsEditable(tab.Path))
            {
                Notify("该格式只读，无法保存");
                return;
            }
            try
            {
                if (_editorBox != null) tab.Model.SetText(_editorBox.Text ?? string.Empty);
                TextFileReader.WriteAllText(tab.Path, tab.Model.Text, EncodingForWrite(tab.Model.Encoding));
                tab.Model.MarkSaved();
                tab.MarkSavedToDisk();
                _draft?.Clear(tab.Path);
                RebuildTabs();
                UpdateTitle(); UpdateStatus();
                Notify("已保存 " + tab.Title);
            }
            catch (Exception e)
            {
                Notify("保存失败：" + e.Message);
            }
        }

        private void SaveAs()
        {
            var tab = Active;
            if (tab == null) return;
            var path = FilePickerFactory.Current.PickSaveFile("另存为", tab.Title ?? "未命名.md", "md");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (_editorBox != null) tab.Model.SetText(_editorBox.Text ?? string.Empty);
                TextFileReader.WriteAllText(path, tab.Model.Text, EncodingForWrite(tab.Model.Encoding));
                tab.Model.Rebind(path);
                tab.Model.MarkSaved();
                tab.Model.MarkSaved();
                _currentPath = Path.GetFullPath(path);
                PushRecent(_currentPath, Path.GetFileName(_currentPath));
                RebuildTabs(); RebuildFileList();
                UpdateTitle(); UpdateStatus();
                Notify("已另存为 " + Path.GetFileName(path));
            }
            catch (Exception e)
            {
                Notify("另存失败：" + e.Message);
            }
        }

        private Encoding ForcedEncoding()
        {
            var key = _settings?.Current?.file?.defaultEncoding ?? "auto";
            switch (key)
            {
                case "utf-8": return new UTF8Encoding(false);
                case "utf-16": return Encoding.Unicode;
                case "gb18030": return TextFileReader.Gb18030;
                default: return null;
            }
        }

        private Encoding EncodingForWrite(Encoding detected) => ForcedEncoding() ?? detected ?? new UTF8Encoding(false);

        private void PushRecent(string path, string title)
        {
            if (string.IsNullOrEmpty(path)) return;
            RecentStore.Touch(_recent, path, title, DateTime.UtcNow.Ticks);
            var limit = Math.Clamp(_settings?.Current?.file?.recentLimit ?? 8, 1, 50);
            if (_recent.Count > limit) _recent.RemoveRange(limit, _recent.Count - limit);
            SaveRecentSafe();
            RebuildFileList();
        }

        private void SaveRecentSafe()
        {
            try
            {
                UpdateRecentProgress();
                _recentStore?.Save(_recent);
            }
            catch { }
        }

        private void UpdateRecentProgress()
        {
            if (_recent.Count == 0 || string.IsNullOrEmpty(_currentPath)) return;
            RecentStore.SetProgress(_recent, _currentPath, (float)Math.Clamp(_scrollRatio, 0, 1));
        }

        // ==================== 编辑 ====================

        private void OnEditorTextChangedHandler(object sender, TextChangedEventArgs e) => OnEditorTextChanged();

        private void OnEditorTextChanged()
        {
            var tab = Active;
            if (tab == null || _editorBox == null) return;
            tab.Model.SetText(_editorBox.Text ?? string.Empty);
            _lastEditUtc = DateTime.UtcNow;
            UpdateLineNumbers();
            UpdateTitle();
            UpdateStatus();
            if (_mode == AppMode.Split)
            {
                _zoomRenderTimer?.Stop();
                _zoomRenderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                _zoomRenderTimer.Tick += (_, _) =>
                {
                    _zoomRenderTimer.Stop();
                    RenderPreviewOnly();
                };
                _zoomRenderTimer.Start();
            }
        }

        private void UpdateLineNumbers()
        {
            if (_lineNumbers == null || _editorBox == null) return;
            var count = Math.Max(1, (_editorBox.Text ?? string.Empty).Count(c => c == '\n') + 1);
            var sb = new StringBuilder();
            for (var i = 1; i <= count; i++) sb.Append(i).Append('\n');
            _lineNumbers.Text = sb.ToString();
        }

        private void PollExternalChanges()
        {
            var tab = Active;
            if (tab == null || string.IsNullOrEmpty(tab.Path) || !File.Exists(tab.Path)) return;
            if (!DocumentFormats.IsEditable(tab.Path)) return;
            var stamp = DocumentTab.StampOf(tab.Path);
            if (stamp == 0 || stamp == tab.DiskStamp) return;
            // 别把正在保存/带未保存修改的标签被外部覆盖
            if (tab.IsDirty) return;
            try
            {
                var text = TextFileReader.ReadAllText(tab.Path, ForcedEncoding(), out var enc);
                if (DocumentFormats.IsPlainText(tab.Path)) text = PlainTextConverter.ToMarkdown(text);
                tab.Model.Load(tab.Path, text, enc);
                tab.DiskStamp = stamp;
                _draft?.Clear(tab.Path);
                SyncEditorFromActive();
                RebuildTabs();
                RenderActive(keepScroll: true);
                UpdateTitle();
                UpdateStatus();
                Notify(tab.Title + " 已更新（外部修改）");
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Watch] 重载外部修改失败: " + e.Message);
            }
        }

        private void AutoSaveTick()
        {
            if (_settings == null || _draft == null) return;
            var interval = _settings.Current.editor.autoSaveSeconds;
            if (interval <= 0) return;
            var tab = Active;
            if (tab == null || !tab.IsDirty) return;
            if ((DateTime.UtcNow - _lastEditUtc).TotalSeconds < interval) return;
            try
            {
                _draft.Save(new DraftRecord
                {
                    originalPath = tab.Path ?? string.Empty,
                    text = tab.Model.Text,
                    encodingName = tab.Model.Encoding?.WebName,
                    cursor = _editorBox?.CaretIndex ?? 0,
                    savedAtUtcTicks = DateTime.UtcNow.Ticks,
                });
                _lastEditUtc = DateTime.UtcNow;
            }
            catch { }
        }

        // ==================== 预览渲染 ====================

        private void RenderActive(bool keepScroll = false)
        {
            if (Active == null)
            {
                if (_previewBox != null) _previewBox.Document = new FlowDocument(new Paragraph(new Run("还没有打开文档")));
                _rendered = null;
                RebuildOutline();
                UpdateStatus();
                UpdateProgress();
                return;
            }
            _currentPath = Active.Path;
            _baseDir = string.IsNullOrEmpty(Active.AssetDirectory) ? (string.IsNullOrEmpty(Active.Path) ? null : Path.GetDirectoryName(Active.Path)) : Active.AssetDirectory;
            var text = Active.Model.Text ?? string.Empty;

            if (_previewBox != null)
            {
                MarkdownRenderer.LinkHandler = OpenExternalLink;
                _rendered = MarkdownRenderer.Render(text, T, _zoom, _baseDir, _heroImage, _settings?.Current?.editor?.lineSpacing ?? 1.75, includeCompletionSticker: true);
                var doc = _rendered.Document;
                doc.PagePadding = new Thickness(72, 8, 72, 0);
                var before = keepScroll ? _scrollRatio : 0;
                _previewBox.Document = doc;
                RebuildOutline();
                RebuildTabs();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_previewScroll != null && keepScroll)
                        _previewScroll.ScrollToVerticalOffset(before * _previewScroll.ScrollableHeight);
                    UpdateProgress();
                    UpdatePaneDeco();
                }), DispatcherPriority.Render);
            }
            else
            {
                _rendered = MarkdownRenderer.Render(text, T, _zoom, _baseDir, _heroImage, _settings?.Current?.editor?.lineSpacing ?? 1.75, includeCompletionSticker: false);
                RebuildOutline();
                RebuildTabs();
            }
            UpdateProgress();
            UpdateStatus();
        }

        private void RenderPreviewOnly()
        {
            if (_previewBox == null || Active == null) return;
            if (_mode == AppMode.Edit) return;
            RenderActive(keepScroll: true);
        }

        private void OnPreviewScrolled()
        {
            UpdateProgress();
            UpdateMilestones();
            UpdatePaneDeco();
            UpdateOutlineActive();
        }

        private void UpdateProgress()
        {
            if (_previewScroll != null)
            {
                _scrollRatio = _previewScroll.ScrollableHeight <= 0.01
                    ? 1.0
                    : Math.Clamp(_previewScroll.VerticalOffset / _previewScroll.ScrollableHeight, 0, 1);
            }
            else if (_previewBox == null)
            {
                _scrollRatio = 0;
            }
            if (_statusPercent != null)
                _statusPercent.Content = (int)Math.Round(_scrollRatio * 100) + "%";
        }

        private void UpdateMilestones()
        {
            if (_milestoneCanvas == null) return;
            var show = _mode == AppMode.Read && _previewScroll != null && _previewScroll.ScrollableHeight > 1;
            if (!show)
            {
                foreach (var (img, _) in _milestones) img.Visibility = Visibility.Collapsed;
                return;
            }
            var ratio = _scrollRatio;
            var pct = (int)Math.Round(ratio * 100);
            var viewH = _milestoneCanvas.ActualHeight > 0 ? _milestoneCanvas.ActualHeight : _rightBar.ActualHeight;
            for (var i = 0; i < _milestones.Count; i++)
            {
                var (img, m) = _milestones[i];
                var lo = (int)Math.Round(m * 100);
                var hi = i + 1 < _milestones.Count ? (int)Math.Round(_milestones[i + 1].ratio * 100) : 100;
                if (pct < lo || pct >= hi)
                {
                    img.Visibility = Visibility.Collapsed;
                    continue;
                }
                var hiRatio = i + 1 < _milestones.Count ? _milestones[i + 1].ratio : 1.0;
                var band = Math.Clamp((ratio - m) / (hiRatio - m), 0, 1);
                var h = img.Height > 1 ? img.Height : 171;
                var y = viewH * 0.8 + (-h - viewH * 0.8) * band;
                Canvas.SetTop(img, y);
                img.Visibility = Visibility.Visible;
            }
        }

        private void UpdatePaneDeco()
        {
            if (_paneDecoEl == null) return;
            var src = _paneDecoImage;
            if (src == null) { _paneDecoEl.Visibility = Visibility.Collapsed; return; }
            var areaW = _centerArea.ActualWidth;
            var areaH = _centerArea.ActualHeight;
            if (areaW <= 1 || areaH <= 1) return;
            double aspect = src.Width / Math.Max(1, src.Height);
            var imgH = areaH * 1.35;
            var imgW = imgH * aspect;
            if (imgW > areaW) { imgW = areaW; imgH = imgW / aspect; }
            var travel = Math.Max(0, imgH - areaH);
            _paneDecoEl.Width = imgW;
            _paneDecoEl.Height = imgH;
            _paneDecoTransform.Y = -_scrollRatio * travel;
        }

        private void UpdateOutlineActive()
        {
            if (_rendered == null || _previewScroll == null || _outlineRows.Count == 0) return;
            string active = null;
            foreach (var (_, _, anchor) in _outlineRows)
            {
                if (!_rendered.Anchors.TryGetValue(anchor, out var block)) continue;
                var rect = block.ContentStart?.GetCharacterRect(LogicalDirection.Forward) ?? Rect.Empty;
                if (rect.IsEmpty) continue;
                var y = rect.Top + _previewScroll.VerticalOffset;
                if (y <= _previewScroll.VerticalOffset + 90) active = anchor;
                else break;
            }
            foreach (var (_, text, anchor) in _outlineRows)
            {
                var on = anchor == active;
                text.Foreground = on ? Kit.Br(T.Accent) : Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.82f));
                text.FontWeight = on ? FontWeights.Bold : (text.FontWeight == FontWeights.Bold ? FontWeights.Normal : text.FontWeight);
            }
        }

        private void ScrollToAnchor(string anchorId)
        {
            if (_rendered == null || _previewScroll == null) return;
            if (!_rendered.Anchors.TryGetValue(anchorId, out var block)) return;
            try
            {
                var rect = block.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (!rect.IsEmpty)
                {
                    var target = _previewScroll.VerticalOffset + rect.Top - 24;
                    _previewScroll.ScrollToVerticalOffset(Math.Max(0, target));
                    return;
                }
            }
            catch { }
        }

        // ==================== 状态 / 标题 ====================

        private void UpdateTitle()
        {
            var tab = Active;
            var name = tab != null ? tab.Title : AppInfo.DisplayName;
            if (_titleLabel != null) _titleLabel.Text = name + " - " + AppInfo.DisplayName;
            Title = name + " - " + AppInfo.DisplayName;
        }

        private void UpdateStatus()
        {
            if (_statusInfo == null) return;
            var tab = Active;
            if (tab == null)
            {
                _statusInfo.Content = "就绪";
                return;
            }
            var text = tab.Model.Text ?? string.Empty;
            var chars = _rendered?.CharCount ?? 0;
            var lines = text.Count(c => c == '\n') + 1;
            var headings = _rendered?.HeadingCount ?? 0;
            var enc = (tab.Model.Encoding ?? new UTF8Encoding(false)).WebName.ToUpperInvariant();
            var dirty = tab.IsDirty ? " · 未保存" : string.Empty;
            _statusInfo.Content = $"{tab.Title} · {chars:N0} 字 · {lines:N0} 行 · {headings} 个标题 · {enc}{dirty}";
        }

        private void Notify(string message)
        {
            if (_statusInfo != null) _statusInfo.Content = message;
            SecureLog.Info("[Shell] " + message);
        }

        private void ApplyMode(AppMode mode)
        {
            _mode = mode;
            if (_contentLayer == null) return;
            // 重建工具栏（模式按钮高亮）与中间区
            BuildShell();
        }

        // ==================== 外部链接 ====================

        private void OpenExternalLink(string href)
        {
            if (string.IsNullOrWhiteSpace(href)) return;
            var url = href.Trim();
            if (url.StartsWith("#", StringComparison.Ordinal))
            {
                ScrollToAnchor(url.Substring(1));
                return;
            }
            if (url.StartsWith("//", StringComparison.Ordinal)) url = "https:" + url;
            else if (url.IndexOf("://", StringComparison.Ordinal) < 0 && !url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(_baseDir))
                {
                    try
                    {
                        var candidate = Path.GetFullPath(Path.Combine(_baseDir, Uri.UnescapeDataString(url)));
                        if (File.Exists(candidate))
                        {
                            if (DocumentFormats.IsSupported(candidate)) { OpenDocument(candidate); return; }
                            Process.Start(new ProcessStartInfo(candidate) { UseShellExecute = true });
                            return;
                        }
                    }
                    catch { }
                }
                if (url.IndexOf('.') > 0 && url.IndexOf(' ') < 0) url = "https://" + url;
            }
            if (!(url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)))
            {
                Notify("不支持的链接：" + url);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                Notify("已在浏览器打开：" + url);
            }
            catch (Exception e)
            {
                Notify("无法打开链接：" + e.Message);
            }
        }

        // ==================== 查找替换 ====================

        private void OpenFindBar()
        {
            if (_mode == AppMode.Read)
            {
                _mode = AppMode.Edit;
                BuildShell();
            }
            if (_findBar != null) _findBar.Visibility = Visibility.Visible;
            _findInput?.Focus();
        }

        private void FindNext(int dir)
        {
            if (_editorBox == null || _findInput == null) return;
            var query = _findInput.Text ?? string.Empty;
            if (query.Length == 0) return;
            var text = _editorBox.Text ?? string.Empty;
            var hits = FindMatcher.FindAll(text, query);
            if (hits.Count == 0) { Notify("找不到：" + query); return; }
            var cur = _editorBox.SelectionStart + (dir > 0 ? _editorBox.SelectionLength : 0);
            var idx = FindMatcher.Navigate(hits, cur, dir);
            if (idx < 0 || idx >= hits.Count) idx = dir > 0 ? 0 : hits.Count - 1;
            _editorBox.Select(hits[idx], query.Length);
            _editorBox.ScrollToLine(text.Take(hits[idx]).Count(c => c == '\n') + 1);
            _editorBox.Focus();
        }

        private void ReplaceOne()
        {
            if (_editorBox == null || _findInput == null || _replaceInput == null) return;
            var query = _findInput.Text ?? string.Empty;
            if (query.Length == 0) return;
            var text = _editorBox.Text ?? string.Empty;
            if (_editorBox.SelectedText.Length > 0 && string.Equals(_editorBox.SelectedText, query, StringComparison.OrdinalIgnoreCase))
            {
                var start = _editorBox.SelectionStart;
                _editorBox.Text = text.Remove(start, _editorBox.SelectionLength).Insert(start, _replaceInput.Text ?? string.Empty);
                _editorBox.CaretIndex = start + (_replaceInput.Text ?? string.Empty).Length;
            }
            FindNext(1);
        }

        private void ReplaceAll()
        {
            if (_editorBox == null || _findInput == null || _replaceInput == null) return;
            var query = _findInput.Text ?? string.Empty;
            if (query.Length == 0) return;
            var text = _editorBox.Text ?? string.Empty;
            var next = FindMatcher.ReplaceAll(text, query, _replaceInput.Text ?? string.Empty, false);
            _editorBox.Text = next;
            Notify("已全部替换");
        }

        // ==================== 缩放唱片 ====================

        private void ToggleZoomPopup()
        {
            if (_zoomPopupOpen) CloseZoomPopup();
            else OpenZoomPopup();
        }

        private void OpenZoomPopup()
        {
            if (_zoomPopup != null) { _zoomPopup.Visibility = Visibility.Visible; _zoomPopupOpen = true; UpdateZoomWidgets(); return; }
            _zoomPopup = new Grid
            {
                Width = 300,
                Height = 300,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 84, 230, 0),
                Visibility = Visibility.Visible,
            };
            _zoomPopup.Children.Add(Kit.Slice("UI/search/btn_square_pink", 46, 46, 46, 46) is NineSlice ns ? MakeFill(ns) : new Border { Background = Kit.Br(T.BgCover) });

            var recordHost = new Grid { Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ClipToBounds = true };
            _recordRotate = new RotateTransform(0, 110, 110);
            _recordImage = new Image { Source = Kit.Img("UI/zoom/record"), Width = 220, Height = 220, RenderTransform = _recordRotate, RenderTransformOrigin = new Point(0.5, 0.5), Stretch = Stretch.UniformToFill };
            recordHost.Children.Add(_recordImage);
            recordHost.MouseLeftButtonDown += OnRecordDown;
            recordHost.MouseMove += OnRecordMove;
            recordHost.MouseLeftButtonUp += OnRecordUp;
            _zoomPopup.Children.Add(recordHost);

            var footer = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 22, 14) };
            _zoomSlider = new Slider { Width = 108, Minimum = 0.5, Maximum = 3.0, Value = _zoom, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
            _zoomSlider.ValueChanged += (_, e) =>
            {
                if (Math.Abs(_zoomSlider.Value - _zoom) < 0.001) return;
                SetZoom(_zoomSlider.Value);
                ScheduleZoomRender();
            };
            footer.Children.Add(_zoomSlider);
            _zoomPercentText = new TextBlock { Text = MakePercent(), FontFamily = Kit.BodyFont(T), FontSize = T.Caption, Foreground = Kit.Br(T.InkDark), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MinWidth = 42, TextAlignment = TextAlignment.Right };
            footer.Children.Add(_zoomPercentText);
            _zoomPopup.Children.Add(footer);

            ShellRoot.Children.Add(_zoomPopup);
            Panel.SetZIndex(_zoomPopup, 50);
            _zoomPopupOpen = true;
            UpdateZoomWidgets();

            _recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _recordTimer.Tick += (_, _) =>
            {
                if (!_zoomPopupOpen || _recordDragging || ReduceMotion) return;
                _recordAngle += 12 * (1.0 / 60.0);
                if (_recordRotate != null) _recordRotate.Angle = _recordAngle;
            };
            _recordTimer.Start();
        }

        private static FrameworkElement MakeFill(NineSlice ns)
        {
            ns.HorizontalAlignment = HorizontalAlignment.Stretch;
            ns.VerticalAlignment = VerticalAlignment.Stretch;
            return ns;
        }

        private void CloseZoomPopup()
        {
            _zoomPopupOpen = false;
            if (_zoomPopup != null) _zoomPopup.Visibility = Visibility.Collapsed;
            _recordTimer?.Stop();
        }

        private void OnRecordDown(object sender, MouseButtonEventArgs e)
        {
            _recordDragging = true;
            _lastRecordAngle = AngleAroundRecord(e.GetPosition((IInputElement)sender));
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void OnRecordMove(object sender, MouseEventArgs e)
        {
            if (!_recordDragging) return;
            var angle = AngleAroundRecord(e.GetPosition((IInputElement)sender));
            var delta = ((angle - _lastRecordAngle + 540) % 360) - 180;
            _lastRecordAngle = angle;
            _recordAngle += delta;
            if (_recordRotate != null) _recordRotate.Angle = _recordAngle;
            SetZoom(_zoom + delta / 360.0);
            ScheduleZoomRender();
            e.Handled = true;
        }

        private void OnRecordUp(object sender, MouseButtonEventArgs e)
        {
            if (!_recordDragging) return;
            _recordDragging = false;
            ((UIElement)sender).ReleaseMouseCapture();
            if (_zoomRenderTimer != null) { _zoomRenderTimer.Stop(); RenderPreviewOnly(); }
            e.Handled = true;
        }

        private static double AngleAroundRecord(Point p)
        {
            var dx = p.X - 110;
            var dy = p.Y - 110;
            return Math.Atan2(dy, dx) * 180 / Math.PI;
        }

        private void ScheduleZoomRender()
        {
            _zoomRenderTimer?.Stop();
            _zoomRenderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _zoomRenderTimer.Tick += (_, _) =>
            {
                _zoomRenderTimer.Stop();
                RenderPreviewOnly();
            };
            _zoomRenderTimer.Start();
        }

        private void SetZoom(double zoom)
        {
            zoom = Math.Clamp(zoom, 0.5, 3.0);
            if (Math.Abs(zoom - _zoom) < 0.001) return;
            _zoom = zoom;
            if (_editorBox != null) _editorBox.FontSize = Math.Max(8, (T.BodySize - 1) * _zoom);
            if (_lineNumbers != null) _lineNumbers.FontSize = Math.Max(8, (T.BodySize - 1) * _zoom);
            UpdateZoomWidgets();
        }

        private string MakePercent() => (int)Math.Round(_zoom * 100) + "%";

        private void UpdateZoomWidgets()
        {
            if (_zoomSlider != null && Math.Abs(_zoomSlider.Value - _zoom) > 0.001) _zoomSlider.Value = _zoom;
            if (_zoomPercentText != null) _zoomPercentText.Text = MakePercent();
        }

        private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                StartMiddleScroll(e.GetPosition(_contentLayer).Y);
                e.Handled = true;
            }
            else if (_zoomPopupOpen && !IsInside(e.OriginalSource as DependencyObject, _zoomPopup) && !(e.OriginalSource is FrameworkElement fe && fe.ToolTip?.ToString()?.Contains("缩放") == true))
            {
                var src = e.OriginalSource as DependencyObject;
                if (src != null && FindAncestorWithTip(src, "缩放") == null) CloseZoomPopup();
            }
        }

        private static bool IsInside(DependencyObject obj, DependencyObject ancestor)
        {
            for (var d = obj; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (ReferenceEquals(d, ancestor)) return true;
            return false;
        }

        private static DependencyObject FindAncestorWithTip(DependencyObject obj, string tip)
        {
            for (var d = obj; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is FrameworkElement fe && fe.ToolTip?.ToString()?.Contains(tip) == true) return d;
            return null;
        }

        private void OnPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_midScrollActive) _midPointerY = e.GetPosition(_contentLayer).Y;
        }

        private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle && _midScrollActive) StopMiddleScroll();
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // WPF 的 RichTextBox 自带滚轮；这里只负责把焦点给预览
        }

        private void StartMiddleScroll(double panelY)
        {
            ScrollViewer target = null;
            if (_previewScroll != null && _mode != AppMode.Edit) target = _previewScroll;
            else if (_editorBox != null)
            {
                _editorScroll ??= FindChild<ScrollViewer>(_editorBox);
                target = _editorScroll;
            }
            if (target == null || target.ScrollableHeight <= 0.5) return;
            _midScrollActive = true;
            _midScrollTarget = target;
            _midStartY = panelY;
            _midPointerY = panelY;
            _midTimer?.Stop();
            _midTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _midTimer.Tick += (_, _) =>
            {
                if (!_midScrollActive || _midScrollTarget == null) return;
                var dy = _midPointerY - _midStartY;
                var abs = Math.Abs(dy);
                if (abs <= MiddleDeadZone) return;
                var speed = Math.Min((abs - MiddleDeadZone) * MiddleGain, MiddleMaxSpeed);
                var next = Math.Clamp(_midScrollTarget.VerticalOffset + Math.Sign(dy) * speed / 60.0, 0, _midScrollTarget.ScrollableHeight);
                _midScrollTarget.ScrollToVerticalOffset(next);
            };
            _midTimer.Start();
        }

        private void StopMiddleScroll()
        {
            _midScrollActive = false;
            _midTimer?.Stop();
            _midTimer = null;
            _midScrollTarget = null;
        }

        // ==================== 皮肤 / 拖拽 ====================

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
                if (string.Equals(skins[i].Id, _theme.CurrentSkinId, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            SwitchSkin(skins[(index + 1) % skins.Count].Id);
        }

        private void SwitchSkin(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (!string.Equals(id, _theme.CurrentSkinId, StringComparison.OrdinalIgnoreCase))
                _theme.Apply(id);
            var prefs = _settings?.Current?.appearance;
            if (prefs != null && !string.Equals(prefs.skinId, _theme.CurrentSkinId, StringComparison.OrdinalIgnoreCase))
            {
                prefs.skinId = _theme.CurrentSkinId;
                _settings.Save();
            }
            UpdateStatus();
            Notify("已切换到皮肤：" + (T.Meta?.name ?? id));
        }

        public void AcceptDroppedPaths(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            var files = new List<string>();
            var zips = new List<string>();
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                try
                {
                    if (Directory.Exists(raw))
                    {
                        foreach (var f in MarkdownFileScanner.Scan(raw))
                            if (files.Count < 12) files.Add(f);
                    }
                    else if (DocumentFormats.IsSupported(raw)) files.Add(raw);
                    else if (SkinPackage.IsArchive(raw)) zips.Add(raw);
                }
                catch { }
            }
            var applied = 0;
            foreach (var zip in zips)
            {
                var res = SkinPackage.Install(zip);
                if (!res.Success) { Notify(res.Message); continue; }
                _theme.Apply(res.SkinId);
                if (_settings != null)
                {
                    _settings.Current.appearance.skinId = _theme.CurrentSkinId;
                    _settings.Save();
                }
                applied++;
                Notify("已应用皮肤：" + res.SkinName);
            }
            var opened = 0;
            foreach (var f in files)
                if (OpenDocument(f)) opened++;
            if (opened > 0 && applied == 0) Notify($"已打开拖入的 {opened} 个文档");
            else if (opened == 0 && applied == 0) Notify("拖入的文件里没有可打开的文档或皮肤压缩包");
        }

        // ==================== 窗口动画 ====================

        private void AnimateScale(UIElement el, double scale, int ms = 120, Action after = null)
        {
            if (el == null) return;
            if (el.RenderTransform is not ScaleTransform st)
            {
                st = new ScaleTransform(1, 1);
                el.RenderTransform = st;
                el.RenderTransformOrigin = new Point(0.5, 0.5);
            }
            var anim = new DoubleAnimation(scale, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            if (after != null) anim.Completed += (_, _) => after();
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        private void AnimateContentOpacity(double to, int ms, Action completed)
        {
            if (ReduceMotion)
            {
                completed?.Invoke();
                return;
            }
            var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            if (completed != null) anim.Completed += (_, _) => completed();
            _contentLayer.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        private void AnimateMaximizeRestore()
        {
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            else WindowState = WindowState.Maximized;
            if (ReduceMotion) return;
            AnimateContentOpacity(0.78, 0, () =>
            {
                var anim = new DoubleAnimation(1, TimeSpan.FromMilliseconds(160));
                _contentLayer.BeginAnimation(UIElement.OpacityProperty, anim);
            });
        }

        private void AnimateMinimize()
        {
            if (ReduceMotion)
            {
                WindowState = WindowState.Minimized;
                return;
            }
            _minimizedByButton = true;
            AnimateContentOpacity(0, 140, () =>
            {
                WindowState = WindowState.Minimized;
                Dispatcher.BeginInvoke(new Action(() => { _contentLayer.Opacity = 1; _contentLayer.BeginAnimation(UIElement.OpacityProperty, null); }), DispatcherPriority.Background);
            });
        }

        private void AnimateClose()
        {
            if (_windowClosing) return;
            _windowClosing = true;
            SaveSessionSafe();
            Action finish = () =>
            {
                Hide();
                Application.Current.Shutdown();
            };
            if (ReduceMotion)
            {
                finish();
                return;
            }
            AnimateContentOpacity(0, 110, finish);
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Normal && _minimizedByButton)
            {
                _minimizedByButton = false;
                if (!ReduceMotion)
                {
                    _contentLayer.Opacity = 0;
                    var anim = new DoubleAnimation(1, TimeSpan.FromMilliseconds(200));
                    _contentLayer.BeginAnimation(UIElement.OpacityProperty, anim);
                }
            }
        }

        // ==================== 会话 ====================

        private void SaveSessionSafe()
        {
            try
            {
                if (_sessionStore == null) return;
                SaveRecentSafe();
                var paths = _tabs.Where(t => !string.IsNullOrEmpty(t.Path)).Select(t => t.Path).ToArray();
                if (paths.Length == 0) return;
                _sessionStore.Save(new SessionRecord
                {
                    mode = (int)_mode,
                    zoom = (float)_zoom,
                    paths = paths,
                    scrolls = _tabs.Select(t => t.Path == _currentPath ? (float)_scrollRatio : t.ScrollY).ToArray(),
                    activeIndex = Math.Clamp(_activeIndex, 0, paths.Length - 1),
                    savedAtUtcTicks = DateTime.UtcNow.Ticks,
                });
            }
            catch { }
        }

        private bool ReduceMotion => _settings?.Current?.appearance?.reduceMotion ?? false;

        private void CaptureShot(string path)
        {
            try
            {
                ShellRoot.UpdateLayout();
                var w = (int)Math.Max(1, ShellRoot.ActualWidth);
                var h = (int)Math.Max(1, ShellRoot.ActualHeight);
                var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(ShellRoot);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using var fs = File.Create(path);
                enc.Save(fs);
                SecureLog.Info("[Shot] 已截图: " + path);
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Shot] 截图失败: " + e.Message);
            }
        }
    }
}
