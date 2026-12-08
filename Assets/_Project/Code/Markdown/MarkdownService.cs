using System;
using System.Collections.Generic;
using System.Text;
using DeniaMd.Core;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace DeniaMd.Markdown
{
    /// <summary>
    /// Markdown 解析门面。只做「文本 → AST」与「AST → 大纲」，
    /// 渲染由 UI 层消费 AST 自行构建控件树（不生成 HTML、不嵌 WebView）。
    /// </summary>
    public static class MarkdownService
    {
        private static readonly MarkdownPipeline Pipeline =
            new MarkdownPipelineBuilder()
                .UseAdvancedExtensions()   // 含 pipe tables / task lists / footnotes / emphasis extras / auto identifiers
                .Build();

        public static MarkdownPipeline DefaultPipeline => Pipeline;

        /// <summary>解析为 AST。异常不外抛，失败时返回 null 并记日志。</summary>
        public static MarkdownDocument Parse(string text)
        {
            if (text == null) return null;
            try
            {
                return Markdig.Markdown.Parse(text, Pipeline);
            }
            catch (Exception e)
            {
                SecureLog.Error("[Markdown] 解析失败", e);
                return null;
            }
        }

        /// <summary>
        /// 提取章节树。按层级建树：遇到更深的标题成为上一个节点的子节点，
        /// 更浅的标题回溯到合适的父级；H1 之前的内容不产生节点。
        /// </summary>
        public static IReadOnlyList<MarkdownOutlineNode> ExtractOutline(string text)
        {
            var doc = Parse(text);
            return doc == null ? Array.Empty<MarkdownOutlineNode>() : ExtractOutline(doc);
        }

        public static IReadOnlyList<MarkdownOutlineNode> ExtractOutline(MarkdownDocument doc)
        {
            var roots = new List<MarkdownOutlineNode>();
            if (doc == null) return roots;

            var seenSlugs = new Dictionary<string, int>(StringComparer.Ordinal);
            var stack = new List<MarkdownOutlineNode>();

            foreach (var heading in doc.Descendants<HeadingBlock>())
            {
                var text = GetPlainText(heading).Trim();
                if (text.Length == 0) continue;

                var slug = Slug.MakeUnique(Slug.FromHeading(text), seenSlugs);
                var node = new MarkdownOutlineNode(heading.Level, text, slug);

                while (stack.Count > 0 && stack[stack.Count - 1].Level >= node.Level)
                    stack.RemoveAt(stack.Count - 1);

                if (stack.Count == 0) roots.Add(node);
                else stack[stack.Count - 1].Children.Add(node);

                stack.Add(node);
            }

            return roots;
        }

        /// <summary>把标题里的行内节点拼成纯文本（含行内代码、强调、链接文字）。</summary>
        public static string GetPlainText(HeadingBlock heading)
        {
            if (heading?.Inline == null) return string.Empty;

            var sb = new StringBuilder();
            foreach (var inline in heading.Inline.Descendants())
            {
                switch (inline)
                {
                    case LiteralInline literal:
                        sb.Append(literal.Content.ToString());
                        break;
                    case CodeInline code:
                        sb.Append(code.Content);
                        break;
                    case LineBreakInline:
                        sb.Append(' ');
                        break;
                }
            }

            return sb.ToString();
        }

        /// <summary>AST 统计，用于自检与性能基线。</summary>
        public static (int headings, int paragraphs, int codeBlocks, int tables) CountBlocks(MarkdownDocument doc)
        {
            if (doc == null) return (0, 0, 0, 0);

            int headings = 0, paragraphs = 0, codeBlocks = 0, tables = 0;
            foreach (var block in doc.Descendants<Block>())
            {
                switch (block)
                {
                    case HeadingBlock: headings++; break;
                    case ParagraphBlock: paragraphs++; break;
                    case CodeBlock: codeBlocks++; break;
                    case Table: tables++; break;
                }
            }
            return (headings, paragraphs, codeBlocks, tables);
        }
    }
}
