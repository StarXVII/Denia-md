using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DeniaMd.EditorTools
{
    /// <summary>
    /// 硬编码色值审计（CONTRIBUTING.md 硬性规则 1）。
    /// 所有视觉颜色必须来自皮肤令牌，否则换肤功能会被逐步蛀空。
    /// 需要在同一行写 <c>color-lint:ignore</c> 才能豁免（用于确实与皮肤无关的场景，
    /// 例如纯黑清屏、调试用色）。
    /// </summary>
    public static class ColorLint
    {
        private const string Root = "Assets/_Project";
        private const string IgnoreToken = "color-lint:ignore";

        private static readonly Regex HexColorInUss =
            new Regex(@"(?<![&\w])#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\b", RegexOptions.Compiled);

        private static readonly Regex ColorCtorInCs =
            new Regex(@"\bnew\s+(?:Color|Color32)\s*\(|\bColor\.(?:FromArgb|red|green|blue|white|black|yellow|cyan|magenta|gray|grey)\b",
                RegexOptions.Compiled);

        [MenuItem("Denia-md/诊断/硬编码色值审计", false, 102)]
        public static void RunFromMenu()
        {
            var violations = Scan();
            Report(violations);
        }

        /// <summary>batchmode 入口：有违规时退出码 1，用于 CI 阻断。</summary>
        public static void Run()
        {
            var violations = Scan();
            Report(violations);
            EditorApplication.Exit(violations.Count == 0 ? 0 : 1);
        }

        public static List<string> Scan()
        {
            var results = new List<string>();
            if (!Directory.Exists(Root)) return results;

            foreach (var file in Directory.EnumerateFiles(Root, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".uss" && ext != ".cs") continue;

                var pattern = ext == ".uss" ? HexColorInUss : ColorCtorInCs;
                var lines = File.ReadAllLines(file);

                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (line.Contains(IgnoreToken)) continue;

                    // 允许把豁免注释写在上一行（长表达式更好排版）
                    if (i > 0 && lines[i - 1].Contains(IgnoreToken)) continue;

                    if (!pattern.IsMatch(line)) continue;

                    results.Add($"{file}:{i + 1}: {line.Trim()}");
                }
            }

            return results;
        }

        private static void Report(List<string> violations)
        {
            if (violations.Count == 0)
            {
                Debug.Log("[ColorLint] 通过：未发现硬编码色值");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"[ColorLint] 发现 {violations.Count} 处硬编码色值（应为 var(--mm-*) 令牌）：");
            foreach (var v in violations.Take(50)) sb.AppendLine("  " + v);
            if (violations.Count > 50) sb.AppendLine($"  …… 其余 {violations.Count - 50} 条省略");

            Debug.LogError(sb.ToString());
        }
    }
}
