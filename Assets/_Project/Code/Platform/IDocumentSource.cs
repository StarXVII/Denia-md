using System;
using System.IO;

namespace DeniaMd.Platform
{
    public enum DocumentChangeKind
    {
        ContentChanged,
        Deleted,
    }

    /// <summary>
    /// 文档源。<b>这是移动端的生死线</b>：Android 的 SAF 给的是 <c>content://</c> URI，
    /// iOS 是沙盒安全书签，两者都没有真实文件路径。所以文档的身份不能是 string path，
    /// 必须是「能开流的东西」。
    /// <para>
    /// 业务代码禁止直接 <c>File.ReadAllText(path)</c>，一律走这里，见 CONTRIBUTING.md 硬性规则 2。
    /// </para>
    /// </summary>
    public interface IDocumentSource : IDisposable
    {
        /// <summary>展示用名称（通常是文件名，不含目录）。</summary>
        string DisplayName { get; }

        /// <summary>真实文件路径；URI 型来源（移动端）为 <c>null</c>。</summary>
        string LocalPath { get; }

        /// <summary>是否可写。只读来源（如压缩包内文档、只读挂载）为 false。</summary>
        bool CanWrite { get; }

        bool Exists { get; }

        /// <summary>外部变更通知。桌面端来自 FileSystemWatcher，移动端通常不会触发，
        /// 需要配合「窗口获焦时校验 mtime」兜底。</summary>
        event Action<DocumentChangeKind> Changed;

        Stream OpenRead();

        Stream OpenWrite();
    }
}
