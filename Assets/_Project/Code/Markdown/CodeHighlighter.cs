using System;
using System.Collections.Generic;
using System.Text;
using DeniaMd.Theme;

namespace DeniaMd.Markdown
{
    /// <summary>
    /// 轻量语法高亮。刻意不引第三方大库：
    /// 只需要 6 种语言、输出是富文本、颜色必须来自皮肤令牌。
    /// 词法分析做到「关键字 / 字符串 / 注释 / 数字」四类即可，肉眼效果够用。
    /// </summary>
    public static class CodeHighlighter
    {
        private static readonly HashSet<string> CSharpKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract","as","base","bool","break","byte","case","catch","char","checked","class","const","continue",
            "decimal","default","delegate","do","double","else","enum","event","explicit","extern","false","finally",
            "fixed","float","for","foreach","goto","if","implicit","in","int","interface","internal","is","lock","long",
            "namespace","new","null","object","operator","out","override","params","private","protected","public",
            "readonly","ref","return","sbyte","sealed","short","sizeof","stackalloc","static","string","struct","switch",
            "this","throw","true","try","typeof","uint","ulong","unchecked","unsafe","ushort","using","virtual","void",
            "volatile","while","var","async","await","record","init","yield","when","with","nameof"
        };

        private static readonly HashSet<string> JsKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "break","case","catch","class","const","continue","debugger","default","delete","do","else","export",
            "extends","finally","for","function","if","import","in","instanceof","let","new","return","super","switch",
            "this","throw","try","typeof","var","void","while","with","yield","async","await","of","static","get","set",
            "interface","type","enum","implements","readonly","public","private","protected","null","undefined","true","false"
        };

        private static readonly HashSet<string> PythonKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "and","as","assert","async","await","break","class","continue","def","del","elif","else","except","finally",
            "for","from","global","if","import","in","is","lambda","nonlocal","not","or","pass","raise","return","try",
            "while","with","yield","True","False","None","self"
        };

        private static readonly HashSet<string> BashKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "if","then","else","elif","fi","for","while","do","done","case","esac","function","return","local",
            "export","source","echo","cd","set","unset","read","exit"
        };

        public static string Highlight(string code, string language, SkinTokens t)
        {
            if (string.IsNullOrEmpty(code)) return string.Empty;

            var lang = NormalizeLanguage(language);
            if (lang == "json") return HighlightJson(code, t);
            if (lang == "text" || lang == "plaintext") return MarkdownRenderer.Escape(code);

            var keywords = lang switch
            {
                "csharp" => CSharpKeywords,
                "javascript" or "typescript" => JsKeywords,
                "python" => PythonKeywords,
                "bash" or "shell" or "sh" => BashKeywords,
                _ => null,
            };

            var lineComment = lang switch
            {
                "csharp" or "javascript" or "typescript" => "//",
                "python" or "bash" or "shell" or "sh" => "#",
                _ => null,
            };

            return Scan(code, keywords, lineComment, t);
        }

        private static string NormalizeLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language)) return "text";

            var l = language.Trim().ToLowerInvariant();
            return l switch
            {
                "cs" or "c#" => "csharp",
                "js" or "node" => "javascript",
                "ts" => "typescript",
                "py" => "python",
                "sh" or "console" or "shell" => "bash",
                "json" or "jsonc" => "json",
                "yml" or "yaml" => "yaml",
                "md" or "markdown" => "text",
                _ => l,
            };
        }

        private static string Scan(string code, HashSet<string> keywords, string lineComment, SkinTokens t)
        {
            var sb = new StringBuilder(code.Length + 64);
            var i = 0;

            var colorKeyword = ColorUtil.ToRichText(t.Accent);
            var colorString = ColorUtil.ToRichText(t.EnvTint);
            var colorComment = ColorUtil.ToRichText(ColorUtil.WithAlpha(t.InkDark, 0.45f));
            var colorNumber = ColorUtil.ToRichText(t.InkDark);
            var colorPlain = ColorUtil.ToRichText(t.InkDark);

            sb.Append($"<mspace=0.6em><color={colorPlain}>");

            while (i < code.Length)
            {
                var c = code[i];

                // 行注释
                if (lineComment != null && c == lineComment[0] && Matches(code, i, lineComment))
                {
                    var end = code.IndexOf('\n', i);
                    if (end < 0) end = code.Length;
                    sb.Append($"<color={colorComment}>{MarkdownRenderer.Escape(code.Substring(i, end - i))}</color>");
                    i = end;
                    continue;
                }

                // 块注释
                if (c == '/' && i + 1 < code.Length && code[i + 1] == '*')
                {
                    var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? code.Length : end + 2;
                    sb.Append($"<color={colorComment}>{MarkdownRenderer.Escape(code.Substring(i, end - i))}</color>");
                    i = end;
                    continue;
                }

                // 字符串
                if (c == '"' || c == '\'' || c == '`')
                {
                    var end = FindStringEnd(code, i, c);
                    sb.Append($"<color={colorString}>{MarkdownRenderer.Escape(code.Substring(i, end - i))}</color>");
                    i = end;
                    continue;
                }

                // 数字
                if (char.IsDigit(c) && (i == 0 || !IsIdentChar(code[i - 1])))
                {
                    var start = i;
                    while (i < code.Length && (char.IsDigit(code[i]) || code[i] == '.' || code[i] == 'x' || code[i] == '_' ||
                                               (code[i] >= 'a' && code[i] <= 'f') || (code[i] >= 'A' && code[i] <= 'F')))
                        i++;
                    sb.Append($"<color={colorNumber}>{code.Substring(start, i - start)}</color>");
                    continue;
                }

                // 标识符 / 关键字
                if (char.IsLetter(c) || c == '_')
                {
                    var start = i;
                    while (i < code.Length && IsIdentChar(code[i])) i++;
                    var word = code.Substring(start, i - start);

                    if (keywords != null && keywords.Contains(word))
                        sb.Append($"<b><color={colorKeyword}>{word}</color></b>");
                    else
                        sb.Append(MarkdownRenderer.Escape(word));
                    continue;
                }

                sb.Append(MarkdownRenderer.Escape(c.ToString()));
                i++;
            }

            sb.Append("</color></mspace>");
            return sb.ToString();
        }

        private static string HighlightJson(string code, SkinTokens t)
        {
            var sb = new StringBuilder(code.Length + 64);
            var i = 0;

            var colorKey = ColorUtil.ToRichText(t.Accent);
            var colorString = ColorUtil.ToRichText(t.EnvTint);
            var colorNumber = ColorUtil.ToRichText(t.InkDark);
            var colorPlain = ColorUtil.ToRichText(ColorUtil.WithAlpha(t.InkDark, 0.9f));

            sb.Append($"<mspace=0.6em><color={colorPlain}>");

            while (i < code.Length)
            {
                var c = code[i];

                if (c == '"')
                {
                    var end = FindStringEnd(code, i, '"');
                    var raw = code.Substring(i, end - i);

                    // 后面紧跟冒号的字符串是键
                    var j = end;
                    while (j < code.Length && char.IsWhiteSpace(code[j])) j++;
                    var isKey = j < code.Length && code[j] == ':';

                    sb.Append($"<color={(isKey ? colorKey : colorString)}>{MarkdownRenderer.Escape(raw)}</color>");
                    i = end;
                    continue;
                }

                if (char.IsDigit(c) || (c == '-' && i + 1 < code.Length && char.IsDigit(code[i + 1])))
                {
                    var start = i;
                    i++;
                    while (i < code.Length && (char.IsDigit(code[i]) || code[i] == '.' || code[i] == 'e' || code[i] == '-'))
                        i++;
                    sb.Append($"<color={colorNumber}>{code.Substring(start, i - start)}</color>");
                    continue;
                }

                sb.Append(MarkdownRenderer.Escape(c.ToString()));
                i++;
            }

            sb.Append("</color></mspace>");
            return sb.ToString();
        }

        private static int FindStringEnd(string code, int start, char quote)
        {
            var i = start + 1;
            while (i < code.Length)
            {
                if (code[i] == '\\') { i += 2; continue; }
                if (code[i] == quote) return i + 1;
                // 普通字符串不跨行
                if (code[i] == '\n' && quote != '`') return i;
                i++;
            }
            return code.Length;
        }

        private static bool Matches(string code, int index, string token)
        {
            if (index + token.Length > code.Length) return false;
            for (var k = 0; k < token.Length; k++)
                if (code[index + k] != token[k])
                    return false;
            return true;
        }

        private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_';
    }
}
