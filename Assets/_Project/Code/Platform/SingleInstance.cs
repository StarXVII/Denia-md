using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using DeniaMd.Core;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 单实例：第二个进程不建窗口，把要打开的文件转交给已在跑的那个，然后自己退出。
    /// <para>
    /// 用命名 Mutex 判断是否首个实例；转交用「临时文件 + 轮询」，
    /// 比引一套 IPC 简单，对「双击打开文档」这种低频操作足够。
    /// </para>
    /// </summary>
    public static class SingleInstance
    {
        private const string MutexName = "DeniaMd.SingleInstance.v1";
        private const string RequestFile = "open-request.txt";
        private const string TempSuffix = ".tmp";

        /// <summary>超过这个时间的请求视为陈旧（上一个进程崩溃留下的）。</summary>
        private static readonly TimeSpan RequestTtl = TimeSpan.FromSeconds(20);

        private static Mutex _mutex;
        private static string _requestPath;

        /// <summary>拿到互斥体返回 true，表示本进程是首个实例。</summary>
        public static bool TryAcquire(string cacheDirectory)
        {
            try
            {
                _requestPath = Path.Combine(cacheDirectory, RequestFile);
                SecureLog.Info("[Single] 转交路径 = " + _requestPath);

                _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
                SecureLog.Info($"[Single] 互斥体 createdNew={createdNew} pid={System.Diagnostics.Process.GetCurrentProcess().Id}");

                if (!createdNew)
                {
                    _mutex.Dispose();
                    _mutex = null;
                    return false;
                }

                // 上一轮崩溃可能留下陈旧请求，先清掉，免得一启动就莫名打开一堆文档
                TryDeleteRequest();
                return true;
            }
            catch (Exception e)
            {
                // 拿不到互斥体也照常启动，单实例只是体验优化
                SecureLog.Warn("[Single] 互斥体初始化失败，按多实例运行: " + e.Message);
                return true;
            }
        }

        /// <summary>把要打开的文件写给已在运行的实例。</summary>
        public static bool ForwardToRunning(IEnumerable<string> paths)
        {
            if (_requestPath == null) return false;

            try
            {
                var sb = new StringBuilder();
                foreach (var p in paths)
                {
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    sb.AppendLine(p);   // 一行一个，路径里不会有换行
                }

                if (sb.Length == 0) return false;

                Directory.CreateDirectory(Path.GetDirectoryName(_requestPath) ?? ".");

                var temp = _requestPath + TempSuffix;
                File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(_requestPath)) File.Replace(temp, _requestPath, null);
                else File.Move(temp, _requestPath);

                SecureLog.Info("[Single] 已转交给运行中的实例");
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Single] 转交失败: " + e.Message);
                return false;
            }
        }

        /// <summary>取走待打开的路径（取完即删）。没有就返回空数组。</summary>
        public static string[] TakeRequestedPaths()
        {
            if (_requestPath == null || !File.Exists(_requestPath)) return Array.Empty<string>();

            try
            {
                // 太旧的请求不处理：可能是上一个进程写到一半崩了
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_requestPath) > RequestTtl)
                {
                    TryDeleteRequest();
                    return Array.Empty<string>();
                }

                var lines = File.ReadAllLines(_requestPath, new UTF8Encoding(false));
                TryDeleteRequest();

                var paths = new List<string>();
                foreach (var line in lines)
                {
                    var p = line?.Trim();
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) paths.Add(p);
                }

                return paths.ToArray();
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Single] 读取转交请求失败: " + e.Message);
                TryDeleteRequest();
                return Array.Empty<string>();
            }
        }

        public static void Release()
        {
            try
            {
                if (_mutex == null) return;
                _mutex.ReleaseMutex();
                _mutex.Dispose();
                _mutex = null;
            }
            catch
            {
                // 退出阶段，失败无所谓
            }
        }

        private static void TryDeleteRequest()
        {
            try
            {
                if (_requestPath != null && File.Exists(_requestPath)) File.Delete(_requestPath);
                var temp = _requestPath + TempSuffix;
                if (File.Exists(temp)) File.Delete(temp);
            }
            catch
            {
                // 删不掉下次启动会被 TTL 挡掉
            }
        }
    }
}
