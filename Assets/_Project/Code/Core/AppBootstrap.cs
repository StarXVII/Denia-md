using System;
using UnityEngine;

namespace DeniaMd.Core
{
    /// <summary>
    /// 应用启动入口。职责只有三件事：
    /// 1) 初始化日志（含脱敏）
    /// 2) 挂全局异常/日志捕获
    /// 3) 把启动信息落到日志里，方便用户反馈问题时直接给日志
    /// 刻意保持极薄——业务装配交给各模块自己的 Bootstrap。
    /// </summary>
    public static class AppBootstrap
    {
        private static bool _initialized;

        public static bool IsInitialized => _initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            Initialize();
        }

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            if (!Services.HasStorage)
            {
                Debug.LogError("[Bootstrap] IStoragePaths 未注册，日志将只输出到控制台。");
                return;
            }

            var storage = Services.Storage;
            storage.EnsureCreated();

            SecureLog.Initialize(storage.LogsDir);
            Application.logMessageReceivedThreaded += OnUnityLog;

            SecureLog.Info($"===== {AppInfo.ProductName} {AppInfo.Version} 启动 =====");
            SecureLog.Info($"平台={Application.platform} 版本={Application.version} Unity={Application.unityVersion}");
            SecureLog.Info($"配置目录={storage.ConfigDir}");
            SecureLog.Info($"日志文件={SecureLog.LogFilePath}");
            SecureLog.Info($"设备={SystemInfo.deviceModel} / {SystemInfo.operatingSystem}");
        }

        private static void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            // 防止 SecureLog 回显到控制台时再次进入这里造成递归
            if (SecureLog.IsSuppressed) return;

            var level = type switch
            {
                LogType.Error or LogType.Exception or LogType.Assert => LogLevel.Error,
                LogType.Warning => LogLevel.Warn,
                _ => LogLevel.Info,
            };

            SecureLog.WriteRaw(level, condition, type == LogType.Log ? null : stackTrace);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _initialized = false;
        }
    }
}
