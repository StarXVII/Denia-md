using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DeniaMd.Core;
using DeniaMd.Document;
using DeniaMd.Markdown;
using DeniaMd.Theme;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.Shell
{
    /// <summary>
    /// 应用外壳：菜单栏 / 格式工具栏 / 左侧栏 / 正文 / 章节栏 / 状态栏。
    /// <para>
    /// 布局全部用 C# 构建而不是 UXML，原因很实际：M1 阶段布局每天都在变，
    /// 代码里改一行比改 UXML + 重新导入快得多；等布局稳定（M2 末）再迁 UXML 更划算。
    /// </para>
    /// </summary>
    public sealed class AppShell
    {
        private readonly VisualElement _root;
        private readonly ThemeService _theme;

        private SkinTokens T => _theme.Tokens;

        // ---- 状态 ----
        private string _currentPath;
        private string _currentText = string.Empty;
        private Encoding _currentEncoding = new UTF8Encoding(false);
        private MarkdownRenderResult _rendered;
        private readonly List<string> _recent = new List<string>();

        // ---- 引用 ----
        private ScrollView _scroll;
        private VisualElement _content;
        private VisualElement _outlineHost;
        private VisualElement _fileListHost;
        private VisualElement _recentHost;
        private Label _statusInfo;
        private Label _statusPercent;
        private VisualElement _progress;
        private VisualElement _leftBar;
        private VisualElement _rightBar;
        private TextField _search;

        public AppShell(VisualElement root, ThemeService theme)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        }

        public string CurrentPath => _currentPath;

        public void Build()
        {
            _root.Clear();
            _root.AddToClassList("mm-root");
            _root.style.flexDirection = FlexDirection.Column;
            _root.style.flexGrow = 1;
            _root.style.height = Length.Percent(100);

            BuildMenuBar();
            BuildToolbar();
            BuildBody();
            BuildStatusBar();

            SkinBinder.Bind(_root, T);

            _theme.Changed += OnThemeChanged;

            // 皮肤热重载：每秒看一次 mtime，不用后台线程
            _root.schedule.Execute(() =>
            {
                if (_theme.CheckForChanges()) { }
            }).Every(1000);
        }

        // ==================== 菜单栏 ====================

        private void BuildMenuBar()
        {
            var bar = Ui.Row("mm-menubar");
            bar.style.height = 44;
            bar.style.minHeight = 44;
            bar.style.flexShrink = 0;
            bar.style.paddingLeft = T.SpacingL;
            bar.style.paddingRight = T.SpacingL;
            bar.name = "menubar";

            bar.Add(MenuButton(bar, "文件", new (string, Action)[]
            {
                ("打开…", () => Notify("文件选择器尚未接入（任务 T0-09 插件位），可直接点击左侧文档列表")),
                ("保存", () => Notify("编辑功能将于 M2 开放")),
                ("另存为…", () => Notify("编辑功能将于 M2 开放")),
                ("重新载入", () => { if (!string.IsNullOrEmpty(_currentPath)) OpenDocument(_currentPath); }),
                ("退出", Quit),
            }));

            bar.Add(MenuButton(bar, "编辑", new (string, Action)[]
            {
                ("撤销", () => Notify("编辑功能将于 M2 开放")),
                ("查找", () => Notify("编辑功能将于 M2 开放")),
            }));

            bar.Add(MenuButton(bar, "视图", new (string, Action)[]
            {
                ("切换左栏", () => ToggleBar(_leftBar)),
                ("切换右栏", () => ToggleBar(_rightBar)),
                ("切换皮肤（下一套）", CycleSkin),
            }));

            bar.Add(MenuButton(bar, "帮助", new (string, Action)[]
            {
                ("关于 Denia-md", () => Notify($"{AppInfo.ProductName} {AppInfo.Version} · 皮肤：{T.Meta?.name}")),
            }));

            bar.Add(Ui.Spacer());

            var saveBtn = Ui.Btn("保存", "mm-btn--secondary mm-btn--small", () => Notify("编辑功能将于 M2 开放"), "Ctrl+S");
            bar.Add(saveBtn);

            var saveAsBtn = Ui.Btn("另存为", "mm-btn--primary mm-btn--small", () => Notify("编辑功能将于 M2 开放"), "Ctrl+Shift+S");
            saveAsBtn.style.marginLeft = T.SpacingS;
            bar.Add(saveAsBtn);

            _root.Add(bar);
        }

        private Button MenuButton(VisualElement bar, string text, (string label, Action action)[] items)
        {
            Button button = null;
            button = new Button(() => Ui.ShowMenu(_root, button, items)) { text = text };
            button.AddToClassList("mm-btn");
            button.AddToClassList("mm-btn--ghost");
            button.focusable = false;
            button.style.marginRight = 2;
            return button;
        }

        // ==================== 格式工具栏 ====================

        private void BuildToolbar()
        {
            var bar = Ui.Row("mm-toolbar");
            bar.style.height = 46;
            bar.style.minHeight = 46;
            bar.style.flexShrink = 0;
            bar.style.paddingLeft = T.SpacingL;
            bar.style.paddingRight = T.SpacingL;

            void AddGroup(params (string glyph, string tip)[] items)
            {
                foreach (var (glyph, tip) in items)
                {
                    var b = Ui.IconBtn(glyph, tip + "（M2 开放）", () => Notify("编辑功能将于 M2 开放"));
                    b.style.opacity = 0.45f;
                    bar.Add(b);
                }
                bar.Add(Ui.Divider(true));
            }

            AddGroup(("B", "加粗"), ("I", "斜体"), ("==", "高亮"), ("S", "删除线"), ("<>", "行内代码"));
            AddGroup(("H1", "标题"), ("•", "无序列表"), ("1.", "有序列表"), ("“", "引用"));
            AddGroup(("链", "插入链接"), ("图", "插入图片"), ("表", "插入表格"), ("—", "分割线"));

            bar.Add(Ui.Spacer());

            var modeGroup = Ui.Row();
            var readPill = Ui.Pill("阅读", () => { });
            readPill.AddToClassList("mm-pill--selected");
            var editPill = Ui.Pill("编辑", () => Notify("编辑模式将于 M2 开放"));
            editPill.style.opacity = 0.45f;
            var splitPill = Ui.Pill("分栏", () => Notify("分栏模式将于 M2 开放"));
            splitPill.style.opacity = 0.45f;

            modeGroup.Add(readPill);
            editPill.style.marginLeft = 6;
            modeGroup.Add(editPill);
            splitPill.style.marginLeft = 6;
            modeGroup.Add(splitPill);

            bar.Add(modeGroup);
            _root.Add(bar);
        }

        // ==================== 主体三栏 ====================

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
        }

        private VisualElement BuildLeftSidebar()
        {
            var side = Ui.Column("mm-sidebar", "mm-sidebar--left");
            side.style.width = 268;
            side.style.paddingLeft = T.SpacingM;
            side.style.paddingRight = T.SpacingM;
            side.style.paddingTop = T.SpacingM;
            side.style.flexShrink = 0;

            _search = new TextField { label = "搜索文档" };
            _search.AddToClassList("mm-input");
            _search.style.marginBottom = T.SpacingM;
            _search.RegisterValueChangedCallback(evt => FilterFileList(evt.newValue));
            side.Add(_search);

            var recentFold = new Foldout { text = "最近打开", value = true };
            recentFold.AddToClassList("mm-foldout");
            _recentHost = Ui.Column();
            recentFold.Add(_recentHost);
            side.Add(recentFold);

            var dirFold = new Foldout { text = "当前目录", value = true };
            dirFold.AddToClassList("mm-foldout");
            _fileListHost = Ui.Column();
            dirFold.Add(_fileListHost);
            side.Add(dirFold);

            var favFold = new Foldout { text = "收藏", value = false };
            favFold.AddToClassList("mm-foldout");
            var favEmpty = Ui.Text("暂无收藏", "mm-text--caption");
            favEmpty.style.paddingTop = T.SpacingS;
            favEmpty.style.paddingBottom = T.SpacingS;
            favFold.Add(favEmpty);
            side.Add(favFold);

            side.Add(Ui.Spacer());
            return side;
        }

        private VisualElement BuildCenter()
        {
            var center = Ui.Column("mm-main");
            center.style.flexGrow = 1;
            center.style.flexShrink = 1;
            center.style.minWidth = 0;

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.AddToClassList("mm-scroll");
            _scroll.style.flexGrow = 1;

            _content = Ui.Column();
            _content.style.flexGrow = 1;
            _scroll.Add(_content);

            _scroll.verticalScroller.valueChanged += _ => UpdateProgress();

            center.Add(_scroll);
            return center;
        }

        private VisualElement BuildRightSidebar()
        {
            var side = Ui.Column("mm-sidebar", "mm-sidebar--right");
            side.style.width = 248;
            side.style.paddingLeft = T.SpacingM;
            side.style.paddingRight = T.SpacingM;
            side.style.paddingTop = T.SpacingM;
            side.style.flexShrink = 0;

            var outlineFold = new Foldout { text = "章节导航", value = true };
            outlineFold.AddToClassList("mm-foldout");
            outlineFold.style.flexGrow = 1;

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("mm-scroll");
            scroll.style.flexGrow = 1;

            _outlineHost = Ui.Column();
            scroll.Add(_outlineHost);
            outlineFold.Add(scroll);

            side.Add(outlineFold);
            return side;
        }

        private void BuildStatusBar()
        {
            var bar = Ui.Row("mm-statusbar");
            bar.style.height = 30;
            bar.style.minHeight = 30;
            bar.style.flexShrink = 0;
            bar.style.paddingLeft = T.SpacingL;
            bar.style.paddingRight = T.SpacingL;

            _statusInfo = Ui.Text("就绪", "mm-text--caption");
            bar.Add(_statusInfo);

            bar.Add(Ui.Spacer());

            _statusPercent = Ui.Text("0%", "mm-text--caption");
            _statusPercent.style.minWidth = 38;
            _statusPercent.style.unityTextAlign = TextAnchor.MiddleRight;

            _progress = Ui.ProgressBar();
            _progress.style.width = 140;
            _progress.style.marginRight = T.SpacingS;

            bar.Add(_progress);
            bar.Add(_statusPercent);

            _root.Add(bar);
        }

        // ==================== 文档 ====================

        public bool OpenDocument(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    Notify("文件不存在：" + Path.GetFileName(path));
                    return false;
                }

                _currentText = TextFileReader.ReadAllText(path, out var encoding);
                _currentEncoding = encoding;
                _currentPath = path;

                PushRecent(path);
                RebuildFileList();
                RenderDocument();

                SecureLog.Info($"[Shell] 打开文档 {path}（{encoding.WebName}，{_currentText.Length} 字符）");
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Error("[Shell] 打开文档失败: " + path, e);
                Notify("打开失败：" + e.Message);
                return false;
            }
        }

        private void RenderDocument()
        {
            _content.Clear();
            _scroll.scrollOffset = Vector2.zero;

            if (string.IsNullOrEmpty(_currentPath))
            {
                ShowEmptyState();
                RebuildOutline();
                UpdateStatus();
                UpdateProgress();
                return;
            }

            var renderer = new MarkdownRenderer(T);
            _rendered = renderer.Render(_currentText);

            _content.Add(_rendered.Root);
            SkinBinder.Bind(_rendered.Root, T);   // 渲染发生在初始绑定之后，必须补绑

            RebuildOutline();
            UpdateStatus();

            // 渲染完成后内容高度才确定，下一帧再算进度
            _root.schedule.Execute(UpdateProgress).ExecuteLater(16);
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

            var hint = Ui.Text("从左侧「当前目录」选一个 Markdown 文件，或用命令行参数传入路径", "mm-text--muted");
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            wrap.Add(hint);

            _content.Add(wrap);
        }

        private void RebuildOutline()
        {
            _outlineHost.Clear();

            var outline = _rendered?.Outline;
            if (outline == null || outline.Count == 0)
            {
                var empty = Ui.Text("本文档没有标题", "mm-text--caption");
                empty.style.paddingTop = T.SpacingS;
                _outlineHost.Add(empty);
                return;
            }

            foreach (var node in outline) AddOutlineNode(node, 0);
        }

        private void AddOutlineNode(MarkdownOutlineNode node, int depth)
        {
            var item = new Label(node.Text);
            item.AddToClassList("mm-listitem");
            item.style.paddingLeft = T.SpacingS + depth * T.SpacingM;
            item.style.unityFontStyleAndWeight = depth == 0 ? FontStyle.Bold : FontStyle.Normal;
            item.style.whiteSpace = WhiteSpace.Normal;

            item.RegisterCallback<ClickEvent>(_ => ScrollToAnchor(node.AnchorId));
            _outlineHost.Add(item);

            foreach (var child in node.Children) AddOutlineNode(child, depth + 1);
        }

        private void ScrollToAnchor(string anchorId)
        {
            if (_rendered == null) return;
            if (!_rendered.Anchors.TryGetValue(anchorId, out var element)) return;

            _scroll.ScrollTo(element);
        }

        // ==================== 左栏列表 ====================

        private void RebuildFileList()
        {
            _fileListHost.Clear();
            _recentHost.Clear();

            // 最近打开
            if (_recent.Count == 0)
            {
                var empty = Ui.Text("暂无记录", "mm-text--caption");
                empty.style.paddingTop = 4;
                _recentHost.Add(empty);
            }
            else
            {
                foreach (var path in _recent.Take(8))
                    _recentHost.Add(FileRow(path));
            }

            // 当前目录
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
                var row = FileRow(file);
                if (string.Equals(file, _currentPath, StringComparison.OrdinalIgnoreCase))
                    row.AddToClassList("mm-listitem--active");
                _fileListHost.Add(row);
            }
        }

        private VisualElement FileRow(string path)
        {
            var row = Ui.Row("mm-listitem");
            row.style.marginBottom = 1;

            var name = Ui.Text(Path.GetFileName(path), "mm-text");
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.overflow = Overflow.Hidden;
            name.style.whiteSpace = WhiteSpace.NoWrap;
            name.style.fontSize = T.BodySize - 1;
            row.Add(name);

            row.tooltip = path;
            row.RegisterCallback<ClickEvent>(_ => OpenDocument(path));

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

        private void PushRecent(string path)
        {
            _recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            _recent.Insert(0, path);
            if (_recent.Count > 20) _recent.RemoveRange(20, _recent.Count - 20);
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

            var chars = _rendered?.CharCount ?? 0;
            var lines = string.IsNullOrEmpty(_currentText) ? 0 : _currentText.Count(c => c == '\n') + 1;
            var enc = _currentEncoding?.WebName?.ToUpperInvariant() ?? "UTF-8";
            var headings = _rendered?.HeadingCount ?? 0;

            _statusInfo.text = $"{Path.GetFileName(_currentPath)} · {chars:N0} 字 · {lines:N0} 行 · {headings} 个标题 · {enc}";
        }

        private void UpdateProgress()
        {
            if (_scroll?.verticalScroller == null || _progress == null) return;

            var scroller = _scroll.verticalScroller;
            var ratio = scroller.highValue <= 0.001f ? 1f : Mathf.Clamp01((float)(scroller.value / scroller.highValue));

            Ui.SetProgress(_progress, ratio);
            if (_statusPercent != null) _statusPercent.text = Mathf.RoundToInt(ratio * 100f) + "%";
        }

        // ==================== 主题 ====================

        private void OnThemeChanged(SkinTokens tokens)
        {
            SkinBinder.Bind(_root, tokens);
            RenderDocument();          // 行内富文本颜色烘在字符串里，必须重渲染
            RebuildFileList();
        }

        private void CycleSkin()
        {
            var skins = _theme.AvailableSkins();
            if (skins.Count <= 1)
            {
                Notify("只找到一套皮肤，把 JSON 放进 skins 目录即可增加");
                return;
            }

            var index = 0;
            for (var i = 0; i < skins.Count; i++)
                if (skins[i].Id == _theme.CurrentSkinId) { index = i; break; }

            var next = skins[(index + 1) % skins.Count];
            _theme.Apply(next.Id);
            Notify("已切换到皮肤：" + next.Name);
        }

        // ==================== 杂项 ====================

        private void ToggleBar(VisualElement bar)
        {
            if (bar == null) return;
            bar.style.display = bar.style.display.value == DisplayStyle.None
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }

        private void Notify(string message)
        {
            if (_statusInfo != null) _statusInfo.text = message;
            SecureLog.Info("[Shell] " + message);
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
