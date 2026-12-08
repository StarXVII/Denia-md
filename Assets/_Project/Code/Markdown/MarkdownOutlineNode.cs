using System;
using System.Collections.Generic;
using System.Text;

namespace DeniaMd.Markdown
{
    /// <summary>
    /// 章节节点，供右侧栏目录树使用。
    /// </summary>
    public sealed class MarkdownOutlineNode
    {
        public MarkdownOutlineNode(int level, string text, string anchorId)
        {
            Level = level;
            Text = text;
            AnchorId = anchorId;
        }

        /// <summary>1 = H1。</summary>
        public int Level { get; }

        public string Text { get; }

        /// <summary>锚点 id，与渲染器写进元素的 id 必须一致（同一套 <see cref="Slug"/> 规则）。</summary>
        public string AnchorId { get; }

        public List<MarkdownOutlineNode> Children { get; } = new List<MarkdownOutlineNode>();

        public override string ToString() => new string('#', Level) + " " + Text + " #" + AnchorId;
    }

    /// <summary>
    /// 标题 → 锚点 id。刻意自己实现而不是依赖 Markdig 的 AutoIdentifiers 内部存储：
    /// 渲染器与大纲必须共用同一套规则，否则点击目录跳不过去。
    /// </summary>
    public static class Slug
    {
        public static string FromHeading(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var sb = new StringBuilder(text.Length);
            var lastWasDash = false;

            foreach (var raw in text.Trim())
            {
                var c = char.ToLowerInvariant(raw);

                // 中日韩文字、字母、数字保留
                if (char.IsLetterOrDigit(c) || c >= 0x2E80)
                {
                    sb.Append(c);
                    lastWasDash = false;
                }
                else if (c == '-' || c == '_' || char.IsWhiteSpace(c))
                {
                    if (!lastWasDash && sb.Length > 0)
                    {
                        sb.Append('-');
                        lastWasDash = true;
                    }
                }
                // 其余标点一律丢弃（与 GitHub 行为一致）
            }

            var result = sb.ToString().Trim('-');
            return result.Length == 0 ? "section" : result;
        }

        /// <summary>同名标题去重：h1, h1-1, h1-2……</summary>
        public static string MakeUnique(string slug, IDictionary<string, int> seen)
        {
            if (seen == null) return slug;
            if (!seen.TryGetValue(slug, out var count))
            {
                seen[slug] = 0;
                return slug;
            }

            count++;
            seen[slug] = count;
            return slug + "-" + count;
        }
    }
}
