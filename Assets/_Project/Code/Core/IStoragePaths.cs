using System;

namespace DeniaMd.Core
{
    /// <summary>
    /// 应用级存储目录。按平台显式解析，<b>不使用</b> <see cref="Environment.SpecialFolder"/>——
    /// Mono 在 macOS 上对 ApplicationData 的映射与预期不一致，会踩坑。
    /// </summary>
    public interface IStoragePaths
    {
        /// <summary>配置与用户数据（settings.json / session.json / skins/）。</summary>
        string ConfigDir { get; }

        /// <summary>可丢弃的缓存（渲染缓存、缩略图）。</summary>
        string CacheDir { get; }

        /// <summary>日志目录。</summary>
        string LogsDir { get; }

        /// <summary>皮肤目录（ConfigDir/skins）。</summary>
        string SkinsDir { get; }

        /// <summary>确保上述目录存在。</summary>
        void EnsureCreated();
    }

    /// <summary>目录布局常量，跨平台一致。</summary>
    public static class StorageLayout
    {
        /// <summary>所有平台统一使用的目录名（即产品名）。</summary>
        public const string AppFolderName = "Denia-md";

        public const string SettingsFile = "settings.json";
        public const string SessionFile = "session.json";
        public const string RecentFile = "recent.json";
        public const string SkinsFolder = "skins";
        public const string LogsFolder = "logs";
    }
}
