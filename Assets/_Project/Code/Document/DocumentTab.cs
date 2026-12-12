using System.IO;

namespace DeniaMd.Document
{
    /// <summary>
    /// 一个打开的文档标签。文本、路径、编码、撤销栈都在 <see cref="Model"/> 里，
    /// 这里只额外记住「切走时看到哪儿」。
    /// </summary>
    public sealed class DocumentTab
    {
        public readonly EditorModel Model = new EditorModel();

        /// <summary>切标签前记录的滚动位置，切回来时恢复。</summary>
        public float ScrollY;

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
    }
}
