using System.IO;
using System.Threading;
using DeniaMd.Platform;

namespace DeniaMd.Document
{
    /// <summary>
    /// 一个打开的文档标签。文本、路径、编码、撤销栈都在 <see cref="Model"/> 里，
    /// 这里只额外记住「切走时看到哪儿」，以及磁盘上那层「是否被别人改过」。
    /// </summary>
    public sealed class DocumentTab
    {
        public readonly EditorModel Model = new EditorModel();

        /// <summary>切标签前记录的滚动位置，切回来时恢复。</summary>
        public float ScrollY;

        /// <summary>
        /// 桌面端文档源（watcher 挂在它身上）。未保存过的新文档、草稿恢复出来的空路径都是 null。
        /// </summary>
        public IDocumentSource Source;

        /// <summary>
        /// epub 解包后的图片目录。非空时预览以它为 BaseDirectory 解析相对路径；
        /// 普通文档为 null（用文件所在目录）。
        /// </summary>
        public string AssetDirectory;

        /// <summary>
        /// 载入 / 保存那一刻的磁盘指纹（mtime + 长度）。
        /// watcher 偶发丢事件（macOS FSEvents、Linux inotify 上限），窗口获焦时用它兜底。
        /// </summary>
        public long DiskStamp;

        private int _external;

        public string Path => Model.FilePath;

        public bool IsDirty => Model.IsDirty;

        /// <summary>侧栏与标题栏显示的名字。</summary>
        public string Title
        {
            get
            {
                if (string.IsNullOrEmpty(Model.FilePath)) return "未命名";
                var name = System.IO.Path.GetFileName(Model.FilePath);
                return string.IsNullOrEmpty(name) ? Model.FilePath : name;
            }
        }

        /// <summary>同一文件用同一个标签，路径比较忽略大小写（Windows/Linux 习惯不同，统一忽略）。</summary>
        public bool Matches(string path)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(Model.FilePath)) return false;
            return string.Equals(
                System.IO.Path.GetFullPath(path),
                System.IO.Path.GetFullPath(Model.FilePath),
                System.StringComparison.OrdinalIgnoreCase);
        }

        // ==================== 外部变更 ====================

        /// <summary>
        /// 记一次「磁盘被改过」。watcher 回调在后台线程，这里只置位，
        /// UI 一律等主线程轮询时再动 —— 跨线程碰 VisualElement 会直接把程序搞崩。
        /// </summary>
        public void NoteExternalChange() => Interlocked.Increment(ref _external);

        /// <summary>主线程取用：有过外部变更就返回 true 并清零。</summary>
        public bool TakeExternalChange() => Interlocked.Exchange(ref _external, 0) > 0;

        /// <summary>重新绑定文档源，顺带记下当前磁盘指纹。</summary>
        public void BindSource(IDocumentSource source)
        {
            Source = source;
            DiskStamp = StampOf(source?.LocalPath);
        }

        /// <summary>保存后调用：把指纹对齐到刚写下去的版本，免得被自己触发的 watcher 当成外部修改。</summary>
        public void MarkSavedToDisk() => DiskStamp = StampOf(Path);

        /// <summary>磁盘指纹：mtime ticks 混上文件长度。读不到文件返回 0。</summary>
        public static long StampOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;

            try
            {
                var info = new FileInfo(path);
                return info.Exists ? info.LastWriteTimeUtc.Ticks * 31 + info.Length : 0;
            }
            catch
            {
                return 0;
            }
        }
    }
}
