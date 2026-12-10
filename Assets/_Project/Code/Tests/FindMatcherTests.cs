using System.Collections.Generic;
using DeniaMd.EditorUI;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>查找匹配的纯逻辑用例：不依赖 UI，覆盖边界与绕回。</summary>
    public sealed class FindMatcherTests
    {
        [Test]
        public void FindAll_空查询返回空()
        {
            Assert.AreEqual(0, FindMatcher.FindAll("abc", "").Count);
            Assert.AreEqual(0, FindMatcher.FindAll("abc", null).Count);
            Assert.AreEqual(0, FindMatcher.FindAll("", "a").Count);
        }

        [Test]
        public void FindAll_默认忽略大小写()
        {
            var hits = FindMatcher.FindAll("Denia denia DENIA", "denia");
            Assert.AreEqual(3, hits.Count);
            CollectionAssert.AreEqual(new[] { 0, 6, 12 }, hits);
        }

        [Test]
        public void FindAll_可切换为大小写敏感()
        {
            var hits = FindMatcher.FindAll("Denia denia DENIA", "denia", caseSensitive: true);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(6, hits[0]);
        }

        [Test]
        public void FindAll_不重叠()
        {
            // "aa" 在 "aaaa" 里算 2 处（0 和 2），不是 3 处
            var hits = FindMatcher.FindAll("aaaa", "aa");
            Assert.AreEqual(2, hits.Count);
            CollectionAssert.AreEqual(new[] { 0, 2 }, hits);
        }

        [Test]
        public void FindAll_中文()
        {
            var hits = FindMatcher.FindAll("我的我的我的", "我的");
            Assert.AreEqual(3, hits.Count);
            CollectionAssert.AreEqual(new[] { 0, 2, 4 }, hits);
        }

        [Test]
        public void Navigate_向后绕回()
        {
            var hits = new List<int> { 0, 6, 12 };
            Assert.AreEqual(6, FindMatcher.Navigate(hits, 0, +1));
            Assert.AreEqual(12, FindMatcher.Navigate(hits, 6, +1));
            Assert.AreEqual(0, FindMatcher.Navigate(hits, 12, +1), "最后一个再往后应绕回第一个");
        }

        [Test]
        public void Navigate_向前绕回()
        {
            var hits = new List<int> { 0, 6, 12 };
            Assert.AreEqual(6, FindMatcher.Navigate(hits, 12, -1));
            Assert.AreEqual(0, FindMatcher.Navigate(hits, 6, -1));
            Assert.AreEqual(12, FindMatcher.Navigate(hits, 0, -1), "第一个再往前应绕回最后一个");
        }

        [Test]
        public void Navigate_无当前项时从头开始()
        {
            var hits = new List<int> { 3, 9 };
            Assert.AreEqual(3, FindMatcher.Navigate(hits, -1, +1));
            Assert.AreEqual(9, FindMatcher.Navigate(hits, -1, -1));
        }

        [Test]
        public void Navigate_空列表返回负一()
        {
            Assert.AreEqual(-1, FindMatcher.Navigate(new List<int>(), 0, +1));
            Assert.AreEqual(-1, FindMatcher.Navigate(null, 0, +1));
        }

        [Test]
        public void Navigate_光标不在命中上时找最近的一个()
        {
            var hits = new List<int> { 0, 10, 20 };
            Assert.AreEqual(10, FindMatcher.Navigate(hits, 5, +1));
            Assert.AreEqual(0, FindMatcher.Navigate(hits, 5, -1));
            Assert.AreEqual(0, FindMatcher.Navigate(hits, 99, +1), "超出末尾应绕回第一个");
        }

        [Test]
        public void IndexOf_给出1基序号()
        {
            var hits = new List<int> { 0, 6, 12 };
            Assert.AreEqual(1, FindMatcher.IndexOf(hits, 0));
            Assert.AreEqual(3, FindMatcher.IndexOf(hits, 12));
            Assert.AreEqual(0, FindMatcher.IndexOf(hits, 7), "不在命中上返回 0");
        }

        [Test]
        public void ReplaceAll_从后往前替换不顶偏下标()
        {
            Assert.AreEqual("X X X", FindMatcher.ReplaceAll("a a a", "a", "X"));
            Assert.AreEqual("bb", FindMatcher.ReplaceAll("aa", "a", "b"));
        }

        [Test]
        public void ReplaceAll_替换串更长也不出错()
        {
            Assert.AreEqual("[a] [a]", FindMatcher.ReplaceAll("a a", "a", "[a]"));
        }

        [Test]
        public void ReplaceAll_空查询原样返回()
        {
            Assert.AreEqual("abc", FindMatcher.ReplaceAll("abc", "", "X"));
            Assert.AreEqual("abc", FindMatcher.ReplaceAll("abc", "z", "X"));
        }

        [Test]
        public void ReplaceAll_删除用空串()
        {
            Assert.AreEqual("ac", FindMatcher.ReplaceAll("abc", "b", ""));
        }
    }
}
