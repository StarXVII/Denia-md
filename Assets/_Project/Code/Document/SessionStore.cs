using System;
using System.IO;
using System.Text;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Document
{
    /// <summary>
    /// 一次会话的快照：窗口、布局、开了哪些文档、各自读到哪儿（T4-08）。
    /// 全部用 JsonUtility 能直接序列化的字段，不写自定义解析。
    /// </summary>
    [Serializable]
    public sealed class SessionRecord
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;

        // ---- 窗口 ----
        /// <summary>窗口是否最大化时不记 x/y 尺寸变化，只记 <see cref="maximized"/>。</summary>
        public bool maximized;
        public int windowX;
        public int windowY;
        public int windowWidth;
        public int windowHeight;

        // ---- 布局 ----
        public float leftBarWidth;
        /// <summary>0=阅读 1=编辑 2=分栏。</summary>
        public int mode;
        public float zoom = 1f;

        // ---- 文档 ----
        public string[] paths = Array.Empty<string>();
        public float[] scrolls = Array.Empty<float>();
        public int activeIndex;

        public long savedAtUtcTicks;
    }

    /// <summary>
    /// 会话仓库：<c>{ConfigDir}/session.json</c>。
    /// 写盘频率比草稿高（切标签、关窗口、每 5s 一次），所以失败只告警不打断。
    /// </summary>
    public sealed class SessionStore
    {
        private const string TempSuffix = ".tmp";

        private readonly string _path;

        public SessionStore(string configDir)
        {
            if (string.IsNullOrEmpty(configDir)) throw new ArgumentNullException(nameof(configDir));
            _path = Path.Combine(configDir, StorageLayout.SessionFile);
        }

        public string Path_ => _path;

        public SessionRecord Load()
        {
            try
            {
                if (!File.Exists(_path)) return null;

                var json = File.ReadAllText(_path, new UTF8Encoding(false));
                if (string.IsNullOrWhiteSpace(json)) return null;

                var record = JsonUtility.FromJson<SessionRecord>(json);
                if (record == null) return null;

                // 版本对不上就当没有会话：会话丢了大不了重开，读错了反而会整出怪状态
                if (record.version != SessionRecord.CurrentVersion) return null;

                record.paths = record.paths ?? Array.Empty<string>();
                record.scrolls = record.scrolls ?? Array.Empty<float>();
                return record;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Session] 读取会话失败，按无会话处理: " + e.Message);
                return null;
            }
        }

        public bool Save(SessionRecord record)
        {
            if (record == null) return false;

            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                record.version = SessionRecord.CurrentVersion;
                record.savedAtUtcTicks = DateTime.UtcNow.Ticks;

                var temp = _path + TempSuffix;
                File.WriteAllText(temp, JsonUtility.ToJson(record, true), new UTF8Encoding(false));

                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Session] 写入会话失败: " + e.Message);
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
                SecureLog.Warn("[Session] 清除会话失败: " + e.Message);
            }
        }

        /// <summary>窗口矩形是否还落在某块屏幕里（拔掉副屏后不能把窗口恢复到看不见的地方）。</summary>
        public static bool IsOnScreen(int x, int y, int width, int height,
            int screenCount, Func<int, (int x, int y, int w, int h)> screenAt)
        {
            if (width <= 0 || height <= 0) return false;

            // 至少要有 80×40 的面积落在某块屏幕内，否则视为不可见
            const int minVisibleW = 80;
            const int minVisibleH = 40;

            for (var i = 0; i < screenCount; i++)
            {
                var (sx, sy, sw, sh) = screenAt(i);
                var overlapW = Math.Min(x + width, sx + sw) - Math.Max(x, sx);
                var overlapH = Math.Min(y + height, sy + sh) - Math.Max(y, sy);
                if (overlapW >= minVisibleW && overlapH >= minVisibleH) return true;
            }

            return false;
        }
    }
}
