using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeniaMd.Document
{
    /// <summary>
    /// 扫描目录下的 Markdown 文件。
    /// <para>
    /// 三个必须处理的细节：
    /// 1) Linux 文件系统大小写敏感 → 扩展名不能只匹配 <c>.md</c>；
    /// 2) 跳过 <c>node_modules</c> 之类的重型目录，否则打开一个前端项目会卡死；
    /// 3) 排序用序数比较，避免不同区域设置下顺序飘忽。
    /// </para>
    /// </summary>
    public static class MarkdownFileScanner
    {
        public static readonly string[] Extensions = { ".md", ".markdown", ".mdown", ".mkd", ".mdx" };

        public static readonly string[] IgnoredDirectories =
        {
            "node_modules", ".git", ".obsidian", ".vs", ".vscode", ".idea",
            "bin", "obj", "Library", "Temp", "dist", "build", "target",
        };

        public static bool IsMarkdownFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return false;

            foreach (var candidate in Extensions)
                if (string.Equals(ext, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        /// <summary>扫描单层目录（不递归），返回完整路径，按文件名序数排序。</summary>
        public static List<string> Scan(string directory)
        {
            var results = new List<string>();
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return results;

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                    if (IsMarkdownFile(file))
                        results.Add(file);
            }
            catch (Exception)
            {
                return results;
            }

            results.Sort((a, b) => string.Compare(
                Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase));
            return results;
        }

        /// <summary>递归扫描，深度受限，跳过重型目录。</summary>
        public static List<string> ScanRecursive(string directory, int maxDepth = 3)
        {
            var results = new List<string>();
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return results;

            Walk(directory, 0, maxDepth, results);
            results.Sort((a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));
            return results;
        }

        private static void Walk(string directory, int depth, int maxDepth, List<string> results)
        {
            if (depth > maxDepth) return;

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                    if (IsMarkdownFile(file))
                        results.Add(file);
            }
            catch { /* 无权限目录直接跳过 */ }

            if (depth == maxDepth) return;

            try
            {
                foreach (var sub in Directory.EnumerateDirectories(directory))
                {
                    var name = Path.GetFileName(sub);
                    if (IgnoredDirectories.Any(d => string.Equals(d, name, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    Walk(sub, depth + 1, maxDepth, results);
                }
            }
            catch { /* 同上 */ }
        }
    }
}
