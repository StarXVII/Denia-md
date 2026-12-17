using System;
using System.Runtime.InteropServices;
using DeniaMd.Core;

namespace DeniaMd.Platform
{
    /// <summary>
    /// .NET/WPF 版窗口控制：句柄由主窗口注册；Inno 的拖入文件钩子等仍复用同一套接口。
    /// </summary>
    public static class WindowControls
    {
        private const int SwHide = 0;
        private const int SwMinimize = 6;
        private const int SwMaximize = 3;
        private const int SwRestore = 9;

        public struct WindowRect
        {
            public int X, Y, Width, Height;
            public bool IsValid => Width > 0 && Height > 0;
        }

        private static IntPtr _hwnd;

        public static void RegisterHandle(IntPtr hwnd) => _hwnd = hwnd;

        public static bool TryGetHandle(out IntPtr hwnd)
        {
            hwnd = _hwnd;
            return hwnd != IntPtr.Zero;
        }

        public static bool TryGetRect(out WindowRect rect)
        {
            rect = default;
            if (_hwnd == IntPtr.Zero || !GetWindowRect(_hwnd, out var r)) return false;
            rect = new WindowRect { X = r.L, Y = r.T, Width = r.R - r.L, Height = r.B - r.T };
            return rect.IsValid;
        }

        public static bool TrySetRect(int x, int y, int width, int height)
        {
            if (_hwnd == IntPtr.Zero || width <= 0 || height <= 0) return false;
            return SetWindowPos(_hwnd, IntPtr.Zero, x, y, width, height, SwpNoZOrder | SwpNoActivate);
        }

        public static bool IsMaximized() => _hwnd != IntPtr.Zero && IsZoomed(_hwnd);

        public static void SetMaximized(bool maximized)
        {
            if (_hwnd != IntPtr.Zero) ShowWindow(_hwnd, maximized ? SwMaximize : SwRestore);
        }

        public static void Minimize()
        {
            if (_hwnd != IntPtr.Zero) ShowWindow(_hwnd, SwMinimize);
        }

        public static void Hide()
        {
            if (_hwnd != IntPtr.Zero) ShowWindow(_hwnd, SwHide);
        }

        public static void ToggleMaximize()
        {
            if (_hwnd == IntPtr.Zero) return;
            ShowWindow(_hwnd, IsZoomed(_hwnd) ? SwRestore : SwMaximize);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int L, T, R, B; }

        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect r);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
    }
}
