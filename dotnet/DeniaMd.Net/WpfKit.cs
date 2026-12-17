using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeniaMd.Theme;
using UnityEngine;

namespace DeniaMd.Net
{
    /// <summary>WPF 界面小工具：美术素材/字体/颜色/九宫格/点击音。</summary>
    public static class Kit
    {
        public static readonly string ResourcesRoot = Path.Combine(AppContext.BaseDirectory, "Resources");

        public static System.Windows.Media.Color Col(UnityEngine.Color c) => System.Windows.Media.Color.FromArgb(
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255));

        public static SolidColorBrush Br(UnityEngine.Color c)
        {
            var b = new SolidColorBrush(Col(c));
            b.Freeze();
            return b;
        }

        public static SolidColorBrush Br(System.Windows.Media.Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".webp", ".bmp" };
        private static readonly Dictionary<string, BitmapSource> Images = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>按 Resources 下的相对路径加载贴图（可省略扩展名）。</summary>
        public static BitmapSource Img(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (Images.TryGetValue(resourcePath, out var cached)) return cached;

            string file = null;
            var exact = Path.Combine(ResourcesRoot, resourcePath);
            if (File.Exists(exact)) file = exact;
            else
                foreach (var ext in ImageExts)
                {
                    var candidate = exact + ext;
                    if (File.Exists(candidate)) { file = candidate; break; }
                }

            if (file == null)
            {
                Images[resourcePath] = null;
                return null;
            }

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.UriSource = new Uri(file, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                Images[resourcePath] = bmp;
                return bmp;
            }
            catch
            {
                Images[resourcePath] = null;
                return null;
            }
        }

        public static BitmapSource Img(UnityEngine.Texture2D tex) => tex?.Bitmap ?? tex?.Bitmap;
        public static BitmapSource FromFile(string path) => Img(Path.GetFullPath(path));

        public static System.Windows.Media.ImageSource Source(UnityEngine.Texture2D tex) => tex?.Bitmap;
        public static System.Windows.Media.ImageSource Source(string resourcePath) => Img(resourcePath);

        private static readonly Dictionary<string, FontFamily> FontCache = new Dictionary<string, FontFamily>();

        public static System.Windows.Media.FontFamily FontFamilyOf(UnityEngine.Font f)
        {
            if (f != null && !string.IsNullOrEmpty(f.Path) && File.Exists(f.Path))
            {
                if (FontCache.TryGetValue(f.Path, out var cached)) return cached;
                try
                {
                    var dir = Path.GetDirectoryName(f.Path) + Path.DirectorySeparatorChar;
                    var ff = new System.Windows.Media.FontFamily(new Uri("file:///" + dir.Replace('\\', '/')), "./#Noto Sans SC");
                    FontCache[f.Path] = ff;
                    return ff;
                }
                catch { }
            }
            return new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        }

        public static FontFamily BodyFont(SkinTokens t) => FontFamilyOf(t?.BodyFont);
        public static FontFamily DisplayFont(SkinTokens t) => FontFamilyOf(t?.DisplayFont);


        public static Image MakeImage(string resourcePath, double width = double.NaN, double height = double.NaN, Stretch stretch = Stretch.Uniform)
        {
            var src = Img(resourcePath);
            var img = new Image { Source = src, Stretch = stretch, SnapsToDevicePixels = true };
            if (!double.IsNaN(width)) img.Width = width;
            if (!double.IsNaN(height)) img.Height = height;
            img.HorizontalAlignment = HorizontalAlignment.Center;
            img.VerticalAlignment = VerticalAlignment.Center;
            return img;
        }

        /// <summary>贴图按钮：底图可选 + 前景图/文字可叠放；带悬停变淡。</summary>
        public static Button ImageButton(string basePath, double width, double height, string tooltip = null, Action onClick = null, double opacityHover = 0.82)
        {
            var btn = NewFlatButton(width, height, onClick);
            if (!string.IsNullOrEmpty(basePath))
            {
                var img = MakeImage(basePath, width, height, Stretch.Uniform);
                img.IsHitTestVisible = false;
                btn.Content = img;
            }
            if (!string.IsNullOrEmpty(tooltip)) btn.ToolTip = tooltip;
            btn.MouseEnter += (_, _) => btn.Opacity = opacityHover;
            btn.MouseLeave += (_, _) => btn.Opacity = 1;
            return btn;
        }

        public static Button NewFlatButton(double width, double height, Action onClick = null, bool playSound = true)
        {
            var btn = new Button
            {
                Width = width,
                Height = height,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Focusable = false,
                Template = FlatTemplate(),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true,
            };
            if (onClick != null) btn.Click += (_, _) => { if (playSound) PlayClick(); onClick(); };
            return btn;
        }

        private static ControlTemplate FlatTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        /// <summary>九宫格贴图元素（按素材像素切片拉伸，圆角不变形）。</summary>
        public static NineSlice Slice(string resourcePath, double left, double top, double right, double bottom)
        {
            return new NineSlice
            {
                Source = Img(resourcePath),
                SliceLeft = left,
                SliceTop = top,
                SliceRight = right,
                SliceBottom = bottom,
            };
        }

        /// <summary>胶囊/按钮：九宫格贴图底 + 居中文字，可带图标。</summary>
        public static Button Chip(string art, double height, double sliceL, double sliceR, double padX, string text, Action onClick,
            double fontSize = 12, System.Windows.Media.Color? textColor = null, string leadingIcon = null, string trailingIcon = null,
            double iconSize = 12)
        {
            var grid = new Grid();
            var bg = Slice("UI/settings/" + art, sliceL, 0, sliceR, 0);
            grid.Children.Add(bg);

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (!string.IsNullOrEmpty(leadingIcon))
            {
                var ic = MakeImage("UI/settings/" + leadingIcon, iconSize, iconSize);
                ic.Margin = new Thickness(0, 0, 5, 0);
                row.Children.Add(ic);
            }
            if (!string.IsNullOrEmpty(text))
            {
                row.Children.Add(new TextBlock
                {
                    Text = text,
                    FontSize = fontSize,
                    Foreground = Br(textColor ?? System.Windows.Media.Colors.Black),
                    FontFamily = CurrentBodyFont,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0),
                });
            }
            if (!string.IsNullOrEmpty(trailingIcon))
            {
                var ic = MakeImage("UI/settings/" + trailingIcon, iconSize, iconSize);
                ic.Margin = new Thickness(5, 0, 0, 0);
                row.Children.Add(ic);
            }
            grid.Children.Add(new Border { Padding = new Thickness(padX, 0, padX, 0), Child = row });

            var btn = NewFlatButton(double.NaN, height, onClick);
            btn.Content = grid;
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            btn.VerticalContentAlignment = VerticalAlignment.Stretch;
            if (onClick != null)
            {
                btn.MouseEnter += (_, _) => btn.Opacity = 0.85;
                btn.MouseLeave += (_, _) => btn.Opacity = 1;
            }
            return btn;
        }


        private static System.Windows.Media.FontFamily _bodyFont = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        public static System.Windows.Media.FontFamily CurrentBodyFont
        {
            get => _bodyFont;
            set => _bodyFont = value ?? new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        }

        // ---- 点击音效（运行时合成「咔哒」WAV） ----
        private static SoundPlayer _player;

        public static void PlayClick()
        {
            try
            {
                if (_player == null)
                {
                    var wav = BuildClickWav();
                    _player = new SoundPlayer(new MemoryStream(wav));
                    _player.Load();
                }
                _player.Play();
            }
            catch { /* 音效失败不影响界面 */ }
        }

        private static byte[] BuildClickWav()
        {
            const int rate = 44100;
            const float duration = 0.075f;
            var count = (int)Math.Ceiling(rate * duration);
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + count * 2);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(rate);
            bw.Write(rate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            bw.Write(count * 2);

            uint seed = 0x9E3779B9u;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)rate;
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                var noise = (seed & 0xFFFF) / 32768f - 1f;
                var s = 0f;
                if (t < 0.022f)
                {
                    var e = (float)Math.Exp(-t / 0.0038f);
                    s += noise * e * 0.55f;
                    s += (float)Math.Sin(2 * Math.PI * 2300f * t) * (float)Math.Exp(-t / 0.0022f) * 0.45f;
                    s += (float)Math.Sin(2 * Math.PI * 900f * t) * (float)Math.Exp(-t / 0.0045f) * 0.25f;
                }
                const float t2 = 0.030f;
                if (t >= t2 && t < t2 + 0.04f)
                {
                    var tt = t - t2;
                    var e = (float)Math.Exp(-tt / 0.0042f);
                    s += noise * e * 0.30f;
                    s += (float)Math.Sin(2 * Math.PI * 1700f * tt) * (float)Math.Exp(-tt / 0.0026f) * 0.28f;
                }
                var fade = Math.Min(1f, i / (rate * 0.001f)) * Math.Min(1f, (count - 1 - i) / (rate * 0.001f));
                var v = (short)(Math.Clamp(s * 0.55f * fade, -1f, 1f) * 32767f * 0.75f);
                bw.Write(v);
            }
            bw.Flush();
            return ms.ToArray();
        }

        // ---- CodeHighlighter 富文本（<color=#RRGGBBAA> / </color>）→ WPF Runs ----
        public static void FillHighlighted(TextBlock target, string rich, System.Windows.Media.Color fallback, double fontSize)
        {
            target.FontSize = fontSize;
            target.Foreground = Br(fallback);
            var stack = new Stack<System.Windows.Media.Color?>();
            var color = fallback;
            var i = 0;
            while (i < rich.Length)
            {
                var lt = rich.IndexOf('<', i);
                if (lt < 0)
                {
                    AppendRun(target, rich.Substring(i), color, fontSize);
                    break;
                }
                if (lt > i) AppendRun(target, rich.Substring(i, lt - i), color, fontSize);
                var gt = rich.IndexOf('>', lt);
                if (gt < 0) { AppendRun(target, rich.Substring(lt), color, fontSize); break; }
                var tag = rich.Substring(lt + 1, gt - lt - 1);
                if (tag.StartsWith("color=", StringComparison.OrdinalIgnoreCase))
                {
                    stack.Push(color);
                    if (ColorUtil.TryParse(tag.Substring(6), out var c)) color = Col(c);
                }
                else if (tag.StartsWith("/color", StringComparison.OrdinalIgnoreCase))
                {
                    color = stack.Count > 0 ? stack.Pop() ?? fallback : fallback;
                }
                else if (tag.StartsWith("mspace", StringComparison.OrdinalIgnoreCase)) { /* 忽略 */ }
                else if (tag == "/mspace" || tag == "b" || tag == "/b" || tag == "i" || tag == "/i") { }
                i = gt + 1;
            }
        }

        private static void AppendRun(TextBlock target, string text, System.Windows.Media.Color color, double fontSize)
        {
            if (string.IsNullOrEmpty(text)) return;
            target.Inlines.Add(new Run(text) { Foreground = Br(color), FontSize = fontSize });
        }
        }

    /// <summary>按素材像素切片绘制的九宫格元素。</summary>
    public sealed class NineSlice : FrameworkElement
    {
        public ImageSource Source { get; set; }
        public double SliceLeft { get; set; }
        public double SliceTop { get; set; }
        public double SliceRight { get; set; }
        public double SliceBottom { get; set; }

        public NineSlice()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var src = Source as BitmapSource;
            if (src == null) return;
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            double sw = src.PixelWidth, sh = src.PixelHeight;
            double l = Math.Min(SliceLeft, sw / 2), t = Math.Min(SliceTop, sh / 2);
            double r = Math.Min(SliceRight, sw / 2), b = Math.Min(SliceBottom, sh / 2);
            double dl = Math.Min(SliceLeft, w / 2), dr = Math.Min(SliceRight, w / 2);
            double dt = Math.Min(SliceTop, h / 2), db = Math.Min(SliceBottom, h / 2);

            // 源列/目标列
            var sx = new[] { 0.0, l, sw - r, sw };
            var sy = new[] { 0.0, t, sh - b, sh };
            var dx = new[] { 0.0, dl, w - dr, w };
            var dy = new[] { 0.0, dt, h - db, h };

            for (var row = 0; row < 3; row++)
            for (var col = 0; col < 3; col++)
            {
                var srect = new System.Windows.Rect(sx[col], sy[row], Math.Max(0.01, sx[col + 1] - sx[col]), Math.Max(0.01, sy[row + 1] - sy[row]));
                var drect = new System.Windows.Rect(dx[col], dy[row], Math.Max(0.01, dx[col + 1] - dx[col]), Math.Max(0.01, dy[row + 1] - dy[row]));
                if (drect.Width <= 0.01 || drect.Height <= 0.01) continue;
                var crop = new CroppedBitmap(src, new Int32Rect((int)Math.Round(srect.X), (int)Math.Round(srect.Y), Math.Max(1, (int)Math.Floor(srect.Width)), Math.Max(1, (int)Math.Floor(srect.Height)))); crop.Freeze(); dc.DrawImage(crop, drect);
            }
        }
    }
}
