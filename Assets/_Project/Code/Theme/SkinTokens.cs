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
        public int RadiusModal { get; private set; }
        public int RadiusPill { get; private set; }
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

        public SkinMeta Meta { get; private set; }

        /// <summary>供诊断：解析过程中被回退的字段名。</summary>
        public string[] Warnings { get; private set; } = System.Array.Empty<string>();

        public static SkinTokens FromManifest(SkinManifest manifest, FontResolver fonts)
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

            var tokens = new SkinTokens
            {
                Meta = manifest.meta ?? new SkinMeta(),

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
                RadiusButton = m.radius?.button ?? 18,
                RadiusModal = m.radius?.modal ?? 24,
                RadiusPill = m.radius?.pill ?? 999,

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

            tokens.Warnings = warnings.ToArray();
            return tokens;
        }

        /// <summary>无需皮肤文件的兜底实例（字体为 null，由调用方决定）。</summary>
        public static SkinTokens Default => FromManifest(SkinManifest.CreateDefault(), null);
    }

    /// <summary>字体解析抽象：编辑期从 Resources 加载，测试期可返回 null。</summary>
    public interface FontResolver
    {
        Font Resolve(string fontName);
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
