using System.Collections.Generic;
using System.Text;

namespace DeniaMd.Theme
{
    public sealed class SkinValidationIssue
    {
        public string Severity;   // "error" / "warn"
        public string Field;
        public string Message;

        public override string ToString() => $"[{Severity}] {Field}: {Message}";
    }

    /// <summary>
    /// 皮肤校验。规范要求「正文与背景对比度 ≥ 4.5:1」，
    /// 这条不靠人眼判断——AI 生成的皮肤很容易做出「好看但看不清」的配色。
    /// </summary>
    public static class SkinValidator
    {
        public const float MinBodyContrast = 4.5f;
        public const float MinLargeTextContrast = 3f;

        public static List<SkinValidationIssue> Validate(SkinManifest manifest)
        {
            var issues = new List<SkinValidationIssue>();
            if (manifest == null)
            {
                issues.Add(Error("manifest", "皮肤清单为空"));
                return issues;
            }

            var tokens = SkinTokens.FromManifest(manifest, null);

            // 颜色解析失败的字段（FromManifest 已记录）
            foreach (var w in tokens.Warnings)
                issues.Add(new SkinValidationIssue { Severity = "warn", Field = "palette", Message = w });

            // 正文对比度：inkDark on bgMain / surfaceLight
            CheckContrast(issues, "palette.inkDark / palette.bgMain", tokens.InkDark, tokens.BgMain, MinBodyContrast);
            CheckContrast(issues, "palette.inkDark / palette.surfaceLight", tokens.InkDark, tokens.SurfaceLight, MinBodyContrast);

            // 主按钮：surfaceLight on accent（大字号，放宽到 3:1）
            CheckContrast(issues, "palette.surfaceLight / palette.accent", tokens.SurfaceLight, tokens.Accent, MinLargeTextContrast);

            // 结构线必须可见，但不要求正文级对比度
            if (ColorUtil.ContrastRatio(tokens.InkDark, tokens.BgMain) < 2f)
                issues.Add(Error("palette.inkDark", "轮廓色与主画布几乎融为一体，手绘边框会看不见"));

            // 度量合理性
            if (tokens.BodySize < 12) issues.Add(Error("typography.body", "正文字号小于 12px，中文阅读会吃力"));
            if (tokens.LineHeight < 1.2f) issues.Add(Error("typography.lineHeight", "行高小于 1.2，中文密排难以阅读"));
            if (tokens.RadiusButton > 24) issues.Add(Warn("metrics.radius.button", "按钮圆角超过 24px，会破坏「非全Q版」的克制感"));
            if (tokens.StrokeHair <= 0) issues.Add(Warn("metrics.stroke.hair", "结构线宽度为 0，控件会失去手绘轮廓"));

            // 规范：强调色占比过高会让界面刺眼，这里只做提醒
            if (ColorUtil.ContrastRatio(tokens.Accent, tokens.BgMain) < 1.5f)
                issues.Add(Warn("palette.accent", "强调色与主画布过于接近，选中态不明显"));

            return issues;
        }

        private static void CheckContrast(List<SkinValidationIssue> issues, string field, UnityEngine.Color fg,
            UnityEngine.Color bg, float min)
        {
            var ratio = ColorUtil.ContrastRatio(fg, bg);
            if (ratio >= min) return;

            issues.Add(new SkinValidationIssue
            {
                Severity = "error",
                Field = field,
                Message = $"对比度 {ratio:F2}:1 低于 {min:F1}:1，文字会看不清",
            });
        }

        private static SkinValidationIssue Error(string field, string message) =>
            new SkinValidationIssue { Severity = "error", Field = field, Message = message };

        private static SkinValidationIssue Warn(string field, string message) =>
            new SkinValidationIssue { Severity = "warn", Field = field, Message = message };

        public static bool HasError(List<SkinValidationIssue> issues)
        {
            foreach (var i in issues)
                if (i.Severity == "error")
                    return true;
            return false;
        }

        public static string Format(List<SkinValidationIssue> issues)
        {
            if (issues.Count == 0) return "皮肤校验通过";

            var sb = new StringBuilder();
            sb.AppendLine($"皮肤校验发现 {issues.Count} 个问题：");
            foreach (var i in issues) sb.AppendLine("  " + i);
            return sb.ToString();
        }
    }
}
