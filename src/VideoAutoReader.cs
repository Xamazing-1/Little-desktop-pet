// 小小桌宠 · 单条抖音视频看完后的收尾器
// ===== 新增文件：不替换现有自动刷抖音流程 =====
// 作用：识别、记忆写入、桌宠反应都完成后，向目标抖音窗口发一次 Down 键。
// 约定：
//   1) 目标窗口在前台：SendInput 发真实按键；
//   2) 目标窗口不在前台：不抢用户焦点，向 WebView2 子窗口 PostMessage；
//   3) 只有空闲且没有聊天时才允许短暂激活窗口，按完立刻还回原前台窗口；
//   4) 任何异常只返回失败，由调用方写 debug.log，绝不让桌宠崩溃。
// 依赖：仅 user32/kernel32，无第三方库；文件本身可直接嵌进 WPF 项目。

using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace XiaoxiaoZhuochong
{
    internal sealed class VideoNextResult
    {
        public bool Sent;
        public bool WasForeground;
        public bool Activated;
        public bool Background;
        public string Detail = "";
    }

    internal static class VideoAutoReader
    {
        // 修改位置：原生按键与窗口判断都集中在这里，DouyinAuto 只调用 PressNextAsync。
        private const int VkDown = 0x28;
        private const uint WmKeyDown = 0x0100;
        private const uint WmKeyUp = 0x0101;
        private const uint KeyeventfKeyup = 0x0002;
        private const uint SwShow = 5;
        private const uint SwRestore = 9;
        private const int GaRoot = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        private delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, int flags);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, uint cmd);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint attach, uint attachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumChildProc cb, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        /// <summary>把 WPF 窗口换成 Win32 句柄；窗口还没创建时返回 IntPtr.Zero。</summary>
        public static IntPtr HandleOf(Window window)
        {
            try
            {
                if (window == null) return IntPtr.Zero;
                return new WindowInteropHelper(window).Handle;
            }
            catch { return IntPtr.Zero; }
        }

        /// <summary>前台判断：目标本身，或目标内部子窗口拿到焦点，都算抖音窗口在前台。</summary>
        public static bool IsDouyinWindowActive(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return false;
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                if (fg == hwnd) return true;
                return GetAncestor(fg, GaRoot) == hwnd;
            }
            catch { return false; }
        }

        /// <summary>
        /// 异步入口：调用方在 UI 线程 await；内部 Task.Run，Sleep/窗口调用不占 WPF 消息循环。
        /// </summary>
        public static Task<VideoNextResult> PressNextAsync(IntPtr hwnd, bool allowActivate,
            bool allowBackground, int settleMs)
        {
            return Task.Run(delegate
            {
                return PressNext(hwnd, allowActivate, allowBackground, settleMs);
            });
        }

        private static VideoNextResult PressNext(IntPtr hwnd, bool allowActivate,
            bool allowBackground, int settleMs)
        {
            VideoNextResult r = new VideoNextResult();
            IntPtr previousForeground = IntPtr.Zero;
            bool wasIdle = Desk.IdleSeconds() >= 30;
            try
            {
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
                {
                    r.Detail = "invalid-window";
                    return r;
                }
                if (!IsWindowVisible(hwnd))
                {
                    r.Detail = "window-hidden";
                    return r;
                }
                if (IsIconic(hwnd) && !allowActivate)
                {
                    r.Detail = "window-minimized";
                    return r;
                }

                previousForeground = GetForegroundWindow();
                r.WasForeground = IsDouyinWindowActive(hwnd);

                // 只有明确允许（空闲、无聊天）才短暂激活；否则绝不抢用户焦点。
                if (!r.WasForeground && allowActivate)
                {
                    r.Activated = ActivateWindow(hwnd, settleMs);
                    if (r.Activated) r.WasForeground = IsDouyinWindowActive(hwnd);
                }

                if (r.WasForeground)
                {
                    r.Sent = SendDownWithSendInput();
                    r.Detail = r.Sent ? "SendInput(foreground)" : "SendInput-failed";
                    // SendInput 被 UIPI 拦下时，退到窗口消息，保证不会“什么都没发生”。
                    if (!r.Sent && allowBackground)
                    {
                        r.Sent = PostDownToWebView(hwnd, out r.Detail);
                        r.Background = r.Sent;
                        if (r.Sent) r.Detail = "PostMessage(after-SendInput)" + r.Detail;
                    }
                }
                else if (allowBackground)
                {
                    r.Sent = PostDownToWebView(hwnd, out r.Detail);
                    r.Background = r.Sent;
                    if (r.Sent) r.Detail = "PostMessage(background)" + r.Detail;
                }
                else
                {
                    r.Detail = "not-foreground";
                }

                if (r.Sent) Thread.Sleep(60);
                return r;
            }
            catch (Exception ex)
            {
                r.Sent = false;
                r.Detail = "exception:" + ex.GetType().Name + ":" + ex.Message;
                return r;
            }
            finally
            {
                // 我们主动激活的窗口，按完立刻还回去；用户中途回来则不抢。
                // SendInput 会重置系统空闲计时，不能再用 IdleSeconds 判断；
                // 改为确认“当前前台仍然是我们的抖音窗口”，用户切走就不还原。
                if (r.Activated && previousForeground != IntPtr.Zero
                    && previousForeground != hwnd && IsWindow(previousForeground)
                    && wasIdle && IsDouyinWindowActive(hwnd))
                {
                    try { SetForegroundWindow(previousForeground); } catch { }
                }
            }
        }

        private static bool SendDownWithSendInput()
        {
            try
            {
                INPUT[] down = new INPUT[1];
                down[0].type = 1; // INPUT_KEYBOARD
                down[0].u.ki.wVk = VkDown;
                down[0].u.ki.wScan = 0;
                down[0].u.ki.dwFlags = 0;
                down[0].u.ki.time = 0;
                down[0].u.ki.dwExtraInfo = IntPtr.Zero;

                uint sentDown = SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(35);

                INPUT[] up = new INPUT[1];
                up[0].type = 1;
                up[0].u.ki.wVk = VkDown;
                up[0].u.ki.wScan = 0;
                up[0].u.ki.dwFlags = KeyeventfKeyup;
                up[0].u.ki.time = 0;
                up[0].u.ki.dwExtraInfo = IntPtr.Zero;
                uint sentUp = SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
                return sentDown == 1 && sentUp == 1;
            }
            catch { return false; }
        }

        private static bool PostDownToWebView(IntPtr topLevel, out string detail)
        {
            detail = "";
            try
            {
                IntPtr target = FindInputChild(topLevel);
                if (target == IntPtr.Zero)
                {
                    // 不能把 WM_KEYDOWN 丢给 WPF 顶层窗口：那只会“返回成功”，
                    // 页面并不会切条。找不到 Chromium 输入子窗口就明确失败，
                    // 让 AutoDouyinPressNextAsync 回退到原来的 DOM 滚动。
                    detail = " no-chromium-child";
                    return false;
                }
                bool down = PostMessage(target, WmKeyDown, new IntPtr(VkDown), new IntPtr(1));
                Thread.Sleep(35);
                bool up = PostMessage(target, WmKeyUp, new IntPtr(VkDown),
                    new IntPtr(unchecked((long)0xC0000001L)));
                detail = " class=" + ClassNameOf(target);
                return down && up;
            }
            catch (Exception ex)
            {
                detail = " post-fail:" + ex.GetType().Name;
                return false;
            }
        }

        private static bool ActivateWindow(IntPtr hwnd, int settleMs)
        {
            try
            {
                if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
                ShowWindow(hwnd, SwShow);
                BringWindowToTop(hwnd);

                IntPtr fg = GetForegroundWindow();
                uint fgPid;
                uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out fgPid);
                uint selfThread = GetCurrentThreadId();
                bool attached = fgThread != 0 && fgThread != selfThread
                    && AttachThreadInput(selfThread, fgThread, true);
                bool ok = SetForegroundWindow(hwnd);
                if (attached) AttachThreadInput(selfThread, fgThread, false);

                if (!ok)
                {
                    BringWindowToTop(hwnd);
                    ok = SetForegroundWindow(hwnd);
                }
                Thread.Sleep(settleMs <= 0 ? 120 : settleMs);
                if (!IsDouyinWindowActive(hwnd)) return false;

                // WebView2 的键盘焦点在 Chromium 子窗口上；先把它点到焦点，再交给 SendInput。
                IntPtr input = FindInputChild(hwnd);
                if (input != IntPtr.Zero)
                {
                    // SetFocus 只对同一输入队列的线程生效；临时挂到 WebView2 线程，
                    // 让 Chromium 的输入子窗口真正拿到键盘焦点。
                    uint targetPid;
                    uint targetThread = GetWindowThreadProcessId(hwnd, out targetPid);
                    uint inputThread = GetCurrentThreadId();
                    bool attachedTarget = targetThread != 0 && targetThread != inputThread
                        && AttachThreadInput(inputThread, targetThread, true);
                    try { SetFocus(input); } catch { }
                    if (attachedTarget) AttachThreadInput(inputThread, targetThread, false);
                    Thread.Sleep(30);
                }
                return IsDouyinWindowActive(hwnd);
            }
            catch { return false; }
        }

        private static IntPtr FindInputChild(IntPtr parent)
        {
            IntPtr render = IntPtr.Zero;
            IntPtr widget1 = IntPtr.Zero;
            IntPtr widget0 = IntPtr.Zero;
            IntPtr other = IntPtr.Zero;
            try
            {
                EnumChildProc cb = delegate(IntPtr h, IntPtr l)
                {
                    string cls = ClassNameOf(h);
                    if (cls.IndexOf("Chrome_RenderWidgetHostHWND", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        render = h;
                        return false;
                    }
                    // 新版 WebView2 常常没有独立的 RenderWidgetHostHWND；
                    // Chrome_WidgetWin_1 是真正处理键盘的 HWND，优先于 _0。
                    if (widget1 == IntPtr.Zero && cls.IndexOf("Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase) >= 0)
                        widget1 = h;
                    if (widget0 == IntPtr.Zero && cls.IndexOf("Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase) >= 0)
                        widget0 = h;
                    if (other == IntPtr.Zero && cls.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0
                        && cls.IndexOf("SystemMessage", StringComparison.OrdinalIgnoreCase) < 0)
                        other = h;
                    return true;
                };
                EnumChildWindows(parent, cb, IntPtr.Zero);
            }
            catch { }
            if (render != IntPtr.Zero) return render;
            if (widget1 != IntPtr.Zero) return widget1;
            if (widget0 != IntPtr.Zero) return widget0;
            return other;
        }

        private static string ClassNameOf(IntPtr hwnd)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : "";
            }
            catch { return ""; }
        }
    }
}
