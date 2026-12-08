using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 平台装配入口。<see cref="RuntimeInitializeLoadType.SubsystemRegistration"/> 早于
    /// <see cref="RuntimeInitializeLoadType.BeforeSceneLoad"/>，因此 Core 的 AppBootstrap
    /// 启动时 Services.Storage 一定已就绪。
    /// </summary>
    public static class PlatformBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            Services.Reset();

            var info = RuntimePlatformInfo.Instance;
            string sandbox = null;
            if (info.Os == HostOs.Android || info.Os == HostOs.IOS)
                sandbox = Application.persistentDataPath;

            Services.RegisterStorage(new StoragePaths(info, sandbox));
        }
    }
}
