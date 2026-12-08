using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DeniaMd.Core
{
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warn = 2,
        Error = 3,
    }

    /// <summary>
    /// 脱敏日志。写入文件前一律过 <see cref="Redactor"/>。
    /// 与 <see cref="Debug"/> 分离：Unity 控制台日志由 AppBootstrap 钩子捕获后转存，
    /// 避免同一行写两次。
    /// </summary>
    public static class SecureLog
    {
        private static readonly object Gate = new object();
        private static readonly List<string> KnownSecrets = new List<string>();

        private static string _logDir;
        private static string _logPath;
        private static LogLevel _minLevel = LogLevel.Info;
        private static long _maxBytesPerFile = 2L * 1024 * 1024;
        private static int _maxRollingFiles = 5;
        private static bool _echoToConsole = true;

        public static bool IsInitialized { get; private set; }

        /// <summary>本线程是否正处于「回显到控制台」阶段，供日志捕获钩子去重。</summary>
        [ThreadStatic] private static bool _suppressed;

        public static bool IsSuppressed => _suppressed;

        public static string LogFilePath => _logPath;

        public static void Initialize(string logDir, LogLevel minLevel = LogLevel.Info, bool echoToConsole = true)
        {
            lock (Gate)
            {
                _logDir = logDir;
                _minLevel = minLevel;
                _echoToConsole = echoToConsole;

                try
                {
                    Directory.CreateDirectory(logDir);
                    _logPath = Path.Combine(logDir, "denia-md.log");
                }
                catch (Exception e)
                {
                    _logPath = null;
                    UnityEngine.Debug.LogError("[SecureLog] 日志目录不可写: " + e.Message);
                }

                IsInitialized = true;
            }
        }

        /// <summary>登记一个运行期已知的密钥，之后所有日志都会精确擦除它。</summary>
        public static void RegisterSecret(string secret)
        {
            if (string.IsNullOrEmpty(secret) || secret.Length < 6) return;
            lock (Gate)
            {
                if (!KnownSecrets.Contains(secret)) KnownSecrets.Add(secret);
            }
        }

        public static void ClearSecrets()
        {
            lock (Gate) KnownSecrets.Clear();
        }

        public static void Verbose(string message) => Write(LogLevel.Debug, message, null);
        public static void Info(string message) => Write(LogLevel.Info, message, null);
        public static void Warn(string message) => Write(LogLevel.Warn, message, null);
        public static void Error(string message) => Write(LogLevel.Error, message, null);

        public static void Error(string message, Exception exception) => Write(LogLevel.Error, message, exception);

        /// <summary>捕获 Unity 控制台日志时使用，保留原始级别与堆栈。</summary>
        public static void WriteRaw(LogLevel level, string message, string stackTrace)
        {
            if (string.IsNullOrEmpty(message)) return;
            var body = string.IsNullOrEmpty(stackTrace) ? message : message + Environment.NewLine + stackTrace;
            Write(level, body, null, alreadyFormatted: true);
        }

        private static void Write(LogLevel level, string message, Exception exception, bool alreadyFormatted = false)
        {
            if (level < _minLevel) return;

            string line;
            lock (Gate)
            {
                var text = alreadyFormatted
                    ? message
                    : exception == null ? message : message + Environment.NewLine + exception;

                text = Redactor.Redact(text, KnownSecrets);

                line = string.Format("{0:yyyy-MM-dd HH:mm:ss.fff} [{1,-5}] {2}",
                    DateTime.Now, level.ToString().ToUpperInvariant(), text);
            }

            if (_echoToConsole && level >= LogLevel.Warn)
            {
                _suppressed = true;
                try
                {
                    UnityEngine.Debug.unityLogger.Log(
                        level == LogLevel.Error ? UnityEngine.LogType.Error : UnityEngine.LogType.Warning, line);
                }
                finally
                {
                    _suppressed = false;
                }
            }

            AppendToFile(line);
        }

        private static void AppendToFile(string line)
        {
            var path = _logPath;
            if (string.IsNullOrEmpty(path)) return;

            try
            {
                lock (Gate)
                {
                    RollIfNeeded(path);
                    File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // 日志失败绝不能影响主流程
            }
        }

        private static void RollIfNeeded(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length < _maxBytesPerFile) return;

                var oldest = path + "." + _maxRollingFiles;
                if (File.Exists(oldest)) File.Delete(oldest);

                for (var i = _maxRollingFiles - 1; i >= 1; i--)
                {
                    var from = path + "." + i;
                    if (File.Exists(from)) File.Move(from, path + "." + (i + 1));
                }

                File.Move(path, path + ".1");
            }
            catch
            {
                // 轮转失败不影响写入
            }
        }

        /// <summary>测试与诊断用：读取当前日志文件内容（已脱敏）。</summary>
        public static string ReadAll()
        {
            var path = _logPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return string.Empty;
            try { return File.ReadAllText(path, Encoding.UTF8); }
            catch { return string.Empty; }
        }

        internal static void ResetForTests()
        {
            lock (Gate)
            {
                KnownSecrets.Clear();
                _logPath = null;
                _logDir = null;
                IsInitialized = false;
                _minLevel = LogLevel.Info;
            }
        }
    }
}
