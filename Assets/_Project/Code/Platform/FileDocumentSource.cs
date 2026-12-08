using System;
using System.IO;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 桌面端文档源：基于本地文件路径 + FileSystemWatcher。
    /// </summary>
    public sealed class FileDocumentSource : IDocumentSource
    {
        private readonly string _path;
        private FileSystemWatcher _watcher;
        private bool _disposed;

        public FileDocumentSource(string path, bool watch = true)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("路径不能为空", nameof(path));

            _path = Path.GetFullPath(path);
            DisplayName = Path.GetFileName(_path);
            CanWrite = true;

            if (watch) TryStartWatcher();
        }

        public string DisplayName { get; }
        public string LocalPath => _path;
        public bool CanWrite { get; }
        public bool Exists => File.Exists(_path);

        public event Action<DocumentChangeKind> Changed;

        /// <summary>最近一次写入时间，供上层做「外部是否真的改过」的二次判定。</summary>
        public DateTime LastWriteTimeUtc
        {
            get
            {
                try { return File.GetLastWriteTimeUtc(_path); }
                catch { return DateTime.MinValue; }
            }
        }

        public Stream OpenRead()
        {
            ThrowIfDisposed();
            // FileShare.ReadWrite：别的编辑器开着这个文件时我们仍能读
            return new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        }

        public Stream OpenWrite()
        {
            ThrowIfDisposed();
            if (!CanWrite) throw new InvalidOperationException("该文档源不可写: " + _path);

            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            return new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.None);
        }

        private void TryStartWatcher()
        {
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

                _watcher = new FileSystemWatcher(dir, DisplayName)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    EnableRaisingEvents = true,
                };

                _watcher.Changed += OnChanged;
                _watcher.Deleted += OnDeleted;
                _watcher.Renamed += OnDeleted;
            }
            catch (Exception)
            {
                // Linux 上 inotify watch 数量可能达上限；监听失败不能阻断打开文档
                _watcher = null;
            }
        }

        private void OnChanged(object sender, FileSystemEventArgs e)
        {
            Changed?.Invoke(DocumentChangeKind.ContentChanged);
        }

        private void OnDeleted(object sender, FileSystemEventArgs e)
        {
            Changed?.Invoke(DocumentChangeKind.Deleted);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FileDocumentSource));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_watcher != null)
            {
                try
                {
                    _watcher.EnableRaisingEvents = false;
                    _watcher.Changed -= OnChanged;
                    _watcher.Deleted -= OnDeleted;
                    _watcher.Renamed -= OnDeleted;
                    _watcher.Dispose();
                }
                catch { /* 释放失败无副作用 */ }
                _watcher = null;
            }
        }

        public override string ToString() => _path;
    }
}
