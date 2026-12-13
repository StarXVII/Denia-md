using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Document
{
    /// <summary>一条「最近打开」。标题与进度在打开时写下来，文件没了也能照常灰显。</summary>
    [Serializable]
    public sealed class RecentEntry
    {
        public string path;
        public string title;

        /// <summary>打开时刻（UTC ticks），用于排序与显示。</summary>
        public long openedAtUtcTicks;

        /// <summary>上次读到哪儿（0–1）。</summary>
        public float progress;
    }

    /// <summary>JsonUtility 不支持根级数组，外面套一层。</summary>
    [Serializable]
    internal sealed class RecentFile
    {
        public List<RecentEntry> entries = new List<RecentEntry>();
    }

    /// <summary>
    /// 最近打开列表：存在 <c>{ConfigDir}/recent.json</c>，重启后保留（T4-03）。
    /// <para>
    /// 只存路径而不是文档源：桌面端路径就是文档身份；将来接别的来源时这里换实现即可。
    /// 写盘与 <see cref="DraftStore"/> 同一套规矩——先写临时文件再替换，避免半截 JSON。
    /// </para>
    /// </summary>
    public sealed class RecentStore
    {
        /// <summary>最多留多少条。</summary>
        public const int Capacity = 20;

        private const string TempSuffix = ".tmp";

        private readonly string _path;

        public RecentStore(string configDir)
        {
            if (string.IsNullOrEmpty(configDir)) throw new ArgumentNullException(nameof(configDir));
            _path = Path.Combine(configDir, StorageLayout.RecentFile);
        }

        public string Path_ => _path;

        /// <summary>读列表；文件不存在或损坏都返回空表，绝不抛。</summary>
        public List<RecentEntry> Load()
        {
            try
            {
                if (!File.Exists(_path)) return new List<RecentEntry>();

                var json = File.ReadAllText(_path, new UTF8Encoding(false));
                if (string.IsNullOrWhiteSpace(json)) return new List<RecentEntry>();

                var file = JsonUtility.FromJson<RecentFile>(json);
                var list = file?.entries ?? new List<RecentEntry>();

                // 脏数据（空路径、重复项）在入口就清掉，后面各处不用再防
                var clean = new List<RecentEntry>(list.Count);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in list)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.path)) continue;
                    if (!seen.Add(entry.path)) continue;
                    clean.Add(entry);
                    if (clean.Count >= Capacity) break;
                }

                return clean;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Recent] 读取最近列表失败，按空表处理: " + e.Message);
                return new List<RecentEntry>();
            }
        }

        public bool Save(IReadOnlyList<RecentEntry> entries)
        {
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var file = new RecentFile { entries = new List<RecentEntry>() };
                if (entries != null)
                {
                    foreach (var entry in entries)
                    {
                        if (entry == null || string.IsNullOrEmpty(entry.path)) continue;
                        file.entries.Add(entry);
                        if (file.entries.Count >= Capacity) break;
                    }
                }

                var temp = _path + TempSuffix;
                File.WriteAllText(temp, JsonUtility.ToJson(file, true), new UTF8Encoding(false));

                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Recent] 写入最近列表失败: " + e.Message);
                return false;
            }
        }

        public void Clear()
        {
            try
            {
                if (File.Exists(_path)) File.Delete(_path);
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Recent] 清空最近列表失败: " + e.Message);
            }
        }

        // ==================== 纯逻辑（单测覆盖） ====================

        /// <summary>把某个路径置顶：先去重再插到头部，超出容量从尾部截。</summary>
        public static void Touch(List<RecentEntry> entries, string path, string title, long nowTicks)
        {
            if (entries == null || string.IsNullOrEmpty(path)) return;

            var existing = Find(entries, path);
            var entry = existing ?? new RecentEntry { path = path };

            entry.title = string.IsNullOrEmpty(title) ? Path.GetFileName(path) : title;
            entry.openedAtUtcTicks = nowTicks;

            entries.RemoveAll(e => e == null || string.IsNullOrEmpty(e.path));
            entries.Remove(entry);
            entries.Insert(0, entry);

            if (entries.Count > Capacity) entries.RemoveRange(Capacity, entries.Count - Capacity);
        }

        /// <summary>更新阅读进度（0–1）；不在列表里就忽略。</summary>
        public static void SetProgress(List<RecentEntry> entries, string path, float progress)
        {
            var entry = Find(entries, path);
            if (entry != null) entry.progress = progress < 0f ? 0f : progress > 1f ? 1f : progress;
        }

        /// <summary>
        /// 把一条记录从列表里去掉（只删记录，不碰磁盘上的文件）。
        /// 返回是否真的删掉了一条 —— 已开标签的路径不会出现在列表里，重复点要能安全地什么都不做。
        /// </summary>
        public static bool Forget(List<RecentEntry> entries, string path)
        {
            if (entries == null || string.IsNullOrEmpty(path)) return false;

            return entries.RemoveAll(e =>
                e != null && string.Equals(e.path, path, StringComparison.OrdinalIgnoreCase)) > 0;
        }

        /// <summary>路径比较统一忽略大小写（Windows 习惯；Linux 上宁可多留一条也不错删）。</summary>
        public static RecentEntry Find(List<RecentEntry> entries, string path)
        {
            if (entries == null || string.IsNullOrEmpty(path)) return null;

            foreach (var entry in entries)
                if (entry != null && string.Equals(entry.path, path, StringComparison.OrdinalIgnoreCase))
                    return entry;

            return null;
        }

        /// <summary>把条目变成侧栏上的一行说明：名称 · 时间 · 进度。</summary>
        public static string Describe(RecentEntry entry)
        {
            if (entry == null) return string.Empty;

            var text = entry.title;
            if (entry.openedAtUtcTicks > 0)
            {
                try
                {
                    var local = new DateTime(entry.openedAtUtcTicks, DateTimeKind.Utc).ToLocalTime();
                    text += " · " + local.ToString("MM-dd HH:mm");
                }
                catch { /* ticks 异常就当没有时间 */ }
            }

            if (entry.progress > 0.001f) text += $" · {Math.Round(entry.progress * 100)}%";
            return text;
        }
    }
}
