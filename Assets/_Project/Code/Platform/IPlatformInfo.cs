using System;

namespace DeniaMd.Platform
{
    public enum HostOs
    {
        Windows,
        MacOS,
        Linux,
        Android,
        IOS,
        Unknown,
    }

    /// <summary>
    /// 平台信息抽象。存在的唯一理由是<b>可测试</b>：
    /// 有了它，三端路径解析可以在任意一台机器上跑单元测试，而不用真去 mac/Linux 上验。
    /// </summary>
    public interface IPlatformInfo
    {
        HostOs Os { get; }

        /// <summary>当前用户主目录（Android/iOS 上为沙盒根）。</summary>
        string HomeDirectory { get; }

        /// <summary>读取环境变量，不存在返回 null。</summary>
        string GetEnvironmentVariable(string name);
    }
}
