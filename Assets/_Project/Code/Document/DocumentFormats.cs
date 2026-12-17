using System;
using System.IO;

namespace DeniaMd.Document
{
    /// <summary>支持的文档格式判断。md 家族 + 纯文本 + epub。</summary>
    public static class DocumentFormats
    {
        public static readonly string[] PlainExtensions = { ".txt" };

        public static readonly string[] AllExtensions =
        {
            ".md", ".markdown", ".mdown", ".mkd", ".mdx", ".txt", ".epub",
        };

        public static string ExtensionOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            try { return Path.GetExtension(path) ?? string.Empty; }
            catch { return string.Empty; }
        }

        /// <summary>纯文本：要转成段落再交给 Markdown 渲染，不能直接当 Markdown 解析。</summary>
        public static bool IsPlainText(string path)
        {
            var ext = ExtensionOf(path);
            foreach (var e in PlainExtensions)
                if (string.Equals(ext, e, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsEpub(string path) =>
            string.Equals(ExtensionOf(path), ".epub", StringComparison.OrdinalIgnoreCase);

        /// <summary>能不能打开（含 md 家族）。</summary>
        public static bool IsSupported(string path)
        {
            var ext = ExtensionOf(path);
            if (string.IsNullOrEmpty(ext)) return false;

            foreach (var e in AllExtensions)
                if (string.Equals(ext, e, StringComparison.OrdinalIgnoreCase)) return true;

            return MarkdownFileScanner.IsMarkdownFile(path);
        }

        /// <summary>能不能编辑保存。epub 是从压缩包里生成的文本，写回去会毁掉原书。</summary>
        public static bool IsEditable(string path) => !IsEpub(path);
    }
}
