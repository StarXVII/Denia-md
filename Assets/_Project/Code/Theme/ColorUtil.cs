using System;
using System.Globalization;
using UnityEngine;

namespace DeniaMd.Theme
{
    /// <summary>
    /// 颜色解析与对比度计算。
    /// 皮肤令牌里颜色一律是字符串（<c>#RGB</c> / <c>#RRGGBB</c> / <c>#RRGGBBAA</c> / <c>rgba(r,g,b,a)</c>），
    /// 解析失败时回退而不是抛异常——皮肤是用户可编辑的数据，不能因为一个错字让程序崩掉。
    /// </summary>
    public static class ColorUtil
    {
        /// <summary>解析失败返回 fallback，并可通过返回值判断是否成功。</summary>
        public static bool TryParse(string text, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            text = text.Trim();

            try
            {
                if (text.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase))
                    return TryParseRgb(text, out color);

                if (text[0] == '#') return TryParseHex(text, out color);

                // 也接受 Unity 的命名颜色
                if (ColorUtility.TryParseHtmlString(text, out color)) return true;
            }
            catch
            {
                // 落到失败分支
            }

            return false;
        }

        public static Color Parse(string text, Color fallback) =>
            TryParse(text, out var c) ? c : fallback;

        private static bool TryParseHex(string text, out Color color)
        {
            color = default;
            var hex = text.Substring(1);

            switch (hex.Length)
            {
                case 3: // #RGB
                case 4: // #RGBA
                {
                    var expanded = string.Empty;
                    foreach (var ch in hex) expanded += new string(ch, 2);
                    hex = expanded;
                    break;
                }
            }

            if (hex.Length != 6 && hex.Length != 8) return false;

            if (!byte.TryParse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)) return false;
            if (!byte.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)) return false;
            if (!byte.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b)) return false;

            var a = (byte)255;
            if (hex.Length == 8 &&
                !byte.TryParse(hex.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a))
                return false;

            color = new Color32(r, g, b, a);
            return true;
        }

        private static bool TryParseRgb(string text, out Color color)
        {
            color = default;

            var open = text.IndexOf('(');
            var close = text.LastIndexOf(')');
            if (open < 0 || close <= open) return false;

            var parts = text.Substring(open + 1, close - open - 1).Split(',');
            if (parts.Length < 3) return false;

            if (!TryParseChannel(parts[0], out var r)) return false;
            if (!TryParseChannel(parts[1], out var g)) return false;
            if (!TryParseChannel(parts[2], out var b)) return false;

            var a = 1f;
            if (parts.Length >= 4 &&
                !float.TryParse(parts[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a))
                return false;

            color = new Color(r, g, b, Mathf.Clamp01(a));
            return true;
        }

        private static bool TryParseChannel(string text, out float value)
        {
            text = text.Trim();
            if (text.EndsWith("%"))
            {
                if (!float.TryParse(text.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
                {
                    value = 0;
                    return false;
                }
                value = Mathf.Clamp01(pct / 100f);
                return true;
            }

            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var raw))
            {
                value = 0;
                return false;
            }

            value = Mathf.Clamp01(raw / 255f);
            return true;
        }

        /// <summary>输出 <c>#RRGGBBAA</c>，用于富文本 <c>&lt;mark&gt;</c> 与 <c>&lt;color&gt;</c> 标签。</summary>
        public static string ToRichText(Color c)
        {
            var r = Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f);
            var g = Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f);
            var b = Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f);
            var a = Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f);
            return $"#{r:X2}{g:X2}{b:X2}{a:X2}";
        }

        /// <summary>WCAG 相对亮度。</summary>
        public static float RelativeLuminance(Color c)
        {
            static float Channel(float v) => v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
            return 0.2126f * Channel(c.r) + 0.7152f * Channel(c.g) + 0.0722f * Channel(c.b);
        }

        /// <summary>WCAG 对比度，范围 1–21。正文建议 ≥ 4.5。</summary>
        public static float ContrastRatio(Color a, Color b)
        {
            var la = RelativeLuminance(a);
            var lb = RelativeLuminance(b);
            var lighter = Mathf.Max(la, lb);
            var darker = Mathf.Min(la, lb);
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        /// <summary>按比例混合两色，用于派生 hover / 禁用等状态色。</summary>
        public static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));

        /// <summary>调整明度（保持 alpha）。正值变亮，负值变暗。</summary>
        public static Color Lighten(Color c, float amount)
        {
            Color.RGBToHSV(c, out var h, out var s, out var v);
            v = Mathf.Clamp01(v + amount);
            var result = Color.HSVToRGB(h, s, v);
            result.a = c.a;
            return result;
        }

        public static Color WithAlpha(Color c, float alpha)
        {
            c.a = Mathf.Clamp01(alpha);
            return c;
        }
    }
}
