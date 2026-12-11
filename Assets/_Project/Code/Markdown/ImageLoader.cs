using System;
using System.Collections.Generic;
using System.IO;
using DeniaMd.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace DeniaMd.Markdown
{
    /// <summary>
    /// 图片地址解析：把 Markdown 里的 src 换算成可加载的绝对位置。
    /// <para>
    /// 纯函数，方便单测 —— 图片加载本身要碰 IO 与网络，不好测。
    /// </para>
    /// </summary>
    public static class ImageSource
    {
        /// <summary>
        /// 解析结果。<see cref="IsRemote"/> 为真时走网络，否则走本地文件。
        /// 解析不出来（空、协议不支持）返回 null。
        /// </summary>
        public sealed class Resolved
        {
            public string Url;
            public bool IsRemote;
            public string DisplayPath;
        }

        /// <summary>
        /// 支持 http/https、file://、绝对路径、以及相对文档目录的路径。
        /// <paramref name="baseDirectory"/> 是当前文档所在目录（可为空）。
        /// </summary>
        public static Resolved Resolve(string src, string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(src)) return null;

            src = src.Trim().Trim('"', '\'');

            // 网络图片
            if (src.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return new Resolved { Url = src, IsRemote = true, DisplayPath = src };
            }

            // 其它协议（data:、ftp:、mailto: 等）不支持，交给兜底占位。
            // 注意别把 Windows 盘符当成协议：C://... 的冒号在下标 1，协议至少要两个字符。
            var colon = src.IndexOf(':');
            if (colon > 1)
            {
                var scheme = src.Substring(0, colon);
                if (!scheme.Equals("file", StringComparison.OrdinalIgnoreCase)) return null;
            }

            string path;
            if (src.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                try { path = new Uri(src).LocalPath; }
                catch { return null; }
            }
            else if (Path.IsPathRooted(src))
            {
                path = src;
            }
            else
            {
                if (string.IsNullOrEmpty(baseDirectory)) return null;
                path = Path.GetFullPath(Path.Combine(baseDirectory, src));
            }

            return new Resolved
            {
                Url = ToFileUri(path),
                IsRemote = false,
                DisplayPath = path,
            };
        }

        /// <summary>Windows 路径转 file:// URI；已经合法的 URI 原样返回。</summary>
        public static string ToFileUri(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) return path;

            try { return new Uri(Path.GetFullPath(path)).AbsoluteUri; }
            catch { return path; }
        }
    }

    /// <summary>
    /// 图片加载：本地与网络统一走 UnityWebRequest，结果按 URL 缓存。
    /// 刻意不做同步加载 —— 一张大图会卡住整帧。
    /// </summary>
    public static class ImageLoader
    {
        /// <summary>加载成功的纹理，按最终 URL 缓存。</summary>
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        /// <summary>已失败过的 URL，避免每次重渲染都重试一遍。</summary>
        private static readonly HashSet<string> Failed = new HashSet<string>();

        public static bool IsCached(string url) => url != null && Cache.ContainsKey(url);

        public static bool HasFailed(string url) => url != null && Failed.Contains(url);

        public static Texture2D GetCached(string url) =>
            url != null && Cache.TryGetValue(url, out var tex) ? tex : null;

        /// <summary>
        /// 异步加载。<paramref name="onLoaded"/> 一定在主线程回调。
        /// 已经缓存则同步回调，调用方不用区分两条路径。
        /// </summary>
        public static void Load(string url, Action<Texture2D> onLoaded, Action<string> onFailed = null)
        {
            if (string.IsNullOrEmpty(url)) { onFailed?.Invoke("空地址"); return; }

            if (Cache.TryGetValue(url, out var cached))
            {
                onLoaded?.Invoke(cached);
                return;
            }

            if (Failed.Contains(url))
            {
                onFailed?.Invoke("此前已加载失败");
                return;
            }

            var request = UnityWebRequestTexture.GetTexture(url, nonReadable: true);
            request.timeout = 10;

            var op = request.SendWebRequest();
            op.completed += _ =>
            {
                try
                {
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Failed.Add(url);
                        SecureLog.Warn($"[Image] 加载失败 {url}: {request.error}");
                        onFailed?.Invoke(request.error ?? "加载失败");
                        return;
                    }

                    var texture = DownloadHandlerTexture.GetContent(request);
                    if (texture == null)
                    {
                        Failed.Add(url);
                        onFailed?.Invoke("纹理为空");
                        return;
                    }

                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    Cache[url] = texture;
                    onLoaded?.Invoke(texture);
                }
                catch (Exception e)
                {
                    Failed.Add(url);
                    SecureLog.Warn($"[Image] 解码失败 {url}: {e.Message}");
                    onFailed?.Invoke(e.Message);
                }
                finally
                {
                    request.Dispose();
                }
            };
        }

        /// <summary>清空缓存（换文档/换皮肤时释放纹理）。</summary>
        public static void Clear()
        {
            foreach (var tex in Cache.Values)
                if (tex != null) UnityEngine.Object.Destroy(tex);

            Cache.Clear();
            Failed.Clear();
        }
    }
}
