using System;
using System.Collections.Generic;
using System.Text;

namespace DeniaMd.Document
{
    /// <summary>
    /// 纯文本 → Markdown 段落。
    /// <para>
    /// txt 不能直接丢给 Markdown 解析：正文里的 <c>#</c>、<c>*</c>、<c>_</c> 会被当成语法吃掉。
    /// 这里把标点全部转义成字面量，再按段落切开。
    /// </para>
    /// </summary>
    public static class PlainTextConverter
    {
        private const string AsciiPunctuation = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";

        public static string ToMarkdown(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalized.Split('\n');

            var hasBlankLine = false;
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0) { hasBlankLine = true; break; }
            }

            var sb = new StringBuilder(normalized.Length + 64);

            if (!hasBlankLine)
            {
                // 没有任何空行（中文小说常见：一行一段）→ 每一行就是一段
                foreach (var line in lines)
                {
                    var t = line.Trim();
                    if (t.Length == 0) continue;
                    AppendParagraph(sb, Escape(t));
                }
                return sb.ToString();
            }

            // 有空行：空行分段，段内折行按「中文不补空格、西文补空格」拼回去
            var buffer = new List<string>();
            void Flush()
            {
                if (buffer.Count == 0) return;

                var joined = new StringBuilder();
                for (var i = 0; i < buffer.Count; i++)
                {
                    var line = buffer[i].Trim();
                    if (line.Length == 0) continue;

                    if (joined.Length > 0 && !IsCjk(joined[joined.Length - 1]) && !IsCjk(line[0]))
                        joined.Append(' ');
                    joined.Append(line);
                }

                if (joined.Length > 0) AppendParagraph(sb, Escape(joined.ToString()));
                buffer.Clear();
            }

            foreach (var line in lines)
            {
                if (line.Trim().Length == 0) Flush();
                else buffer.Add(line);
            }
            Flush();

            return sb.ToString();
        }

        private static void AppendParagraph(StringBuilder sb, string escaped)
        {
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append(escaped);
        }

        /// <summary>把 ASCII 标点转义成字面量（CommonMark 的反斜杠转义）。</summary>
        private static string Escape(string line)
        {
            var needs = false;
            for (var i = 0; i < line.Length; i++)
            {
                if (AsciiPunctuation.IndexOf(line[i]) >= 0) { needs = true; break; }
            }
            if (!needs) return line;

            var sb = new StringBuilder(line.Length + 16);
            foreach (var c in line)
            {
                if (AsciiPunctuation.IndexOf(c) >= 0) sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool IsCjk(char c) =>
            (c >= 0x4E00 && c <= 0x9FFF) ||     // 基本汉字
            (c >= 0x3400 && c <= 0x4DBF) ||     // 扩展 A
            (c >= 0x3040 && c <= 0x30FF) ||     // 假名
            (c >= 0xAC00 && c <= 0xD7AF) ||     // 谚文
            (c >= 0xF900 && c <= 0xFAFF) ||
            (c >= 0xFF00 && c <= 0xFFEF);       // 全角标点
    }
}
