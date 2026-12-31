using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DeniaMd.Platform
{
    /// <summary>
    /// WebP 解码（调用 libwebp 原生库）。Unity 自带的 <c>ImageConversion.LoadImage</c> 只支持 PNG/JPG/EXR，
    /// 不读 WebP，所以立绘序列帧用 WebP 打包时要走这里。
    /// <para>
    /// 分两层：<see cref="DecodeForTexture"/> 只做字节流解码 + 缩放 + 行翻转，不碰 Unity 对象，
    /// 可以在后台线程并行调用；<see cref="CreateTexture"/> / <see cref="Upload"/> 必须在主线程调用。
    /// </para>
    /// </summary>
    public static class WebPDecoder
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private const string DllName = "libwebp-7";
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        private const string DllName = "libwebp";
#elif UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
        private const string DllName = "webp";
#else
        private const string DllName = "libwebp";
#endif

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "WebPDecodeRGBA")]
        private static extern IntPtr WebPDecodeRGBA(IntPtr data, UIntPtr dataSize, out int width, out int height);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "WebPFree")]
        private static extern void WebPFree(IntPtr ptr);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "WebPGetDecoderVersion")]
        private static extern int WebPGetDecoderVersion();

        /// <summary>一张 4×4 无损 WebP（上半红、下半蓝、左下角绿），用来探测原生库能否加载。</summary>
        private const string ProbeBase64 = "UklGRjAAAABXRUJQVlA4TCMAAAAvA8AAABcgEEjaH3qN+RcQFPk/2vwHXwoEAsn7m0Qc0f+gAQA=";

        private static int _supportChecked;      // 0=未测，1=可用，-1=不可用（库没放进来/架构不对）
        private static string _versionText = "";

        /// <summary>原生库是否可用；不可用时调用方走静态图/其它格式兜底，不让角色变空白。</summary>
        public static bool IsSupported
        {
            get
            {
                if (_supportChecked != 0) return _supportChecked > 0;

                try
                {
                    var bytes = Convert.FromBase64String(ProbeBase64);
                    if (DecodeRgba(bytes, out var w, out var h, out _) && w == 4 && h == 4)
                    {
                        var v = WebPGetDecoderVersion();
                        _versionText = $"{(v >> 16) & 0xFF}.{(v >> 8) & 0xFF}.{v & 0xFF}";
                        _supportChecked = 1;
                    }
                    else
                    {
                        _supportChecked = -1;
                    }
                }
                catch (Exception e)
                {
                    Core.SecureLog.Warn("[WebP] libwebp 不可用: " + e.GetType().FullName + " | " + e.ToString());
                    _supportChecked = -1;
                }

                return _supportChecked > 0;
            }
        }

        public static string VersionText => IsSupported ? _versionText : "unavailable";

        /// <summary>原生解码为自顶向下的 RGBA 字节（与 Unity 的 bottom-up 相反），后台线程可用。</summary>
        private static bool DecodeRgba(byte[] webp, out int width, out int height, out byte[] rgba)
        {
            width = height = 0;
            rgba = null;
            if (webp == null || webp.Length == 0) return false;

            GCHandle handle = GCHandle.Alloc(webp, GCHandleType.Pinned);
            IntPtr ptr = IntPtr.Zero;
            try
            {
                ptr = WebPDecodeRGBA(handle.AddrOfPinnedObject(), new UIntPtr((ulong)webp.Length),
                    out width, out height);
                if (ptr == IntPtr.Zero || width <= 0 || height <= 0) return false;

                var len = (long)width * height * 4L;
                if (len > int.MaxValue) return false;

                rgba = new byte[(int)len];
                Marshal.Copy(ptr, rgba, 0, rgba.Length);
                return true;
            }
            finally
            {
                if (ptr != IntPtr.Zero) WebPFree(ptr);
                handle.Free();
            }
        }

        /// <summary>
        /// 解码成 Unity <c>LoadRawTextureData</c> 可直接吃的 RGBA32（<b>自底向上</b>的行序），
        /// 高度超过 <paramref name="maxHeight"/> 时按面积均值（box filter）缩小——面积均值不会把细发丝/线条压出锯齿摩尔纹。
        /// 可在后台线程调用。
        /// </summary>
        public static bool DecodeForTexture(byte[] webp, int maxHeight, out int width, out int height, out byte[] bottomUpRgba)
        {
            width = height = 0;
            bottomUpRgba = null;

            if (!DecodeRgba(webp, out var srcW, out var srcH, out var src)) return false;

            var dstH = maxHeight > 0 && srcH > maxHeight ? maxHeight : srcH;
            var dstW = Math.Max(1, (int)Math.Round(srcW * (dstH / (float)srcH)));
            width = dstW;
            height = dstH;
            bottomUpRgba = new byte[dstW * dstH * 4];

            if (dstW == srcW && dstH == srcH)
            {
                // 不缩放：逐行从底部倒着拷过去，顺带完成上下翻转
                var stride = srcW * 4;
                for (var y = 0; y < srcH; y++)
                    Buffer.BlockCopy(src, y * stride, bottomUpRgba, (srcH - 1 - y) * stride, stride);
                return true;
            }

            var srcStride = srcW * 4;
            var dstStride = dstW * 4;
            // 预先算每列的源像素起止，行内直接用
            var xStart = new int[dstW];
            var xEnd = new int[dstW];
            for (var dx = 0; dx < dstW; dx++)
            {
                xStart[dx] = (int)((long)dx * srcW / dstW);
                xEnd[dx] = Math.Max(xStart[dx] + 1, (int)((long)(dx + 1) * srcW / dstW));
            }

            for (var dy = 0; dy < dstH; dy++)
            {
                var sy0 = (int)((long)dy * srcH / dstH);
                var sy1 = Math.Max(sy0 + 1, (int)((long)(dy + 1) * srcH / dstH));
                // dy 从顶部数；写到底部行号，所以落点在 dstH-1-dy
                var dstRow = (dstH - 1 - dy) * dstStride;

                for (var dx = 0; dx < dstW; dx++)
                {
                    var sx0 = xStart[dx];
                    var sx1 = xEnd[dx];
                    int r = 0, g = 0, b = 0, a = 0;
                    for (var sy = sy0; sy < sy1; sy++)
                    {
                        var rowBase = sy * srcStride;
                        for (var sx = sx0; sx < sx1; sx++)
                        {
                            var i = rowBase + sx * 4;
                            r += src[i];
                            g += src[i + 1];
                            b += src[i + 2];
                            a += src[i + 3];
                        }
                    }

                    var count = (sy1 - sy0) * (sx1 - sx0);
                    var o = dstRow + dx * 4;
                    bottomUpRgba[o] = (byte)(r / count);
                    bottomUpRgba[o + 1] = (byte)(g / count);
                    bottomUpRgba[o + 2] = (byte)(b / count);
                    bottomUpRgba[o + 3] = (byte)(a / count);
                }
            }

            return true;
        }

        /// <summary>在 Resources 里存成 .webp.bytes 时，Unity 的 TextAsset 名会保留 .webp，路径要带后缀。</summary>
        public static byte[] LoadWebPBytes(string resourcePathWithoutExtension)
        {
            var asset = Resources.Load<TextAsset>(resourcePathWithoutExtension + ".webp");
            return asset != null ? asset.bytes : null;
        }

        /// <summary>主线程：创建用于播放的可复用 RGBA32 纹理。</summary>
        public static Texture2D CreateTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "mm-webp-frame",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            return tex;
        }

        /// <summary>主线程：把后台解好的一帧灌进已有纹理（复用同一张，避免每帧 new 贴图）。</summary>
        public static void Upload(Texture2D tex, byte[] bottomUpRgba)
        {
            if (tex == null || bottomUpRgba == null) return;
            tex.LoadRawTextureData(bottomUpRgba);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }
    }
}
