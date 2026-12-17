using System;
using System.Collections.Generic;
using System.IO;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Theme
{
    /// <summary>
    /// 主题服务：持有当前令牌，皮肤切换时通知所有订阅者重绑。
    /// 热重载不用后台线程，而是由 UI 层定时调用 <see cref="CheckForChanges"/>
    /// （文件 mtime 变化才重新加载），避免线程回调碰 UI 的坑。
    /// </summary>
    public sealed class ThemeService
    {
        private readonly FontResolver _fonts;
        private readonly TextureResolver _textures;
        private DateTime _lastWriteUtc = DateTime.MinValue;
        private string _watchedPath;

        public ThemeService(FontResolver fonts = null, TextureResolver textures = null)
        {
            _fonts = fonts ?? ResourcesFontResolver.Instance;
            _textures = textures ?? ResourcesTextureResolver.Instance;
        }

        public SkinTokens Tokens { get; private set; } = SkinTokens.Default;
        public SkinManifest Manifest { get; private set; } = SkinManifest.CreateDefault();
        public string CurrentSkinId { get; private set; } = SkinLoader.DefaultSkinId;

        /// <summary>令牌变更。参数是新的令牌集合。</summary>
        public event Action<SkinTokens> Changed;

        /// <summary>皮肤文件被外部修改并已重载。</summary>
        public event Action<string> HotReloaded;

        public IReadOnlyList<SkinSource> AvailableSkins() => SkinLoader.List();

        public void Apply(string skinId)
        {
            CurrentSkinId = string.IsNullOrEmpty(skinId) ? SkinLoader.DefaultSkinId : skinId;

            Manifest = SkinLoader.Load(CurrentSkinId);
            var source = SkinLoader.Find(CurrentSkinId);

            // 压缩包皮肤自带贴图目录：先查目录再回退内置 Resources/Skins
            var resolver = _textures;
            if (source != null && !string.IsNullOrEmpty(source.AssetDir))
                resolver = new SkinTextureResolver(source.AssetDir, _textures ?? ResourcesTextureResolver.Instance);

            Tokens = SkinTokens.FromManifest(Manifest, _fonts, resolver);

            if (Tokens.Warnings.Length > 0)
                foreach (var w in Tokens.Warnings)
                    SecureLog.Warn("[Theme] " + w);

            _watchedPath = source?.FilePath;
            _lastWriteUtc = GetWriteTime(_watchedPath);

            Changed?.Invoke(Tokens);
        }

        /// <summary>用已构造好的令牌直接应用（测试与「AI 生成皮肤」预览用）。</summary>
        public void ApplyTokens(SkinTokens tokens, string skinId = null)
        {
            if (tokens == null) return;
            Tokens = tokens;
            if (!string.IsNullOrEmpty(skinId)) CurrentSkinId = skinId;
            Changed?.Invoke(Tokens);
        }

        /// <summary>
        /// 检查当前皮肤文件是否被改过，改过则重载。由 UI 层每秒调用一次。
        /// 返回是否发生了重载。
        /// </summary>
        public bool CheckForChanges()
        {
            if (string.IsNullOrEmpty(_watchedPath)) return false;

            var writeTime = GetWriteTime(_watchedPath);
            if (writeTime == DateTime.MinValue || writeTime <= _lastWriteUtc) return false;

            _lastWriteUtc = writeTime;

            var previous = CurrentSkinId;
            Apply(previous);

            SecureLog.Info($"[Theme] 皮肤已热重载: {previous}");
            HotReloaded?.Invoke(previous);
            return true;
        }

        private static DateTime GetWriteTime(string path)
        {
            if (string.IsNullOrEmpty(path)) return DateTime.MinValue;
            try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; }
            catch { return DateTime.MinValue; }
        }
    }
}
