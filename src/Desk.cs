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

    /// <summary>
    /// 桌面图标层相关的 Win32 调用。桌宠要“躲到图标后面”，唯一可行的做法是把自己的窗口
    /// 变成 SHELLDLL_DefView（图标列表）的兄弟窗口、并排在它下面一层。
    /// </summary>
    internal static class Desk
    {
        public const int GWL_STYLE = -16;
        public const int WS_CHILD = 0x40000000;
        public const int WS_POPUP = unchecked((int)0x80000000);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_FRAMECHANGED = 0x0020;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const int LVM_FIRST = 0x1000;
        public const int LVM_GETITEMCOUNT = LVM_FIRST + 4;
        public const int LVM_GETITEMPOSITION = LVM_FIRST + 16;
        public const int LVM_GETITEMRECT = LVM_FIRST + 14;
        public const int LVIR_BOUNDS = 0;

        public const int PROCESS_VM_OPERATION = 0x0008;
        public const int PROCESS_VM_READ = 0x0010;
        public const int PROCESS_VM_WRITE = 0x0020;
        public const int MEM_COMMIT = 0x1000;
        public const int MEM_RESERVE = 0x2000;
        public const int PAGE_READWRITE = 0x04;
        public const int MEM_RELEASE = 0x8000;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string title);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

        [DllImport("user32.dll")]
        public static extern IntPtr SetParent(IntPtr child, IntPtr parent);

        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hwnd, ref POINT p);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);

        [DllImport("kernel32.dll")]
        public static extern IntPtr OpenProcess(int access, bool inherit, int pid);

        [DllImport("kernel32.dll")]
        public static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, int size, int type, int protect);

        [DllImport("kernel32.dll")]
        public static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, int size, int type);

        [DllImport("kernel32.dll")]
        public static extern bool ReadProcessMemory(IntPtr proc, IntPtr addr, out POINT buf, int size, out int read);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, int flags);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT p);

        public const int GA_ROOT = 2;

        /// <summary>这个屏幕点最上面的是不是桌面（图标看得见）。</summary>
        public static bool IsDesktopAt(int x, int y)
        {
            POINT p;
            p.X = x;
            p.Y = y;
            IntPtr h = WindowFromPoint(p);
            if (h == IntPtr.Zero) return false;

            IntPtr root = GetAncestor(h, GA_ROOT);
            if (root == IntPtr.Zero) root = h;
            char[] cls = new char[64];
            GetClassName(root, cls, cls.Length);
            string name = new string(cls).Trim('\0');
            return name == "Progman" || name == "WorkerW";
        }

        [DllImport("kernel32.dll", EntryPoint = "ReadProcessMemory")]
        public static extern bool ReadProcessMemoryRect(IntPtr proc, IntPtr addr, out RECT buf, int size, out int read);

        [DllImport("kernel32.dll")]
        public static extern bool WriteProcessMemory(IntPtr proc, IntPtr addr, ref RECT buf, int size, out int written);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);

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

        internal struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        /// <summary>找到图标所在的宿主窗口（Progman 或其下的 WorkerW）与 SHELLDLL_DefView。</summary>
        public static bool FindHost(out IntPtr host, out IntPtr defView)
        {
            IntPtr progman = FindWindow("Progman", null);
            defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero) { host = progman; return true; }

            IntPtr worker = IntPtr.Zero;
            for (int guard = 0; guard < 64; guard++)
            {
                worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                if (worker == IntPtr.Zero) break;
                defView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) { host = worker; return true; }
            }
            host = IntPtr.Zero;
            defView = IntPtr.Zero;
            return false;
        }

        /// <summary>读取桌面图标位置（屏幕物理像素）。失败返回 null。</summary>
        public static List<POINT> IconPoints()
        {
            IntPtr host, defView;
            if (!FindHost(out host, out defView)) return null;
            IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
            if (listView == IntPtr.Zero) return null;

            int pid;
            GetWindowThreadProcessId(listView, out pid);
            IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (proc == IntPtr.Zero) return null;

            IntPtr mem = IntPtr.Zero;
            List<POINT> result = new List<POINT>();
            try
            {
                mem = VirtualAllocEx(proc, IntPtr.Zero, 16, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
                if (mem == IntPtr.Zero) return null;
                int count = (int)SendMessage(listView, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
                if (count <= 0 || count > 4096) return null;
                for (int i = 0; i < count; i++)
                {
                    SendMessage(listView, LVM_GETITEMPOSITION, new IntPtr(i), mem);
                    POINT pt;
                    int read;
                    if (!ReadProcessMemory(proc, mem, out pt, 8, out read)) continue;
                    POINT screen = pt;
                    if (!ClientToScreen(listView, ref screen)) continue;
                    result.Add(screen);
                }
                return result;
            }
            catch { return null; }
            finally
            {
                if (mem != IntPtr.Zero) VirtualFreeEx(proc, mem, 0, MEM_RELEASE);
                CloseHandle(proc);
            }
        }

        /// <summary>读取桌面图标的完整矩形（屏幕物理像素）。失败返回 null。</summary>
        public static List<RECT> IconRects()
        {
            IntPtr host, defView;
            if (!FindHost(out host, out defView)) return null;
            IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
            if (listView == IntPtr.Zero) return null;

            int pid;
            GetWindowThreadProcessId(listView, out pid);
            IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (proc == IntPtr.Zero) return null;

            IntPtr mem = IntPtr.Zero;
            List<RECT> result = new List<RECT>();
            try
            {
                mem = VirtualAllocEx(proc, IntPtr.Zero, 32, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
                if (mem == IntPtr.Zero) return null;
                int count = (int)SendMessage(listView, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
                if (count <= 0 || count > 4096) return null;

                for (int i = 0; i < count; i++)
                {
                    RECT seed;
                    seed.Left = LVIR_BOUNDS;
                    seed.Top = 0;
                    seed.Right = 0;
                    seed.Bottom = 0;
                    int written;
                    WriteProcessMemory(proc, mem, ref seed, 16, out written);

                    SendMessage(listView, LVM_GETITEMRECT, new IntPtr(i), mem);
                    RECT rr;
                    int read;
                    if (!ReadProcessMemoryRect(proc, mem, out rr, 16, out read)) continue;

                    POINT tl;
                    tl.X = rr.Left;
                    tl.Y = rr.Top;
                    POINT br;
                    br.X = rr.Right;
                    br.Y = rr.Bottom;
                    if (!ClientToScreen(listView, ref tl)) continue;
                    if (!ClientToScreen(listView, ref br)) continue;

                    RECT screen;
                    screen.Left = tl.X;
                    screen.Top = tl.Y;
                    screen.Right = br.X;
                    screen.Bottom = br.Y;
                    result.Add(screen);
                }
                return result;
            }
            catch { return null; }
            finally
            {
                if (mem != IntPtr.Zero) VirtualFreeEx(proc, mem, 0, MEM_RELEASE);
                CloseHandle(proc);
            }
        }
    }
}
