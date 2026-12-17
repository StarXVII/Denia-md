using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DeniaMd.Platform
{
    /// <summary>
    /// Windows 无边框窗口控制：去掉系统标题栏后补上最小化 / 最大化 / 拖动。
    /// 编辑器内与非 Windows 平台一律空操作——编辑器主窗口不属于本应用，绝不能改它的窗口样式。
    /// </summary>
    public static class WindowControls
    {
        private const int GwlStyle = -16;
        private const long WsPopup = 0x80000000L;
        private const long WsCaption = 0x00C00000L;
        private const long WsThickFrame = 0x00040000L;
        private const long WsMinimizeBox = 0x00020000L;
        private const long WsMaximizeBox = 0x00010000L;
        private const long WsSysMenu = 0x00080000L;
        private const uint WmNcLButtonDown = 0x00A1;
        private const int HtCaption = 2;
        private const int SwMinimize = 6;
        private const int SwMaximize = 3;
        private const int SwRestore = 9;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpFrameChanged = 0x0020;

        private static bool Available =>
            !Application.isEditor && Application.platform == RuntimePlatform.WindowsPlayer;

        /// <summary>窗口矩形（屏幕像素）。会话恢复用它记位置，不掺 Unity 的 Screen 尺寸。</summary>
        public struct WindowRect
        {
            public int X;
            public int Y;
            public int Width;
            public int Height;
            public bool IsValid => Width > 0 && Height > 0;
        }

        /// <summary>取本进程窗口句柄；编辑器或非 Windows 返回 false。</summary>
        public static bool TryGetHandle(out IntPtr hwnd)
        {
            hwnd = IntPtr.Zero;
            if (!Available) return false;

            hwnd = Hwnd();
            return hwnd != IntPtr.Zero;
        }

        public static bool TryGetRect(out WindowRect rect)
        {
            rect = default;
            if (!TryGetHandle(out var hwnd)) return false;

            if (!GetWindowRect(hwnd, out var native)) return false;
            rect = new WindowRect
            {
                X = native.Left,
                Y = native.Top,
                Width = native.Right - native.Left,
                Height = native.Bottom - native.Top,
            };
            return rect.IsValid;
        }

        /// <summary>把窗口摆到指定矩形（尺寸与位置一起给，避免与 Unity 的尺寸管理打架）。</summary>
        public static bool TrySetRect(int x, int y, int width, int height)
        {
            if (!TryGetHandle(out var hwnd)) return false;
            if (width <= 0 || height <= 0) return false;

            return SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height,
                SwpNoZOrder | SwpNoActivate);
        }

        public static bool IsMaximized()
        {
            if (!TryGetHandle(out var hwnd)) return false;
            return IsZoomed(hwnd);
        }

        public static void SetMaximized(bool maximized)
        {
            if (!TryGetHandle(out var hwnd)) return;
            ShowWindow(hwnd, maximized ? SwMaximize : SwRestore);
        }

        /// <summary>
        /// 去掉标题栏与边框绘制，保留 WS_THICKFRAME（拖边缩放、贴边分屏、最大化不压任务栏）
        /// 与 WS_SYSMENU（Alt+F4、任务栏菜单）。
        /// </summary>
        public static void ApplyBorderless()
        {
            if (!Available) return;
            var hwnd = Hwnd();
            if (hwnd == IntPtr.Zero) return;

            var style = GetStyle(hwnd);
            style &= ~(WsCaption | WsMinimizeBox | WsMaximizeBox);
            style |= WsPopup | WsThickFrame | WsMinimizeBox | WsMaximizeBox | WsSysMenu;
            SetStyle(hwnd, style);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SwpNoMove | SwpNoSize | SwpNoZOrder | SwpFrameChanged);
        }

        public static void Minimize()
        {
            if (!Available) return;
            var hwnd = Hwnd();
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, SwMinimize);
        }

        /// <summary>立即隐藏窗口（关闭动画收尾用：先隐藏再退出，避免空窗口残留）。</summary>
        public static void Hide()
        {
            if (!Available) return;
            var hwnd = Hwnd();
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0);
        }

        public static void ToggleMaximize()
        {
            if (!Available) return;
            var hwnd = Hwnd();
            if (hwnd == IntPtr.Zero) return;
            ShowWindow(hwnd, IsZoomed(hwnd) ? SwRestore : SwMaximize);
        }

        /// <summary>把拖动交给系统：获得贴边分屏、跨屏，以及最大化状态下拖拽自动还原。</summary>
        public static void BeginDrag()
        {
            if (!Available) return;
            var hwnd = Hwnd();
            if (hwnd == IntPtr.Zero) return;
            ReleaseCapture();
            SendMessage(hwnd, WmNcLButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
        }

        private static IntPtr Hwnd()
        {
            // 只动自己进程的窗口：GetActiveWindow/GetForegroundWindow 可能指向别的程序
            var h = FindOwnWindow();
            return h != IntPtr.Zero ? h : GetActiveWindow();
        }

        private static IntPtr FindOwnWindow()
        {
            var pid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            IntPtr found = IntPtr.Zero;

            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                GetWindowThreadProcessId(hWnd, out var windowPid);
                if (windowPid != pid) return true;

                found = hWnd;
                return false;
            }, IntPtr.Zero);

            return found;
        }

        private static long GetStyle(IntPtr hwnd) => IntPtr.Size == 8
            ? GetWindowLongPtrW(hwnd, GwlStyle).ToInt64()
            : GetWindowLongW(hwnd, GwlStyle);

        private static void SetStyle(IntPtr hwnd, long style)
        {
            if (IntPtr.Size == 8) SetWindowLongPtrW(hwnd, GwlStyle, new IntPtr(style));
            else SetWindowLongW(hwnd, GwlStyle, new IntPtr((int)style));
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private const uint SwpNoActivate = 0x0010;

        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLongW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
