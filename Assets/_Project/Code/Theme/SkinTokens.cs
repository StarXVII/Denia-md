using System;
using System.Collections.Generic;
using System.IO;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Theme
{
    /// <summary>
    /// 解析后的令牌（应用层）。皮肤 JSON → 这里 → <see cref="SkinBinder"/> 注入视觉树。
    /// 全部是不可变的值，改皮肤等于换一整个实例，避免半更新状态。
    /// </summary>
    public sealed class SkinTokens
    {
        // ---- 调色盘 ----
        public Color BgMain { get; private set; }
        public Color BgCover { get; private set; }
        public Color Accent { get; private set; }
        public Color SurfaceLight { get; private set; }
        public Color InkDark { get; private set; }
        public Color EnvTint { get; private set; }
        public Color Error { get; private set; }
        public Color Scrim { get; private set; }

        // ---- 字体 ----
        public Font DisplayFont { get; private set; }
        public Font BodyFont { get; private set; }
        public int H1 { get; private set; }
        public int H2 { get; private set; }
        public int H3 { get; private set; }
        public int H4 { get; private set; }
        public int BodySize { get; private set; }
        public int Caption { get; private set; }
        public int CodeSize { get; private set; }
        public float LineHeight { get; private set; }

        // ---- 度量 ----
        public int RadiusXs { get; private set; }
        public int RadiusInput { get; private set; }
        public int RadiusCard { get; private set; }
        public int RadiusButton { get; private set; }
        public int RadiusAction { get; private set; }
        public int RadiusModal { get; private set; }
        public int RadiusPill { get; private set; }
        public int RadiusSegment { get; private set; }
        public float StrokeHair { get; private set; }
        public float StrokeIcon { get; private set; }
        public float StrokeAccent { get; private set; }
        public int OffsetX { get; private set; }
        public int OffsetY { get; private set; }
        public int SpacingXs { get; private set; }
        public int SpacingS { get; private set; }
        public int SpacingM { get; private set; }
        public int SpacingL { get; private set; }
        public int SpacingXl { get; private set; }

        // ---- 底图与装饰（贴图）----
        public Texture2D SidebarLeft { get; private set; }
        public Texture2D SidebarRight { get; private set; }
        public Texture2D WindowBackground { get; private set; }
        public Texture2D PaneDecoImage { get; private set; }
        public Color Overlay { get; private set; }
        public Texture2D HeroImage { get; private set; }
        public int HeroHeight { get; private set; }
        public Color HeroScrim { get; private set; }
        public Color HeroTitleColor { get; private set; }
        public Color HeroSubtitleBg { get; private set; }
        public Color HeroSubtitleColor { get; private set; }
        public Texture2D Avatar { get; private set; }
        public Texture2D Sticker { get; private set; }
        public string AppName { get; private set; }
        public string VersionLabel { get; private set; }

        public SkinMeta Meta { get; private set; }

        /// <summary>供诊断：解析过程中被回退的字段名。</summary>
        public string[] Warnings { get; private set; } = System.Array.Empty<string>();

        public static SkinTokens FromManifest(SkinManifest manifest, FontResolver fonts, TextureResolver textures = null)
        {
            manifest ??= SkinManifest.CreateDefault();
            var p = manifest.palette ?? new SkinPalette();
            var t = manifest.typography ?? new SkinTypography();
            var m = manifest.metrics ?? new SkinMetrics();

            var fallback = new SkinPalette();
            var warnings = new System.Collections.Generic.List<string>();

            Color Resolve(string value, string name, string fallbackHex)
            {
                if (ColorUtil.TryParse(value, out var c)) return c;
                warnings.Add($"palette.{name} = \"{value}\" 无法解析，回退 {fallbackHex}");
                return ColorUtil.Parse(fallbackHex, Color.magenta);
            }

            var bg = manifest.backgrounds ?? new SkinBackgrounds();
            var hero = manifest.hero ?? new SkinHero();
            var decor = manifest.decor ?? new SkinDecor();

            var tokens = new SkinTokens
            {
                Meta = manifest.meta ?? new SkinMeta(),

                SidebarLeft = textures?.Resolve(bg.sidebarLeft),
                SidebarRight = textures?.Resolve(bg.sidebarRight),
                WindowBackground = textures?.Resolve(bg.window),
                PaneDecoImage = textures?.Resolve(bg.paneDeco),
                Overlay = Resolve(bg.overlay, nameof(bg.overlay), "rgba(251,240,247,0.72)"),

                HeroImage = textures?.Resolve(hero.image),
                HeroHeight = hero.height <= 0 ? 200 : hero.height,
                HeroScrim = Resolve(hero.scrim, nameof(hero.scrim), "rgba(28,18,40,0.28)"),
                HeroTitleColor = Resolve(hero.titleColor, nameof(hero.titleColor), "#FFFFFF"),
                HeroSubtitleBg = Resolve(hero.subtitleBg, nameof(hero.subtitleBg), "rgba(255,255,255,0.20)"),
                HeroSubtitleColor = Resolve(hero.subtitleColor, nameof(hero.subtitleColor), "#FFFFFF"),

                Avatar = textures?.Resolve(decor.avatar),
                Sticker = textures?.Resolve(decor.sticker),
                AppName = string.IsNullOrEmpty(decor.appName) ? "Denia-md" : decor.appName,
                // 版本号以程序为准，不从皮肤文件读：皮肤的用户副本只在首次复制，
                // 之后再改内置皮肤，老用户看到的永远是旧版本号
                VersionLabel = "v" + AppInfo.Version,

                BgMain = Resolve(p.bgMain, nameof(p.bgMain), fallback.bgMain),
                BgCover = Resolve(p.bgCover, nameof(p.bgCover), fallback.bgCover),
                Accent = Resolve(p.accent, nameof(p.accent), fallback.accent),
                SurfaceLight = Resolve(p.surfaceLight, nameof(p.surfaceLight), fallback.surfaceLight),
                InkDark = Resolve(p.inkDark, nameof(p.inkDark), fallback.inkDark),
                EnvTint = Resolve(p.envTint, nameof(p.envTint), fallback.envTint),
                Error = Resolve(p.error, nameof(p.error), fallback.error),
                Scrim = Resolve(p.scrim, nameof(p.scrim), fallback.scrim),

                DisplayFont = fonts?.Resolve(t.displayFont) ?? null,
                BodyFont = fonts?.Resolve(t.bodyFont) ?? null,

                H1 = t.h1, H2 = t.h2, H3 = t.h3, H4 = t.h4,
                BodySize = t.body, Caption = t.caption, CodeSize = t.code,
                LineHeight = t.lineHeight <= 0 ? 1.75f : t.lineHeight,

                RadiusXs = m.radius?.xs ?? 6,
                RadiusInput = m.radius?.input ?? 12,
                RadiusCard = m.radius?.card ?? 16,
                RadiusButton = m.radius?.button ?? 10,
                RadiusAction = m.radius?.action ?? 13,
                RadiusModal = m.radius?.modal ?? 24,
                RadiusPill = m.radius?.pill ?? 999,
                RadiusSegment = m.radius?.segment ?? 15,

                StrokeHair = m.stroke?.hair ?? 1f,
                StrokeIcon = m.stroke?.icon ?? 1.5f,
                StrokeAccent = m.stroke?.accent ?? 1.5f,

                OffsetX = m.offset?.x ?? 2,
                OffsetY = m.offset?.y ?? 2,

                SpacingXs = m.spacing?.xs ?? 4,
                SpacingS = m.spacing?.s ?? 8,
                SpacingM = m.spacing?.m ?? 12,
                SpacingL = m.spacing?.l ?? 16,
                SpacingXl = m.spacing?.xl ?? 24,
            };

            // 没有任何底图时蒙版必须透明，否则纯色皮肤会被盖上一层浅色，侧栏变得又亮又糊
            if (tokens.SidebarLeft == null && tokens.SidebarRight == null && tokens.WindowBackground == null)
                tokens.Overlay = Color.clear;

            tokens.Warnings = warnings.ToArray();
            return tokens;
        }

        /// <summary>无需皮肤文件的兜底实例（字体为 null，由调用方决定）。</summary>
        public static SkinTokens Default => FromManifest(SkinManifest.CreateDefault(), null);

        /// <summary>预览缩放：只放大字号，调色盘/度量/装饰保持原样。</summary>
        public SkinTokens Scaled(float factor)
        {
            var c = (SkinTokens)MemberwiseClone();
            c.H1 = Mathf.RoundToInt(H1 * factor);
            c.H2 = Mathf.RoundToInt(H2 * factor);
            c.H3 = Mathf.RoundToInt(H3 * factor);
            c.H4 = Mathf.RoundToInt(H4 * factor);
            c.BodySize = Mathf.RoundToInt(BodySize * factor);
            c.Caption = Mathf.RoundToInt(Caption * factor);
            c.CodeSize = Mathf.RoundToInt(CodeSize * factor);
            return c;
        }
    }

    /// <summary>字体解析抽象：编辑期从 Resources 加载，测试期可返回 null。</summary>
    public interface FontResolver
    {
        Font Resolve(string fontName);
    }

    /// <summary>贴图解析抽象：编辑期从 Resources/Skins 加载，测试期可返回 null。</summary>
    public interface TextureResolver
    {
        Texture2D Resolve(string name);
    }

    /// <summary>从 <c>Resources/Skins/</c> 加载皮肤贴图。</summary>
    public sealed class ResourcesTextureResolver : TextureResolver
    {
        public static readonly ResourcesTextureResolver Instance = new ResourcesTextureResolver();

        private readonly System.Collections.Generic.Dictionary<string, Texture2D> _cache =
            new System.Collections.Generic.Dictionary<string, Texture2D>();

        public Texture2D Resolve(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_cache.TryGetValue(name, out var cached)) return cached;

            var tex = Resources.Load<Texture2D>("Skins/" + name);
            if (tex == null)
                Debug.LogWarning($"[Theme] 找不到贴图 Resources/Skins/{name}，该装饰位将被跳过");

            _cache[name] = tex;
            return tex;
        }
    }

    /// <summary>
    /// 从皮肤压缩包解出的目录里按文件名加载贴图（不带扩展名，自动尝试常见图片格式）；
    /// 目录里没有时回退到内置 <c>Resources/Skins/</c>，所以皮肤包可以只覆盖部分素材。
    /// </summary>
    public sealed class SkinTextureResolver : TextureResolver
    {
        private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".webp", ".bmp" };
        private static readonly Dictionary<string, Texture2D> Cache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private readonly string _dir;
        private readonly TextureResolver _fallback;

        public SkinTextureResolver(string dir, TextureResolver fallback = null)
        {
            _dir = dir;
            _fallback = fallback ?? ResourcesTextureResolver.Instance;
        }

        public Texture2D Resolve(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            if (!string.IsNullOrEmpty(_dir))
            {
                var file = FindFile(_dir, name);
                if (file != null)
                {
                    try
                    {
                        // 文件被重新导入（覆盖安装）后 mtime 会变，缓存自动失效
                        var key = file + "|" + File.GetLastWriteTimeUtc(file).Ticks;
                        if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (tex.LoadImage(File.ReadAllBytes(file)))
                        {
                            Cache[key] = tex;
                            return tex;
                        }

                        if (Application.isPlaying) UnityEngine.Object.Destroy(tex);
                        else UnityEngine.Object.DestroyImmediate(tex);
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[Theme] 读取皮肤贴图失败 {file}: {e.Message}");
                    }
                }
            }

            return _fallback?.Resolve(name);
        }

        private static string FindFile(string dir, string name)
        {
            try
            {
                if (name.IndexOf('.') > 0)
                {
                    var direct = Path.Combine(dir, name);
                    if (File.Exists(direct)) return direct;
                }

                foreach (var ext in Extensions)
                {
                    var path = Path.Combine(dir, name + ext);
                    if (File.Exists(path)) return path;
                }
            }
            catch
            {
                // 目录不可读就当没找到
            }

            return null;
        }
    }

    /// <summary>从 <c>Resources/Fonts/</c> 加载字体。</summary>
    public sealed class ResourcesFontResolver : FontResolver
    {
        public static readonly ResourcesFontResolver Instance = new ResourcesFontResolver();

        private readonly System.Collections.Generic.Dictionary<string, Font> _cache =
            new System.Collections.Generic.Dictionary<string, Font>();

        public Font Resolve(string fontName)
        {
            if (string.IsNullOrEmpty(fontName)) return null;
            if (_cache.TryGetValue(fontName, out var cached)) return cached;

            var font = Resources.Load<Font>("Fonts/" + fontName);
            if (font == null)
                Debug.LogWarning($"[Theme] 找不到字体 Resources/Fonts/{fontName}，将回退到内置字体");

            _cache[fontName] = font;
            return font;
        }
    }
}
