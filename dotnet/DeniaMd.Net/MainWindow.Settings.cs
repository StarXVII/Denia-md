using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeniaMd.Core;
using DeniaMd.Document;
using DeniaMd.Platform;
using DeniaMd.Settings;
using DeniaMd.Theme;

namespace DeniaMd.Net
{
    public partial class MainWindow
    {
        private static readonly string[] SettingsTabNames = { "个人资料", "外观", "编辑器", "文件", "关于" };
        private static readonly string[] SettingsTabIcons = { "icon_user", "icon_palette", "icon_edit", "icon_folder", "icon_info" };
        private StackPanel _settingsBodyPanel;
        private readonly List<TextBlock> _settingsTabTexts = new List<TextBlock>();
        private readonly List<NineSlice> _settingsTabPills = new List<NineSlice>();

        private void OpenSettings(int startTab = 0)
        {
            CloseSettings();
            _settingsOverlay = new Grid { Background = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.34f)) };
            _settingsOverlay.MouseLeftButtonDown += (_, e) => { if (ReferenceEquals(e.OriginalSource, _settingsOverlay)) CloseSettings(); };

            var w = Math.Clamp(ActualWidth * 0.55, 540, 820);
            var h = Math.Clamp(ActualHeight * 0.72, 460, 720);
            var panel = new Grid { Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var bg = Kit.Slice("UI/settings/panel_settings", 34, 34, 34, 34);
            bg.HorizontalAlignment = HorizontalAlignment.Stretch;
            bg.VerticalAlignment = VerticalAlignment.Stretch;
            panel.Children.Add(bg);

            var content = new Grid { Margin = new Thickness(28, 22, 28, 26) };
            panel.Children.Add(content);
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 顶栏
            var header = new Grid { Margin = new Thickness(16, 2, 16, 0) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(header);
            header.Children.Add(Kit.MakeImage("UI/settings/icon_settings", 27, 27));
            var title = new TextBlock
            {
                Text = "设置",
                FontFamily = Kit.DisplayFont(T),
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                Foreground = Kit.Br(T.InkDark),
                Margin = new Thickness(9, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(title, 1);
            header.Children.Add(title);
            var close = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(19),
                BorderBrush = Kit.Br(T.InkDark),
                BorderThickness = new Thickness(2),
                Background = Kit.Br(ColorUtil.Parse("#F6D3DF", new UnityEngine.Color(1f, 1f, 1f, 1f))),
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = Cursors.Hand,
                Child = Kit.MakeImage("UI/settings/icon_close", 15, 15),
            };
            close.MouseLeftButtonDown += (_, e) => { e.Handled = true; Kit.PlayClick(); CloseSettings(); };
            Grid.SetColumn(close, 3);
            header.Children.Add(close);

            // 页签栏
            var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            Grid.SetRow(tabRow, 1);
            content.Children.Add(tabRow);
            _settingsTabTexts.Clear();
            _settingsTabPills.Clear();
            for (var i = 0; i < SettingsTabNames.Length; i++)
            {
                var idx = i;
                var tab = new Grid { Height = 32, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                var pill = Kit.Slice("UI/settings/tab_pill", 15, 0, 15, 0);
                pill.HorizontalAlignment = HorizontalAlignment.Stretch;
                pill.VerticalAlignment = VerticalAlignment.Stretch;
                pill.Margin = new Thickness(-6, 0, -6, 0);
                tab.Children.Add(pill);
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
                row.Children.Add(Kit.MakeImage("UI/settings/" + SettingsTabIcons[i], 17, 17));
                var txt = new TextBlock { Text = SettingsTabNames[i], FontFamily = Kit.BodyFont(T), FontSize = 14, Foreground = Kit.Br(T.InkDark), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(txt);
                tab.Children.Add(row);
                tab.MouseLeftButtonDown += (_, e) => { e.Handled = true; Kit.PlayClick(); SelectSettingsTab(idx); };
                tabRow.Children.Add(tab);
                _settingsTabPills.Add(pill);
                _settingsTabTexts.Add(txt);
            }

            var sep = Kit.MakeImage("UI/settings/panel_separator_dashed", double.NaN, 3, Stretch.Fill);
            sep.HorizontalAlignment = HorizontalAlignment.Stretch;
            sep.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(sep, 2);
            content.Children.Add(sep);

            // 内容区（可滚动、不显示滚动条）
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 8, 0, 0),
            };
            Grid.SetRow(scroll, 3);
            content.Children.Add(scroll);
            _settingsBodyPanel = new StackPanel();
            scroll.Content = _settingsBodyPanel;

            // 底栏：Q 版角色 + 确定/取消
            var footer = new Grid { Margin = new Thickness(0, 8, 2, 0) };
            Grid.SetRow(footer, 4);
            content.Children.Add(footer);
            var chibi = Kit.MakeImage("UI/settings/char_chibi_bust", 96, 77);
            chibi.HorizontalAlignment = HorizontalAlignment.Left;
            chibi.Margin = new Thickness(22, 0, 0, -10);
            chibi.IsHitTestVisible = false;
            footer.Children.Add(chibi);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            footer.Children.Add(buttons);
            var ok = MakeDialogChip("确定", true, CloseSettings);
            ok.Margin = new Thickness(0, 0, 10, 0);
            buttons.Children.Add(ok);
            buttons.Children.Add(MakeDialogChip("取消", false, CloseSettings));

            _settingsOverlay.Children.Add(panel);
            ShellRoot.Children.Add(_settingsOverlay);
            SelectSettingsTab(Math.Clamp(startTab, 0, SettingsTabNames.Length - 1));
        }

        private Button MakeDialogChip(string text, bool primary, Action onClick)
        {
            var btn = Kit.Chip(primary ? "btn_confirm" : "btn_cancel", 34, 15, primary ? 38 : 15, 0, text, onClick, 15, Kit.Col(T.InkDark));
            btn.MinWidth = primary ? 112 : 90;
            return btn;
        }

        private void CloseSettings()
        {
            if (_settingsOverlay == null) return;
            _settingsOverlay.Visibility = Visibility.Collapsed;
            ShellRoot.Children.Remove(_settingsOverlay);
            _settingsOverlay = null;
            _settingsBodyPanel = null;
        }

        private void SelectSettingsTab(int index)
        {
            if (_settingsBodyPanel == null) return;
            _settingsTab = Math.Clamp(index, 0, SettingsTabNames.Length - 1);
            for (var i = 0; i < _settingsTabTexts.Count; i++)
            {
                var active = i == _settingsTab;
                _settingsTabPills[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                _settingsTabTexts[i].FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                _settingsTabTexts[i].Foreground = Kit.Br(active ? T.InkDark : ColorUtil.WithAlpha(T.InkDark, 0.72f));
            }
            _settingsBodyPanel.Children.Clear();
            _assocLabel = null;
            switch (_settingsTab)
            {
                case 0: BuildProfilePage(); break;
                case 1: BuildAppearancePage(); break;
                case 2: BuildEditorPage(); break;
                case 3: BuildFilePage(); break;
                default: BuildAboutPage(); break;
            }
        }

        private void ReopenSettings(int tab)
        {
            Dispatcher.BeginInvoke(new Action(() => OpenSettings(tab)), System.Windows.Threading.DispatcherPriority.Background);
        }

        // ==================== 卡片行 ====================

        private StackPanel SettingsRow(string title, string description, FrameworkElement right, string icon, bool tall = false)
        {
            var card = new Grid { Height = tall ? 132 : 90, Margin = new Thickness(0, 0, 2, 5) };
            var bg = Kit.Slice("UI/settings/" + (tall ? "card_tall" : "card_slim"), 28, 0, 28, 0);
            bg.HorizontalAlignment = HorizontalAlignment.Stretch;
            bg.VerticalAlignment = VerticalAlignment.Stretch;
            card.Children.Add(bg);

            var row = new Grid { Margin = new Thickness(20, 8, 18, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            card.Children.Add(row);

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(left);
            var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(head);
            if (!string.IsNullOrEmpty(icon))
            {
                var ic = Kit.MakeImage("UI/settings/" + icon, 18, 18);
                ic.Margin = new Thickness(0, 0, 6, 0);
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                head.Children.Add(ic);
            }
            head.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = Kit.DisplayFont(T),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = Kit.Br(T.InkDark),
                VerticalAlignment = VerticalAlignment.Center,
            });
            if (!string.IsNullOrEmpty(description))
            {
                left.Children.Add(new TextBlock
                {
                    Text = description,
                    FontFamily = Kit.BodyFont(T),
                    FontSize = 11.5,
                    Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.55f)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(string.IsNullOrEmpty(icon) ? 0 : 24, 2, 0, 0),
                });
            }
            if (right != null)
            {
                right.VerticalAlignment = VerticalAlignment.Center;
                right.Margin = new Thickness(10, 0, 0, 0);
                Grid.SetColumn(right, 1);
                row.Children.Add(right);
            }
            _settingsBodyPanel.Children.Add(card);
            return left;
        }

        private Button ChipPink(string text, Action onClick, string icon = null) =>
            Kit.Chip("chip_pink", 26, 13, 13, 13, text, onClick, 11.5, Kit.Col(T.InkDark), icon, null, 12);

        private Button ChipCream(string text, Action onClick) =>
            Kit.Chip("chip_cream", 28, 15, 15, 12, text, onClick, 11.5, Kit.Col(ColorUtil.WithAlpha(T.InkDark, 0.8f)));

        private Button ChipGray(string text, Action onClick) =>
            Kit.Chip("chip_gray", 26, 13, 13, 13, text, onClick, 11.5, Kit.Col(ColorUtil.WithAlpha(T.InkDark, 0.65f)));

        private Button ChipMagenta(string text, Action onClick) =>
            Kit.Chip("chip_magenta", 28, 13, 13, 14, text, onClick, 12, System.Windows.Media.Colors.White);

        private StackPanel CustomImageChips(string file, Action pick, Action reset)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(file))
            {
                var r = ChipCream("恢复默认", reset);
                r.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(r);
            }
            row.Children.Add(ChipPink("更换", pick, "icon_camera"));
            return row;
        }

        private static string CustomState(string file) => string.IsNullOrEmpty(file) ? "跟随皮肤" : "自定义";

        private FrameworkElement StepperChip(string text, Action onMinus, Action onPlus, double valueWidth = 36)
        {
            var grid = new Grid();
            var bg = Kit.Slice("UI/settings/chip_cream", 15, 0, 15, 0);
            bg.HorizontalAlignment = HorizontalAlignment.Stretch;
            bg.VerticalAlignment = VerticalAlignment.Stretch;
            grid.Children.Add(bg);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 9, 0) };
            grid.Children.Add(row);
            var minus = Kit.ImageButton("UI/settings/icon_minus", 16, 20, "减少", onMinus);
            minus.Content = Kit.MakeImage("UI/settings/icon_minus", 11, 11);
            row.Children.Add(minus);
            var label = new TextBlock
            {
                Text = text,
                FontFamily = Kit.BodyFont(T),
                FontSize = 11.5,
                Foreground = Kit.Br(T.InkDark),
                MinWidth = valueWidth,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0),
            };
            row.Children.Add(label);
            var plus = Kit.ImageButton("UI/settings/icon_plus", 16, 20, "增加", onPlus);
            plus.Content = Kit.MakeImage("UI/settings/icon_plus", 12, 12);
            row.Children.Add(plus);
            grid.Height = 28;
            return grid;
        }

        // ==================== 各页 ====================

        private void BuildProfilePage()
        {
            var profile = _settings?.Current?.profile;
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var thumb = new Border
            {
                Width = 48,
                Height = 48,
                CornerRadius = new CornerRadius(24),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.25f)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 10, 0),
            };
            if (_avatarImage != null) thumb.Child = new Image { Source = _avatarImage, Stretch = Stretch.UniformToFill };
            right.Children.Add(thumb);
            right.Children.Add(ChipPink("更换", PickAvatar, "icon_camera"));
            SettingsRow("头像", "点击更换，会自动复制到配置目录", right, "icon_user");

            SettingsRow("用户名", "显示在侧栏与「我的」卡片",
                ChipPink(string.IsNullOrWhiteSpace(profile?.displayName) ? "未命名" : profile.displayName,
                    () => EditProfileText(false), "icon_pencil"), "icon_tag");

            SettingsRow("一句话签名", "卡片上的一行小字，可留空",
                ChipPink(string.IsNullOrWhiteSpace(profile?.signature) ? "未设置" : profile.signature,
                    () => EditProfileText(true), "icon_pencil"), "icon_pen_nib");
        }

        private void PickAvatar()
        {
            if (_settings == null) { Notify("设置还没就绪"); return; }
            var path = FilePickerFactory.Current.PickOpenFile("选择头像", "*.png;*.jpg;*.jpeg;*.webp;*.bmp");
            if (string.IsNullOrEmpty(path)) return;
            var rel = _settings.ImportAvatar(path);
            if (string.IsNullOrEmpty(rel)) { Notify("这个文件不是可用的图片"); return; }
            _settings.Current.profile.avatarFile = rel;
            _settings.Save();
            ReloadAppearanceImages();
            BuildShell();
            ReopenSettings(0);
            Notify("头像已更新");
        }

        private void EditProfileText(bool signature)
        {
            if (_settings == null) return;
            var profile = _settings.Current.profile;
            var initial = signature ? profile.signature : profile.displayName;
            var value = PromptText(signature ? "一句话签名" : "用户名", signature ? "留空则不显示" : "显示在侧栏与「我的」卡片", initial, signature ? 40 : 20);
            if (value == null) return;
            if (signature) profile.signature = value;
            else profile.displayName = value;
            _settings.Save();
            BuildShell();
            ReopenSettings(0);
        }

        private string PromptText(string title, string hint, string initial, int maxLength)
        {
            var win = new Window
            {
                Title = title,
                Width = 380,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Kit.Br(T.SurfaceLight),
                WindowStyle = WindowStyle.ToolWindow,
                ShowInTaskbar = false,
            };
            var root = new StackPanel { Margin = new Thickness(18) };
            win.Content = root;
            root.Children.Add(new TextBlock { Text = title, FontFamily = Kit.DisplayFont(T), FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Kit.Br(T.InkDark) });
            root.Children.Add(new TextBlock { Text = hint, FontFamily = Kit.BodyFont(T), FontSize = 11.5, Foreground = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.55f)), Margin = new Thickness(0, 4, 0, 8) });
            var box = new TextBox
            {
                Text = initial ?? string.Empty,
                MaxLength = maxLength,
                FontFamily = Kit.BodyFont(T),
                FontSize = T.BodySize,
                Background = Kit.Br(T.SurfaceLight),
                Foreground = Kit.Br(T.InkDark),
                BorderBrush = Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.4f)),
            };
            root.Children.Add(box);
            string result = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            root.Children.Add(row);
            row.Children.Add(MakeDialogChip("确定", true, () => { result = box.Text; win.DialogResult = true; win.Close(); }));
            row.Children.Add(MakeDialogChip("取消", false, () => { win.DialogResult = false; win.Close(); }));
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { result = box.Text; win.DialogResult = true; win.Close(); } };
            win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
            win.ShowDialog();
            return result;
        }

        private void BuildAppearancePage()
        {
            var app = _settings?.Current?.appearance ?? new AppearanceSettings();

            SettingsRow("皮肤", $"当前：{T.Meta?.name ?? "默认"}；把皮肤压缩包（.zip）拖入窗口即可更换",
                ChipPink("切换", () =>
                {
                    CycleSkin();
                    if (_settingsOverlay == null) OpenSettings(1);
                    else SelectSettingsTab(1);
                }, "icon_swap"), "icon_palette");

            SettingsRow("背景图", $"替换窗格底图，当前：{CustomState(app.windowBgFile)}",
                CustomImageChips(app.windowBgFile, PickWindowBg, ResetWindowBg), "icon_image");

            SettingsRow("正文区装饰图", "替换右侧立绘，随阅读进度上下平移",
                CustomImageChips(app.paneDecoFile, PickPaneDeco, ResetPaneDeco), "deco_sparkles_dark");

            SettingsRow("封面图", $"文档顶部主视觉底图，当前：{CustomState(app.heroFile)}",
                CustomImageChips(app.heroFile, PickHero, ResetHero), "icon_image");

            TextBlock fontLabel = null;
            void ApplyFont(int next)
            {
                next = Math.Clamp((int)Math.Round(next / 10.0) * 10, 80, 150);
                app.fontSize = next;
                _settings?.Save();
                _zoom = next / 100.0;
                if (_editorBox != null) _editorBox.FontSize = Math.Max(8, (T.BodySize - 1) * _zoom);
                UpdateZoomWidgets();
                RenderActive(keepScroll: true);
                if (fontLabel != null) fontLabel.Text = next + "%";
            }
            var fontStep = StepperChip(Math.Clamp(app.fontSize, 80, 150) + "%", () => ApplyFont(app.fontSize - 10), () => ApplyFont(app.fontSize + 10));
            fontLabel = FindTextBlock(fontStep);
            SettingsRow("正文字号", "80% – 150%", fontStep, "icon_typography_aa");

            var motionOn = app.reduceMotion;
            SettingsRow("减少动效", "关掉切换与滚动的过渡动画",
                motionOn
                    ? ChipPink("开", () => { app.reduceMotion = false; _settings?.Save(); SelectSettingsTab(1); })
                    : ChipGray("关", () => { app.reduceMotion = true; _settings?.Save(); SelectSettingsTab(1); }),
                "icon_lightning");
        }

        private static TextBlock FindTextBlock(DependencyObject parent)
        {
            if (parent == null) return null;
            if (parent is TextBlock tb) return tb;
            if (parent is Panel p)
                foreach (DependencyObject c in p.Children)
                {
                    var r = FindTextBlock(c);
                    if (r != null) return r;
                }
            if (parent is ContentControl cc && cc.Content is DependencyObject cdo) return FindTextBlock(cdo);
            if (parent is Decorator d) return FindTextBlock(d.Child);
            return null;
        }

        private string PickImageFile(string title)
        {
            return FilePickerFactory.Current.PickOpenFile(title, "*.png;*.jpg;*.jpeg;*.webp;*.bmp");
        }

        private void PickHero()
        {
            if (_settings == null) return;
            var path = PickImageFile("选择封面图");
            if (string.IsNullOrEmpty(path)) return;
            var rel = _settings.ImportHeroImage(path);
            if (string.IsNullOrEmpty(rel)) { Notify("这个文件不是可用的图片"); return; }
            _settings.Current.appearance.heroFile = rel;
            _settings.Save();
            ReloadAppearanceImages();
            RenderActive(keepScroll: true);
            SelectSettingsTab(1);
            Notify("封面图已更新");
        }

        private void ResetHero()
        {
            if (_settings == null) return;
            _settings.Current.appearance.heroFile = "";
            _settings.Save();
            ReloadAppearanceImages();
            RenderActive(keepScroll: true);
            SelectSettingsTab(1);
            Notify("封面图已恢复跟随皮肤");
        }

        private void PickWindowBg()
        {
            if (_settings == null) return;
            var path = PickImageFile("选择背景图");
            if (string.IsNullOrEmpty(path)) return;
            var rel = _settings.ImportWindowBgImage(path);
            if (string.IsNullOrEmpty(rel)) { Notify("这个文件不是可用的图片"); return; }
            _settings.Current.appearance.windowBgFile = rel;
            _settings.Save();
            ReloadAppearanceImages();
            ApplyBackgroundLive();
            SelectSettingsTab(1);
            Notify("背景图已更新");
        }

        private void ResetWindowBg()
        {
            if (_settings == null) return;
            _settings.Current.appearance.windowBgFile = "";
            _settings.Save();
            ReloadAppearanceImages();
            ApplyBackgroundLive();
            SelectSettingsTab(1);
            Notify("背景图已恢复跟随皮肤");
        }

        private void PickPaneDeco()
        {
            if (_settings == null) return;
            var path = PickImageFile("选择装饰图");
            if (string.IsNullOrEmpty(path)) return;
            var rel = _settings.ImportPaneDecoImage(path);
            if (string.IsNullOrEmpty(rel)) { Notify("这个文件不是可用的图片"); return; }
            _settings.Current.appearance.paneDecoFile = rel;
            _settings.Save();
            ReloadAppearanceImages();
            ApplyPaneDecoLive();
            SelectSettingsTab(1);
            Notify("正文区装饰图已更新");
        }

        private void ResetPaneDeco()
        {
            if (_settings == null) return;
            _settings.Current.appearance.paneDecoFile = "";
            _settings.Save();
            ReloadAppearanceImages();
            ApplyPaneDecoLive();
            SelectSettingsTab(1);
            Notify("正文区装饰图已恢复跟随皮肤");
        }

        private void ApplyBackgroundLive()
        {
            if (_bgLayer == null) return;
            _bgLayer.Children.Clear();
            _bgLayer.Children.Add(new Border { Background = Kit.Br(T.BgMain) });
            var winBg = _windowBgImage ?? Kit.Img(T.WindowBackground);
            if (winBg != null)
                _bgLayer.Children.Add(new Border { Background = new ImageBrush(winBg) { Stretch = Stretch.UniformToFill } });
        }

        private void ApplyPaneDecoLive()
        {
            if (_paneDecoEl != null)
            {
                _paneDecoEl.Source = _paneDecoImage;
                UpdatePaneDeco();
            }
        }

        private void BuildEditorPage()
        {
            var prefs = _settings?.Current?.editor;
            if (prefs == null)
            {
                SettingsRow("行高", "设置还没就绪", null, "icon_sort_list");
                return;
            }

            TextBlock lineLabel = null;
            void ApplyLine(float next)
            {
                next = Math.Clamp((float)Math.Round(next * 10) / 10f, 1.3f, 2.2f);
                prefs.lineSpacing = next;
                _settings.Save();
                RenderActive(keepScroll: true);
                if (lineLabel != null) lineLabel.Text = next.ToString("0.0");
            }
            var lineStep = StepperChip(prefs.lineSpacing.ToString("0.0"), () => ApplyLine(prefs.lineSpacing - 0.1f), () => ApplyLine(prefs.lineSpacing + 0.1f), 30);
            lineLabel = FindTextBlock(lineStep);
            SettingsRow("行高", "正文行距倍率", lineStep, "icon_sort_list");

            var autoChoices = new[] { 0, 10, 30, 60, 120 };
            SettingsRow("自动保存草稿间隔", "编辑停顿多久后写草稿",
                ChipPink(AutoText(prefs.autoSaveSeconds), () =>
                {
                    var i = Array.IndexOf(autoChoices, prefs.autoSaveSeconds);
                    prefs.autoSaveSeconds = autoChoices[(i + 1) % autoChoices.Length];
                    _settings.Save();
                    SelectSettingsTab(2);
                }), "icon_timer");

            var modeKeys = new[] { "read", "edit", "split" };
            var modeNames = new[] { "阅读", "编辑", "分栏" };
            SettingsRow("默认打开模式", "打开文档时进入阅读 / 编辑 / 分栏",
                ChipPink(ModeName(prefs.defaultMode), () =>
                {
                    var i = Array.IndexOf(modeKeys, prefs.defaultMode);
                    prefs.defaultMode = modeKeys[(i + 1) % modeKeys.Length];
                    _settings.Save();
                    SelectSettingsTab(2);
                }), "icon_book");

            var tabChoices = new[] { 2, 4, 8 };
            SettingsRow("Tab 宽度", "制表符按几个空格显示",
                ChipPink(prefs.tabWidth.ToString(), () =>
                {
                    var i = Array.IndexOf(tabChoices, prefs.tabWidth);
                    prefs.tabWidth = tabChoices[(i + 1) % tabChoices.Length];
                    _settings.Save();
                    SelectSettingsTab(2);
                }), "icon_indent");
        }

        private static string AutoText(int seconds) => seconds <= 0 ? "关闭" : seconds + " 秒";

        private static string ModeName(string key) => key == "edit" ? "编辑" : key == "split" ? "分栏" : "阅读";

        private void BuildFilePage()
        {
            var prefs = _settings?.Current?.file ?? new FileSettings();

            var assocRow = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            assocRow.Children.Add(btnRow);
            _assocLabel = new TextBlock { FontFamily = Kit.BodyFont(T), FontSize = 11.5, Foreground = Kit.Br(T.Accent), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            assocRow.Children.Add(_assocLabel);
            btnRow.Children.Add(ChipMagenta("设为默认", () =>
            {
                var message = FileAssociation.StartSetup();
                SecureLog.Info("[Assoc] " + message);
                RefreshAssocStatus();
                Notify(message);
            }));
            RefreshAssocStatus();
            SettingsRow("默认打开方式", null, assocRow, "icon_file", tall: true);

            SettingsRow("启动时", "上次打开的文档 / 空白 / 指定文件",
                ChipPink(StartupText(prefs), () =>
                {
                    if (prefs.startup == "last") prefs.startup = "blank";
                    else if (prefs.startup == "blank") prefs.startup = "file";
                    else prefs.startup = "last";
                    if (prefs.startup == "file")
                    {
                        var path = FilePickerFactory.Current.PickOpenFile("启动时打开的文档", "md");
                        if (string.IsNullOrEmpty(path))
                        {
                            prefs.startup = "last";
                        }
                        else prefs.startupFile = path;
                    }
                    _settings?.Save();
                    SelectSettingsTab(3);
                }), "icon_rocket");

            var recentChoices = new[] { 4, 8, 12, 20 };
            SettingsRow("最近打开条数", "侧栏历史记录最多显示几条",
                ChipPink(Math.Clamp(prefs.recentLimit, 1, 50).ToString(), () =>
                {
                    var i = Array.IndexOf(recentChoices, prefs.recentLimit);
                    prefs.recentLimit = recentChoices[(i + 1) % recentChoices.Length];
                    _settings?.Save();
                    TrimRecent();
                    RebuildFileList();
                    SelectSettingsTab(3);
                }), "icon_history");

            var encKeys = new[] { "auto", "utf-8", "gb18030", "utf-16" };
            var encNames = new[] { "自动", "UTF-8", "GB18030", "UTF-16" };
            SettingsRow("默认编码", "打开与保存时使用的编码",
                ChipPink(EncName(prefs.defaultEncoding), () =>
                {
                    var i = Array.IndexOf(encKeys, prefs.defaultEncoding);
                    if (i < 0) i = 0;
                    for (var step = 1; step <= encKeys.Length; step++)
                    {
                        var next = encKeys[(i + step) % encKeys.Length];
                        if (next == "gb18030" && TextFileReader.Gb18030 == null) continue;
                        prefs.defaultEncoding = next;
                        break;
                    }
                    _settings?.Save();
                    SelectSettingsTab(3);
                }), "icon_code_file");
        }

        private void TrimRecent()
        {
            var limit = Math.Clamp(_settings?.Current?.file?.recentLimit ?? 8, 1, 50);
            if (_recent.Count > limit) _recent.RemoveRange(limit, _recent.Count - limit);
            SaveRecentSafe();
        }

        private string StartupText(FileSettings prefs)
        {
            if (prefs.startup == "blank") return "空白";
            if (prefs.startup == "file" && !string.IsNullOrEmpty(prefs.startupFile))
            {
                var name = Path.GetFileName(prefs.startupFile);
                return name.Length > 12 ? name.Substring(0, 12) + "…" : name;
            }
            return "上次文档";
        }

        private static string EncName(string key)
        {
            switch (key)
            {
                case "utf-8": return "UTF-8";
                case "gb18030": return "GB18030";
                case "utf-16": return "UTF-16";
                default: return "自动";
            }
        }

        private void RefreshAssocStatus()
        {
            if (_assocLabel == null) return;
            try
            {
                var status = FileAssociation.GetStatus();
                _assocLabel.Text = FileAssociation.Describe(status);
                _assocLabel.Foreground = status == FileAssociation.Status.Default ? Kit.Br(T.Accent) : Kit.Br(ColorUtil.WithAlpha(T.InkDark, 0.6f));
            }
            catch { }
        }

        private void BuildAboutPage()
        {
            SettingsRow("Denia-md", $"版本 {AppInfo.Version} · .NET 10 / WPF 重构版", null, "icon_info");
            SettingsRow("渲染管线", "Markdig 解析 → FlowDocument 渲染（无 WebView）", null, "icon_book");
            SettingsRow("皮肤", $"当前：{T.Meta?.name ?? "默认"}（支持压缩包拖入）", null, "icon_palette");
            SettingsRow("开源许可", "MIT · Noto Sans SC (OFL) · Markdig (BSD-2-Clause)", null, "icon_certificate");
        }
    }
}
