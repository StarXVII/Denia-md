using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using DeniaMd.Core;

namespace DeniaMd.Theme
{
    public sealed class SkinInstallResult
    {
        public bool Success;
        public string SkinId;
        public string SkinName;
        public string Message;
    }

    /// <summary>
    /// 皮肤压缩包（.zip）导入：压缩包内放皮肤清单 <c>skin.json</c> 与清单引用的图片
    /// （如 hero.jpg / window.jpg / avatar.png / sticker.png / pane_deco.png），
    /// 解压到 <c>&lt;ConfigDir&gt;/skins/&lt;id&gt;/</c>；允许整包套一层顶层文件夹。
    /// 导入后由调用方切换皮肤即可生效，导入即替换同 id 的旧皮肤。
    /// </summary>
    public static class SkinPackage
    {
        public static bool IsArchive(string path) =>
            !string.IsNullOrEmpty(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        /// <summary>安装（或覆盖）皮肤压缩包；<paramref name="userDir"/> 为空时用配置目录的 skins。</summary>
        public static SkinInstallResult Install(string zipPath, string userDir = null)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                return Fail("找不到皮肤压缩包: " + zipPath);

            var rootDir = string.IsNullOrEmpty(userDir) ? SkinLoader.UserDir : userDir;
            if (string.IsNullOrEmpty(rootDir))
                return Fail("没有可用的皮肤目录");

            string tempDir = null;
            try
            {
                Directory.CreateDirectory(rootDir);

                using (var stream = File.OpenRead(zipPath))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var entries = new List<ZipArchiveEntry>();
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;   // 目录项
                        var full = entry.FullName.Replace('\\', '/');
                        if (full.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) continue;
                        if (entry.Name.StartsWith(".", StringComparison.Ordinal)) continue;
                        entries.Add(entry);
                    }

                    var manifestEntry = FindManifest(entries, out var manifestText);
                    if (manifestEntry == null || string.IsNullOrWhiteSpace(manifestText))
                        return Fail("压缩包里缺少皮肤清单（skin.json）");

                    var manifest = SkinManifest.FromJson(manifestText);
                    var id = manifest?.meta?.id;
                    if (string.IsNullOrWhiteSpace(id)) id = Path.GetFileNameWithoutExtension(zipPath);
                    id = SanitizeId(id);
                    if (string.IsNullOrEmpty(id)) return Fail("皮肤清单缺少可用的 meta.id");

                    // 清单所在的顶层目录（支持整包套一层文件夹）
                    var manifestPath = manifestEntry.FullName.Replace('\\', '/');
                    var slash = manifestPath.LastIndexOf('/');
                    var prefix = slash >= 0 ? manifestPath.Substring(0, slash + 1) : string.Empty;

                    tempDir = Path.Combine(rootDir, ".import-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tempDir);

                    File.WriteAllText(Path.Combine(tempDir, "skin.json"),
                        manifestText ?? manifest.ToJson(), new UTF8Encoding(false));

                    var tempFull = Path.GetFullPath(tempDir);
                    foreach (var entry in entries)
                    {
                        if (entry == manifestEntry) continue;

                        var full = entry.FullName.Replace('\\', '/');
                        if (prefix.Length > 0)
                        {
                            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                            full = full.Substring(prefix.Length);
                        }

                        if (string.IsNullOrEmpty(full)) continue;

                        var target = Path.GetFullPath(Path.Combine(tempDir,
                            full.Replace('/', Path.DirectorySeparatorChar)));
                        // 防 Zip Slip：解出的文件必须落在临时目录里
                        if (!target.StartsWith(tempFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            continue;

                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        entry.ExtractToFile(target, true);
                    }

                    var targetDir = Path.Combine(rootDir, id);
                    if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
                    Directory.Move(tempDir, targetDir);
                    tempDir = null;

                    var name = string.IsNullOrEmpty(manifest?.meta?.name) ? id : manifest.meta.name;
                    SecureLog.Info($"[Skin] 已安装皮肤包「{name}」({id}) ← {zipPath}");
                    return new SkinInstallResult
                    {
                        Success = true,
                        SkinId = id,
                        SkinName = name,
                        Message = $"已安装皮肤：{name}",
                    };
                }
            }
            catch (Exception e)
            {
                SecureLog.Error("[Skin] 安装皮肤包失败", e);
                return Fail("皮肤压缩包解析失败：" + e.Message);
            }
            finally
            {
                if (tempDir != null)
                {
                    try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
                    catch { /* 清理失败不影响结果 */ }
                }
            }
        }

        private static ZipArchiveEntry FindManifest(List<ZipArchiveEntry> entries, out string text)
        {
            text = null;

            ZipArchiveEntry preferred = null;
            foreach (var entry in entries)
            {
                if (!string.Equals(entry.Name, "skin.json", StringComparison.OrdinalIgnoreCase)) continue;
                // 优先根目录，其次唯一的顶层目录
                if (preferred == null || entry.FullName.IndexOf('/') < 0) preferred = entry;
            }

            if (preferred != null)
            {
                text = ReadText(preferred);
                if (SkinLoader.LooksLikeManifest(text)) return preferred;
            }

            foreach (var entry in entries)
            {
                if (!entry.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                var candidate = ReadText(entry);
                if (!SkinLoader.LooksLikeManifest(candidate)) continue;
                text = candidate;
                return entry;
            }

            text = null;
            return null;
        }

        private static string ReadText(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        private static string SanitizeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return string.Empty;
            id = id.Trim();

            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(id.Length);
            foreach (var ch in id)
            {
                if (Array.IndexOf(invalid, ch) >= 0 || ch == '/' || ch == '\\') sb.Append('_');
                else sb.Append(ch);
            }

            var result = sb.ToString().Trim().TrimEnd('.');
            return result == "." || result == ".." ? string.Empty : result;
        }

        private static SkinInstallResult Fail(string message)
        {
            SecureLog.Warn("[Skin] " + message);
            return new SkinInstallResult { Success = false, Message = message };
        }
    }
}
