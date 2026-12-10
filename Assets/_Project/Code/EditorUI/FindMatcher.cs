using System;
using System.Collections.Generic;

namespace DeniaMd.EditorUI
{
    /// <summary>
    /// 查找匹配的纯逻辑：不碰 UI，方便单测。
    /// 约定：非重叠匹配、支持大小写开关、导航到头会绕回。
    /// </summary>
    public static class FindMatcher
    {
        /// <summary>返回所有匹配的起始下标（升序、非重叠）。查询为空时返回空列表。</summary>
        public static List<int> FindAll(string text, string query, bool caseSensitive = false)
        {
            var hits = new List<int>();
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return hits;
            if (query.Length > text.Length) return hits;

            var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            var index = 0;
            while (index <= text.Length - query.Length)
            {
                var found = text.IndexOf(query, index, comparison);
                if (found < 0) break;

                hits.Add(found);
                // 从匹配串之后继续，避免重叠命中（"aa" 在 "aaa" 里算 1 处而不是 2 处）
                index = found + query.Length;
            }

            return hits;
        }

        /// <summary>
        /// 在命中列表里找「下一个/上一个」。<paramref name="from"/> 是当前匹配的起始位置；
        /// 传 -1 表示还没有当前项（从头开始）。到头会绕回，保证返回的永远是有效下标。
        /// </summary>
        public static int Navigate(IReadOnlyList<int> hits, int from, int direction)
        {
            if (hits == null || hits.Count == 0) return -1;

            if (from < 0) return direction >= 0 ? hits[0] : hits[hits.Count - 1];

            // 定位当前项（IReadOnlyList 没有 IndexOf，手写一遍）
            var current = -1;
            for (var i = 0; i < hits.Count; i++)
            {
                if (hits[i] != from) continue;
                current = i;
                break;
            }

            if (current < 0)
            {
                // 当前光标不在某个命中上：找第一个大于 from 的
                if (direction >= 0)
                {
                    foreach (var hit in hits)
                        if (hit > from) return hit;
                    return hits[0];
                }

                for (var i = hits.Count - 1; i >= 0; i--)
                    if (hits[i] < from) return hits[i];
                return hits[hits.Count - 1];
            }

            var next = current + (direction >= 0 ? 1 : -1);
            if (next >= hits.Count) next = 0;
            if (next < 0) next = hits.Count - 1;
            return hits[next];
        }

        /// <summary>命中序号（1 基）用于显示「3 / 12」；不在命中上时返回 0。</summary>
        public static int IndexOf(IReadOnlyList<int> hits, int position)
        {
            if (hits == null) return 0;
            for (var i = 0; i < hits.Count; i++)
                if (hits[i] == position) return i + 1;
            return 0;
        }

        /// <summary>
        /// 全部替换。从后往前替换，避免前面的替换把后面的下标顶偏。
        /// </summary>
        public static string ReplaceAll(string text, string query, string replacement,
            bool caseSensitive = false)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return text;

            var hits = FindAll(text, query, caseSensitive);
            if (hits.Count == 0) return text;

            var sb = new System.Text.StringBuilder(text);
            for (var i = hits.Count - 1; i >= 0; i--)
            {
                sb.Remove(hits[i], query.Length);
                sb.Insert(hits[i], replacement ?? string.Empty);
            }

            return sb.ToString();
        }
    }
}
