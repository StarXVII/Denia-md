using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace DeniaMd.Document
{
    /// <summary>
    /// epub 读取：解包 → 按 spine 顺序拼章节 → 转成 Markdown，图片解到缓存目录。
    /// <para>
    /// 只做「能读」这一层：container.xml → OPF → spine → 章节 XHTML。
    /// 不做排版还原（CSS、分页、字体一律忽略），版式交给本应用自己的渲染器。
    /// </para>
    /// </summary>
    public static class EpubReader
    {
        public sealed class Book
        {
            public string Markdown;
            public string Title;
            /// <summary>图片解压到的目录，渲染时当 BaseDirectory 用。</summary>
            public string AssetDirectory;
            public int ChapterCount;
        }

        private static readonly Regex TagAttr = new Regex(@"([\w:-]+)\s*=\s*""([^""]*)""", RegexOptions.Compiled);
        private static readonly Regex Comment = new Regex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex Head = new Regex(@"<head[^>]*>.*?</head>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ScriptStyle = new Regex(@"<(script|style)[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex HeadingOpen = new Regex(@"<h([1-6])[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex HeadingClose = new Regex(@"</h([1-6])\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ImgTag = new Regex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SvgImage = new Regex(@"<image\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex AnyTag = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex ManyNewlines = new Regex(@"\n{3,}", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"[ \t\u00A0]{2,}", RegexOptions.Compiled);

        public static Book Read(string path, string cacheRoot, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    error = "文件不存在";
                    return null;
                }

                using (var stream = File.OpenRead(path))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var entries = IndexEntries(archive);

                    var opfPath = FindOpfPath(archive, entries);
                    if (string.IsNullOrEmpty(opfPath))
                    {
                        error = "不是有效的 epub：缺少 container.xml 或 OPF";
                        return null;
                    }

                    var opf = ReadText(archive, entries, opfPath);
                    if (string.IsNullOrEmpty(opf))
                    {
                        error = "OPF 读不出来";
                        return null;
                    }

                    var opfDir = DirOf(opfPath);
                    var manifest = ParseManifest(opf);
                    var spine = ParseSpine(opf);

                    var assetDir = Path.Combine(cacheRoot, "epub", StableName(path));
                    Directory.CreateDirectory(assetDir);

                    var sb = new StringBuilder();
                    var title = ExtractTitle(opf);
                    var chapters = 0;
                    var imageIndex = 0;
                    var extracted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var idref in spine)
                    {
                        if (!manifest.TryGetValue(idref, out var item)) continue;

                        var chapterPath = CombineZipPath(opfDir, item.Href);
                        var html = ReadText(archive, entries, chapterPath);
                        if (string.IsNullOrEmpty(html)) continue;

                        var chapterDir = DirOf(chapterPath);
                        string ResolveImage(string src)
                        {
                            if (string.IsNullOrEmpty(src)) return null;

                            // data: 直接跳过；其余按章节相对路径找包内条目
                            if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return null;

                            var clean = Uri.UnescapeDataString(src.Split('#')[0]);
                            var entryPath = CombineZipPath(chapterDir, clean);
                            if (!entries.ContainsKey(entryPath)) return null;

                            if (extracted.TryGetValue(entryPath, out var existing)) return existing;

                            var ext = Path.GetExtension(entryPath);
                            if (string.IsNullOrEmpty(ext)) ext = ".png";

                            var name = $"img{++imageIndex}{ext.ToLowerInvariant()}";
                            var target = Path.Combine(assetDir, name);

                            using (var s = entries[entryPath].Open())
                            using (var fs = File.Create(target))
                                s.CopyTo(fs);

                            extracted[entryPath] = name;
                            return name;
                        }

                        var md = HtmlToMarkdown(html, ResolveImage);
                        if (string.IsNullOrWhiteSpace(md)) continue;

                        if (sb.Length > 0) sb.Append("\n\n");
                        sb.Append(md.Trim());
                        chapters++;
                    }

                    if (chapters == 0)
                    {
                        error = "epub 里没有可读的章节";
                        return null;
                    }

                    return new Book
                    {
                        Markdown = sb.ToString(),
                        Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(path) : title,
                        AssetDirectory = assetDir,
                        ChapterCount = chapters,
                    };
                }
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
        }

        // ==================== 包结构 ====================

        private static Dictionary<string, ZipArchiveEntry> IndexEntries(ZipArchive archive)
        {
            var map = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in archive.Entries)
            {
                var name = e.FullName.Replace('\\', '/').TrimStart('/');
                if (name.Length == 0) continue;
                map[name] = e;
            }
            return map;
        }

        private static string FindOpfPath(ZipArchive archive, Dictionary<string, ZipArchiveEntry> entries)
        {
            if (entries.TryGetValue("META-INF/container.xml", out var entry))
            {
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                {
                    var xml = reader.ReadToEnd();
                    var m = Regex.Match(xml, @"full-path\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase);
                    if (m.Success) return m.Groups[1].Value.Replace('\\', '/').TrimStart('/');
                }
            }

            // container.xml 坏了就退而求其次：找包内第一个 .opf
            foreach (var key in entries.Keys)
                if (key.EndsWith(".opf", StringComparison.OrdinalIgnoreCase)) return key;

            return null;
        }

        private static Dictionary<string, (string Href, string MediaType)> ParseManifest(string opf)
        {
            var map = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(opf, @"<item\b[^>]*>", RegexOptions.IgnoreCase))
            {
                var attrs = ParseAttrs(m.Value);
                if (!attrs.TryGetValue("id", out var id) || !attrs.TryGetValue("href", out var href)) continue;
                attrs.TryGetValue("media-type", out var media);
                map[id] = (href, media ?? string.Empty);
            }
            return map;
        }

        private static List<string> ParseSpine(string opf)
        {
            var list = new List<string>();
            foreach (Match m in Regex.Matches(opf, @"<itemref\b[^>]*>", RegexOptions.IgnoreCase))
            {
                var attrs = ParseAttrs(m.Value);
                if (attrs.TryGetValue("idref", out var idref)) list.Add(idref);
            }
            return list;
        }

        private static string ExtractTitle(string opf)
        {
            var m = Regex.Match(opf, @"<dc:title[^>]*>(.*?)</dc:title>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            return m.Success ? Decode(m.Groups[1].Value).Trim() : null;
        }

        private static Dictionary<string, string> ParseAttrs(string tag)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in TagAttr.Matches(tag))
                map[m.Groups[1].Value] = Decode(m.Groups[2].Value);
            return map;
        }

        private static string ReadText(ZipArchive archive, Dictionary<string, ZipArchiveEntry> entries, string path)
        {
            if (!entries.TryGetValue(path, out var entry)) return null;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        private static string DirOf(string zipPath)
        {
            var i = zipPath.LastIndexOf('/');
            return i < 0 ? string.Empty : zipPath.Substring(0, i);
        }

        private static string CombineZipPath(string dir, string href)
        {
            var h = href.Replace('\\', '/');
            if (h.StartsWith("/", StringComparison.Ordinal)) return h.TrimStart('/');
            if (string.IsNullOrEmpty(dir)) return h;

            // 处理 ../ 这类相对跳转
            var parts = new List<string>(dir.Split('/'));
            foreach (var seg in h.Split('/'))
            {
                if (seg == "." || seg.Length == 0) continue;
                if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
                else parts.Add(seg);
            }
            return string.Join("/", parts);
        }

        private static string StableName(string path)
        {
            // 用路径哈希当缓存目录名：同一本书重开直接复用，不同书不打架
            unchecked
            {
                var hash = 17;
                foreach (var c in Path.GetFullPath(path)) hash = hash * 31 + c;
                return "b" + hash.ToString("x8");
            }
        }

        // ==================== XHTML → Markdown ====================

        private static string HtmlToMarkdown(string html, Func<string, string> resolveImage)
        {
            var s = Comment.Replace(html, string.Empty);
            s = Head.Replace(s, string.Empty);
            s = ScriptStyle.Replace(s, string.Empty);

            // 图片先换掉，免得被后面的「剥标签」吃掉 src
            s = ImgTag.Replace(s, m =>
            {
                var attrs = ParseAttrs(m.Value);
                var src = attrs.TryGetValue("src", out var v) ? v : null;
                var alt = attrs.TryGetValue("alt", out var a) ? a : string.Empty;
                var local = resolveImage != null ? resolveImage(src) : null;
                return local == null ? string.Empty : $"\n\n![{alt}]({local})\n\n";
            });
            s = SvgImage.Replace(s, m =>
            {
                var attrs = ParseAttrs(m.Value);
                var src = attrs.TryGetValue("xlink:href", out var v) ? v
                    : attrs.TryGetValue("href", out var h2) ? h2 : null;
                var local = resolveImage != null ? resolveImage(src) : null;
                return local == null ? string.Empty : $"\n\n![]({local})\n\n";
            });

            // 标题
            s = HeadingOpen.Replace(s, m => "\n\n" + new string('#', m.Groups[1].Value[0] - '0') + " ");
            s = HeadingClose.Replace(s, "\n\n");

            // 段落 / 换行 / 列表
            s = Regex.Replace(s, @"</p\s*>", "\n\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</div\s*>", "\n\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li\b[^>]*>", "\n- ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</li\s*>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<blockquote\b[^>]*>", "\n\n> ", RegexOptions.IgnoreCase);

            s = AnyTag.Replace(s, string.Empty);
            s = Decode(s);
            s = Spaces.Replace(s, " ");
            s = ManyNewlines.Replace(s, "\n\n");

            // 每行去首尾空白，保留列表/引用标记
            var lines = s.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var t = lines[i].Trim();
                lines[i] = t;
            }
            return string.Join("\n", lines).Trim();
        }

        private static string Decode(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('&') < 0) return s;
            return System.Net.WebUtility.HtmlDecode(s);
        }
    }
}
