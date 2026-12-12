using System;
using System.IO;
using System.Linq;
using System.Text;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Document
{
    /// <summary>草稿内容。<see cref="text"/> 是完整正文，恢复时直接顶替编辑器内容。</summary>
    [Serializable]
    public sealed class DraftRecord
    {
        /// <summary>草稿对应的原文件路径；空表示从未保存过的新文档。</summary>
        public string originalPath;

        /// <summary>正文。</summary>
        public string text;

        /// <summary>原文件编码名（保存回去时沿用）。</summary>
        public string encodingName;

        /// <summary>光标位置。</summary>
        public int cursor;

        /// <summary>写入时刻（UTC ticks），用来判断是否过期、以及淘汰最旧的。</summary>
        public long savedAtUtcTicks;
    }

    /// <summary>
    /// 草稿仓库：**每个文档一份**，存在 <c>{directory}/drafts/{路径hash}.json</c>。
    /// <para>
    /// 早先是单份 <c>draft.json</c>，多标签之后会互相覆盖 ——
    /// A 改了一半切到 B，A 的草稿就被 B 顶掉了。
    /// </para>
    /// <para>
    /// 文件名用 hash 而不是路径本身：路径里有 <c>:</c> <c>/</c> <c>\</c>，
    /// 直接拼进文件名在三个平台上都要出问题。
    /// </para>
    /// </summary>
    public sealed class DraftStore
    {
        private const string FolderName = "drafts";
        private const string TempSuffix = ".tmp";

        /// <summary>最多保留多少份，超出按时间淘汰最旧的。</summary>
        public const int Capacity = 20;

        private readonly string _directory;

        public DraftStore(string directory)
        {
            _directory = Path.Combine(directory ?? throw new ArgumentNullException(nameof(directory)), FolderName);
        }

        public string Directory_ => _directory;

        public int Count
        {
            get
            {
                try
                {
                    return Directory.Exists(_directory)
                        ? Directory.GetFiles(_directory, "*.json").Length
                        : 0;
                }
                catch { return 0; }
            }
        }

        /// <summary>写入草稿。先写临时文件再替换，避免写到一半被杀留下半截 JSON。</summary>
        public bool Save(DraftRecord record)
        {
            if (record == null) return false;

            try
            {
                Directory.CreateDirectory(_directory);
                record.savedAtUtcTicks = DateTime.UtcNow.Ticks;

                var path = FileFor(record.originalPath);
                var json = JsonUtility.ToJson(record, true);
                var temp = path + TempSuffix;

                File.WriteAllText(temp, json, new UTF8Encoding(false));

                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);

                Evict();
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 写入草稿失败: " + e.Message);
                return false;
            }
        }

        /// <summary>读某个文档的草稿；不存在或损坏返回 null。</summary>
        public DraftRecord TryLoad(string originalPath)
        {
            try
            {
                var path = FileFor(originalPath);
                return File.Exists(path) ? Read(path) : null;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 读取草稿失败，已忽略: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// 取最新的一份草稿，给启动时恢复用。
        /// 已过期（原文件在草稿之后被改过）的直接删掉并跳过。
        /// </summary>
        public DraftRecord TryLoadNewest()
        {
            try
            {
                if (!Directory.Exists(_directory)) return null;

                var files = Directory.GetFiles(_directory, "*.json")
                    .Select(f => new { File = f, Time = File.GetLastWriteTimeUtc(f) })
                    .OrderByDescending(x => x.Time)
                    .ToList();

                foreach (var entry in files)
                {
                    var record = Read(entry.File);
                    if (record == null) continue;

                    if (IsStale(record))
                    {
                        SecureLog.Info("[Draft] 草稿已过期，丢弃: " + (record.originalPath ?? "(未命名)"));
                        TryDelete(entry.File);
                        continue;
                    }

                    return record;
                }
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 扫描草稿失败: " + e.Message);
            }

            return null;
        }

        /// <summary>删除某个文档的草稿（保存成功后调用）。</summary>
        public void Clear(string originalPath)
        {
            try { TryDelete(FileFor(originalPath)); }
            catch (Exception e) { SecureLog.Warn("[Draft] 删除草稿失败: " + e.Message); }
        }

        public void ClearAll()
        {
            try
            {
                if (!Directory.Exists(_directory)) return;
                foreach (var f in Directory.GetFiles(_directory, "*.json")) TryDelete(f);
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 清空草稿失败: " + e.Message);
            }
        }

        /// <summary>
        /// 草稿是否还有效：原文件在草稿之后被改过，说明用户已在别处保存，草稿过期。
        /// </summary>
        public static bool IsStale(DraftRecord record)
        {
            if (record == null) return true;
            if (string.IsNullOrEmpty(record.originalPath)) return false;   // 新文档没有原文件，永远有效
            if (!File.Exists(record.originalPath)) return false;            // 原文件被删了，草稿更该留

            try
            {
                var fileTime = File.GetLastWriteTimeUtc(record.originalPath).Ticks;
                return fileTime > record.savedAtUtcTicks;
            }
            catch
            {
                return false;
            }
        }

        // ==================== 内部 ====================

        private DraftRecord Read(string path)
        {
            var json = File.ReadAllText(path, new UTF8Encoding(false));
            if (string.IsNullOrWhiteSpace(json)) return null;

            var record = JsonUtility.FromJson<DraftRecord>(json);
            if (record == null || string.IsNullOrEmpty(record.text)) return null;
            return record;
        }

        private string FileFor(string originalPath)
        {
            // 未命名文档用固定名字，全应用只会有一份
            var key = string.IsNullOrEmpty(originalPath) ? "__untitled__" : originalPath.ToLowerInvariant();
            return Path.Combine(_directory, Hash(key) + ".json");
        }

        /// <summary>FNV-1a 32 位。只用来做文件名，不需要抗碰撞强度。</summary>
        private static string Hash(string text)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var c in text)
                {
                    hash ^= c;
                    hash *= 16777619u;
                }
                return hash.ToString("x8");
            }
        }

        /// <summary>超出上限就按写入时间删最旧的。</summary>
        private void Evict()
        {
            try
            {
                var files = Directory.GetFiles(_directory, "*.json");
                if (files.Length <= Capacity) return;

                foreach (var f in files.OrderBy(File.GetLastWriteTimeUtc).Take(files.Length - Capacity))
                    TryDelete(f);
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 淘汰旧草稿失败: " + e.Message);
            }
        }

        private static void TryDelete(string path)
        {
            if (File.Exists(path)) File.Delete(path);

            var temp = path + TempSuffix;
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
