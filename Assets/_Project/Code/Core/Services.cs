using System;

namespace DeniaMd.Core
{
    /// <summary>
    /// 极简服务定位器。刻意不引入 DI 框架：
    /// 本项目模块数有限，构造函数注入 + 这里做启动期装配已经够用。
    /// </summary>
    public static class Services
    {
        private static IStoragePaths _storage;

        /// <summary>存储路径。未注册时回退到 <see cref="UnityEngine.Application.persistentDataPath"/>。</summary>
        public static IStoragePaths Storage
        {
            get
            {
                if (_storage == null)
                    throw new InvalidOperationException(
                        "IStoragePaths 未注册。Platform 模块应在 SubsystemRegistration 阶段调用 Services.RegisterStorage()。");
                return _storage;
            }
        }

        public static bool HasStorage => _storage != null;

        public static void RegisterStorage(IStoragePaths storage)
        {
            if (storage == null) throw new ArgumentNullException(nameof(storage));
            _storage = storage;
        }

        /// <summary>域重载 / 测试清理。</summary>
        public static void Reset()
        {
            _storage = null;
        }
    }
}
