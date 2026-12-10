using System;
using System.IO;
using System.Text;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Document
{
    /// <summary>草稿内容。<see cref="Text"/> 是完整正文，恢复时直接顶替编辑器内容。</summary>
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

        /// <summary>写入草稿时的 UTC ticks，用于判断草稿是否已过期。</summary>
        public long savedAtUtcTicks;
    }

    /// <summary>
    /// 自动保存草稿。放在缓存目录：崩溃/强杀后下次启动能捞回来。
    /// <para>
    /// 刻意不依赖 UI：草稿的写入时机、过期判断、损坏兜底都能单测。
    /// </para>
    /// </summary>
    public sealed class DraftStore
    {
        private const string DraftFileName = "draft.json";
        private const string TempSuffix = ".tmp";

        private readonly string _directory;
        private readonly string _path;

        public DraftStore(string directory)
        {
            _directory = directory ?? throw new ArgumentNullException(nameof(directory));
            _path = Path.Combine(_directory, DraftFileName);
        }

        /// <summary>草稿文件是否已存在。</summary>
        public bool Exists => File.Exists(_path);

        public string Path_ => _path;

        /// <summary>
        /// 写入草稿。先写临时文件再替换，避免写到一半被杀留下半截 JSON。
        /// </summary>
        public bool Save(DraftRecord record)
        {
            if (record == null) return false;

            try
            {
                Directory.CreateDirectory(_directory);
                record.savedAtUtcTicks = DateTime.UtcNow.Ticks;

                var json = JsonUtility.ToJson(record, true);
                var temp = _path + TempSuffix;

                File.WriteAllText(temp, json, new UTF8Encoding(false));

                // File.Replace 要求目标已存在；首次写入用 Move
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);

                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 写入草稿失败: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 读回草稿。文件不存在、JSON 损坏、正文为空都返回 null —— 草稿是尽力而为，
        /// 任何异常都不能挡住启动。
        /// </summary>
        public DraftRecord TryLoad()
        {
            try
            {
                if (!File.Exists(_path)) return null;

                var json = File.ReadAllText(_path, new UTF8Encoding(false));
                if (string.IsNullOrWhiteSpace(json)) return null;

                var record = JsonUtility.FromJson<DraftRecord>(json);
                if (record == null || string.IsNullOrEmpty(record.text)) return null;

                return record;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 读取草稿失败，已忽略: " + e.Message);
                return null;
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

        /// <summary>删除草稿（保存成功后调用）。</summary>
        public void Clear()
        {
            try
            {
                if (File.Exists(_path)) File.Delete(_path);
                var temp = _path + TempSuffix;
                if (File.Exists(temp)) File.Delete(temp);
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Draft] 删除草稿失败: " + e.Message);
            }
        }
    }
}
