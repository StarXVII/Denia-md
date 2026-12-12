using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Platform
{
    /// <summary>
    /// 把文件拖进窗口（T4-01 的「拖拽入窗」）。
    /// <para>
    /// Unity 运行期没有 OS 级拖拽 API（<c>DragAndDrop</c> 是编辑器专属），
    /// 所以 Windows 上走 <c>WM_DROPFILES</c>：给窗口换一个 WndProc 钩子，
    /// 收到消息后<b>只把路径塞进队列</b>，主线程轮询取走再打开。
    /// </para>
    /// <para>
    /// 回调里绝对不能碰 UI、也不能抛异常——异常穿回原生代码会直接崩进程，
    /// 所以整个回调包了 try/catch，任何失败都退回原来的 WndProc。
    /// </para>
    /// </summary>
    public static class FileDrop
    {
        private const int GwlpWndProc = -4;
        private const uint WmDropFiles = 0x0233;
        private const uint DragQueryFileCount = 0xFFFFFFFF;

        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private static readonly Queue<string> Pending = new Queue<string>();
        private static readonly object Gate = new object();

        // 必须由静态字段持有：delegate 被 GC 掉后原生回调会踩空
        private static WndProcDelegate _proc;
        private static IntPtr _oldProc = IntPtr.Zero;
        private static IntPtr _hwnd = IntPtr.Zero;
        private static bool _installed;

        public static bool IsSupported =>
            !Application.isEditor && Application.platform == RuntimePlatform.WindowsPlayer;

        public static bool IsInstalled => _installed;

        /// <summary>装钩子。幂等；不支持的平台返回 false。</summary>
        public static bool Install()
        {
            if (_installed) return true;
            if (!IsSupported) return false;

            if (!WindowControls.TryGetHandle(out var hwnd)) return false;

            try
            {
                DragAcceptFiles(hwnd, true);

                _proc = WndProc;
                _hwnd = hwnd;
                _oldProc = IntPtr.Size == 8
                    ? SetWindowLongPtrW(hwnd, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_proc))
                    : new IntPtr(SetWindowLongW(hwnd, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_proc)));

                _installed = _oldProc != IntPtr.Zero;
                if (!_installed)
                    SecureLog.Warn("[Drop] 挂窗口钩子失败，拖拽入窗不可用");

                return _installed;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Drop] 初始化拖拽失败: " + e.Message);
                return false;
            }
        }

        public static void Uninstall()
        {
            if (!_installed || _hwnd == IntPtr.Zero || _oldProc == IntPtr.Zero) return;

            try
            {
                if (IntPtr.Size == 8) SetWindowLongPtrW(_hwnd, GwlpWndProc, _oldProc);
                else SetWindowLongW(_hwnd, GwlpWndProc, _oldProc);
            }
            catch { /* 退出阶段失败无副作用 */ }

            _installed = false;
            _oldProc = IntPtr.Zero;
            _hwnd = IntPtr.Zero;
        }

        /// <summary>主线程取走攒下的路径（一次清空）。</summary>
        public static List<string> TakePending()
        {
            lock (Gate)
            {
                if (Pending.Count == 0) return null;

                var list = new List<string>(Pending);
                Pending.Clear();
                return list;
            }
        }

        private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WmDropFiles)
            {
                try
                {
                    Collect(wParam);
                }
                catch (Exception e)
                {
                    // 只记日志，不再往上抛：这个栈下面是原生消息循环
                    SecureLog.Warn("[Drop] 处理拖拽失败: " + e.Message);
                }

                return IntPtr.Zero;
            }

            return _oldProc == IntPtr.Zero
                ? IntPtr.Zero
                : CallWindowProcW(_oldProc, hWnd, msg, wParam, lParam);
        }

        private static void Collect(IntPtr hdrop)
        {
            var count = DragQueryFileW(hdrop, DragQueryFileCount, null, 0);
            var buffer = new StringBuilder(1024);

            for (uint i = 0; i < count; i++)
            {
                buffer.Clear();
                var length = DragQueryFileW(hdrop, i, buffer, (uint)buffer.Capacity);
                if (length > 0) Enqueue(buffer.ToString());
            }

            DragFinish(hdrop);
        }

        private static void Enqueue(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            lock (Gate)
            {
                // 一次拖 100 个文件也只是几十 KB，但别让它无限长
                if (Pending.Count < 256) Pending.Enqueue(path);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void DragAcceptFiles(IntPtr hWnd, bool fAccept);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "DragQueryFileW")]
        private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);

        [DllImport("shell32.dll")]
        private static extern void DragFinish(IntPtr hDrop);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLongW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
        private static extern IntPtr CallWindowProcW(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
