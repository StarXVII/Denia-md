using System;

namespace DeniaMd.Core
{
    /// <summary>
    /// 输入性能探针：加 <c>-denia-perf</c> 启动时，每次文本变化都会记一行
    /// 「距上一次输入多久 / 我们的处理占多久 / 文档多大」。
    /// <para>
    /// 逐键延迟 ≈ gap（上一次输入到这一次输入的间隔）。手动按 4 字/秒逐字敲，
    /// gap 就近似等于「这一下按键被处理完花了多久」；它主要由 UI Toolkit 的
    /// <c>TextField</c> 自己决定（整篇重新排版 + 生成字形网格），我们的处理只有几毫秒。
    /// 留着这个开关，是为了以后换编辑器实现时能直接对比。
    /// </para>
    /// </summary>
    public static class PerfProbe
    {
        public static readonly bool Enabled = Array.Exists(
            Environment.GetCommandLineArgs(),
            a => string.Equals(a, "-denia-perf", StringComparison.OrdinalIgnoreCase));

        private static double _lastEditAt = -1;

        /// <summary>记一次输入：<paramref name="handlerMs"/> 是应用层处理耗时。</summary>
        public static void LogEdit(double handlerMs, int length)
        {
            if (!Enabled) return;

            var now = DateTime.UtcNow.TimeOfDay.TotalMilliseconds / 1000.0;
            var gap = _lastEditAt > 0 ? (now - _lastEditAt) * 1000.0 : -1;
            _lastEditAt = now;

            SecureLog.Info($"[Perf] 逐键间隔={gap:F0}ms 应用层处理={handlerMs:F1}ms 字符={length}");
        }

        /// <summary>记一次行号位置表重建（大文档里这是唯一可能拖慢输入的自家逻辑）。</summary>
        public static void LogRebuild(double ms, int lines)
        {
            if (!Enabled) return;
            SecureLog.Info($"[Perf] 行位置表重建={ms:F1}ms 行数={lines}");
        }
    }
}
