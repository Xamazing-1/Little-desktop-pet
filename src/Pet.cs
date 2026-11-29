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
    internal static class Program
    {
        private static Mutex mutex;

        [STAThread]
        private static void Main()
        {
            bool created;
            mutex = new Mutex(true, "XiaoxiaoZhuochong.SingleInstance", out created);
            if (!created)
            {
                System.Windows.MessageBox.Show("小小桌宠已经在桌面上了 (｡･ω･｡)ﾉ", "小小桌宠");
                return;
            }
            try
            {
                System.Windows.Application app = new System.Windows.Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                PetWindow win = new PetWindow();
                app.MainWindow = win;
                win.Show();
                app.Run();
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log"), ex.ToString());
                }
                catch { }
                System.Windows.MessageBox.Show(ex.ToString(), "小小桌宠 · 启动失败");
            }
        }
    }

    internal enum St
    {
        Idle, Pet, PinchL, PinchR, Annoyed1, Annoyed2, Annoyed3,
        Crying, AskHug, Hug, FeedBase, FeedReady, Chew, Study, Toy, Walk
    }

    internal enum Zone { Move, Head, CheekL, CheekR }

    // ---------------------------------------------------------------- 设置

    internal sealed class Settings
    {
        public double Scale = 1.0;
        public double X = double.NaN;
        public double Y = double.NaN;
        public bool TopMost = true;
        public bool Chatter = true;
        public int ChatterInterval = 45;
        public bool EnablePet = true;
        public bool EnablePinch = true;
        public int StudyMinutes = 10;
        public bool Autostart = false;
        public double Affection = 60.0;      // 好感度 0~200，初始 60

        public static Settings Load(string path)
        {
            Settings s = new Settings();
            if (!File.Exists(path)) return s;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                try
                {
                    switch (k)
                    {
                        case "scale": s.Scale = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "x": s.X = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "y": s.Y = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "topmost": s.TopMost = v == "1"; break;
                        case "chatter": s.Chatter = v == "1"; break;
                        case "chatter_interval": s.ChatterInterval = int.Parse(v, CultureInfo.InvariantCulture); break;
                        case "pet": s.EnablePet = v == "1"; break;
                        case "pinch": s.EnablePinch = v == "1"; break;
                                    case "study_minutes": s.StudyMinutes = int.Parse(v, CultureInfo.InvariantCulture); break;
                        case "autostart": s.Autostart = v == "1"; break;
                        case "affection": s.Affection = double.Parse(v, CultureInfo.InvariantCulture); break;
                    }
                }
                catch { }
            }
            return s;
        }

        public void Save(string path)
        {
            string[] lines = new string[]
            {
                "# 小小桌宠配置（可直接编辑，重启生效）",
                "[window]",
                "scale=" + Scale.ToString("0.###", CultureInfo.InvariantCulture),
                "x=" + (double.IsNaN(X) ? "" : X.ToString("0.##", CultureInfo.InvariantCulture)),
                "y=" + (double.IsNaN(Y) ? "" : Y.ToString("0.##", CultureInfo.InvariantCulture)),
                "topmost=" + (TopMost ? "1" : "0"),
                "",
                "[behavior]",
                    "pet=" + (EnablePet ? "1" : "0"),
                "pinch=" + (EnablePinch ? "1" : "0"),
                "chatter=" + (Chatter ? "1" : "0"),
                "chatter_interval=" + ChatterInterval,
                "study_minutes=" + StudyMinutes,
                "autostart=" + (Autostart ? "1" : "0"),
                "affection=" + Affection.ToString("0.#", CultureInfo.InvariantCulture),
            };
            try { File.WriteAllLines(path, lines); } catch { }
        }
    }

    // ---------------------------------------------------------------- 台词

    internal static class Lines
    {
        public static readonly string[] Idle = new string[]
        {
            "探头——(｡･ω･｡)ﾉ", "没什么事，就是看看你。", "刚刚有一粒灰尘飘过去。",
            "你忙，我在旁边待机。", "绝对没有偷偷打哈欠。", "今天的发呆名额，还剩一点。",
            "分你一半？", "嗯？叫我了吗？", "偷偷伸个懒腰——",
            "这会儿好安静。", "小鲸鱼浮上来换口气。", "噗噜噗噜～",
            "鼠标又从那边跑过去了。", "想说点什么来着……", "完了，被发呆吃掉了。",
            "我就坐这儿，不乱跑。", "小声打个招呼：嗨。"
        };

        public static readonly string[] Poke = new string[]
        {
            "欸？", "干嘛呀 (・ω・)", "在这儿呢。", "戳到呆毛了。", "唔，痒痒的。"
        };

        public static readonly string[] Pet = new string[]
        {
            "唔……再摸一下 (〃ω〃)", "脑袋再借你的手心靠一小会儿。", "被温柔对待。",
            "呆毛也跟着软下来了。", "这样就很好了。"
        };

        public static readonly string[] Pinch1 = new string[]
        {
            "哼，小鲸鱼也会生气的 (｡•ˇ‸ˇ•｡)", "先摆一下小尾巴。", "被你捏扁一点点啦。", "我要鼓回来。"
        };

        public static readonly string[] Pinch2 = new string[]
        {
            "怎么又捏嘛……( •̀ - •́ )", "眉毛皱起来了，眼睛也有点湿。", "喂——不许偷捏。", "我可是会记住的哦。"
        };

        public static readonly string[] Pinch3 = new string[]
        {
            "再捏就、就真的哭了哦……(｡•́︿•̀｡)", "眼泪挂在眼角，正在努力忍住。", "脸颊酸酸的……", "换成摸摸头好不好。"
        };

        public static readonly string[] Cry = new string[]
        {
            "呜哇，小鲸鱼要被捏扁啦！(＞﹏＜)", "哼……鼻子酸酸的 (｡•́︿•̀｡)", "先不捏了，要轻轻摸摸头。"
        };

        public static readonly string[] Soothe = new string[]
        {
            "呜……轻轻摸就好 (｡•́︿•̀｡)", "吸吸鼻子，已经好一点点了。"
        };

        public static readonly string[] AskHug = new string[]
        {
            "手伸好啦，抱一下嘛 (つ´ω`)つ", "抱抱就原谅你。"
        };

        public static readonly string[] HugDone = new string[]
        {
            "抱到了，不许松手哦。", "嗯……这样就不难过了。", "呆毛也开心地翘起来了。"
        };

        public static readonly string[] Feed = new string[]
        {
            "端好饭碗～", "饭来啦！(๑´ڡ`๑)", "小口啊呜，不许饭粒逃走。"
        };

        public static readonly string[] FeedDone = new string[]
        {
            "吃饱啦，谢谢你。", "碗见底了，满足。", "再来一点点也可以……开玩笑的。"
        };

        public static readonly string[] Hungry = new string[]
        {
            "肚子有点空了……想吃大白饭。", "饭碗在哪儿呀？", "闻到饭的味道了吗？"
        };

        public static readonly string[] Study = new string[]
        {
            "再看一页……就一页！", "先记下来，免得它跑掉。", "嘘，我在和这道题对视。",
            "这段有点绕……我把它拆成小块吃掉，啊不是，读掉。", "先别告诉我答案。", "翻页，沙啦——",
            "这几个字怎么越看越陌生……眨眨眼，再认一次。"
        };

        public static readonly string[] StudyDone = new string[]
        {
            "学完这一轮啦，抬头等你摸摸头。", "这一轮看完了。摸摸头，就再来一轮。"
        };

        // 很久没人理的时候小声嘀咕
        public static readonly string[] Neglect = new string[]
        {
            "主人已经忘了我了吗？", "陪陪我好吗？", "鱼鱼一个人好孤单"
        };

        public static readonly string[] NoFeed = new string[]
        {
            "先安抚我一下，再吃饭好不好。", "现在不想吃，先摸摸头嘛。"
        };

        public static string Pick(Random r, string[] pool)
        {
            return pool[r.Next(pool.Length)];
        }
    }

    // ---------------------------------------------------------------- Win32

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

    // ---------------------------------------------------------------- 主窗口

    internal sealed class PetWindow : Window
    {
        private const double BASE_HEIGHT = 267.0;      // 角色全身高度（DIP），原来是 200，放大到 4/3
        private const double BUBBLE_SPACE = 128.0;
        private const double AFF_BAR_W = 152.0;        // 好感度条宽度（DIP）

        // 排查用：同目录放 debug.flag 时会写 debug.log
        private static readonly bool DebugOn = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug.flag"));

        internal static void Log(string text)
        {
            if (!DebugOn) return;
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff ") + text + Environment.NewLine);
            }
            catch { }
        }

        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string ConfigPath = Path.Combine(AppDir, "settings.ini");
        private static readonly string FrameDir = Path.Combine(AppDir, "assets", "body_v1");
        private static readonly string IconPath = Path.Combine(AppDir, "assets", "tray.ico");

        private static readonly string[] FrameNames = new string[]
        {
            "idle", "idle_blink", "blink", "petting",
            "pinch_left", "pinch_right",
            "resist_a", "resist_b", "cling",
            "toy_a", "toy_1", "toy_2", "toy_3", "toy_4", "toy_5", "toy_6", "toy_7", "toy_8", "toy_9", "toy_10", "toy_b",
            "walk_01", "walk_02", "walk_03", "walk_04", "walk_05", "walk_06", "walk_07",
            "walk_08", "walk_09", "walk_10", "walk_11", "walk_12", "walk_13", "walk_14",
            "walk_15", "walk_16", "walk_17", "walk_18", "walk_19", "walk_20", "walk_21",
            "walk_22", "walk_23", "walk_24", "walk_25", "walk_26", "walk_27",
            "annoyed_1", "annoyed_2", "annoyed_3", "crying", "asking_hug", "hugging",
            "feeding_base", "feeding_ready", "feeding_chew", "study", "study_tired",
        };

        // 走路：27 帧一个循环（取自三视图行走视频里侧身那只，光影已对齐原帧）
        // 窗口 START=76 / 27 帧，是整帧搜索出来的真实周期：第 27 帧接回第 1 帧这一步的
        // 姿势差异和中间任何一步完全一样（比值 1.01），所以首尾天然闭合，不用再补一帧
        private static readonly string[] WalkFrames = new string[]
        {
            "walk_01", "walk_02", "walk_03", "walk_04", "walk_05", "walk_06", "walk_07", "walk_08", "walk_09",
            "walk_10", "walk_11", "walk_12", "walk_13", "walk_14", "walk_15", "walk_16", "walk_17", "walk_18",
            "walk_19", "walk_20", "walk_21", "walk_22", "walk_23", "walk_24", "walk_25", "walk_26", "walk_27"
        };

        // 源视频 24fps，一帧 41.67ms，27 帧一圈 1125ms。
        // 这个速度下每帧脚底正好往后挪 5.9px（半个身位的一倍），和素材里支撑脚的位移一致，不打滑。
        private const double WALK_FRAME_MS = 41.67;
        private const long WALK_TOTAL_MS = 1125;

        // 抱小狐狸的动作序列：12 帧（胸前沿弧线举到脸边，中间 10 帧过渡）
        private static readonly string[] ToyFrames = new string[]
        {
            "toy_a", "toy_1", "toy_2", "toy_3", "toy_4", "toy_5",
            "toy_6", "toy_7", "toy_8", "toy_9", "toy_10", "toy_b"
        };

        // 抱小狐狸每一段的停留时长（ms）：按相邻帧实际位移量分配，位移大的一段短、位移小的一段长
        private static readonly int[] ToyStepMs = new int[]
        {
            201, 143, 241, 187, 197, 213, 259, 223, 232, 245, 161
        };

        // 单程总时长：原来每帧都用循环把 11 个数加一遍，现在启动时算一次
        private static readonly long ToyTotalMs = SumToy();

        private static long SumToy()
        {
            long s = 0;
            for (int i = 0; i < ToyStepMs.Length; i++) s += ToyStepMs[i];
            return s;
        }

        private double frameAspect = 0.603;   // 帧画布宽高比，启动时按 idle 帧实际尺寸修正

        private Settings cfg = new Settings();
        private readonly Dictionary<string, BitmapImage> frames = new Dictionary<string, BitmapImage>();
        private BitmapImage puff;      // 云朵/热气用的软光斑
        private readonly Dictionary<string, Rect> frameBox = new Dictionary<string, Rect>();
        private readonly Random rnd = new Random();

        // 界面
        private Grid root;
        private Grid bubbleHost;
        private Border bubble;
        private TextBlock bubbleText;
        private Border hugButton;
        private System.Windows.Shapes.Polygon bubbleTail;
        private Grid charHost;
        private Grid charWrap;
        private Image charImage;
        private Canvas fx;
        private ScaleTransform scaleT;
        private RotateTransform rotateT;
        private TranslateTransform translateT;

        private double charSize;
        private double charW;
        private DispatcherTimer timer;
        private DateTime now = DateTime.Now;
        private DateTime startedAt = DateTime.Now;
        private double dt = 0.033;
        private readonly Stopwatch clock = Stopwatch.StartNew();   // dt 的高精度来源
        private long lastClockTicks = 0;

        // 状态
        private St state = St.Idle;
        private bool timeLimited;
        private DateTime stateUntil;
        private DateTime stateStart;
        private string currentFrame = "";
        private System.Windows.Shapes.Ellipse shadowOval;
        // 行走帧的侧身天然比正面矮（1335 对 1480），画面上要跟待机一样高：
        // 只把行走帧的显示框按 1480/1335 放大约 11%，她的身高就不随走路变化了
        private const double WALK_ZOOM = 1.1086;

        // ---- 预建并冻结的画刷 / 字体 / 字表（性能优化）
        // 原来好感度条每 40ms 都 new 一个 LinearGradientBrush 赋给 Background，等于每帧告诉 WPF
        // "背景变了"，整条进度条跟着重绘，25fps 白烧 CPU；现在只在档位切换时换一次静态引用。
        // 粒子同理：每颗爱心/星光都新建 Brush、FontFamily，现在共用这几个冻结对象。
        private static readonly Brush AffFillLow = FrozenGrad(158, 182, 199, 121, 143, 159);
        private static readonly Brush AffFillMid = FrozenGrad(245, 167, 184, 238, 123, 150);
        private static readonly Brush AffFillHigh = FrozenGrad(255, 150, 176, 240, 82, 124);
        private static readonly Brush AffHeartLow = FrozenSolid(139, 164, 182);
        private static readonly Brush AffHeartMid = FrozenSolid(238, 108, 138);
        private static readonly Brush AffHeartHigh = FrozenSolid(232, 62, 106);
        private static readonly Brush StudyFillRun = FrozenGrad(246, 208, 138, 233, 168, 84);
        private static readonly Brush StudyFillPause = FrozenGrad(222, 205, 182, 190, 168, 140);
        private static readonly Brush HeartBrush = FrozenSolidA(235, 226, 118, 148);
        private static readonly Brush MarkBrush = FrozenSolidA(240, 92, 78, 62);
        private static readonly Brush SparkleBrush = FrozenSolidA(225, 255, 247, 220);
        private static readonly FontFamily SymbolFont = new FontFamily("Segoe UI Symbol");
        private static readonly FontFamily SymbolFont2 = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI");
        private static readonly FontFamily MarkFont = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
        private static readonly string[] SparkleGlyph = new string[] { "✧", "✦", "·" };

        private static Brush FrozenGrad(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
        {
            LinearGradientBrush b = new LinearGradientBrush(Color.FromRgb(r1, g1, b1), Color.FromRgb(r2, g2, b2), 0);
            b.Freeze();
            return b;
        }

        private static Brush FrozenSolid(byte r, byte g, byte bl)
        {
            SolidColorBrush sb = new SolidColorBrush(Color.FromRgb(r, g, bl));
            sb.Freeze();
            return sb;
        }

        private static Brush FrozenSolidA(byte a, byte r, byte g, byte bl)
        {
            SolidColorBrush sb = new SolidColorBrush(Color.FromArgb(a, r, g, bl));
            sb.Freeze();
            return sb;
        }

        // 进度条/时间条的"脏值"缓存：值没变就一个属性都不写，避免无谓的布局与重绘
        private int affShownTier = -1;
        private int affShownVal = -1;
        private double affShownW = -1.0;
        private int studyShownSec = -1;
        private double studyShownW = -1.0;
        private bool studyShownPaused;
        private double lastTy = double.NaN;
        private double lastRot = double.NaN;
        private IntPtr hwndCache = IntPtr.Zero;

        // 粒子的对象池：爱心/标记/星光反复生成，元素和文字对象直接复用，不再每颗 new 一套
        private readonly Stack<TextBlock> txtPool = new Stack<TextBlock>();
        private readonly Stack<System.Windows.Controls.Image> imgPool = new Stack<System.Windows.Controls.Image>();

        private int pinchCount;
        private DateTime lastPinch = DateTime.MinValue;
        private DateTime pinchCooldown = DateTime.MinValue;

        // 数值
        private double mood = 78.0;
        private double hunger = 22.0;
        private DateTime lastFeed = DateTime.Now;
        private DateTime lastTouch = DateTime.Now;

        // 好感度
        private const double AffMax = 200.0;
        private const double AffLow = 50.0;      // 低于此值进入抗拒期
        private const double AffHigh = 100.0;    // 超过此值解锁全部状态
        private DateTime resistShowUntil = DateTime.MinValue;
        private DateTime nextResistShow = DateTime.MinValue;
        private bool resistDragSaid;
        private Canvas affBar;
        private Border affTrack;
        private Border affFill;
        private TextBlock affHeart;
        private Grid affKnob;
        private Canvas studyBar;
        private Border studyTrack;
        private Border studyFill;
        private TextBlock studyIcon;
        private TextBlock studyLabel;
        private TextBlock affLabel;

        // 抚摸 / 拖动
        private Zone dragZone = Zone.Move;
        private bool dragging;
        private bool gotPet;
        private bool gotPinch;
        private Point dragStartCursor;
        private Point dragStartWindow;
        private Point dragStartLocal;
        private double dragTravel;
        private double sootheSeconds;
        private DateTime petHeartAt = DateTime.MinValue;
        private DateTime pressAt = DateTime.MinValue;

        // 读书
        private double studyTotal;
        private double studyLeft;
        private bool studyPaused;
        private bool studyWaitingPet;
        private bool onceStudyTip;

        // 吃饭
        private int chewLeft;
        private double chewTimer;

        // 气泡
        private double bubbleAlpha;
        private double bubbleTarget;
        private DateTime bubbleHideAt = DateTime.MinValue;
        private DateTime lastLineAt = DateTime.MinValue;
        private DateTime studyBubbleAt = DateTime.MinValue;

        // 闲聊
        private DateTime nextChatter = DateTime.MinValue;
        private string lastChatter = "";

        // 眨眼：idle_blink 只把原画的眼睑/睫毛贴到 idle 上（整只不重画），闭眼 120ms
        private DateTime blinkUntil = DateTime.MinValue;
        private DateTime nextBlink = DateTime.MinValue;
        private bool blinkChained;
        // 眯眼笑：偶尔一段 1.6 秒的弯眼睛表情（原画的 blink 帧，整身略有差异，所以停久一点才不闪）
        private DateTime smileUntil = DateTime.MinValue;
        private DateTime nextSmile = DateTime.MinValue;

        // 粒子
        private sealed class Particle
        {
            public FrameworkElement El;
            public TranslateTransform Tt;     // 用变换搬运，而不是每帧改 Canvas.Left/Top（后者会触发布局）
            public double Ox;                 // 生成时的画布坐标，变换量 = 当前 - 原点
            public double Oy;
            public double X;
            public double Y;
            public double Vx;
            public double Vy;
            public double Life;
            public double Age;
            public double G = 3.0;      // 重力加速度，云朵/星光设为 0
        }
        private readonly List<Particle> particles = new List<Particle>();

        // 托盘
        private WF.NotifyIcon notify;
        private WF.ContextMenuStrip menu;
        private WF.ToolStripMenuItem topMostItem;
        private WF.ToolStripMenuItem autoStartItem;

        private DateTime nextToy = DateTime.MinValue;
        private DateTime nextSparkle = DateTime.MinValue;
        private DateTime nextSteam = DateTime.MinValue;

        // 自动左右走
        private DateTime nextWalk = DateTime.MinValue;
        private DateTime walkLogAt = DateTime.MinValue;
        private int walkDir = -1;              // -1 往左，+1 往右（素材本身朝左）
        private double walkPos = 0;            // 走路时自己维护的窗口横坐标（DIP），不依赖 Left 的取整回写
        private ScaleTransform flipT;
        private double flipCur = 1.0;         // 当前镜像系数（-1 = 镜像朝右，1 = 原样朝左），转身时在两者之间过渡
        private double flipTarget = 1.0;
        private double walkPhaseMs = 0;       // 走路帧的相位（ms），按播放速率累加，不等同于经过的时间
        private DateTime walkStartedAt = DateTime.MinValue;

        // 站着蹲一会儿（以前躲猫猫时蹲下的那个姿势）

        // 久坐/久躺的小变化
        private DateTime lastMove = DateTime.Now;

        // 全屏让位
        private bool yielded;
        private int fsFull;
        private int fsFree;
        private DateTime nextFsCheck = DateTime.MinValue;

        // -------------------------------------------------------- 构造

        public PetWindow()
        {
            cfg = Settings.Load(ConfigPath);
            LoadFrames();
            LoadPuff();

            Title = "小小桌宠";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = cfg.TopMost;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;

            BuildUi();
            ApplyScale(cfg.Scale, false);

            Loaded += OnLoaded;
            Closing += OnClosing;
            Closed += delegate { System.Windows.Application.Current.Shutdown(); };
            StateChanged += delegate { SyncTimerInterval(); };
            MouseRightButtonUp += delegate { ShowMenuAtCursor(); };
            MouseWheel += OnWheel;

            timer = new DispatcherTimer(DispatcherPriority.Render);
            timer.Interval = TimeSpan.FromMilliseconds(40);
            timer.Tick += Tick;
            timer.Start();

            now = DateTime.Now;
            startedAt = now;
            nextBlink = now.AddSeconds(2.5 + rnd.NextDouble() * 3);
            nextSmile = now.AddSeconds(18 + rnd.NextDouble() * 20);
            nextChatter = now.AddSeconds(12 + rnd.NextDouble() * 15);
            nextToy = now.AddSeconds(130 + rnd.NextDouble() * 110);
            nextWalk = now.AddSeconds(38 + rnd.NextDouble() * 55);
            if (DebugOn)
            {
                // debug.flag 里写 demo 时，几秒后依次演示打瞌睡、抱玩偶
                try
                {
                    string flag = File.ReadAllText(Path.Combine(AppDir, "debug.flag"));
                    if (flag.IndexOf("demo", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        nextToy = now.AddSeconds(8);
                        nextWalk = now.AddSeconds(10);
                        lastMove = now.AddSeconds(-95);
                    }
                }
                catch { }
            }
            nextSparkle = now.AddSeconds(2 + rnd.NextDouble() * 2);
            nextResistShow = now.AddSeconds(40 + rnd.NextDouble() * 50);
            blinkUntil = DateTime.MinValue;
            smileUntil = DateTime.MinValue;
        }

        // 帧解码宽度：源图 896×1485，但屏幕上最大也就 1.6 倍缩放后再乘 DPI 那么宽
        // （150% DPI 下约 390 物理像素）。按原图解码每帧要 1~5MB，59 帧白占几百 MB；
        // 这里按"最大显示尺寸"解码，正好 1:1 命中像素，再大的分辨率在屏幕上也看不出来。
        private static int FrameDecodeWidth()
        {
            double dpi = 1.0;
            try
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                    dpi = g.DpiX / 96.0;
            }
            catch { }
            if (dpi <= 0.1 || dpi > 4.0) dpi = 1.0;
            double maxCharW = BASE_HEIGHT * 1.6 * 0.605;      // 最大缩放（1.6 倍）下的角色宽度（DIP）
            int w = (int)Math.Ceiling(maxCharW * dpi);        // 换算成物理像素
            if (w < 360) w = 360;
            if (w > 896) w = 896;
            return w;
        }

        private void LoadFrames()
        {
            int decodeW = FrameDecodeWidth();
            string[] names = FrameNames;
            BitmapImage[] imgs = new BitmapImage[names.Length];

            // 59 张 PNG 约 44MB，串行解码要等一两秒；各自独立、解码后 Freeze，直接并行
            System.Threading.Tasks.Parallel.For(0, names.Length, i =>
            {
                string path = Path.Combine(FrameDir, names[i] + ".png");
                if (!File.Exists(path)) return;
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(path);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (decodeW < 896) bmp.DecodePixelWidth = decodeW;
                    bmp.EndInit();
                    bmp.Freeze();
                    imgs[i] = bmp;
                }
                catch { }
            });

            for (int i = 0; i < names.Length; i++)
            {
                if (imgs[i] != null) frames[names[i]] = imgs[i];
            }
            Log("decodeW=" + decodeW + " loaded=" + frames.Count + " px=" + (frames.ContainsKey("idle") ? frames["idle"].PixelWidth + "x" + frames["idle"].PixelHeight : "?") + " ms=" + clock.ElapsedMilliseconds);
            if (!frames.ContainsKey("idle"))
            {
                throw new FileNotFoundException("找不到角色素材，请确认 assets\\body_v1\\idle.png 存在。", "idle.png");
            }
            BitmapImage idleImg = frames["idle"];
            if (idleImg.PixelHeight > 0)
            {
                frameAspect = idleImg.PixelWidth / (double)idleImg.PixelHeight;
            }

            // 每帧的可见区域（归一化到整块画布），用来算摸头/捏脸热区
            string boxPath = Path.Combine(FrameDir, "frames.txt");
            if (File.Exists(boxPath))
            {
                foreach (string raw in File.ReadAllLines(boxPath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 5) continue;
                    try
                    {
                        frameBox[parts[0]] = new Rect(
                            double.Parse(parts[1], CultureInfo.InvariantCulture),
                            double.Parse(parts[2], CultureInfo.InvariantCulture),
                            double.Parse(parts[3], CultureInfo.InvariantCulture) - double.Parse(parts[1], CultureInfo.InvariantCulture),
                            double.Parse(parts[4], CultureInfo.InvariantCulture) - double.Parse(parts[2], CultureInfo.InvariantCulture));
                    }
                    catch { }
                }
            }
        }

        private void LoadPuff()
        {
            string path = Path.Combine(AppDir, "assets", "fx", "puff.png");
            if (!File.Exists(path)) return;
            BitmapImage b = new BitmapImage();
            b.BeginInit();
            b.UriSource = new Uri(path);
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.EndInit();
            b.Freeze();
            puff = b;
        }

        private FontFamily CuteFont;

        // 说话用的可爱字体：优先用随素材带的站酷快乐体（assets\fonts\zcool_kuaile.ttf），
        // 文件缺失或加载失败时退回系统自带的幼圆，再退不回就用雅黑
        private FontFamily LoadCuteFont()
        {
            try
            {
                string dir = Path.Combine(AppDir, "assets", "fonts");
                string file = Path.Combine(dir, "zcool_kuaile.ttf");
                if (File.Exists(file))
                {
                    FontFamily ff = new FontFamily(new Uri(dir + Path.DirectorySeparatorChar), "./#ZCOOL KuaiLe");
                    Typeface tf = new Typeface(ff, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                    GlyphTypeface gt;
                    if (tf.TryGetGlyphTypeface(out gt)) return ff;
                }
            }
            catch { }
            return new FontFamily("YouYuan, 幼圆, Microsoft YaHei UI, Microsoft YaHei");
        }

        private void BuildUi()
        {
            CuteFont = LoadCuteFont();
            root = new Grid();
            root.Background = null;
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions[0].Height = new GridLength(BUBBLE_SPACE);
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);

            // ---- 气泡
            bubbleHost = new Grid();
            bubbleHost.VerticalAlignment = VerticalAlignment.Bottom;
            bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
            bubbleHost.Margin = new Thickness(8, 0, 8, 2);
            Grid.SetRow(bubbleHost, 0);

            StackPanel bubbleStack = new StackPanel();
            bubbleStack.HorizontalAlignment = HorizontalAlignment.Center;

            bubble = new Border();
            bubble.CornerRadius = new CornerRadius(16);
            bubble.Background = new SolidColorBrush(Color.FromArgb(246, 253, 250, 243));
            bubble.BorderBrush = new SolidColorBrush(Color.FromArgb(200, 213, 196, 168));
            bubble.BorderThickness = new Thickness(1);
            bubble.Padding = new Thickness(14, 9, 14, 11);
            bubble.MaxWidth = 320;
            bubble.Opacity = 0;

            StackPanel textStack = new StackPanel();
            bubbleText = new TextBlock();
            bubbleText.TextWrapping = TextWrapping.Wrap;
            bubbleText.FontFamily = CuteFont;
            bubbleText.FontSize = 15;
            bubbleText.LineHeight = 23;
            bubbleText.Foreground = new SolidColorBrush(Color.FromRgb(74, 64, 50));
            bubbleText.TextAlignment = TextAlignment.Left;
            textStack.Children.Add(bubbleText);

            hugButton = new Border();
            hugButton.CornerRadius = new CornerRadius(11);
            hugButton.Background = new SolidColorBrush(Color.FromArgb(255, 250, 226, 232));
            hugButton.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 235, 176, 192));
            hugButton.BorderThickness = new Thickness(1);
            hugButton.Padding = new Thickness(12, 4, 12, 5);
            hugButton.Margin = new Thickness(0, 7, 0, 0);
            hugButton.HorizontalAlignment = HorizontalAlignment.Left;
            hugButton.Cursor = Cursors.Hand;
            hugButton.Visibility = Visibility.Collapsed;
            TextBlock hugText = new TextBlock();
            hugText.Text = "♡ 抱抱她";
            hugText.FontFamily = CuteFont;
            hugText.FontSize = 13;
            hugText.Foreground = new SolidColorBrush(Color.FromRgb(176, 78, 100));
            hugButton.Child = hugText;
            hugButton.MouseLeftButtonUp += delegate { DoHug(); };
            textStack.Children.Add(hugButton);

            bubble.Child = textStack;
            bubbleStack.Children.Add(bubble);

            // 气泡小尖角
            System.Windows.Shapes.Polygon tail = new System.Windows.Shapes.Polygon();
            bubbleTail = tail;
            PointCollection pts = new PointCollection();
            pts.Add(new Point(0, 0));
            pts.Add(new Point(15, 0));
            pts.Add(new Point(7.5, 8));
            tail.Points = pts;
            tail.Fill = new SolidColorBrush(Color.FromArgb(246, 253, 250, 243));
            tail.Width = 15;
            tail.Height = 8;
            tail.HorizontalAlignment = HorizontalAlignment.Center;
            tail.Margin = new Thickness(0, -1, 0, 0);
            bubbleStack.Children.Add(tail);

            bubbleHost.Children.Add(bubbleStack);
            root.Children.Add(bubbleHost);

            // ---- 角色
            charHost = new Grid();
            charHost.Background = null;
            Grid.SetRow(charHost, 1);

            charWrap = new Grid();
            charWrap.Background = null;

            charImage = new Image();
            charImage.Stretch = Stretch.Fill;
            charImage.HorizontalAlignment = HorizontalAlignment.Center;
            charImage.VerticalAlignment = VerticalAlignment.Bottom;
            charImage.SnapsToDevicePixels = false;
            RenderOptions.SetBitmapScalingMode(charImage, BitmapScalingMode.HighQuality);
            charImage.Cursor = Cursors.Hand;
            charWrap.Children.Add(charImage);

            scaleT = new ScaleTransform(1, 1);
            rotateT = new RotateTransform(0);
            translateT = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(scaleT);
            tg.Children.Add(rotateT);
            tg.Children.Add(translateT);
            charWrap.RenderTransform = tg;
            charWrap.RenderTransformOrigin = new Point(0.5, 0.94);

            charImage.MouseLeftButtonDown += OnCharDown;
            charImage.MouseMove += OnCharMove;
            charImage.MouseLeftButtonUp += OnCharUp;

            // 脚底影子：一律垫在角色下面，柔边椭圆，随缩放一起变
            shadowOval = new System.Windows.Shapes.Ellipse();
            shadowOval.HorizontalAlignment = HorizontalAlignment.Center;
            shadowOval.VerticalAlignment = VerticalAlignment.Bottom;
            shadowOval.IsHitTestVisible = false;
            RadialGradientBrush shg = new RadialGradientBrush();
            shg.Center = new Point(0.5, 0.62);
            shg.GradientOrigin = new Point(0.5, 0.62);
            shg.RadiusX = 0.5;
            shg.RadiusY = 0.5;
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(130, 116, 112, 110), 0.0));
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(78, 116, 112, 110), 0.45));
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(28, 116, 112, 110), 0.78));
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(0, 116, 112, 110), 1.0));
            shadowOval.Fill = shg;
            RenderOptions.SetBitmapScalingMode(shadowOval, BitmapScalingMode.HighQuality);
            charHost.Children.Add(shadowOval);

            charHost.Children.Add(charWrap);

            fx = new Canvas();
            fx.IsHitTestVisible = false;
            charHost.Children.Add(fx);

            root.Children.Add(charHost);
            Content = root;

            // ---- 好感度条（浮在她头顶上方；说话时让位给气泡）
            affBar = new Canvas();
            affBar.Width = AFF_BAR_W;
            affBar.Height = 30;
            affBar.HorizontalAlignment = HorizontalAlignment.Center;
            affBar.VerticalAlignment = VerticalAlignment.Bottom;
            affBar.Margin = new Thickness(0, 0, 0, 4);
            affBar.IsHitTestVisible = false;
            affBar.Opacity = 0.0;
            Grid.SetRow(affBar, 0);

            affTrack = new Border();
            affTrack.Width = AFF_BAR_W - 10;
            affTrack.Height = 11;
            affTrack.CornerRadius = new CornerRadius(5.5);
            affTrack.Background = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
            affTrack.BorderBrush = new SolidColorBrush(Color.FromArgb(130, 255, 226, 234));
            affTrack.BorderThickness = new Thickness(1);
            Canvas.SetLeft(affTrack, 5);
            Canvas.SetTop(affTrack, 4);
            affBar.Children.Add(affTrack);

            affFill = new Border();
            affFill.Height = 9;
            affFill.CornerRadius = new CornerRadius(4.5);
            affFill.Background = new LinearGradientBrush(
                Color.FromRgb(245, 167, 184), Color.FromRgb(238, 123, 150), 0);
            Canvas.SetLeft(affFill, 6);
            Canvas.SetTop(affFill, 5);
            affBar.Children.Add(affFill);

            affKnob = new Grid();
            affKnob.Width = 15;
            affKnob.Height = 15;
            System.Windows.Shapes.Ellipse knobBg = new System.Windows.Shapes.Ellipse();
            knobBg.Fill = new SolidColorBrush(Color.FromArgb(250, 255, 255, 255));
            knobBg.Stroke = new SolidColorBrush(Color.FromRgb(238, 108, 138));
            knobBg.StrokeThickness = 1.2;
            affKnob.Children.Add(knobBg);

            affHeart = new TextBlock();
            affHeart.Text = "♥";
            affHeart.FontFamily = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI");
            affHeart.FontSize = 9.5;
            affHeart.Foreground = new SolidColorBrush(Color.FromRgb(238, 108, 138));
            affHeart.HorizontalAlignment = HorizontalAlignment.Center;
            affHeart.VerticalAlignment = VerticalAlignment.Center;
            affHeart.Margin = new Thickness(0, -1, 0, 0);
            affKnob.Children.Add(affHeart);
            affKnob.IsHitTestVisible = false;
            affBar.Children.Add(affKnob);

            affLabel = new TextBlock();
            affLabel.Width = AFF_BAR_W;
            affLabel.TextAlignment = TextAlignment.Center;
            affLabel.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
            affLabel.FontSize = 9.5;
            affLabel.Foreground = new SolidColorBrush(Color.FromRgb(158, 106, 120));
            Canvas.SetLeft(affLabel, 0);
            Canvas.SetTop(affLabel, 16);
            affBar.Children.Add(affLabel);

            root.Children.Add(affBar);

            // ---- 看书时间条（同一套圆角样式，叠在好感度条上方）
            studyBar = new Canvas();
            studyBar.Width = AFF_BAR_W;
            studyBar.Height = 30;
            studyBar.HorizontalAlignment = HorizontalAlignment.Center;
            studyBar.VerticalAlignment = VerticalAlignment.Bottom;
            studyBar.Margin = new Thickness(0, 0, 0, 34);
            studyBar.IsHitTestVisible = false;
            studyBar.Opacity = 0.0;
            Grid.SetRow(studyBar, 0);

            studyTrack = new Border();
            studyTrack.Width = AFF_BAR_W - 10;
            studyTrack.Height = 11;
            studyTrack.CornerRadius = new CornerRadius(5.5);
            studyTrack.Background = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
            studyTrack.BorderBrush = new SolidColorBrush(Color.FromArgb(130, 246, 214, 170));
            studyTrack.BorderThickness = new Thickness(1);
            Canvas.SetLeft(studyTrack, 5);
            Canvas.SetTop(studyTrack, 4);
            studyBar.Children.Add(studyTrack);

            studyFill = new Border();
            studyFill.Height = 9;
            studyFill.CornerRadius = new CornerRadius(4.5);
            studyFill.Background = StudyFillRun;
            Canvas.SetLeft(studyFill, 6);
            Canvas.SetTop(studyFill, 5);
            studyBar.Children.Add(studyFill);

            studyIcon = new TextBlock();
            studyIcon.Text = "✎";
            studyIcon.FontFamily = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI");
            studyIcon.FontSize = 11;
            studyIcon.Foreground = new SolidColorBrush(Color.FromRgb(198, 138, 62));
            studyBar.Children.Add(studyIcon);

            studyLabel = new TextBlock();
            studyLabel.Width = AFF_BAR_W;
            studyLabel.TextAlignment = TextAlignment.Center;
            studyLabel.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
            studyLabel.FontSize = 9.5;
            studyLabel.Foreground = new SolidColorBrush(Color.FromRgb(150, 112, 66));
            Canvas.SetLeft(studyLabel, 0);
            Canvas.SetTop(studyLabel, 16);
            studyBar.Children.Add(studyLabel);

            root.Children.Add(studyBar);

            SetImage("idle");
        }

        // -------------------------------------------------------- 尺寸与位置

        private void ApplyScale(double scale, bool keepAnchor)
        {
            double s = Math.Max(0.7, Math.Min(1.6, scale));
            double prevW = Width;
            double prevH = Height;
            cfg.Scale = s;
            charSize = BASE_HEIGHT * s;
            charW = charSize * frameAspect;
            double w = Math.Max(charW + 24.0, 300.0);
            double h = charSize + BUBBLE_SPACE;

            if (keepAnchor && !double.IsNaN(Left) && prevW > 0)
            {
                Left += (prevW - w) * 0.5;
                Top += (prevH - h);
            }

            Width = w;
            Height = h;
            ApplyImageBox();
            shadowOval.Width = Math.Max(50.0, charW * 0.72);
            shadowOval.Height = Math.Max(9.0, charSize * 0.048);
            bubble.MaxWidth = w - 26;
            bubbleHost.Width = w;
            ClampToScreen();
        }

        private void ClampToScreen()
        {
            Rect wa = SystemParameters.WorkArea;
            if (double.IsNaN(Left) || double.IsNaN(Top)) return;
            double maxLeft = wa.Right - charW * 0.55;
            double minLeft = wa.Left - charW * 0.45;
            double maxTop = wa.Bottom - charSize * 0.85 - 4;
            double minTop = wa.Top - BUBBLE_SPACE * 0.6;
            if (Left > maxLeft) Left = maxLeft;
            if (Left < minLeft) Left = minLeft;
            if (Top > maxTop) Top = maxTop;
            if (Top < minTop) Top = minTop;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!double.IsNaN(cfg.X) && !double.IsNaN(cfg.Y))
            {
                Left = cfg.X;
                Top = cfg.Y;
            }
            else
            {
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 16;
                Top = wa.Bottom - Height;
            }
            ClampToScreen();
            if (AffTier() == 0) GoCorner(false);      // 抗拒期只在右下角蹲着
            BuildTray();
            if (AffTier() == 0)
                Say("……哼。", 4.0);
            else
                Say("下来啦，我就在这儿陪着你 (｡･ω･｡)ﾉ", 5.0);
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            cfg.X = Left;
            cfg.Y = Top;
            cfg.Save(ConfigPath);
            if (notify != null) { notify.Visible = false; notify.Dispose(); notify = null; }
        }

        private void ExitApp()
        {
            cfg.X = Left;
            cfg.Y = Top;
            cfg.Save(ConfigPath);
            if (notify != null) { notify.Visible = false; notify.Dispose(); }
            System.Windows.Application.Current.Shutdown();
        }

        // -------------------------------------------------------- 输入

        private Point CursorDip()
        {
            POINT p;
            Desk.GetCursorPos(out p);
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src == null) return new Point(p.X, p.Y);
            return src.CompositionTarget.TransformFromDevice.Transform(new Point(p.X, p.Y));
        }

        private Zone ZoneAt(double nx, double ny)
        {
            Rect b = CurrentBox();
            double rx = (nx - b.X) / Math.Max(0.01, b.Width);
            double ry = (ny - b.Y) / Math.Max(0.01, b.Height);
            if (rx < -0.03 || rx > 1.03 || ry < -0.03 || ry > 1.03) return Zone.Move;

            if (ry >= 0.23 && ry <= 0.34)
            {
                if (rx >= 0.31 && rx <= 0.47) return cfg.EnablePinch ? Zone.CheekL : Zone.Head;
                if (rx >= 0.53 && rx <= 0.69) return cfg.EnablePinch ? Zone.CheekR : Zone.Head;
            }
            if (ry <= 0.40 && rx >= 0.12 && rx <= 0.88) return Zone.Head;
            return Zone.Move;
        }

        private Rect CurrentBox()
        {
            Rect r;
            if (currentFrame != null && frameBox.TryGetValue(currentFrame, out r) && r.Width > 0.02 && r.Height > 0.02) return r;
            if (frameBox.TryGetValue("idle", out r)) return r;
            return new Rect(0.1, 0.06, 0.8, 0.93);
        }

        private void OnCharDown(object sender, MouseButtonEventArgs e)
        {
            if (state == St.Walk) SetState(St.Idle, 0);     // 一碰就停下站好
            Point p = e.GetPosition(charImage);
            double nx = p.X / Math.Max(1.0, charImage.ActualWidth);
            double ny = p.Y / Math.Max(1.0, charImage.ActualHeight);
            dragZone = ZoneAt(nx, ny);
            dragStartCursor = CursorDip();
            dragStartWindow = new Point(Left, Top);
            dragStartLocal = p;
            dragTravel = 0;
            gotPet = false;
            gotPinch = false;
            dragging = true;
            pressAt = now;
            charImage.CaptureMouse();
            lastTouch = now;
            lastMove = now;
            Log("down zone=" + dragZone + " nx=" + nx.ToString("0.000") + " ny=" + ny.ToString("0.000") + " act=" + charImage.ActualWidth.ToString("0") + "x" + charImage.ActualHeight.ToString("0") + " win=" + Left.ToString("0") + "," + Top.ToString("0"));

            if (dragZone == Zone.Head && state == St.Crying)
            {
                sootheSeconds = 0;
            }
            e.Handled = true;
        }

        private void OnCharMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            Point cur = CursorDip();
            double dx = cur.X - dragStartCursor.X;
            double dy = cur.Y - dragStartCursor.Y;
            dragTravel = Math.Max(dragTravel, Math.Abs(dx) + Math.Abs(dy));

            if (dragZone == Zone.Move)
            {
                if (AffTier() == 0)
                {
                    // 好感太低，拉不动她；只是死抓着地面
                    if (!resistDragSaid && dragTravel > 10)
                    {
                        resistDragSaid = true;
                        Say("不、不动！(＞﹏＜)", 3.0);
                        SpawnMark("✕", 2);
                    }
                    return;
                }
                Left = dragStartWindow.X + dx;
                Top = dragStartWindow.Y + dy;
                ClampToScreen();
                    return;
            }

            if (dragZone == Zone.Head)
            {
                if (state == St.Crying)
                {
                    return;
                }
                if (cfg.EnablePet && !gotPet && dragTravel > 9 && state != St.FeedBase && state != St.FeedReady && state != St.Chew)
                {
                    gotPet = true;
                    AddAffection(5.0);          // 摸一次头 +5
                    SpawnCloudRing(12, 0.8);     // 被摸时身边浮起一圈云泡
                    if (studyWaitingPet)
                    {
                        studyWaitingPet = false;
                        StartStudy(cfg.StudyMinutes);
                        return;
                    }
                    SetState(St.Pet, 0);
                    mood = Math.Min(100.0, mood + 2);
                    if (rnd.Next(3) == 0) Say(Lines.Pick(rnd, Lines.Pet), 3.5);
                }
                if (gotPet && now >= petHeartAt)
                {
                    if (AffTier() >= 1) SpawnHeart(2);
                    petHeartAt = now.AddMilliseconds(230);
                }
                // 抓着脑袋也能把她挪走：拖得远一点就是“拎起来走”，轻轻挪只是摸头
                if (dragTravel > 26 && AffTier() != 0)
                {
                    Left = dragStartWindow.X + dx;
                    Top = dragStartWindow.Y + dy;
                    ClampToScreen();
                        }
                return;
            }

            if ((dragZone == Zone.CheekL || dragZone == Zone.CheekR) && cfg.EnablePinch)
            {
                if (!gotPinch && dragTravel > 10)
                {
                    gotPinch = true;
                    Log("pinch trigger travel=" + dragTravel.ToString("0.0"));
                    DoPinch(dragZone == Zone.CheekL);
                }
            }
        }

        private void OnCharUp(object sender, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            charImage.ReleaseMouseCapture();

            if (dragZone == Zone.Move)
            {
                if (AffTier() == 0) { resistDragSaid = false; return; }
                cfg.X = Left;
                cfg.Y = Top;
                cfg.Save(ConfigPath);
                return;
            }

            if (dragZone == Zone.Head)
            {
                if (gotPet)
                {
                    if (state == St.Pet) SetState(St.Idle, 0);
                    mood = Math.Min(100.0, mood + 3);
                }
                else if (dragTravel < 8 && (now - pressAt).TotalSeconds < 0.55)
                {
                    Poke();
                }
                if (dragTravel > 26 && AffTier() != 0)
                {
                    cfg.X = Left;
                    cfg.Y = Top;
                    cfg.Save(ConfigPath);
                }
            }
            sootheSeconds = 0;
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            double step = e.Delta > 0 ? 0.05 : -0.05;
            ApplyScale(cfg.Scale + step, true);
            cfg.Save(ConfigPath);
            e.Handled = true;
        }

        private void Poke()
        {
            if (state == St.Crying || state == St.AskHug)
            {
                Say(Lines.Pick(rnd, Lines.Soothe), 3.2);
                return;
            }
            Say(Lines.Pick(rnd, Lines.Poke), 2.8);
            mood = Math.Min(100.0, mood + 0.6);
            AddAffection(0.8);
            Hop();
            SpawnMark("♪", 1);
        }

        // -------------------------------------------------------- 状态机

        private void SetState(St s, double seconds)
        {
            if (s != state) Log("state " + state + " -> " + s + (seconds > 0 ? " (" + seconds + "s)" : ""));
            state = s;
            stateStart = now;
            timeLimited = seconds > 0;
            stateUntil = now.AddSeconds(seconds);
            // 卡顿的根子之一：定时器原来固定 40ms，而走路每帧要么 86ms 要么 43ms，
            // 都不是 40 的整数倍，帧与帧的间隔只能凑成 80/120ms 之类，忽长忽短；
            // 窗口位置也跟着 40ms 一跳一跳。走路时把刷新改成 21.5ms（86 和 43 都是它的整数倍），
            // 每帧停留时长精确、位移也细到 1 个 DIP 左右。不走的时候仍是 40ms，不多吃 CPU
            SyncTimerInterval();
            if (s == St.Walk)
            {
                walkPhaseMs = 0;
                walkStartedAt = now;
            }
            else if (flipT != null)
            {
                // 离开走路时立刻回到正面（别让她在待机里还转一圈）
                flipCur = 1.0;
                flipTarget = 1.0;
                flipT.ScaleX = 1.0;
            }
            if (s == St.Idle)
            {
                hugButton.Visibility = Visibility.Collapsed;
            }
            if (s == St.AskHug)
            {
                SetImage("asking_hug");
            }
        }

        private void OnTimeout()
        {
            switch (state)
            {
                case St.PinchL:
                case St.PinchR:
                    if (pinchCount >= 4)
                    {
                        SetState(St.Crying, 0);
                        Say(Lines.Pick(rnd, Lines.Cry), 6.0);
                        SpawnMark("！", 2);
                        mood = Math.Max(8.0, mood - 20);
                    }
                    else
                    {
                        St lv = pinchCount == 1 ? St.Annoyed1 : (pinchCount == 2 ? St.Annoyed2 : St.Annoyed3);
                        SetState(lv, 2.8);
                    }
                    break;
                case St.Annoyed1:
                case St.Annoyed2:
                case St.Annoyed3:
                    SetState(St.Idle, 0);
                    break;
                case St.FeedBase:
                    SetImage("feeding_ready");
                    SetState(St.FeedReady, 2.0);
                    break;
                case St.FeedReady:
                    chewLeft = 6;
                    chewTimer = 0.3;
                    SetState(St.Chew, 0);
                    break;
                case St.Hug:
                    SetState(St.Idle, 0);
                    mood = Math.Min(100.0, mood + 6);
                    Say(Lines.Pick(rnd, Lines.HugDone), 4.0);
                    SpawnHeart(4);
                    break;
                case St.Pet:
                    SetState(St.Idle, 0);
                    break;
                case St.Toy:
                    SetState(St.Idle, 0);
                    ScheduleToy(150, 260);
                    break;
                case St.Walk:
                    SetState(St.Idle, 0);
                    Log("walk end left=" + Left.ToString("0"));
                    ScheduleWalk(40, 90);
                    break;
            }
        }

        private void DoPinch(bool left)
        {
            if (now < pinchCooldown) return;
            if (state == St.Crying || state == St.AskHug) return;
            pinchCooldown = now.AddSeconds(1.0);
            pinchCount++;
            lastPinch = now;
            Log("DoPinch left=" + left + " count=" + pinchCount);
            mood = Math.Max(0.0, mood - 7);
            AddAffection(-4.0);
            SetState(left ? St.PinchL : St.PinchR, 0.55);
            SpawnMark("✕", 1);
            if (pinchCount == 1) Say(Lines.Pick(rnd, Lines.Pinch1), 3.4);
            else if (pinchCount == 2) Say(Lines.Pick(rnd, Lines.Pinch2), 3.4);
            else if (pinchCount == 3) Say(Lines.Pick(rnd, Lines.Pinch3), 3.6);
            else Say("……真的哭了。", 3.0);
        }

        private void DoHug()
        {
            if (state == St.Hug) return;
            if (AffTier() == 0)
            {
                Say("才、才不给你抱。", 3.0);
                SpawnMark("✕", 2);
                return;
            }
            pinchCount = 0;
            SetState(St.Hug, 6.5);
            mood = Math.Min(100.0, mood + 15);
            AddAffection(10.0);            // 抱一抱 +10
            lastTouch = now;
            Say("抱抱——", 2.0);
            SpawnHeart(6);
            SpawnCloudRing(13, 0.95);
            SetImage("hugging");
        }

        private void Feed()
        {
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (state == St.Crying || state == St.AskHug)
            {
                Say(Lines.Pick(rnd, Lines.NoFeed), 3.5);
                return;
            }
            if (state == St.Study)
            {
                studyPaused = true;
            }
            if (AffTier() == 0)
            {
                Say("不吃。拿走。", 3.0);
                SpawnMark("✕", 2);
                return;
            }
            pinchCount = 0;
            SetState(St.FeedBase, 1.5);
            SetImage("feeding_base");
            Say(Lines.Pick(rnd, Lines.Feed), 3.0);
        }

        private void FinishFeed()
        {
            hunger = Math.Max(0.0, hunger - 45);
            lastFeed = now;
            mood = Math.Min(100.0, mood + 7);
            AddAffection(5.0);            // 喂一顿 +5
            lastTouch = now;
            Say(Lines.Pick(rnd, Lines.FeedDone), 4.0);
            SpawnHeart(3);
            if (studyPaused)
            {
                studyPaused = false;
                SetState(St.Study, 0);
            }
            else
            {
                SetState(St.Idle, 0);
            }
        }

        private void StartStudy(int minutes)
        {
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (AffTier() == 0)
            {
                Say("不看书。今天不看书。", 3.0);
                return;
            }
            cfg.StudyMinutes = Math.Max(1, Math.Min(120, minutes));
            cfg.Save(ConfigPath);
            lastTouch = now;
            studyTotal = minutes * 60.0;
            studyLeft = studyTotal;
            studyWaitingPet = false;
            studyPaused = false;
            onceStudyTip = true;
            pinchCount = 0;
            SetState(St.Study, 0);
            SetImage("study");
            Say(Lines.Pick(rnd, Lines.Study), 4.0);
            SpawnMark("✎", 1);
        }

        private void StopStudy()
        {
            if (state != St.Study) return;
            studyWaitingPet = true;
            SetState(St.Idle, 0);
            Say("好，休息一下。", 3.0);
        }

        private void FinishStudy()
        {
            studyWaitingPet = true;
            SetState(St.Idle, 0);
            mood = Math.Min(100.0, mood + 4);
            AddAffection(studyTotal / 300.0);    // 每陪看书 5 分钟 +1
            lastTouch = now;
            Say(Lines.Pick(rnd, Lines.StudyDone), 5.5);
            SpawnHeart(2);
        }

        // -------------------------------------------------------- 每帧

        // 定时器频率按"现在有没有事要动"来定，而不是一直 25fps：
        //   走路 20.83ms（每帧 41.67ms 拆两刷，位置细到 1 DIP）
        //   有粒子/气泡/条在淡入淡出 40ms
        //   完全静止（待机、没粒子、气泡收起）100ms —— 这一档占了绝大部分时间
        //   收进托盘 500ms（Tick 里还会直接 return，等于只剩心跳）
        private void SyncTimerInterval()
        {
            if (timer == null) return;
            TimeSpan want;
            if (!IsVisible || WindowState == WindowState.Minimized) want = TimeSpan.FromMilliseconds(500);
            else if (state == St.Walk) want = TimeSpan.FromMilliseconds(20.83);
            else if (IsCalm()) want = TimeSpan.FromMilliseconds(100);
            else want = TimeSpan.FromMilliseconds(40);
            if (timer.Interval != want) timer.Interval = want;
        }

        // 真的没什么在动：这时不需要 25fps，眨眼延迟 60ms 也看不出来
        private bool IsCalm()
        {
            if (state != St.Idle || dragging) return false;
            if (particles.Count > 0) return false;
            if (bubbleAlpha > 0.004 || hugButton.Opacity > 0.004) return false;
            if (affBar != null && affBar.Opacity < 0.995) return false;
            if (studyBar != null && studyBar.Opacity > 0.005) return false;
            return true;
        }

        private void Tick(object sender, EventArgs e)
        {
            // 收进托盘 / 被 Win+D 最小化时不推进任何动画：直接返回，CPU 降到 0。
            // （以前这里照样 25fps 跑完整套 UI 计算，只是画不出来，纯浪费）
            long ticksNow = clock.ElapsedTicks;
            if (!IsVisible || WindowState == WindowState.Minimized)
            {
                lastClockTicks = ticksNow;
                return;
            }

            // dt 用高精度计时器算，不用 DateTime.Now：系统时钟只有 ~15.6ms 的粒度，
            // 刷新提到 21.5ms 之后两次 Tick 常常读到同一个时刻（dt=0），会被下面的兜底值 0.033 顶掉，
            // 位置就被多推进一大截——走路会比设定的速度还快 7 成
            now = DateTime.Now;
            if (lastClockTicks > 0)
                dt = (ticksNow - lastClockTicks) / (double)Stopwatch.Frequency;
            lastClockTicks = ticksNow;
            if (dt <= 0.0 || dt > 0.5) dt = 0.033;

            UpdateStats();
            UpdateAffection();

            if (timeLimited && now >= stateUntil)
            {
                timeLimited = false;
                OnTimeout();
            }

            UpdateProgress();
            UpdateIdleActs();
            UpdateWalk();
            UpdateSparkle();
            UpdateFullscreen();
            UpdateBlink();
            UpdateFrame();
            UpdateFlip();
            UpdateTransforms();

            if (state == St.Crying && sootheSeconds > 1.4)
            {
                sootheSeconds = 0;
                SetState(St.AskHug, 0);
                Say(Lines.Pick(rnd, Lines.AskHug), 8.0);
                SetImage("asking_hug");
                hugButton.Visibility = Visibility.Visible;
            }

            UpdateParticles();
            UpdateBubble();
            UpdateChatter();
            UpdateAffBar();
            UpdateStudyBar();
            SyncTimerInterval();     // 按"这一帧之后还有没有东西在动"决定下一帧的间隔
        }

        private void UpdateStats()
        {
            if (now - lastFeed > TimeSpan.FromSeconds(95))
            {
                hunger = Math.Min(100.0, hunger + dt * 0.55);
                if (now - lastFeed > TimeSpan.FromSeconds(95)) lastFeed = now;
            }
            if (now - lastTouch > TimeSpan.FromSeconds(240))
            {
                mood = Math.Max(10.0, mood - dt * 0.06);
            }
            if (now - lastPinch > TimeSpan.FromSeconds(26)) pinchCount = 0;
        }

        private void UpdateProgress()
        {
            if (state == St.Study && !studyPaused)
            {
                studyLeft -= dt;
                if (studyLeft <= 0)
                {
                    studyLeft = 0;
                    FinishStudy();
                }
            }

            if (state == St.Chew)
            {
                chewTimer -= dt;
                if (now >= nextSteam)
                {
                    nextSteam = now.AddSeconds(0.5);
                    SpawnSteam(1 + rnd.Next(2));
                }
                if (chewTimer <= 0)
                {
                    chewTimer = 0.34;
                    chewLeft--;
                    if (chewLeft <= 0) FinishFeed();
                }
            }

            if (state == St.Pet && dragging)
            {
                mood = Math.Min(100.0, mood + dt * 1.5);
            }

            if (dragging && dragZone == Zone.Head && state == St.Crying)
            {
                sootheSeconds += dt;
            }
        }

        private void UpdateBlink()
        {
            if (state != St.Idle) return;

            // 排查用（同目录有 debug.flag 时）：眨眼拉长到 650ms、0.8 秒一循环，方便截图核对
            if (DebugOn)
            {
                blinkUntil = now.AddMilliseconds(650);
                nextBlink = now.AddSeconds(0.8);
                return;
            }

            // 眨眼：3.5~8.5 秒一次，闭眼 120ms；大约三成机会紧接着再眨一下（连眨两下更自然，
            // 但只允许连两下，不然会一路眨下去）
            if (now >= nextBlink)
            {
                blinkUntil = now.AddMilliseconds(120);
                Log("blink");
                if (rnd.NextDouble() < 0.28 && !blinkChained)
                {
                    blinkChained = true;
                    nextBlink = now.AddSeconds(0.19 + rnd.NextDouble() * 0.06);
                }
                else
                {
                    blinkChained = false;
                    nextBlink = now.AddSeconds(3.5 + rnd.NextDouble() * 5.0);
                }
            }

            // 眯眼笑：隔二三十秒弯一下眼睛
            if (now >= nextSmile)
            {
                smileUntil = now.AddSeconds(1.6);
                Log("smile");
                nextSmile = now.AddSeconds(22 + rnd.NextDouble() * 40);
            }
        }

        private string FrameForState()
        {
            int tier = AffTier();
            if (dragging && tier == 0) return "cling";      // 拉她也不动，死抓住地面
            if (tier == 0 && (state == St.Idle || state == St.Pet)) return "resist_a";

            switch (state)
            {
                case St.Pet: return "petting";
                case St.PinchL: return "pinch_left";
                case St.PinchR: return "pinch_right";
                case St.Annoyed1: return "annoyed_1";
                case St.Annoyed2: return "annoyed_2";
                case St.Annoyed3: return "annoyed_3";
                case St.Crying: return "crying";
                case St.AskHug: return "asking_hug";
                case St.Hug: return "hugging";
                case St.FeedBase: return "feeding_base";
                case St.FeedReady: return "feeding_ready";
                case St.Chew:
                    return ((int)(now - stateStart).TotalMilliseconds / 340) % 2 == 0 ? "feeding_chew" : "feeding_base";
                case St.Study:
                    return studyLeft < studyTotal * 0.35 ? "study_tired" : "study";
                case St.Toy:
                    {
                        // 抱小狐狸：12 帧来回循环。每段时长按相邻帧位移量分配（跨度大的段走得快、跨度小的段走得慢），
                        // 整体节奏均匀，单程约 2.3 秒，比原先每帧 150ms 明显慢一些
                        long el2 = (long)(now - stateStart).TotalMilliseconds;
                        long per = ToyTotalMs;                     // 预计算，不再每帧求和
                        long pt = el2 % (per * 2);
                        if (pt >= per) pt = per * 2 - pt;   // 往返
                        int idx2 = 0;
                        long acc2 = 0;
                        for (int i2 = 0; i2 < ToyStepMs.Length; i2++)
                        {
                            acc2 += ToyStepMs[i2];
                            if (pt < acc2) { idx2 = i2; break; }
                        }
                        return ToyFrames[idx2];
                    }
                case St.Walk:
                    {
                        // 走路：27 帧按源视频 24fps 原速播放（每帧 41.67ms），循环闭合。
                        // 相位用 walkPhaseMs（按播放速率累加），起步/收尾减速时步频跟着变慢，脚不打滑
                        int idx = (int)((walkPhaseMs % WALK_TOTAL_MS) / WALK_FRAME_MS);
                        if (idx < 0) idx = 0;
                        if (idx >= WalkFrames.Length) idx = WalkFrames.Length - 1;
                        return WalkFrames[idx];
                    }
                default:
                    if (tier == 0) return "resist_a";       // 抗拒期：扣着盆抱臂，赖在原地
                    if (now < resistShowUntil) return "resist_b";   // 小心翼翼期偶尔抗议一下
                    if (now < blinkUntil) return "idle_blink";
                    if (now < smileUntil) return "blink";
                    return "idle";
            }
        }

        private void UpdateFrame()
        {
            string name = FrameForState();
            if (name != currentFrame) SetImage(name);
            // 走路素材本身朝左：往右走时水平镜像
            bool flip = (state == St.Walk && walkDir > 0);
            ApplyFlip(flip);
        }

        private void ApplyFlip(bool flip)
        {
            if (flipT == null)
            {
                flipT = new ScaleTransform(1, 1);
                charImage.RenderTransformOrigin = new Point(0.5, 0.5);
                charImage.RenderTransform = flipT;
            }
            // 只是设定目标：真正的镜像由 UpdateFlip 在 0.16 秒里把 ScaleX 从 1 走到 -1，
            // 中间会经过 0（侧面对着你），看着就是"转身"，不再是瞬间翻面
            flipTarget = flip ? -1.0 : 1.0;
        }

        private void UpdateFlip()
        {
            if (flipT == null) return;
            double step = dt / 0.16;
            if (flipCur < flipTarget) flipCur = Math.Min(flipTarget, flipCur + step);
            else if (flipCur > flipTarget) flipCur = Math.Max(flipTarget, flipCur - step);
            // 转身时给一点"挤压"：越过 0 附近稍微变窄，像真的转了个身
            double squash = 1.0 - 0.18 * Math.Max(0.0, 1.0 - Math.Abs(flipCur) * 1.6);
            flipT.ScaleX = flipCur * squash;
        }

        // 开步的瞬间直接到位：站着是正面、走路要侧身，这一步是换整套图，不需要再转一圈
        private void SnapFlip()
        {
            flipCur = flipTarget;
            if (flipT != null) flipT.ScaleX = flipCur;
        }

        // -------------------------------------------------------- 好感度
        // 0~49 抗拒期：扣着盆抱臂、赖在右下角、拉不动；50~100 小心翼翼；101~200 全解锁

        private int AffTier()
        {
            double a = cfg.Affection;
            if (a < AffLow) return 0;
            if (a <= AffHigh) return 1;
            return 2;
        }

        private void AddAffection(double d)
        {
            int before = AffTier();
            cfg.Affection = Math.Max(0.0, Math.Min(AffMax, cfg.Affection + d));
            int after = AffTier();
            if (before != after)
            {
                Log("affection tier " + before + " -> " + after + " (" + cfg.Affection.ToString("0") + ")");
                OnTierChanged(before, after);
            }
        }

        private void OnTierChanged(int before, int after)
        {
            cfg.Save(ConfigPath);
            if (after == 0)
            {
                SetState(St.Idle, 0);
                resistDragSaid = false;
                resistShowUntil = DateTime.MinValue;
                GoCorner(true);
                Say("哼，不跟你玩了。", 4.0);
                SpawnMark("✕", 2);
            }
            else if (after == 1)
            {
                SetState(St.Idle, 0);
                Say("……勉强理你一下。", 4.0);
            }
            else
            {
                SetState(St.Idle, 0);
                Say("好啦好啦，最喜欢你了 (〃ω〃)", 4.0);
                SpawnHeart(5);
            }
        }

        // 右下角：她贴到屏幕右下边缘蹲守
        private Point CornerPos()
        {
            Rect wa = SystemParameters.WorkArea;
            double l = wa.Right - charW * 0.5 - Width * 0.5 - 8;
            double t = wa.Bottom - Height;
            if (double.IsNaN(l)) l = wa.Right - Width;
            return new Point(l, t);
        }

        private void GoCorner(bool animate)
        {
            Point p = CornerPos();
            Left = p.X;
            Top = p.Y;
            ClampToScreen();
        }

        private void KeepCorner()
        {
            Point p = CornerPos();
            if (Math.Abs(Left - p.X) > 8 || Math.Abs(Top - p.Y) > 8) GoCorner(true);
        }

        private void UpdateAffection()
        {
            // 三十分钟没人理：好感 -1，并小声抱怨一句
            if (now - lastTouch > TimeSpan.FromMinutes(30))
            {
                lastTouch = now;
                int before = AffTier();
                AddAffection(-1.0);
                if (before == AffTier() && state == St.Idle)
                {
                    Say(Lines.Pick(rnd, Lines.Neglect), 6.0);
                    Log("neglect -1 -> " + cfg.Affection.ToString("0.#"));
                }
            }

            if (AffTier() == 0)
            {
                KeepCorner();
                return;
            }

            // 小心翼翼期：偶尔突然摆出扣盆抗议的样子
            if (AffTier() == 1)
            {
                if (now >= nextResistShow && state == St.Idle && !dragging)
                {
                    resistShowUntil = now.AddSeconds(2.6);
                    nextResistShow = now.AddSeconds(45 + rnd.NextDouble() * 70);
                    Log("resist show");
                }
            }
        }

        private void UpdateStudyBar()
        {
            if (studyBar == null) return;
            bool show = state == St.Study && IsVisible;
            if (show)
            {
                // 暂停时的配色只在切换那一刻换，别每帧 new 一个渐变刷
                if (studyPaused != studyShownPaused)
                {
                    studyShownPaused = studyPaused;
                    studyFill.Background = studyPaused ? StudyFillPause : StudyFillRun;
                }

                double ratio = studyTotal > 0 ? Math.Max(0.0, Math.Min(1.0, studyLeft / studyTotal)) : 0.0;
                double fw = Math.Max(4.0, (AFF_BAR_W - 12.0) * ratio);
                if (studyShownW < 0 || Math.Abs(fw - studyShownW) > 0.4)
                {
                    studyShownW = fw;
                    studyFill.Width = fw;
                    Canvas.SetLeft(studyIcon, 5 + fw - 8);
                    Canvas.SetTop(studyIcon, -1);
                }

                int left = (int)Math.Round(studyLeft);
                if (left != studyShownSec)
                {
                    studyShownSec = left;
                    studyLabel.Text = "看书 " + (left / 60) + ":" + (left % 60).ToString("00");
                }
            }
            FadeCanvas(studyBar, (show && bubbleAlpha <= 0.35) ? 1.0 : 0.0, 6.0);
        }


        private void UpdateAffBar()
        {
            if (affBar == null) return;

            // 宽度、文字、配色只在值真的变了才写。以前三段每帧都赋值，WPF 会认为
            // "进度条变了"并重画整条，25fps 不停歇，是待机时最大的 CPU 开销
            double ratio = Math.Max(0.0, Math.Min(1.0, cfg.Affection / AffMax));
            double fillW = Math.Max(6.0, (AFF_BAR_W - 12.0) * ratio);
            if (affShownW < 0 || Math.Abs(fillW - affShownW) > 0.4)
            {
                affShownW = fillW;
                affFill.Width = fillW;
                Canvas.SetLeft(affKnob, 5 + fillW - 7.5);
                Canvas.SetTop(affKnob, 2);
            }

            int val = (int)Math.Round(cfg.Affection, MidpointRounding.AwayFromZero);
            if (val != affShownVal)
            {
                affShownVal = val;
                affLabel.Text = val.ToString() + " / 200";
            }

            int tier = AffTier();
            if (tier != affShownTier)
            {
                affShownTier = tier;
                if (tier == 0) { affFill.Background = AffFillLow; affHeart.Foreground = AffHeartLow; }
                else if (tier == 1) { affFill.Background = AffFillMid; affHeart.Foreground = AffHeartMid; }
                else { affFill.Background = AffFillHigh; affHeart.Foreground = AffHeartHigh; }
            }

            FadeCanvas(affBar, (bubbleAlpha > 0.35 || !IsVisible) ? 0.0 : 1.0, 6.0);
        }

        // 统一透明度缓动：接近目标就一步到位，免得小数点后无穷小的变化逼 WPF 每帧重绘
        private void FadeCanvas(Canvas el, double target, double speed)
        {
            double cur = el.Opacity;
            double diff = target - cur;
            if (Math.Abs(diff) < 0.004)
            {
                if (cur != target) el.Opacity = target;
                return;
            }
            double next = cur + diff * Math.Min(1.0, dt * speed);
            el.Opacity = (Math.Abs(target - next) < 0.01) ? target : next;
        }


        private void UpdateSparkle()
        {
            if (!IsVisible) return;
            if (state != St.Idle) return;
            if (hugButton != null && bubbleAlpha > 0.4) return;
            if (now < nextSparkle) return;
            nextSparkle = now.AddSeconds(1.6 + rnd.NextDouble() * 2.4);
            SpawnSparkle(1 + rnd.Next(2));
        }

        // -------------------------------------------------------- 抱玩偶

        private void ScheduleToy(double a, double b)
        {
            nextToy = now.AddSeconds(a + rnd.NextDouble() * (b - a));
        }

        private bool CanIdleAct()
        {
            if (AffTier() < 1) return false;
            if (state != St.Idle) return false;
            if (dragging) return false;
            return true;
        }

        private void StartToy()
        {
            if (!CanIdleAct()) return;
            SetState(St.Toy, 9.5);
            lastMove = now;
            if (rnd.Next(2) == 0) Say("抱着小狐狸，就不无聊了。", 3.2);
            SpawnSparkle(2);
            Log("toy");
        }

        private void StartToy2()
        {
            if (dragging) return;
            SetState(St.Toy, 9.5);
            lastMove = now;
            Say("抱着小狐狸，就不无聊了。", 3.2);
            SpawnSparkle(2);
            Log("toy menu");
        }

        // -------------------------------------------------------- 自动左右走

        private void ScheduleWalk(double a, double b)
        {
            nextWalk = now.AddSeconds(a + rnd.NextDouble() * (b - a));
        }

        private void StartWalk()
        {
            if (!CanIdleAct()) return;
            walkDir = rnd.Next(2) == 0 ? -1 : 1;
            walkPos = Left;                                   // 每次开走都以窗口当前位置为起点
            SetState(St.Walk, 5.0 + rnd.NextDouble() * 4.0);   // 走 5~9 秒，走到边上自己掉头
            lastMove = now;
            ApplyFlip(walkDir > 0);
            SnapFlip();
            if (rnd.Next(3) == 0) Say("走两步～坐得腿都麻了。", 3.2);
            Log("walk dir=" + walkDir);
        }

        private void StartWalkFromMenu()
        {
            if (dragging) return;
            if (state != St.Idle) return;
            walkDir = rnd.Next(2) == 0 ? -1 : 1;
            walkPos = Left;
            SetState(St.Walk, 8.0);
            lastMove = now;
            ApplyFlip(walkDir > 0);
            SnapFlip();
            Log("walk menu");
        }

        private void UpdateWalk()
        {
            if (state != St.Walk) return;
            if (dragging) { SetState(St.Idle, 0); return; }
            if (state != St.Walk) return;

            // 0.2 身位/秒：慢悠悠地挪。这个速度正好和 27 帧×41.67ms 的步频对得上
            // （一圈 1.125 秒走 0.225 个身位，和素材里支撑脚的位移实测一致），脚底不会打滑
            double speed = charSize * 0.20;
            Rect wa = SystemParameters.WorkArea;
            double minLeft = wa.Left - charW * 0.45;
            double maxLeft = wa.Right - charW * 0.55;

            // 速度系数 f：起步 0.35 秒从 0 缓到 1，收尾（还剩不到 0.4 秒）再缓回 0，
            // 快到边界也在 28 DIP 内渐停——起步急冲、到点急刹、"撞墙"式掉头都不再有了。
            // 关键：帧相位和位移用同一个 f 推进，迈一步的距离随速度一起缩，所以减速时脚也不打滑
            double tIn = Math.Min(1.0, (now - walkStartedAt).TotalSeconds / 0.35);
            double fIn = tIn * tIn * (3.0 - 2.0 * tIn);
            double remS = (stateUntil - now).TotalSeconds;
            double tOut = Math.Min(1.0, Math.Max(0.0, remS) / 0.40);
            double fOut = tOut * tOut * (3.0 - 2.0 * tOut);
            // 快到边界时提前 26 DIP 减速，但只减到 30%——不能一路渐停到 0，
            // 否则位置会无限逼近边界却永远差一点，看着像在边上磨蹭
            double edge = walkDir > 0 ? (maxLeft - walkPos) : (walkPos - minLeft);
            double fEdge = 1.0;
            if (edge < 26.0) fEdge = 0.30 + 0.70 * Math.Max(0.0, edge) / 26.0;
            double f = fIn * fOut * fEdge * Math.Abs(flipCur);

            // 位置在程序里自己累加（walkPos），不读回窗口的 Left。
            // Window.Left 会被窗口实际位置（整像素）同步回去，慢速下每跳只走 1.3 个 DIP，
            // 取整会吃掉零头：走一会儿就比该走的速度慢一截，而且位移是一格一格蹦的
            walkPos += walkDir * speed * f * dt;
            walkPhaseMs += dt * 1000.0 * f;
            if (walkPos <= minLeft)
            {
                walkPos = minLeft;
                walkDir = 1;
                ApplyFlip(true);
            }
            else if (walkPos >= maxLeft)
            {
                walkPos = maxLeft;
                walkDir = -1;
                ApplyFlip(false);
            }
            Left = walkPos;
            if (DebugOn && now >= walkLogAt)
            {
                // 只有开了调试才拼字符串：以前每 0.5 秒都要 ToString 三次再丢掉
                walkLogAt = now.AddMilliseconds(500);
                Log("walk left=" + Left.ToString("0") + " dir=" + walkDir + " f=" + f.ToString("0.00"));
            }
        }

        private void UpdateIdleActs()
        {
            if (!CanIdleAct()) return;
            if (now >= nextToy)
            {
                StartToy();
                ScheduleToy(160, 300);
            }
            else if (now >= nextWalk)
            {
                StartWalk();
                ScheduleWalk(45, 95);
            }
        }

        private double AffChatterScale()
        {
            int tier = AffTier();
            if (tier == 0) return 1.8;      // 闹脾气，话少
            if (tier == 1) return 1.15;
            return 0.5;                     // 好感满档：话变多
        }

        private double DpiScale()
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src == null || src.CompositionTarget == null) return 1.0;
            double s = src.CompositionTarget.TransformToDevice.M11;
            return s <= 0.1 ? 1.0 : s;
        }

        private IntPtr Handle()
        {
            // 句柄不会变，缓存一次就够：之前全屏检测每 0.7 秒都 new 一个 WindowInteropHelper
            if (hwndCache == IntPtr.Zero)
                hwndCache = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            return hwndCache;
        }

        // -------------------------------------------------------- 全屏让位

        private void UpdateFullscreen()
        {
            if (now < nextFsCheck) return;
            nextFsCheck = now.AddSeconds(0.7);
            if (!IsVisible) return;

            bool full = Desk.IsForegroundFullscreen(Handle());
            if (full) { fsFull++; fsFree = 0; }
            else { fsFree++; fsFull = 0; }

            if (!yielded && fsFull >= 2 && cfg.TopMost)
            {
                // 别的软件全屏了：取消置顶，并把自己压到那个窗口下面
                yielded = true;
                Topmost = false;
                IntPtr fg = Desk.GetForegroundWindow();
                Desk.SetWindowPos(Handle(), fg, 0, 0, 0, 0,
                    Desk.SWP_NOMOVE | Desk.SWP_NOSIZE | Desk.SWP_NOACTIVATE);
                Log("fullscreen: yield");
            }
            else if (yielded && fsFree >= 3)
            {
                yielded = false;
                Topmost = cfg.TopMost;
                Desk.SetWindowPos(Handle(), Desk.HWND_TOPMOST, 0, 0, 0, 0,
                    Desk.SWP_NOMOVE | Desk.SWP_NOSIZE | Desk.SWP_NOACTIVATE);
                Log("fullscreen: back");
            }
        }

        // -------------------------------------------------------- 久坐久躺

        private void SetImage(string name)
        {
            BitmapImage bmp;
            if (!frames.TryGetValue(name, out bmp)) bmp = frames["idle"];
            charImage.Source = bmp;
            currentFrame = name;
            ApplyImageBox();
        }

        // 行走帧统一放大 11%，让她走路时和站着一样高；其余帧按原尺寸
        private void ApplyImageBox()
        {
            double k = (currentFrame.StartsWith("walk_")) ? WALK_ZOOM : 1.0;
            charImage.Width = charW * k;
            charImage.Height = charSize * k;
        }

        private DateTime hopAt = DateTime.MinValue;

        private void Hop()
        {
            hopAt = now;
        }

        private void UpdateTransforms()
        {
            double t = (now - startedAt).TotalSeconds;
            // 呼吸动作已删除：常态不再有胸口起伏、也不再有随呼吸的微缩放与上下浮动，站着就是站着
            double sway = Math.Sin(t * 1.15);
            int tier = AffTier();          // 一帧只算一次（原来是每处都调一遍）

            double bob = 0.0;
            double rot = 0.0;
            double sx = 1.0;
            double sy = 1.0;

            if (state == St.Idle)
            {
                if (tier == 0 && !dragging)
                {
                    // 顶着盆，站着一拱一拱地闹别扭
                    rot = Math.Sin(t * 1.1) * 2.4;
                    bob = sway * 0.6;
                }
            }

            switch (state)
            {
                case St.Pet:
                    if (tier == 0 && dragging)
                    {
                        // 死抓着地面，被拽得直晃
                        rot = Math.Sin(t * 13.0) * 2.0;
                        bob = Math.Sin(t * 11.0) * 1.0;
                        break;
                    }
                    bob = Math.Sin(t * 7.0) * 1.4 + 1.0;
                    rot += Math.Sin(t * 5.0) * 0.9;
                    break;
                case St.PinchL:
                    rot = -3.2 + Math.Sin(t * 26.0) * 1.6;
                    break;
                case St.PinchR:
                    rot = 3.2 + Math.Sin(t * 26.0) * 1.6;
                    break;
                case St.Annoyed1:
                case St.Annoyed2:
                case St.Annoyed3:
                    bob = Math.Abs(Math.Sin(t * 8.0)) * -1.2;
                    rot += Math.Sin(t * 12.0) * 0.5;
                    break;
                case St.Crying:
                    rot = Math.Sin(t * 15.0) * 0.9;
                    bob = Math.Sin(t * 9.0) * 0.9;
                    break;
                case St.AskHug:
                    bob = sway * 1.4 - 1.0;
                    break;
                case St.Hug:
                    bob = sway * 1.2 - 1.6;
                    break;
                case St.Chew:
                    // 咀嚼只做轻微的上下点头，整只不再额外放大——喂饭三个阶段都和待机同一尺寸
                    bob = Math.Abs(Math.Sin(t * 9.5)) * -1.0;
                    break;
                case St.FeedBase:
                case St.FeedReady:
                    // 原来这里把整只放大 1.13（"镜头推近"），导致端碗时比她本人大一圈；
                    // 现在取消，喂饭帧和 idle 是同一张画布、同一个人，尺寸完全对齐
                    bob = sway * 0.6 - 0.6;
                    break;
                case St.Toy:
                    // 抱着小狐狸，慢慢左右晃着哄它
                    bob = sway * 1.4 - 1.0;
                    rot = Math.Sin(t * 1.5) * 2.2;
                    break;
                case St.Study:
                    bob = sway * 1.2;
                    break;
            }

            // 轻轻跳一下
            double hop = 0;
            if ((now - hopAt).TotalSeconds < 0.5)
            {
                double p = (now - hopAt).TotalSeconds / 0.5;
                hop = -Math.Sin(p * Math.PI) * 5.0;
            }

            // 只在值真的变了才写：待机（全解锁档）这一帧的 bob/rot 恒为 0，
            // 以前每 40ms 都往 Transform 里写一次同样的数，现在写完一次就静止
            double ty = bob + hop;
            if (double.IsNaN(lastTy) || Math.Abs(ty - lastTy) > 0.01)
            {
                lastTy = ty;
                translateT.X = 0.0;
                translateT.Y = ty;
            }
            if (double.IsNaN(lastRot) || Math.Abs(rot - lastRot) > 0.02)
            {
                lastRot = rot;
                rotateT.Angle = rot;
            }
            if (scaleT.ScaleX != sx) scaleT.ScaleX = sx;
            if (scaleT.ScaleY != sy) scaleT.ScaleY = sy;

            // 呼吸动作已删除：不再做胸口缩放，整只也不再有呼吸带来的微缩放/上下浮动
        }

        // -------------------------------------------------------- 粒子

        // 粒子元素复用：爱心/标记/星光/云泡反复生成，元素本身从池里取，不再每次 new
        private TextBlock RentText()
        {
            TextBlock tb;
            if (txtPool.Count > 0) tb = txtPool.Pop();
            else { tb = new TextBlock(); tb.IsHitTestVisible = false; }
            return tb;
        }

        private System.Windows.Controls.Image RentImage()
        {
            System.Windows.Controls.Image im;
            if (imgPool.Count > 0) im = imgPool.Pop();
            else { im = new System.Windows.Controls.Image(); im.IsHitTestVisible = false; }
            im.Source = puff;
            return im;
        }

        private void SpawnHeart(int count)
        {
            for (int i = 0; i < count; i++)
            {
                TextBlock tb = RentText();
                tb.Text = rnd.Next(3) == 0 ? "♥" : "♡";
                tb.FontFamily = SymbolFont;
                tb.FontSize = 13 + rnd.Next(9);
                tb.FontWeight = FontWeights.Normal;
                tb.Foreground = HeartBrush;
                AddParticle(tb, 0.0);
            }
        }

        private void SpawnMark(string mark, int count)
        {
            for (int i = 0; i < count; i++)
            {
                TextBlock tb = RentText();
                tb.Text = mark;
                tb.FontFamily = MarkFont;
                tb.FontSize = 18 + rnd.Next(6);
                tb.FontWeight = FontWeights.Bold;
                tb.Foreground = MarkBrush;
                AddParticle(tb, 0.55);
            }
        }

        private void AddParticle(TextBlock tb, double spreadBias)
        {
            double baseX = (Width - charW) * 0.5 + charW * 0.5;
            double baseY = charSize * 0.10;
            Particle p = new Particle();
            p.El = tb;
            p.X = baseX + (rnd.NextDouble() - 0.5) * charW * 0.30;
            p.Y = baseY + rnd.NextDouble() * charSize * 0.07;
            p.Vx = (rnd.NextDouble() - 0.5) * 12.0;
            p.Vy = 14.0 + rnd.NextDouble() * 18.0;
            p.Life = 1.2 + rnd.NextDouble() * 0.6;
            p.Age = 0;
            p.Ox = p.X;
            p.Oy = p.Y;
            p.Tt = new TranslateTransform(0, 0);
            tb.RenderTransform = p.Tt;
            Canvas.SetLeft(tb, p.X);
            Canvas.SetTop(tb, p.Y);
            tb.Opacity = 0.95;
            fx.Children.Add(tb);
            particles.Add(p);
        }

        // 通用的粒子（云朵、星光用，重力可关掉）
        private void AddParticleEl(FrameworkElement el, double x, double y, double vx, double vy, double life, double g)
        {
            Particle p = new Particle();
            p.El = el;
            p.X = x;
            p.Y = y;
            p.Vx = vx;
            p.Vy = vy;
            p.Life = life;
            p.Age = 0;
            p.G = g;
            p.Ox = x;
            p.Oy = y;
            p.Tt = new TranslateTransform(0, 0);
            el.RenderTransform = p.Tt;
            el.Opacity = 0.0;
            Canvas.SetLeft(el, x);
            Canvas.SetTop(el, y);
            fx.Children.Add(el);
            particles.Add(p);
        }

        private double FxCenterX()
        {
            return (Width - charW) * 0.5 + charW * 0.5;
        }

        // 身边浮起一圈白云泡泡
        private void SpawnCloudRing(int count, double radiusScale)
        {
            if (puff == null) return;
            double cx = FxCenterX();
            double cy = charSize * 0.52;
            double rx = charW * 0.55 * radiusScale;
            double ry = charSize * 0.14 * radiusScale;
            for (int i = 0; i < count; i++)
            {
                double a = Math.PI * 2.0 * i / count + (rnd.NextDouble() - 0.5) * 0.25;
                System.Windows.Controls.Image img = RentImage();
                img.Width = img.Height = 12 + rnd.Next(9);
                double x = cx + Math.Cos(a) * rx - img.Width * 0.5;
                double y = cy + Math.Sin(a) * ry - img.Height * 0.5;
                AddParticleEl(img, x, y,
                    Math.Cos(a) * 22.0, Math.Sin(a) * 6.0 - 12.0,
                    1.9 + rnd.NextDouble() * 0.7, 0.0);
            }
        }

        // 细小星光
        private void SpawnSparkle(int count)        {
            for (int i = 0; i < count; i++)
            {
                TextBlock tb = RentText();
                tb.Text = SparkleGlyph[rnd.Next(SparkleGlyph.Length)];
                tb.FontFamily = SymbolFont2;
                tb.FontSize = 8 + rnd.Next(8);
                tb.FontWeight = FontWeights.Normal;
                tb.Foreground = SparkleBrush;
                double x = FxCenterX() - charW * 0.55 + rnd.NextDouble() * charW * 1.1;
                double y = charSize * 0.12 + rnd.NextDouble() * charSize * 0.62;
                AddParticleEl(tb, x, y,
                    (rnd.NextDouble() - 0.5) * 12.0, -5.0 - rnd.NextDouble() * 12.0,
                    2.4 + rnd.NextDouble() * 1.4, 0.0);
            }
        }

        // 吃饭时碗口升起的小云泡（热气）
        private void SpawnSteam(int count)
        {
            if (puff == null) return;
            for (int i = 0; i < count; i++)
            {
                System.Windows.Controls.Image img = new System.Windows.Controls.Image();
                img.Source = puff;
                img.Width = img.Height = 10 + rnd.Next(8);
                img.IsHitTestVisible = false;
                double x = FxCenterX() - 8 + (rnd.NextDouble() - 0.5) * charW * 0.22;
                double y = charSize * 0.58 + (rnd.NextDouble() - 0.5) * 6.0;
                AddParticleEl(img, x, y, (rnd.NextDouble() - 0.5) * 8.0, -16.0 - rnd.NextDouble() * 8.0,
                    1.4 + rnd.NextDouble() * 0.5, 0.0);
            }
        }

        private void UpdateParticles()
        {
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                Particle p = particles[i];
                p.Age += dt;
                p.X += p.Vx * dt;
                p.Y -= p.Vy * dt;
                p.Vy += p.G * dt;
                // 变换替代 Canvas.Left/Top：只重绘、不重新布局，粒子再多也不会触发 arrange
                p.Tt.X = p.X - p.Ox;
                p.Tt.Y = p.Y - p.Oy;
                double fade = 1.0 - p.Age / p.Life;
                double inRamp = Math.Min(1.0, p.Age * 4.0);
                p.El.Opacity = Math.Max(0.0, Math.Min(1.0, fade * inRamp));
                if (p.Age >= p.Life)
                {
                    fx.Children.Remove(p.El);
                    TextBlock tb = p.El as TextBlock;
                    if (tb != null)
                    {
                        tb.Text = "";
                        if (txtPool.Count < 64) txtPool.Push(tb);
                    }
                    else
                    {
                        System.Windows.Controls.Image im = p.El as System.Windows.Controls.Image;
                        if (im != null)
                        {
                            im.Source = null;
                            if (imgPool.Count < 64) imgPool.Push(im);
                        }
                    }
                    particles.RemoveAt(i);
                }
            }
        }

        // -------------------------------------------------------- 气泡与闲聊

        private void Say(string text, double seconds)
        {
            bubbleText.Text = text;
            bubbleTarget = 1.0;
            bubbleHideAt = now.AddSeconds(seconds);
            lastLineAt = now;
        }

        private void UpdateBubble()
        {
            // 求抱抱时气泡要一直挂着，哭了则隔一会儿提醒一次
            if (state == St.AskHug)
            {
                if (now > bubbleHideAt) bubbleHideAt = now.AddSeconds(3);
            }
            else if (state == St.Crying && now > bubbleHideAt)
            {
                bubbleText.Text = "呜……摸摸我的头，好不好。";
                bubbleHideAt = now.AddSeconds(5);
                lastLineAt = now;
            }

            double target = now < bubbleHideAt ? 1.0 : 0.0;
            bubbleTarget = target;
            // 缓动到接近目标就直接贴上去：气泡不透明时不再每帧写一次 Opacity
            double bd = target - bubbleAlpha;
            if (Math.Abs(bd) > 0.004)
            {
                bubbleAlpha += bd * Math.Min(1.0, dt * 9.0);
                if (Math.Abs(target - bubbleAlpha) < 0.01) bubbleAlpha = target;
                bubble.Opacity = bubbleAlpha;
                if (bubbleTail != null) bubbleTail.Opacity = bubbleAlpha;
            }
            else if (bubbleAlpha != target)
            {
                bubbleAlpha = target;
                bubble.Opacity = target;
                if (bubbleTail != null) bubbleTail.Opacity = target;
            }

            double hbTarget = (state == St.AskHug) ? 1.0 : 0.0;
            double cur = hugButton.Opacity;
            double hd = hbTarget - cur;
            if (Math.Abs(hd) > 0.004)
            {
                double nv = cur + hd * Math.Min(1.0, dt * 5.0);
                hugButton.Opacity = (Math.Abs(hbTarget - nv) < 0.01) ? hbTarget : nv;
            }
            else if (cur != hbTarget) hugButton.Opacity = hbTarget;
            if (state != St.AskHug && hugButton.Opacity < 0.05) hugButton.Visibility = Visibility.Collapsed;
            else if (state == St.AskHug) hugButton.Visibility = Visibility.Visible;

            // 读书时的计时气泡（改成头顶的时间条了，这里只在开始/暂停时提示一次）
            if (state == St.Study && !studyPaused && onceStudyTip)
            {
                onceStudyTip = false;
                int total = (int)Math.Ceiling(studyLeft);
                bubbleText.Text = "陪你看书 " + (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
                bubbleTarget = 0.95;
                bubbleHideAt = now.AddSeconds(2.0);
                studyBubbleAt = now;
            }
        }

        private void UpdateChatter()
        {
            if (!cfg.Chatter) return;
            if (now < nextChatter) return;
            double interval = cfg.ChatterInterval * (0.78 + rnd.NextDouble() * 0.5) * AffChatterScale();
            nextChatter = now.AddSeconds(Math.Max(12.0, interval));

            if (state == St.Crying || state == St.AskHug || state == St.Hug) return;
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (state == St.Toy) return;   // 正忙着抱玩偶，别插嘴

            string[] pool;
            if (state == St.Study)
            {
                if (rnd.Next(2) == 0) return;
                pool = Lines.Study;
            }
            else if (hunger > 68 && rnd.Next(3) > 0)
            {
                pool = Lines.Hungry;
            }
            else
            {
                pool = Lines.Idle;
            }

            string line = Lines.Pick(rnd, pool);
            if (line == lastChatter) line = Lines.Pick(rnd, pool);
            lastChatter = line;
            Say(line, 5.0);
        }

        private void SayIdleLine(bool force)
        {
            string[] pool = hunger > 70 ? Lines.Hungry : Lines.Idle;
            Say(Lines.Pick(rnd, pool), 5.0);
        }

        // -------------------------------------------------------- 托盘与菜单

        private void BuildTray()
        {
            notify = new WF.NotifyIcon();
            try
            {
                notify.Icon = new SD.Icon(IconPath);
            }
            catch
            {
                notify.Icon = SD.SystemIcons.Application;
            }
            notify.Text = "小小桌宠 · 图鲸鲸";
            notify.Visible = true;
            notify.DoubleClick += delegate { ShowFromTray(); };

            menu = BuildMenu();
            notify.ContextMenuStrip = menu;
        }

        private WF.ContextMenuStrip BuildMenu()
        {
            WF.ContextMenuStrip m = new WF.ContextMenuStrip();
            m.ShowImageMargin = false;
            // 所有"让她做点什么"的项都收进「动作」，主菜单只留开关和工具类
            WF.ToolStripMenuItem act = new WF.ToolStripMenuItem("动作");
            act.DropDownItems.Add("摸摸头", null, delegate { PetFromMenu(); });
            act.DropDownItems.Add("喂她大白饭", null, delegate { Feed(); });
            act.DropDownItems.Add("抱抱她", null, delegate { DoHug(); });

            WF.ToolStripMenuItem study = new WF.ToolStripMenuItem("陪她看书");
            int[] minutes = new int[] { 5, 10, 20, 30, 60 };
            foreach (int mm in minutes)
            {
                int value = mm;
                study.DropDownItems.Add(value + " 分钟", null, delegate { StartStudy(value); });
            }
            study.DropDownItems.Add(new WF.ToolStripSeparator());
            study.DropDownItems.Add("按设置时长（" + cfg.StudyMinutes + " 分钟）", null, delegate { StartStudy(cfg.StudyMinutes); });
            act.DropDownItems.Add(study);
            act.DropDownItems.Add("让她休息", null, delegate { StopStudy(); });
            act.DropDownItems.Add("抱抱小狐狸", null, delegate { StartToy2(); });
            act.DropDownItems.Add("让她走走", null, delegate { StartWalkFromMenu(); });
            act.DropDownItems.Add(new WF.ToolStripSeparator());
            act.DropDownItems.Add("说句话", null, delegate { SayIdleLine(true); });
            m.Items.Add(act);

            WF.ToolStripMenuItem affItem = new WF.ToolStripMenuItem("好感度");
            affItem.DropDownItems.Add("查看当前好感度", null, delegate {
                Say("现在是 " + cfg.Affection.ToString("0") + " / 200。", 3.5);
            });
            affItem.DropDownItems.Add("+20", null, delegate { AddAffection(20.0); cfg.Save(ConfigPath); });
            affItem.DropDownItems.Add("-20", null, delegate { AddAffection(-20.0); cfg.Save(ConfigPath); });
            affItem.DropDownItems.Add("重置为 60", null, delegate {
                AddAffection(60.0 - cfg.Affection);
                cfg.Save(ConfigPath);
                Say("好感度回到 60 啦。", 3.0);
            });
            m.Items.Add(affItem);

            WF.ToolStripMenuItem size = new WF.ToolStripMenuItem("大小");
            size.DropDownItems.Add("小", null, delegate { SetScaleFromMenu(0.75); });
            size.DropDownItems.Add("标准", null, delegate { SetScaleFromMenu(1.0); });
            size.DropDownItems.Add("大", null, delegate { SetScaleFromMenu(1.28); });
            size.DropDownItems.Add("特大", null, delegate { SetScaleFromMenu(1.55); });
            m.Items.Add(size);

            m.Items.Add(new WF.ToolStripSeparator());

            topMostItem = new WF.ToolStripMenuItem("窗口置顶");
            topMostItem.CheckOnClick = true;
            topMostItem.Checked = cfg.TopMost;
            topMostItem.Click += delegate { Topmost = topMostItem.Checked; cfg.TopMost = topMostItem.Checked; cfg.Save(ConfigPath); };
            m.Items.Add(topMostItem);

            autoStartItem = new WF.ToolStripMenuItem("开机自启");
            autoStartItem.CheckOnClick = true;
            autoStartItem.Checked = IsAutoStartEnabled();
            autoStartItem.Click += delegate { SetAutoStart(autoStartItem.Checked); };
            m.Items.Add(autoStartItem);

            m.Items.Add("藏到托盘", null, delegate { HideToTray(); });
            m.Items.Add("使用说明", null, delegate { OpenReadme(); });
            m.Items.Add("退出", null, delegate { ExitApp(); });

            m.Opening += delegate
            {
                if (topMostItem != null) topMostItem.Checked = Topmost;
                if (autoStartItem != null) autoStartItem.Checked = IsAutoStartEnabled();
            };
            return m;
        }

        private void SetScaleFromMenu(double s)
        {
            ApplyScale(s, true);
            cfg.Save(ConfigPath);
        }

        private void PetFromMenu()
        {
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (state == St.Crying)
            {
                SetState(St.AskHug, 0);
                hugButton.Visibility = Visibility.Visible;
                Say(Lines.Pick(rnd, Lines.AskHug), 8.0);
                return;
            }
            if (studyWaitingPet)
            {
                studyWaitingPet = false;
                StartStudy(cfg.StudyMinutes);
                return;
            }
            SetState(St.Pet, 2.6);
            mood = Math.Min(100.0, mood + 8);
            Say(Lines.Pick(rnd, Lines.Pet), 3.6);
            SpawnHeart(4);
        }

        private void ShowMenuAtCursor()
        {
            if (menu == null) return;
            POINT p;
            Desk.GetCursorPos(out p);
            menu.Show(new SD.Point(p.X, p.Y));
        }

        private void HideToTray()
        {
            Hide();
            SyncTimerInterval();   // 收起来就降到 500ms 心跳，别继续 25fps 空转
        }

        private void ShowFromTray()
        {
            if (!IsVisible) Show();
            SyncTimerInterval();
            Activate();
        }

        private void OpenReadme()
        {
            string path = Path.Combine(AppDir, "使用说明.txt");
            try
            {
                if (File.Exists(path)) System.Diagnostics.Process.Start("notepad.exe", "\"" + path + "\"");
                else Say("说明文件不见啦。", 3.0);
            }
            catch { }
        }

        private static string RunKeyPath()
        {
            return @"Software\Microsoft\Windows\CurrentVersion\Run";
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath(), false))
                {
                    if (k == null) return false;
                    object v = k.GetValue("XiaoxiaoZhuochong");
                    return v != null;
                }
            }
            catch { return false; }
        }

        private void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath(), true))
                {
                    if (k == null) return;
                    if (on)
                    {
                        string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                        k.SetValue("XiaoxiaoZhuochong", "\"" + exe + "\"");
                    }
                    else
                    {
                        k.DeleteValue("XiaoxiaoZhuochong", false);
                    }
                }
                cfg.Autostart = on;
                cfg.Save(ConfigPath);
            }
            catch { }
        }
    }
}












