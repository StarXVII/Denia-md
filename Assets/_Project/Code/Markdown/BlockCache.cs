using System.Collections.Generic;
using UnityEngine.UIElements;

namespace DeniaMd.Markdown
{
    /// <summary>
    /// 块级控件缓存：按「块源码 + 渲染选项」做键，命中就直接复用上次建好的元素。
    /// <para>
    /// 用 <see cref="TryTake"/> 而不是 TryGet —— 一个元素只能挂到一个父节点上，
    /// 取出来就从表里移除，避免同一实例在一棵树里出现两次。
    /// </para>
    /// </summary>
    public sealed class BlockCache
    {
        /// <summary>上限：超了整体丢弃，避免长文档切换几十次后内存只涨不降。</summary>
        public const int Capacity = 4000;

        private readonly Dictionary<string, VisualElement> _map = new Dictionary<string, VisualElement>();

        public int Count => _map.Count;
        public int Hits { get; private set; }
        public int Misses { get; private set; }

        public void ResetStats()
        {
            Hits = 0;
            Misses = 0;
        }

        public bool TryTake(string key, out VisualElement element)
        {
            if (key != null && _map.TryGetValue(key, out element))
            {
                _map.Remove(key);
                Hits++;
                return true;
            }

            element = null;
            Misses++;
            return false;
        }

        public void Put(string key, VisualElement element)
        {
            if (key == null || element == null) return;

            if (_map.Count >= Capacity) Clear();
            _map[key] = element;
        }

        public void Clear()
        {
            // 不销毁元素：它们可能还挂在当前可见的树上
            _map.Clear();
        }
    }
}
