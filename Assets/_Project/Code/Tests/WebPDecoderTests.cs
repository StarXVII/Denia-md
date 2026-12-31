using System;
using NUnit.Framework;
using UnityEngine;
using DeniaMd.Platform;

namespace DeniaMd.Tests
{
    public sealed class WebPDecoderTests
    {
        private const string ProbeBase64 = "UklGRjAAAABXRUJQVlA4TCMAAAAvA8AAABcgEEjaH3qN+RcQFPk/2vwHXwoEAsn7m0Qc0f+gAQA=";

        [Test]
        public void 原生库可用且自带样本解码通过()
        {
            Assert.IsTrue(WebPDecoder.IsSupported, "libwebp 应能加载，版本=" + WebPDecoder.VersionText);
        }

        [Test]
        public void 解码结果已翻成Unity自底向上行序_颜色通道正确()
        {
            var bytes = Convert.FromBase64String(ProbeBase64);
            Assert.IsTrue(WebPDecoder.DecodeForTexture(bytes, 0, out var w, out var h, out var rgba));
            Assert.AreEqual(4, w);
            Assert.AreEqual(4, h);
            Assert.AreEqual(4 * 4 * 4, rgba.Length);

            // LoadRawTextureData 的行 0 是贴图底部：原图左下角的绿色应落在 rgba[0] 位置
            Assert.AreEqual(0, rgba[0]);     // R
            Assert.AreEqual(255, rgba[1]);   // G
            Assert.AreEqual(0, rgba[2]);     // B

            // 贴图最上面一行（数组末尾）应是原图顶部的红色
            var topRow = (h - 1) * w * 4;
            Assert.AreEqual(255, rgba[topRow]);     // R
            Assert.AreEqual(0, rgba[topRow + 1]);   // G
            Assert.AreEqual(0, rgba[topRow + 2]);   // B
        }

        [Test]
        public void 带缩放解码尺寸比例正确且首尾行方向不反()
        {
            var bytes = Convert.FromBase64String(ProbeBase64);
            Assert.IsTrue(WebPDecoder.DecodeForTexture(bytes, 2, out var w, out var h, out var rgba));
            Assert.AreEqual(2, w);
            Assert.AreEqual(2, h);

            // 顶行红（缩放后左格是红+底部混入极少，但应偏红；直接看左上 R>150）
            var lastRow = (h - 1) * w * 4;
            Assert.Greater(rgba[lastRow], 150);
            // 左下格包含原左下绿点与下方蓝 → B 高
            Assert.Greater(rgba[2], 120);
        }

        [Test]
        public void 创建纹理并上传后读回颜色一致()
        {
            Assert.IsTrue(WebPDecoder.IsSupported);
            var bytes = Convert.FromBase64String(ProbeBase64);
            Assert.IsTrue(WebPDecoder.DecodeForTexture(bytes, 0, out var w, out var h, out var rgba));

            var tex = WebPDecoder.CreateTexture(w, h);
            try
            {
                WebPDecoder.Upload(tex, rgba);
                var bottomLeft = tex.GetPixel(0, 0);
                var topLeft = tex.GetPixel(0, 3);
                Assert.AreEqual(1f, bottomLeft.g, 0.01f, "左下应为绿");
                Assert.AreEqual(1f, topLeft.r, 0.01f, "左上应为红");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void 空字节流安全失败不抛异常()
        {
            Assert.IsFalse(WebPDecoder.DecodeForTexture(null, 512, out _, out _, out _));
            Assert.IsFalse(WebPDecoder.DecodeForTexture(Array.Empty<byte>(), 512, out _, out _, out _));
        }
    }
}
