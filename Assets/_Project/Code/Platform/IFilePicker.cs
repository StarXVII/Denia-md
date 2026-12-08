using System;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 文件对话框抽象。Unity <b>运行期没有</b>内置文件对话框
    /// （<c>EditorUtility.OpenFilePanel</c> 只在编辑器可用），
    /// 三端桌面都要靠原生插件；移动端分别是 SAF 与 UIDocumentPicker。
    /// </summary>
    public interface IFilePicker
    {
        bool IsSupported { get; }

        /// <summary>返回选中文件的完整路径；用户取消返回 null。</summary>
        string PickOpenFile(string title, string extension = "md");

        /// <summary>返回另存为的目标路径；用户取消返回 null。</summary>
        string PickSaveFile(string title, string defaultFileName, string extension = "md");
    }

    /// <summary>
    /// 占位实现：插件尚未接入时使用，明确告诉上层「不支持」而不是静默失败。
    /// 接入 UnityStandaloneFileBrowser 后由 <see cref="FilePickerFactory"/> 替换。
    /// </summary>
    public sealed class NullFilePicker : IFilePicker
    {
        public static readonly NullFilePicker Instance = new NullFilePicker();

        public bool IsSupported => false;

        public string PickOpenFile(string title, string extension = "md") => null;

        public string PickSaveFile(string title, string defaultFileName, string extension = "md") => null;
    }

    /// <summary>
    /// 文件选择器工厂。M0 阶段返回 <see cref="NullFilePicker"/>；
    /// 插件接入后只改这里，业务层不动。
    /// </summary>
    public static class FilePickerFactory
    {
        private static IFilePicker _current = NullFilePicker.Instance;

        public static IFilePicker Current => _current;

        /// <summary>测试或插件注册用。</summary>
        public static void Register(IFilePicker picker)
        {
            _current = picker ?? NullFilePicker.Instance;
        }

        public static void Reset() => _current = NullFilePicker.Instance;
    }
}
