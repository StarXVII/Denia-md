using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeniaMd.Platform
{
    /// <summary>
    /// Windows 原生文件对话框（Vista+ 的 IFileDialog）。
    /// <para>
    /// Unity 运行期没有内置文件对话框，也不想为这一件事引入第三方 DLL，
    /// 所以直接走 COM —— 和 <see cref="WindowControls"/> 用 Win32 是同一路子。
    /// 非 Windows 平台由工厂继续返回 <see cref="NullFilePicker"/>。
    /// </para>
    /// </summary>
    public sealed class WindowsFilePicker : IFilePicker
    {
        public bool IsSupported => true;

        public string PickOpenFile(string title, string extension = "md")
            => Show(title, extension, null, save: false);

        public string PickSaveFile(string title, string defaultFileName, string extension = "md")
            => Show(title, extension, defaultFileName, save: true);

        /// <summary>
        /// 自检：只创建对话框并读一次选项，不弹窗。
        /// 能跑通说明 CLSID/IID 与 vtable 顺序都对 —— 这是 COM 互操作最容易错的地方。
        /// </summary>
        public bool SelfTest()
        {
            try
            {
                var open = (IFileDialog)new FileOpenDialogRcw();
                open.GetOptions(out var o);
                Marshal.ReleaseComObject(open);

                var save = (IFileDialog)new FileSaveDialogRcw();
                save.GetOptions(out var s2);
                Marshal.ReleaseComObject(save);

                Core.SecureLog.Info($"[Picker] COM 自检通过（open={o}, save={s2}）");
                return true;
            }
            catch (Exception e)
            {
                Core.SecureLog.Error("[Picker] COM 自检失败: " + e.Message);
                return false;
            }
        }

        private static string Show(string title, string extension, string suggestedName, bool save)
        {
            IFileDialog dialog = null;
            try
            {
                dialog = save
                    ? (IFileDialog)new FileSaveDialogRcw()
                    : (IFileDialog)new FileOpenDialogRcw();

                dialog.GetOptions(out var options);
                options |= FileOptions.ForceFileSystem | FileOptions.PathMustExist;
                options |= FileOptions.NoChangeDir;   // 别把用户的当前目录改掉
                if (!save) options |= FileOptions.FileMustExist;
                dialog.SetOptions(options);

                if (!string.IsNullOrEmpty(title)) dialog.SetTitle(title);

                // extension 里带 * 时当成完整通配（如 "*.png;*.jpg"），否则补成 "*.<ext>"
                var pattern = extension.Contains("*") ? extension : "*." + extension;
                var spec = new[] { new FilterSpec("可选文件", pattern) };
                dialog.SetFileTypes((uint)spec.Length, spec);

                if (save && !string.IsNullOrEmpty(suggestedName)) dialog.SetFileName(suggestedName);
                if (save) dialog.SetDefaultExtension(extension);

                var hr = dialog.Show(GetOwnerWindow());
                if (hr != 0) return null;   // 用户取消（ERROR_CANCELLED）或失败

                dialog.GetResult(out var item);
                if (item == null) return null;

                try
                {
                    item.GetDisplayName(ShellItemDisplayName.FileSystemPath, out var ptr);
                    if (ptr == IntPtr.Zero) return null;

                    try { return Marshal.PtrToStringUni(ptr); }
                    finally { Marshal.FreeCoTaskMem(ptr); }
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
            catch (Exception e)
            {
                Core.SecureLog.Warn("[Picker] 打开文件对话框失败: " + e.Message);
                return null;
            }
            finally
            {
                if (dialog != null && Marshal.IsComObject(dialog)) Marshal.ReleaseComObject(dialog);
            }
        }

        /// <summary>把对话框挂到本进程主窗口上，否则它会独立漂浮、还会抢焦点。</summary>
        private static IntPtr GetOwnerWindow()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                    return p.MainWindowHandle;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        // ==================== COM 声明 ====================

        [Flags]
        private enum FileOptions : uint
        {
            ForceFileSystem = 0x00000040,
            PathMustExist = 0x00000800,
            FileMustExist = 0x00001000,
            NoChangeDir = 0x00000008,
        }

        private enum ShellItemDisplayName : uint
        {
            FileSystemPath = 0x80058000,
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FilterSpec
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string Name;
            [MarshalAs(UnmanagedType.LPWStr)] public string Spec;

            public FilterSpec(string name, string spec)
            {
                Name = name;
                Spec = spec;
            }
        }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] specs);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(FileOptions options);
            void GetOptions(out FileOptions options);
            void SetDefaultFolder(IntPtr folder);
            void SetFolder(IntPtr folder);
            void GetFolder(out IntPtr folder);
            void GetCurrentSelection(out IntPtr item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
            void AddPlace(IntPtr item, int alignment);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr bindCtx, ref Guid handler, ref Guid riid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(ShellItemDisplayName format, out IntPtr name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem other, uint hint, out int order);
        }

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRcw { }

        [ComImport, Guid("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B")]
        private class FileSaveDialogRcw { }
    }
}
