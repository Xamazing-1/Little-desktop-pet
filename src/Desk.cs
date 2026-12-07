// 小小桌宠 · 桌面宠物主程序
// 素材与动作来自 Wallpaper Engine 工程 3820189840 的图鲸鲸立绘。
// 编译：见 src\build.bat（.NET Framework 4.8 + csc，无需安装任何运行时之外的依赖）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace XiaoxiaoZhuochong
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    /// <summary>
    /// 少量必要的 Win32 调用：判断前台窗口是否全屏（全屏时她要自动让位）、
    /// 置顶窗口、取屏幕/光标位置。图标层相关的跨进程读取代码已经移除，不再碰别的进程内存。
    /// </summary>
    internal static class Desk
    {

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

                        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, int flags);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT p);

        public const int GA_ROOT = 2;

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        public const int MONITOR_DEFAULTTONEAREST = 2;

        // 前台窗口很少变：记住上一次的窗口句柄和判定结果，
        // 同一个小窗连续检查时直接返回，省掉每次的 GetClassName / GetWindowRect
        private static IntPtr lastFg;
        private static bool lastFgFull;

        /// <summary>前台窗口是否铺满了它所在的整块屏幕（含任务栏区域）。</summary>
        public static bool IsForegroundFullscreen(IntPtr self)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == lastFg) return lastFgFull;
            lastFg = fg;
            lastFgFull = ComputeFullscreen(fg, self);
            return lastFgFull;
        }

        private static bool ComputeFullscreen(IntPtr fg, IntPtr self)
        {
            if (fg == IntPtr.Zero || fg == self) return false;

            char[] cls = new char[64];
            GetClassName(fg, cls, cls.Length);
            string name = new string(cls).Trim('\0');
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "NotifyIconOverflowWindow")
                return false;

            RECT r;
            if (!GetWindowRect(fg, out r)) return false;
            IntPtr mon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            if (mon == IntPtr.Zero) return false;
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(mon, ref mi)) return false;

            RECT m = mi.rcMonitor;
            return r.Left <= m.Left + 2 && r.Top <= m.Top + 2
                && r.Right >= m.Right - 2 && r.Bottom >= m.Bottom - 2;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, char[] buf, int max);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT p);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        /// <summary>系统最近一次键鼠输入过去了多少秒；用来判断主人是不是在忙。</summary>
        public static int IdleSeconds()
        {
            try
            {
                LASTINPUTINFO info = new LASTINPUTINFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref info)) return 0;
                uint now = unchecked((uint)Environment.TickCount);
                uint idle = now - info.dwTime;
                if (idle > int.MaxValue) idle = 0;
                return (int)(idle / 1000);
            }
            catch { return 0; }
        }

        internal struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

    }
}
