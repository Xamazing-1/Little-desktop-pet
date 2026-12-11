// QQ农场一键长草 v2.1 (WeChat Launcher)
// 功能：定位微信 -> 建桌面快捷方式 -> 启动微信 -> 点“进入微信” -> 点“发现” -> 点“小程序”
//
// 编译：
//   csc /target:winexe /codepage:65001 /optimize+ /win32icon:app.ico ^
//       /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll ^
//       /out:"QQ农场一键长草.exe" WeChatLauncher.cs
//
// 可选用法：
//   QQ农场一键长草.exe                建快捷方式 -> 开微信 -> 进入微信 -> 发现 -> 小程序（默认）
//   QQ农场一键长草.exe -v             完成后弹出提示
//   QQ农场一键长草.exe -s             只建快捷方式，不启动微信
//   QQ农场一键长草.exe -enter         只点当前登录窗口的“进入微信”，不启动、不建快捷方式
//   QQ农场一键长草.exe -no-auto       启动微信但不自动点“进入微信”
//   QQ农场一键长草.exe -no-discover   进入微信后不点左侧“发现”
//   QQ农场一键长草.exe -no-miniprogram 只点“发现”，不再点“小程序”
//   QQ农场一键长草.exe -wait 40       等待“进入微信”出现的最长秒数（默认 25）
//   QQ农场一键长草.exe -direct        快捷方式直接指向微信本体，不经过本工具
//   QQ农场一键长草.exe -r             删除桌面上的“QQ农场一键长草”快捷方式
//   QQ农场一键长草.exe -path "路径"    手动指定微信 exe 位置
//   QQ农场一键长草.exe -out "目录"     把快捷方式建到别的目录（默认桌面）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("QQ农场一键长草")]
[assembly: AssemblyProduct("QQ农场一键长草")]
[assembly: AssemblyDescription("QQ经典农场 一键务农、偷取、领礼包、访好友")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyCopyright("")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]

internal sealed class Options
{
    public bool Help;
    public bool Quiet;
    public bool Verbose;
    public bool NoLaunch;
    public bool NoAuto;
    public bool NoDiscover;
    public bool NoMiniProgram;
    public bool NoFarm;
    public bool NoGift;
    public bool NoFriend;
    public bool DirectShortcut;
    public bool EnterOnly;
    public bool Remove;
    public int WaitSeconds = 25;
    public string ExplicitPath;
    public string Folder;
    public string LogFile;

    public static Options Parse(string[] args)
    {
        Options o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (string.IsNullOrEmpty(a)) continue;
            if (a.Length > 1 && (a[0] == '-' || a[0] == '/')) a = a.Substring(1);
            switch (a.ToLowerInvariant())
            {
                case "h":
                case "help":
                case "?":
                    o.Help = true;
                    break;
                case "q":
                case "quiet":
                case "silent":
                    o.Quiet = true;
                    break;
                case "v":
                case "verbose":
                    o.Verbose = true;
                    break;
                case "s":
                case "shortcut":
                case "shortcut-only":
                case "no-launch":
                    o.NoLaunch = true;
                    break;
                case "no-auto":
                case "no-enter":
                case "manual":
                    o.NoAuto = true;
                    break;
                case "no-discover":
                case "no-faxian":
                case "no-compass":
                    o.NoDiscover = true;
                    break;
                case "no-miniprogram":
                case "no-mini":
                case "no-mp":
                    o.NoMiniProgram = true;
                    break;
                case "no-farm":
                case "no-qqfarm":
                    o.NoFarm = true;
                    break;
                case "no-friend":
                case "no-visit":
                    o.NoFriend = true;
                    break;
                case "no-gift":
                case "no-gifts":
                case "no-claim":
                    o.NoGift = true;
                    break;
                case "direct":
                    o.DirectShortcut = true;
                    break;
                case "enter":
                case "enter-only":
                case "login":
                    o.EnterOnly = true;
                    break;
                case "r":
                case "remove":
                case "uninstall":
                    o.Remove = true;
                    break;
                case "wait":
                    if (i + 1 < args.Length)
                    {
                        int seconds;
                        if (int.TryParse(args[++i], out seconds) && seconds > 0 && seconds <= 300)
                            o.WaitSeconds = seconds;
                    }
                    break;
                case "path":
                    if (i + 1 < args.Length) o.ExplicitPath = args[++i];
                    break;
                case "log":
                    o.LogFile = (i + 1 < args.Length && !args[i + 1].StartsWith("-"))
                        ? args[++i]
                        : Path.Combine(Path.GetTempPath(), "wechat_launcher.log");
                    break;
                case "out":
                case "folder":
                case "dir":
                    if (i + 1 < args.Length) o.Folder = args[++i];
                    break;
            }
        }
        return o;
    }
}

internal static class Program
{
    private const string ShortcutBaseName = "QQ农场一键长草";
    private const int SW_RESTORE = 9;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;

    private static string LogPath;
    private static bool SkipGift;
    private static bool SkipFriends;
    private static IntPtr FarmWindow;

    private static void Log(string message)
    {
        if (string.IsNullOrEmpty(LogPath)) return;
        try
        {
            File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + "\r\n", Encoding.UTF8);
        }
        catch { }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Options opt = Options.Parse(args);
        SkipGift = opt.NoGift;
        SkipFriends = opt.NoFriend;
        if (!string.IsNullOrEmpty(opt.LogFile))
        {
            LogPath = opt.LogFile;
            try { File.WriteAllText(LogPath, "", Encoding.UTF8); } catch { }
            Log("启动，参数：" + string.Join(" ", args));
        }
        if (opt.Help)
        {
            ShowUsage();
            return 0;
        }

        try
        {
            // 只负责点“进入微信”
            if (opt.EnterOnly)
            {
                string state = AutoEnterWeChat(opt.WaitSeconds);
                if (opt.Verbose && !opt.Quiet)
                {
                    MessageBox.Show(state == null ? "已点击“进入微信”。" : state,
                        "QQ农场一键长草", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return state == null ? 0 : 5;
            }

            string folder = ResolveFolder(opt.Folder);
            string lnkPath = Path.Combine(folder, ShortcutBaseName + ".lnk");

            if (opt.Remove)
            {
                if (File.Exists(lnkPath))
                {
                    File.Delete(lnkPath);
                    Popup(opt, "已完成", "已删除桌面上的“QQ农场一键长草”快捷方式。");
                    return 0;
                }
                Popup(opt, "提示", "桌面上没有找到“QQ农场一键长草”快捷方式，无需删除。");
                return 0;
            }

            string target;
            if (!string.IsNullOrEmpty(opt.ExplicitPath))
            {
                target = NormalizeExe(opt.ExplicitPath);
                if (target == null)
                {
                    Popup(opt, "找不到微信", "你指定的路径不是有效的微信程序：\r\n\r\n" + opt.ExplicitPath);
                    return 2;
                }
            }
            else
            {
                target = LocateWeChat();
                if (target == null)
                {
                    Popup(opt, "没有找到微信",
                        "没能在这台电脑上定位到微信。\r\n\r\n" +
                        "如果微信装在比较特殊的位置，可以这样指定：\r\n" +
                        "  QQ农场一键长草.exe -path \"D:\\微信\\WeChat\\WeChat.exe\"\r\n\r\n" +
                        "或者先安装微信，再运行本程序。");
                    return 3;
                }
            }

            // 默认让快捷方式指向本工具，这样双击桌面图标就能自动点“进入微信”
            string shortcutTarget = opt.DirectShortcut ? target : Application.ExecutablePath;
            string shortcutIcon = opt.DirectShortcut ? target : Application.ExecutablePath;
            string shortcutState = EnsureShortcut(lnkPath, shortcutTarget, shortcutIcon);

            string launchError = null;
            string enterState = null;
            string discoverState = null;
            string miniState = null;
            string farmState = null;
            bool farmAlreadyOpen = false;
            if (!opt.NoLaunch)
            {
                launchError = Launch(target);
                if (launchError == null)
                {
                    enterState = opt.NoAuto
                        ? "已跳过自动点击（-no-auto）"
                        : AutoEnterWeChat(opt.WaitSeconds);

                    bool entered = enterState == null ||
                        enterState.IndexOf("微信已直接进入", StringComparison.Ordinal) >= 0;

                    if (entered && !opt.NoDiscover)
                    {
                        WaitForMainWindow(6000);
                        Thread.Sleep(400);

                        // 小程序窗口如果是开着的，就停在它上面，不再去点侧栏
                        if (!opt.NoFarm && FindFarmWindow() != IntPtr.Zero)
                        {
                            Log("Farm: 启动时小程序已经开着，直接切到前台");
                            BringToFront(FindFarmWindow());
                            farmAlreadyOpen = true;
                            // 如果它正停在“暂无法打开小程序”，顺手点一下“再次尝试”
                            if (WatchFarmWindow(6, 1)) ClickFarmQuickActions();
                        }
                        else
                        {
                            discoverState = ClickDiscoverIcon();

                            if (discoverState == null && !opt.NoMiniProgram)
                            {
                                Thread.Sleep(1200);
                                miniState = ClickMiniProgram();

                                if (miniState == null && !opt.NoFarm)
                                {
                                    Thread.Sleep(1400);
                                    farmState = ClickFarmMiniProgram();
                                }
                            }
                        }
                    }
                }
            }

            StringBuilder msg = new StringBuilder();
            msg.AppendLine(shortcutState);
            msg.AppendLine("快捷方式：" + lnkPath);
            msg.AppendLine("微信位置：" + target);
            if (!opt.NoLaunch)
            {
                if (launchError != null) msg.AppendLine("启动微信失败：" + launchError);
                else msg.AppendLine("微信已启动。");
                if (enterState == null) msg.AppendLine("已自动点击“进入微信”。");
                else if (!opt.NoAuto) msg.AppendLine(enterState);
                if (!opt.NoDiscover)
                {
                    if (farmAlreadyOpen)
                    {
                        msg.AppendLine("QQ经典农场 本来就开着，已切到前台。");
                    }
                    else
                    {
                        msg.AppendLine(discoverState == null ? "已点击左侧“发现”图标。" : discoverState);
                        if (!opt.NoMiniProgram)
                        {
                            msg.AppendLine(miniState == null ? "已点开“小程序”。" : miniState);
                            if (miniState == null && !opt.NoFarm)
                                msg.AppendLine(farmState == null ? "已点开 QQ经典农场。" : farmState);
                        }
                    }
                }
            }

            if (opt.Verbose && !opt.Quiet)
                MessageBox.Show(msg.ToString(), "QQ农场一键长草", MessageBoxButtons.OK, MessageBoxIcon.Information);

            int exitCode = launchError == null ? 0 : 4;
            if (exitCode == 0 && !opt.NoLaunch && !opt.NoAuto && enterState != null &&
                enterState.IndexOf("微信已直接进入", StringComparison.Ordinal) < 0)
                exitCode = 6;
            if (exitCode == 0 && miniState != null) exitCode = 8;
            if (exitCode == 0 && farmState != null) exitCode = 9;

            return exitCode;
        }
        catch (Exception ex)
        {
            Popup(opt, "运行出错", ex.Message + "\r\n\r\n（" + ex.GetType().FullName + "）");
            return 1;
        }
    }

    // ---------------- 自动点击“进入微信” ----------------

    /// <summary>
    /// 等待账号选择窗口出现并点击“进入微信”。
    /// 返回 null 表示点成功，否则返回没点到的原因。
    /// </summary>
    private static string AutoEnterWeChat(int waitSeconds)
    {
        Log("AutoEnter: 开始，最长等待 " + waitSeconds + " 秒");
        if (!IsWeChatRunning())
        {
            Log("AutoEnter: 微信进程不在");
            return "微信没有在运行";
        }

        DateTime deadline = DateTime.Now.AddSeconds(waitSeconds);
        IntPtr loginWindow = IntPtr.Zero;

        while (DateTime.Now < deadline)
        {
            loginWindow = FindLoginWindow();
            if (loginWindow != IntPtr.Zero) break;
            if (FindMainWindow() != IntPtr.Zero)
            {
                Log("AutoEnter: 直接找到主窗口");
                return "微信已直接进入，无需点击";
            }
            Thread.Sleep(300);
        }

        if (loginWindow == IntPtr.Zero) return "没有等到账号选择窗口";
        Log("AutoEnter: 找到登录窗口 0x" + loginWindow.ToInt64().ToString("X"));

        int attempts = 0;
        while (DateTime.Now < deadline)
        {
            try
            {
                if (!IsWindow(loginWindow)) return null; // 窗口关了，说明已经进去

                AutomationElement window = AutomationElement.FromHandle(loginWindow);
                if (window == null) break;

                Condition condition = new AndCondition(
                    new PropertyCondition(AutomationElement.NameProperty, "进入微信"),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

                AutomationElement button = window.FindFirst(TreeScope.Descendants, condition);
                if (button != null)
                {
                    attempts++;
                    Log("AutoEnter: 第 " + attempts + " 次找到按钮，矩形 " + button.Current.BoundingRectangle);
                    ClickByMouse(loginWindow, button);

                    // 给微信最多 8 秒反应时间，窗口关掉就算成功
                    for (int i = 0; i < 40; i++)
                    {
                        Thread.Sleep(200);
                        if (!IsWindow(loginWindow))
                        {
                            Log("AutoEnter: 登录窗口已关闭，成功");
                            return null;
                        }
                    }
                    if (FindMainWindow() != IntPtr.Zero)
                    {
                        Log("AutoEnter: 主窗口已出现，成功");
                        return null;
                    }
                    Log("AutoEnter: 点击后窗口仍未关闭");
                }
            }
            catch (ElementNotAvailableException)
            {
                return null;
            }
            catch
            {
                // 窗口还在初始化，继续等
            }
            Thread.Sleep(300);
        }

        return attempts > 0
            ? "点击没有生效，请手动点一下“进入微信”"
            : "没有点到“进入微信”，请手动点一下";
    }

    private static bool IsWeChatRunning()
    {
        try
        {
            foreach (Process p in Process.GetProcesses())
            {
                string n = p.ProcessName.ToLowerInvariant();
                if (n == "wechat" || n == "weixin") return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>收集微信进程的所有可见顶层窗口（忽略提示框一类的小窗体）。</summary>
    private static List<IntPtr> GetWeChatWindows()
    {
        List<IntPtr> list = new List<IntPtr>();

        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;

            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);

            try
            {
                string processName = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
                if (processName != "wechat" && processName != "weixin") return true;
            }
            catch { return true; }

            RECT r;
            if (!GetWindowRect(hWnd, out r)) return true;
            if (r.Right - r.Left < 200 || r.Bottom - r.Top < 200) return true;

            list.Add(hWnd);
            return true;
        }, IntPtr.Zero);

        return list;
    }

    private static Condition EnterButtonCondition()
    {
        return new AndCondition(
            new PropertyCondition(AutomationElement.NameProperty, "进入微信"),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
    }

    /// <summary>找账号选择窗口：必须窗口里真的有“进入微信”按钮，避免误判残留窗体。</summary>
    private static IntPtr FindLoginWindow()
    {
        foreach (IntPtr hWnd in GetWeChatWindows())
        {
            try
            {
                AutomationElement element = AutomationElement.FromHandle(hWnd);
                if (element != null && element.FindFirst(TreeScope.Descendants, EnterButtonCondition()) != null)
                    return hWnd;
            }
            catch { }
        }
        return IntPtr.Zero;
    }

    /// <summary>找已经登录的主窗口。</summary>
    private static IntPtr FindMainWindow()
    {
        foreach (IntPtr hWnd in GetWeChatWindows())
        {
            StringBuilder sb = new StringBuilder(256);
            GetClassName(hWnd, sb, sb.Capacity);
            string cls = sb.ToString();

            if (cls.IndexOf("MainWnd", StringComparison.OrdinalIgnoreCase) >= 0 ||
                cls.IndexOf("MainWindow", StringComparison.OrdinalIgnoreCase) >= 0)
                return hWnd;

            RECT r;
            if (GetWindowRect(hWnd, out r))
            {
                if (r.Right - r.Left >= 900 && r.Bottom - r.Top >= 600) return hWnd;
            }
        }
        return IntPtr.Zero;
    }

    // ---------------- 点击左侧“发现”图标 ----------------

    private static void WaitForMainWindow(int timeoutMs)
    {
        DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
        while (DateTime.Now < deadline)
        {
            if (FindMainWindow() != IntPtr.Zero) return;
            Thread.Sleep(200);
        }
    }

    /// <summary>
    /// 在微信主窗口里按偏移真实点击某个位置。微信 4.x 的界面是自绘的，
    /// 系统读不到控件，只能按 DPI 比例坐标点击。基准为 144 DPI（150%）。
    /// </summary>
    private static string ClickAtOffset(double baseX, double baseY, string label)
    {
        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return "没有找到微信主窗口，未点“" + label + "”";

        RECT rect;
        if (!GetWindowRect(hwnd, out rect)) return "读不到微信窗口位置";

        uint dpi = GetWindowDpi(hwnd);
        double scale = dpi / 144.0;
        if (scale <= 0.2) scale = 1.0;

        int x = rect.Left + (int)Math.Round(baseX * scale);
        int y = rect.Top + (int)Math.Round(baseY * scale);

        if (!BringToFront(hwnd)) return "微信窗口没能切到前台，未点“" + label + "”";

        POINT old;
        GetCursorPos(out old);

        SetCursorPos(x, y);
        Thread.Sleep(120);
        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(200);
        SetCursorPos(old.X, old.Y);

        Log("Click: " + label + " (" + x + "," + y + ")，DPI=" + dpi);
        return null;
    }

    /// <summary>左侧栏“发现”（指南针）图标：右 47、下 384（144 DPI 基准）。</summary>
    private static string ClickDiscoverIcon()
    {
        return ClickAtOffset(47, 384, "发现");
    }

    /// <summary>“发现”页里的“小程序”一行：右 180、下 443（144 DPI 基准）。带重试。</summary>
    private static string ClickMiniProgram()
    {
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            string result = ClickAtOffset(180, 443, "小程序");
            if (result != null) return result;

            Thread.Sleep(600);
            if (IsGreenAt(180, 443))
            {
                Log("MiniProgram: 第 " + attempt + " 次点击生效");
                return null;
            }
            Log("MiniProgram: 第 " + attempt + " 次点击后未检测到选中，重试");
            Thread.Sleep(500);
        }
        return "点了“小程序”但没检测到打开";
    }

    /// <summary>检查窗口内某点是不是微信的选中态绿色。</summary>
    private static bool IsGreenAt(double baseX, double baseY)
    {
        try
        {
            IntPtr hwnd = FindMainWindow();
            if (hwnd == IntPtr.Zero) return false;

            RECT rect;
            if (!GetWindowRect(hwnd, out rect)) return false;

            uint dpi = GetWindowDpi(hwnd);
            double scale = dpi / 144.0;
            if (scale <= 0.2) scale = 1.0;

            int x = rect.Left + (int)Math.Round(baseX * scale);
            int y = rect.Top + (int)Math.Round(baseY * scale);

            using (Bitmap bmp = new Bitmap(1, 1))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(x, y, 0, 0, new Size(1, 1));
                Color c = bmp.GetPixel(0, 0);
                Log("MiniProgram: 采样颜色 R=" + c.R + " G=" + c.G + " B=" + c.B);
                return c.G > 100 && c.G > c.R + 25 && c.G > c.B + 25;
            }
        }
        catch
        {
            return false;
        }
    }

    // ---------------- 打开“我的小程序”并点开 QQ经典农场 ----------------

    /// <summary>“我的常用”右上角的“我的小程序 &gt;”：右 1099、下 448（144 DPI 基准）。</summary>
    private const double MyMiniProgramX = 1099;
    private const double MyMiniProgramY = 448;

    /// <summary>
    /// 点“我的小程序”打开弹窗，再在可滚动的列表里找“QQ经典农场”并点开。
    /// 列表项没有控件信息，靠图标配色（天空蓝 + 黄字）定位。
    /// </summary>
    private static string ClickFarmMiniProgram()
    {
        // 先记下当前有哪些微信窗口，等下只要“冒出新窗口”就知道是小程序开着
        HashSet<IntPtr> before = SnapshotWeChatWindows();

        // 上次已经开着小程序窗口：直接切到前台，不重复点
        IntPtr existing = FindFarmWindow();
        if (existing != IntPtr.Zero)
        {
            Log("Farm: QQ经典农场 已经开着，直接切到前台");
            BringToFront(existing);
            if (WatchFarmWindow(8, 1)) ClickFarmQuickActions();
            return null;
        }

        string result = ClickAtOffset(MyMiniProgramX, MyMiniProgramY, "我的小程序");
        if (result != null) return result;
        Thread.Sleep(900);

        // 微信有时会把上次的小程序窗口自动恢复出来（这时它也可能是“新窗口”）
        existing = FindFarmWindow();
        if (existing == IntPtr.Zero)
        {
            existing = WaitForNewWeChatWindow(before, 1500);
            if (existing != IntPtr.Zero) FarmWindow = existing;
        }
        if (existing != IntPtr.Zero)
        {
            Log("Farm: 微信自动恢复了小程序窗口");
            BringToFront(existing);
            if (WatchFarmWindow(45, 3)) ClickFarmQuickActions();
            return null;
        }

        if (!IsMyMiniProgramDialogOpen())
        {
            Log("MyMiniProgram: 没检测到弹窗，再点一次");
            result = ClickAtOffset(MyMiniProgramX, MyMiniProgramY, "我的小程序");
            if (result != null) return result;
            Thread.Sleep(1200);
            if (!IsMyMiniProgramDialogOpen()) return "点了“我的小程序”但弹窗没打开";
        }

        // 先把列表滚回顶部，保证每次从同一个起点往下找
        ScrollInWindow(0.678, 0.522, 8);
        Thread.Sleep(500);

        for (int attempt = 1; attempt <= 8; attempt++)
        {
            existing = FindFarmWindow();
            if (existing == IntPtr.Zero)
            {
                IntPtr fresh = WaitForNewWeChatWindow(before, 500);
                if (fresh != IntPtr.Zero)
                {
                    FarmWindow = fresh;
                    existing = fresh;
                    Log("Farm: 认出点开的小程序窗口 " + fresh);
                }
            }
            if (existing != IntPtr.Zero)
            {
                Log("Farm: 小程序窗口已出现");
                BringToFront(existing);
                if (WatchFarmWindow(45, 3)) ClickFarmQuickActions();
                return null;
            }

            POINT? hit = FindFarmIcon();
            if (hit.HasValue)
            {
                Log("Farm: 第 " + attempt + " 次找到图标 (" + hit.Value.X + "," + hit.Value.Y + ")");
                ClickScreenPoint(hit.Value.X, hit.Value.Y);
                if (WaitFarmWindowOpened(before, 9000))
                {
                    Log("Farm: 小程序窗口已出现");
                    if (WatchFarmWindow(45, 3)) ClickFarmQuickActions();
                    return null;
                }
                Log("Farm: 点完没等到 QQ经典农场 窗口");
            }
            else
            {
                Log("Farm: 第 " + attempt + " 次没找到图标，列表往下滚");
            }

            ScrollInWindow(0.678, 0.522, -3);
            Thread.Sleep(700);
        }

        return "“我的小程序”里没找到 QQ经典农场";
    }

    /// <summary>“我的小程序”弹窗是浅灰底（44,44,44），比页面底色（17,17,17）亮，用两点采样判断是否打开。</summary>
    private static bool IsMyMiniProgramDialogOpen()
    {
        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return false;

        RECT rect;
        if (!GetWindowRect(hwnd, out rect)) return false;

        uint dpi = GetWindowDpi(hwnd);
        double scale = dpi / 144.0;
        if (scale <= 0.2) scale = 1.0;

        int[,] probes = new int[,] { { 520, 100 }, { 760, 110 } };
        for (int i = 0; i < probes.GetLength(0); i++)
        {
            int x = rect.Left + (int)Math.Round(probes[i, 0] * scale);
            int y = rect.Top + (int)Math.Round(probes[i, 1] * scale);
            try
            {
                using (Bitmap bmp = new Bitmap(1, 1))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(x, y, 0, 0, new Size(1, 1));
                    Color c = bmp.GetPixel(0, 0);
                    if (c.R < 30) return false;
                }
            }
            catch
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>整屏找“QQ经典农场”的圆形图标：天空蓝像素 + 黄色文字像素同时足够多。</summary>
    private static POINT? FindFarmIcon()
    {
        // 小程序窗口开着会挡住微信，截屏不可信
        if (FindFarmWindow() != IntPtr.Zero) return null;

        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return null;

        RECT rect;
        if (!GetWindowRect(hwnd, out rect)) return null;

        int w = rect.Right - rect.Left;
        int h = rect.Bottom - rect.Top;
        if (w < 400 || h < 300) return null;

        // 必须让微信在最前面，否则截屏截到的是别的窗口
        if (!BringToFront(hwnd)) return null;
        if (GetForegroundWindow() != hwnd) return null;
        Thread.Sleep(150);

        uint dpi = GetWindowDpi(hwnd);
        double scale = dpi / 144.0;
        if (scale <= 0.2) scale = 1.0;

        // 只看右侧内容区，避开左侧栏和窗口边角
        int left = (int)Math.Round(455 * scale);
        int top = (int)Math.Round(80 * scale);
        int right = w - (int)Math.Round(8 * scale);
        int bottom = h - (int)Math.Round(40 * scale);
        int rw = right - left;
        int rh = bottom - top;
        if (rw < 160 || rh < 160) return null;

        int iw = rw + 1;
        int[] cyan = new int[iw * (rh + 1)];
        int[] yellow = new int[iw * (rh + 1)];

        using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
                g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(w, h));

            System.Drawing.Imaging.BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * h];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

                for (int y = 0; y < rh; y++)
                {
                    int src = y * stride;
                    int cur = (y + 1) * iw;
                    int prev = y * iw;
                    int cy = 0;
                    int yl = 0;
                    for (int x = 0; x < rw; x++)
                    {
                        int i = src + (left + x) * 4;
                        int b = buf[i];
                        int g2 = buf[i + 1];
                        int r2 = buf[i + 2];

                        if (b > 150 && g2 > 150 && b - g2 >= 8 && b - r2 >= 40) cy++;
                        if (r2 > 235 && g2 > 155 && g2 < 232 && b < 100) yl++;

                        cyan[cur + x + 1] = cyan[prev + x + 1] + cy;
                        yellow[cur + x + 1] = yellow[prev + x + 1] + yl;
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        int half = (int)Math.Round(28 * scale);
        if (half < 12) half = 12;
        int step = Math.Max(4, (int)Math.Round(6 * scale));

        int bestScore = 0;
        int bestX = -1;
        int bestY = -1;

        for (int y = half; y + half < rh; y += step)
        {
            for (int x = half; x + half < rw; x += step)
            {
                int x1 = x - half;
                int y1 = y - half;
                int x2 = x + half;
                int y2 = y + half;

                int cSum = cyan[y2 * iw + x2] - cyan[y1 * iw + x2]
                         - cyan[y2 * iw + x1] + cyan[y1 * iw + x1];
                if (cSum < 150) continue;

                int ySum = yellow[y2 * iw + x2] - yellow[y1 * iw + x2]
                         - yellow[y2 * iw + x1] + yellow[y1 * iw + x1];
                if (ySum < 80) continue;

                int score = Math.Min(cSum, ySum * 3);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestX = x;
                    bestY = y;
                }
            }
        }

        if (bestX < 0) return null;

        POINT pt = new POINT();
        pt.X = rect.Left + left + bestX;
        pt.Y = rect.Top + top + bestY;
        Log("Farm: 匹配分 " + bestScore);
        return pt;
    }

    /// <summary>
    /// 小程序窗口打开后盯一会儿：如果出现“暂无法打开小程序”，就点一下“再次尝试”；
    /// 没出现这个页面就什么都不做。返回 true 表示已经看到农场游戏画面。
    /// </summary>
    private static bool WatchFarmWindow(int seconds, int maxRetries)
    {
        Log("Farm: 观察 " + seconds + " 秒，出现“暂无法打开小程序”才会点“再次尝试”");
        DateTime deadline = DateTime.Now.AddSeconds(seconds);
        int retries = 0;
        int misses = 0;

        while (DateTime.Now < deadline)
        {
            IntPtr hwnd = FindFarmWindow();
            if (hwnd == IntPtr.Zero)
            {
                // 窗口重建的瞬间会短暂消失，容忍几次
                if (++misses > 10) return false;
                Thread.Sleep(600);
                continue;
            }
            misses = 0;

            // 挂着“我知道了”的弹窗先关掉，不然画面被挡住，什么都判断不出来
            if (DismissDialogs(hwnd, 2) > 0)
            {
                Thread.Sleep(500);
                continue;
            }

            RECT rect;
            if (!GetWindowRect(hwnd, out rect)) return false;

            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            if (w < 200 || h < 200) return false;

            double mean;
            POINT icon;
            bool error = AnalyzeFarmPage(rect, w, h, out mean, out icon);

            if (error && retries < maxRetries)
            {
                retries++;
                // “再次尝试”按钮在整页高度的 44% 左右（实测 512/1160）
                int buttonY = rect.Top + (int)Math.Round(h * 0.441);
                Log("Farm: 出现“暂无法打开小程序”，点“再次尝试” (" + icon.X + "," + buttonY + ")");
                ClickScreenPoint(icon.X, buttonY, hwnd);
                Thread.Sleep(4000);
                continue;
            }

            // 纯白页（加载中/错误页）白色占比很高；游戏画面、开着左侧面板都不高
            double white = WhiteRatioOf(hwnd);
            if (mean < 175 || white < 0.72)
            {
                Log("Farm: 已经是游戏画面（亮度 " + mean.ToString("0") + "，白色占比 " + white.ToString("0.00") + "）");
                return true;
            }

            Thread.Sleep(1200);
        }

        return false;
    }

    /// <summary>客户区里接近纯白的像素占比，用来区分“白屏”和“有内容的画面”。</summary>
    private static double WhiteRatioOf(IntPtr hwnd)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return 1.0;

        int white = 0;
        int total = 0;
        for (int y = 0; y < h; y += 4)
        {
            int rb = y * stride;
            for (int x = 0; x < w; x += 4)
            {
                int i = rb + x * 4;
                total++;
                if (buf[i] > 238 && buf[i + 1] > 238 && buf[i + 2] > 238) white++;
            }
        }

        if (total <= 0) return 1.0;
        return (double)white / total;
    }

    /// <summary>判断小程序窗口里是不是“暂无法打开小程序”的白色提示页。</summary>
    private static bool AnalyzeFarmPage(RECT rect, int w, int h, out double mean, out POINT icon)
    {
        mean = 255;
        icon = new POINT();

        int stride;
        byte[] buf;

        using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
                g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(w, h));

            System.Drawing.Imaging.BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                stride = bd.Stride;
                buf = new byte[stride * h];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        long sum = 0;
        int n = 0;
        long bx = 0;
        long by = 0;
        int blue = 0;
        int halfH = h / 2;

        for (int y = 0; y < h; y += 3)
        {
            int src = y * stride;
            for (int x = 0; x < w; x += 3)
            {
                int i = src + x * 4;
                int b = buf[i];
                int g2 = buf[i + 1];
                int r2 = buf[i + 2];

                sum += (b + g2 + r2) / 3;
                n++;

                if (y < halfH && b > 190 && b - r2 > 120 && b - g2 > 60 && g2 > 90 && g2 < 200)
                {
                    blue++;
                    bx += x;
                    by += y;
                }
            }
        }

        mean = n > 0 ? (double)sum / n : 255;
        if (blue < 120) return false;

        int cx = (int)(bx / blue);
        int cy = (int)(by / blue);

        int x0 = Math.Max(0, cx - 45);
        int x1 = Math.Min(w, cx + 45);
        int y0 = Math.Max(0, cy - 45);
        int y1 = Math.Min(h, cy + 45);
        int yellow = 0;

        for (int y = y0; y < y1; y += 2)
        {
            int src = y * stride;
            for (int x = x0; x < x1; x += 2)
            {
                int i = src + x * 4;
                int b = buf[i];
                int g2 = buf[i + 1];
                int r2 = buf[i + 2];
                if (r2 > 235 && g2 > 150 && g2 < 232 && b < 100) yellow++;
            }
        }

        // 蓝圈里带黄色的是农场 logo，不是错误图标
        if (yellow > 20) return false;

        icon.X = rect.Left + cx;
        icon.Y = rect.Top + cy;
        return true;
    }

    private static void ClickScreenPoint(int x, int y)
    {
        ClickScreenPoint(x, y, FindMainWindow());
    }

    private static void ClickScreenPoint(int x, int y, IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) BringToFront(hwnd);

        POINT old;
        GetCursorPos(out old);

        SetCursorPos(x, y);
        Thread.Sleep(150);
        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(200);
        SetCursorPos(old.X, old.Y);

        Log("Click: 屏幕坐标 (" + x + "," + y + ")");
    }

    /// <summary>在窗口内某个比例位置滚鼠标滚轮，正数向上、负数向下。</summary>
    private static void ScrollInWindow(double fx, double fy, int notches)
    {
        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return;

        RECT rect;
        if (!GetWindowRect(hwnd, out rect)) return;

        int x = rect.Left + (int)((rect.Right - rect.Left) * fx);
        int y = rect.Top + (int)((rect.Bottom - rect.Top) * fy);

        POINT old;
        GetCursorPos(out old);

        SetCursorPos(x, y);
        Thread.Sleep(150);
        mouse_event(MOUSEEVENTF_WHEEL, 0, 0, unchecked((uint)(notches * 120)), UIntPtr.Zero);
        Thread.Sleep(200);
        SetCursorPos(old.X, old.Y);

        Log("Scroll: (" + x + "," + y + ") " + notches + " 格");
    }

    /// <summary>等“QQ经典农场”小程序窗口出现。</summary>
    private static bool WaitForFarmWindow(int timeoutMs)
    {
        DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
        while (DateTime.Now < deadline)
        {
            if (FindFarmWindow() != IntPtr.Zero) return true;
            Thread.Sleep(300);
        }
        return false;
    }

    /// <summary>
    /// 找 QQ经典农场 小程序窗口。
    /// 优先用记住的句柄（小程序是微信新开的一个顶层窗口，标题不一定规范），
    /// 记不住时再按标题里带“农场”去找。
    /// </summary>
    private static IntPtr FindFarmWindow()
    {
        if (FarmWindow != IntPtr.Zero && IsWindow(FarmWindow) && IsWindowVisible(FarmWindow))
        {
            NormalizeFarmWindow(FarmWindow);
            return FarmWindow;
        }

        IntPtr result = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return true;

            StringBuilder sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            if (sb.ToString().IndexOf("农场", StringComparison.Ordinal) >= 0)
            {
                result = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (result != IntPtr.Zero) FarmWindow = result;
        if (result != IntPtr.Zero) NormalizeFarmWindow(result);
        return result;
    }

    private static bool FarmSized;

    /// <summary>
    /// 小程序会按窗口大小重排界面：窗口太小底下一排按钮会被挤出画面，模板就对不上。
    /// 统一调到 608x1147（截图基准尺寸），只做一次。
    /// </summary>
    private static void NormalizeFarmWindow(IntPtr hwnd)
    {
        if (FarmSized) return;
        FarmSized = true;

        RECT rc;
        if (!GetClientRect(hwnd, out rc)) return;

        int cw = rc.Right - rc.Left;
        int ch = rc.Bottom - rc.Top;
        if (cw >= 585 && cw <= 645 && ch >= 1100) return;

        RECT wr;
        if (!GetWindowRect(hwnd, out wr)) return;

        int ncW = (wr.Right - wr.Left) - cw;
        int ncH = (wr.Bottom - wr.Top) - ch;

        int tw = 608 + ncW;
        int th = 1147 + ncH;

        int sw = GetSystemMetrics(0);
        int sh = GetSystemMetrics(1);

        int x = wr.Left;
        int y = wr.Top;
        if (x + tw > sw) x = Math.Max(0, sw - tw - 8);
        if (y + th > sh) y = Math.Max(0, sh - th - 8);
        if (y < 0) y = 0;

        SetWindowPos(hwnd, IntPtr.Zero, x, y, tw, th, 0x0044);
        Log("Farm: 窗口 " + cw + "x" + ch + " 不合适，已调成 608x1147（图标才对得上）");
        Thread.Sleep(1000);
    }

    /// <summary>记下当前微信所有可见的顶层窗口，用来发现之后新开出来的窗口。</summary>
    private static HashSet<IntPtr> SnapshotWeChatWindows()
    {
        HashSet<IntPtr> set = new HashSet<IntPtr>();

        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;

            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);

            try
            {
                string processName = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
                if (processName != "wechat" && processName != "weixin" && processName != "wechatappex") return true;
            }
            catch { return true; }

            set.Add(hWnd);
            return true;
        }, IntPtr.Zero);

        return set;
    }

    /// <summary>
    /// 等微信新开一个够大的窗口——点开小程序时，游戏是在一个新建窗口里加载的，
    /// 所以只要“点之前没有、点之后冒出来”就认它，不依赖标题。
    /// </summary>
    private static IntPtr WaitForNewWeChatWindow(HashSet<IntPtr> before, int timeoutMs)
    {
        DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
        IntPtr fallback = IntPtr.Zero;

        while (true)
        {
            IntPtr preferred = IntPtr.Zero;
            IntPtr any = IntPtr.Zero;

            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd)) return true;
                if (before.Contains(hWnd)) return true;

                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);

                try
                {
                    string processName = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
                    if (processName != "wechat" && processName != "weixin" && processName != "wechatappex") return true;
                }
                catch { return true; }

                RECT r;
                if (!GetWindowRect(hWnd, out r)) return true;
                if (r.Right - r.Left < 260 || r.Bottom - r.Top < 360) return true;

                // 小程序窗口是 Chrome_WidgetWin_* 一类；标题里带“农场”的也算
                bool miniLike = false;

                StringBuilder cls = new StringBuilder(256);
                GetClassName(hWnd, cls, cls.Capacity);
                if (cls.ToString().IndexOf("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase) >= 0)
                    miniLike = true;

                if (!miniLike)
                {
                    int len = GetWindowTextLength(hWnd);
                    if (len > 0)
                    {
                        StringBuilder t = new StringBuilder(len + 1);
                        GetWindowText(hWnd, t, t.Capacity);
                        if (t.ToString().IndexOf("农场", StringComparison.Ordinal) >= 0) miniLike = true;
                    }
                }

                if (miniLike)
                {
                    preferred = hWnd;
                    return false;
                }

                if (any == IntPtr.Zero) any = hWnd;
                return true;
            }, IntPtr.Zero);

            if (preferred != IntPtr.Zero) return preferred;
            if (any != IntPtr.Zero && fallback == IntPtr.Zero) fallback = any;

            if (DateTime.Now >= deadline) return fallback;
            Thread.Sleep(250);
        }
    }

    /// <summary>点开小程序后等窗口出现：先认新开的窗口，再退回按标题找。</summary>
    private static bool WaitFarmWindowOpened(HashSet<IntPtr> before, int timeoutMs)
    {
        IntPtr hwnd = WaitForNewWeChatWindow(before, timeoutMs);
        if (hwnd != IntPtr.Zero)
        {
            FarmWindow = hwnd;

            StringBuilder title = new StringBuilder(256);
            GetWindowText(hwnd, title, title.Capacity);

            Log("Farm: 认到新开的小程序窗口“" + title.ToString() + "” " + hwnd);
            return true;
        }

        Log("Farm: 没等到新窗口，按标题再找一次");
        return WaitForFarmWindow(Math.Max(timeoutMs / 2, 4000));
    }

    // ---------------- 农场页：一键务农 / 一键偷取 ----------------

    /// <summary>
    /// 农场画面出来以后，依次找“一键务农”和“一键偷取”的圆形按钮。
    /// 图标是游戏画面的一部分，用模板匹配在整页里找；找不到就跳过，不乱点。
    /// </summary>
    private static void ClickFarmQuickActions()
    {
        Thread.Sleep(600);

        IntPtr hwnd = FindFarmWindow();
        if (hwnd != IntPtr.Zero) DismissDialogs(hwnd, 2);

        ClickFarmButton("一键务农");
        Thread.Sleep(1800);
        ClickFarmButton("一键偷取");
        Thread.Sleep(1500);
        OpenGiftPanelAndClaim();
        Thread.Sleep(1200);
        VisitFriends();
    }

    private static void ClickFarmButton(string name)
    {
        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            double score;
            POINT pt;
            bool found = FindFarmTemplate(hwnd, name, out score, out pt);
            Log("Farm: " + name + " 匹配分 " + score.ToString("0.00"));

            if (found)
            {
                Log("Farm: 点击“" + name + "” (" + pt.X + "," + pt.Y + ")");
                ClickScreenPoint(pt.X, pt.Y, hwnd);
                FindFarmWindow(); // 保持窗口句柄新鲜
                return;
            }

            if (attempt < 3)
            {
                Thread.Sleep(1500);
            }
        }

        Log("Farm: 没出现“" + name + "”，跳过");
    }

    /// <summary>在农场窗口里找指定模板图标，返回最佳位置与分数。</summary>
    private static bool FindFarmTemplate(IntPtr hwnd, string name, out double best, out POINT pt)
    {
        best = 0;
        pt = new POINT();

        Bitmap tpl = LoadFarmTemplate(name);
        if (tpl == null)
        {
            Log("Farm: 缺少模板 素材\\" + name + ".png");
            return false;
        }

        try
        {
            if (!BringToFront(hwnd)) return false;
            if (GetForegroundWindow() != hwnd) return false;
            Thread.Sleep(150);

            int w, h, stride;
            byte[] buf;
            RECT origin;
            if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return false;
            if (w < 300 || h < 400) return false;

            const int TN = 17;
            double[] tv = new double[TN * TN];
            double mt = 0;
            for (int j = 0; j < TN; j++)
            {
                for (int i = 0; i < TN; i++)
                {
                    Color c = tpl.GetPixel(
                        (int)((i + 0.5) * tpl.Width / TN),
                        (int)((j + 0.5) * tpl.Height / TN));
                    double g0 = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    tv[j * TN + i] = g0;
                    mt += g0;
                }
            }
            mt /= TN * TN;

            double vt = 0;
            for (int k = 0; k < tv.Length; k++) vt += (tv[k] - mt) * (tv[k] - mt);
            double st = Math.Sqrt(vt);
            if (st < 1) return false;

            // 模板是在 608 宽的画面上裁的，按当前窗口宽度等比缩放
            double scale = w / 608.0;
            int bw = (int)Math.Round(tpl.Width * scale);
            int bh = (int)Math.Round(tpl.Height * scale);
            if (bh < 20) bh = 20;
            if (bw < 20) bw = 20;

            int step = Math.Max(3, (int)Math.Round(4 * scale));
            int x0 = (int)(w * 0.05);
            int x1 = w - bw - 1;
            int y0 = (int)(h * 0.10);
            int y1 = h - bh - 1;
            if (x1 <= x0 || y1 <= y0) return false;

            for (int y = y0; y <= y1; y += step)
            {
                for (int x = x0; x <= x1; x += step)
                {
                    double gs = 0;
                    double gv2 = 0;
                    double cross = 0;

                    for (int j = 0; j < TN; j++)
                    {
                        int yy = y + (int)((j + 0.5) * bh / TN);
                        int rowBase = yy * stride;
                        for (int i = 0; i < TN; i++)
                        {
                            int xx = x + (int)((i + 0.5) * bw / TN);
                            int idx = rowBase + xx * 4;
                            double g0 = 0.299 * buf[idx + 2] + 0.587 * buf[idx + 1] + 0.114 * buf[idx];
                            gs += g0;
                            gv2 += g0 * g0;
                            cross += g0 * tv[j * TN + i];
                        }
                    }

                    double n = TN * TN;
                    double mg = gs / n;
                    double vg = gv2 - n * mg * mg;
                    if (vg <= 1) continue;

                    double score = (cross - n * mg * mt) / (Math.Sqrt(vg) * st);
                    if (score > best)
                    {
                        best = score;
                        pt.X = origin.Left + x + bw / 2;
                        pt.Y = origin.Top + y + bh / 2;
                    }
                }
            }

            if (best < 0.55) return false;

            // 粗定位后再在附近逐像素细找一次，分数更稳
            int fx = pt.X - origin.Left - bw / 2;
            int fy = pt.Y - origin.Top - bh / 2;
            for (int y = Math.Max(y0, fy - step); y <= Math.Min(y1, fy + step); y++)
            {
                for (int x = Math.Max(x0, fx - step); x <= Math.Min(x1, fx + step); x++)
                {
                    double gs = 0;
                    double gv2 = 0;
                    double cross = 0;

                    for (int j = 0; j < TN; j++)
                    {
                        int yy = y + (int)((j + 0.5) * bh / TN);
                        int rowBase = yy * stride;
                        for (int i = 0; i < TN; i++)
                        {
                            int xx = x + (int)((i + 0.5) * bw / TN);
                            int idx = rowBase + xx * 4;
                            double g0 = 0.299 * buf[idx + 2] + 0.587 * buf[idx + 1] + 0.114 * buf[idx];
                            gs += g0;
                            gv2 += g0 * g0;
                            cross += g0 * tv[j * TN + i];
                        }
                    }

                    double n = TN * TN;
                    double mg = gs / n;
                    double vg = gv2 - n * mg * mg;
                    if (vg <= 1) continue;

                    double score = (cross - n * mg * mt) / (Math.Sqrt(vg) * st);
                    if (score > best)
                    {
                        best = score;
                        pt.X = origin.Left + x + bw / 2;
                        pt.Y = origin.Top + y + bh / 2;
                    }
                }
            }

            return best >= 0.68;
        }
        finally
        {
            tpl.Dispose();
        }
    }

    // ---------------- 农场页：左侧福利面板 & 领取礼包 ----------------

    private sealed class Hit
    {
        public double Score;
        public int X;
        public int Y;
    }

    /// <summary>
    /// 进农场以后点开左侧栏（福利面板），把“礼包中心”里能点的“领取”都点掉。
    /// 只认“领取”这两个字的样子；没看到就不点。
    /// </summary>
    private static void OpenGiftPanelAndClaim()
    {
        if (SkipGift) return;

        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;

        if (!BringToFront(hwnd)) return;
        Thread.Sleep(300);

        // 有弹窗先点掉，否则点不到侧栏按钮
        DismissDialogs(hwnd, 3);

        if (IsGiftPanelOpen(hwnd))
        {
            Log("Gift: 福利面板已经开着");
        }
        else
        {
            ClickFarmHeaderToggle(hwnd);
            Thread.Sleep(1100);

            if (!IsGiftPanelOpen(hwnd))
            {
                Log("Gift: 面板没打开，再点一次");
                ClickFarmHeaderToggle(hwnd);
                Thread.Sleep(1300);
            }
        }

        if (!IsGiftPanelOpen(hwnd))
        {
            Log("Gift: 面板打不开，跳过领取");
            return;
        }

        List<POINT> clicked = new List<POINT>();
        int total = 0;
        for (int round = 0; round < 3; round++)
        {
            if (round > 0)
            {
                ScrollFarmPanel(hwnd, -5);
                Thread.Sleep(800);
            }

            int n = ClickGiftButtons(hwnd, clicked);
            total += n;
            if (n == 0 && round > 0) break;
        }

        Log("Gift: 一共点了 " + total + " 个“领取”");

        // 收尾前把可能还挂着的弹窗点掉
        int left = DismissDialogs(hwnd, 3);
        if (left > 0) Log("Gift: 收尾又关掉 " + left + " 个弹窗");

        // 领完点标题栏那个“→|”图标，把面板收起来
        if (IsGiftPanelOpen(hwnd))
        {
            ClickFarmHeaderToggle(hwnd);
            Thread.Sleep(600);

            if (IsGiftPanelOpen(hwnd))
            {
                Log("Gift: 面板还开着，再点一次");
                ClickFarmHeaderToggle(hwnd);
                Thread.Sleep(600);
            }
            Log("Gift: 收起左侧面板");
        }
    }

    /// <summary>左侧面板开着的时候，左边一大片是白色；游戏画面则是草地和天空。</summary>
    private static bool IsGiftPanelOpen(IntPtr hwnd)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return false;

        int white = 0;
        int total = 0;
        for (int y = (int)(h * 0.06); y < (int)(h * 0.94); y += 8)
        {
            int rowBase = y * stride;
            for (int x = (int)(w * 0.02); x < (int)(w * 0.40); x += 8)
            {
                int i = rowBase + x * 4;
                total++;
                if (buf[i] > 238 && buf[i + 1] > 238 && buf[i + 2] > 238) white++;
            }
        }

        if (total <= 0) return false;

        double ratio = (double)white / total;
        Log("Gift: 左侧白色占比 " + ratio.ToString("0.00"));
        return ratio > 0.50;
    }

    /// <summary>点小程序标题栏最左边那个“展开/收起侧栏”的按钮（位置固定）。</summary>
    private static void ClickFarmHeaderToggle(IntPtr hwnd)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return;

        uint dpi = GetWindowDpi(hwnd);
        if (dpi == 0) dpi = 96;
        double s = dpi / 144.0;

        int x = origin.Left + (int)Math.Round(36 * s);
        int y = origin.Top + (int)Math.Round(30 * s);

        Log("Gift: 点标题栏侧栏按钮 (" + x + "," + y + ")");
        ClickScreenPoint(x, y, hwnd);
    }

    /// <summary>在左侧面板里找所有“领取”按钮并逐个点掉，返回本轮点了几次。</summary>
    private static int ClickGiftButtons(IntPtr hwnd, List<POINT> clicked)
    {
        Bitmap tpl = LoadFarmTemplate("领取按钮");
        if (tpl == null)
        {
            Log("Gift: 缺少模板 素材\\领取按钮.png");
            return 0;
        }

        Bitmap use = tpl;
        Bitmap scaled = null;

        try
        {
            if (!BringToFront(hwnd)) return 0;
            if (GetForegroundWindow() != hwnd) return 0;
            Thread.Sleep(200);

            int w, h, stride;
            byte[] buf;
            RECT origin;
            if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return 0;

            // 模板是在 150% 缩放下截的，屏幕不是这个比例就先缩放模板
            uint dpi = GetWindowDpi(hwnd);
            if (dpi == 0) dpi = 96;
            double scale = dpi / 144.0;

            if (Math.Abs(scale - 1.0) > 0.05)
            {
                int nw = (int)Math.Round(tpl.Width * scale);
                int nh = (int)Math.Round(tpl.Height * scale);
                if (nw < 30 || nh < 14) return 0;

                scaled = new Bitmap(nw, nh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(tpl, 0, 0, nw, nh);
                }
                use = scaled;
            }

            List<Hit> hits = FindGiftButtons(buf, w, h, stride, use);
            if (hits.Count == 0)
            {
                Log("Gift: 这一屏没找到“领取”");
                return 0;
            }

            int count = 0;
            List<POINT> thisRound = new List<POINT>();

            foreach (Hit hit in hits)
            {
                int cx = origin.Left + hit.X;
                int cy = origin.Top + hit.Y;

                bool dup = false;
                foreach (POINT p in clicked)
                {
                    if (Math.Abs(p.X - cx) < 40 && Math.Abs(p.Y - cy) < 40) { dup = true; break; }
                }
                foreach (POINT p in thisRound)
                {
                    if (!dup && Math.Abs(p.X - cx) < 40 && Math.Abs(p.Y - cy) < 40) dup = true;
                }
                if (dup) continue;

                Log("Gift: 点“领取” (" + cx + "," + cy + ") 分数 " + hit.Score.ToString("0.00"));
                ClickScreenPoint(cx, cy, hwnd);
                Thread.Sleep(800);

                // 弹窗（“需要周六”/“恭喜获得”）挡着就点“我知道了”，然后继续下一个
                DismissDialogs(hwnd, 2);

                POINT np;
                np.X = cx;
                np.Y = cy;
                thisRound.Add(np);
                clicked.Add(np);
                count++;
            }

            return count;
        }
        finally
        {
            if (scaled != null) scaled.Dispose();
            tpl.Dispose();
        }
    }

    /// <summary>
    /// 找“领取”按钮。按钮上的字很小，匹配峰特别尖，直接按 4 像素步长扫会漏掉，
    /// 所以先用 4×4 平均缩小的画面粗定位，再回原图在附近逐像素精修。
    /// </summary>
    private static List<Hit> FindGiftButtons(byte[] buf, int w, int h, int stride, Bitmap tpl)
    {
        const int K = 4;
        const int TN = 25;

        List<Hit> result = new List<Hit>();

        int cw = w / K;
        int ch = h / K;
        int tcw = tpl.Width / K;
        int tch = tpl.Height / K;
        if (cw < tcw + 20 || ch < tch + 20) return result;

        // 粗层的画面（K×K 平均灰度）
        float[] cgray = new float[cw * ch];
        for (int y = 0; y < ch; y++)
        {
            for (int x = 0; x < cw; x++)
            {
                double s = 0;
                for (int j = 0; j < K; j++)
                {
                    int rb = (y * K + j) * stride;
                    for (int i = 0; i < K; i++)
                    {
                        int idx = rb + (x * K + i) * 4;
                        s += 0.299 * buf[idx + 2] + 0.587 * buf[idx + 1] + 0.114 * buf[idx];
                    }
                }
                cgray[y * cw + x] = (float)(s / (K * K));
            }
        }

        // 粗层的模板
        float[] ctpl = new float[tcw * tch];
        double cmt = 0;
        for (int y = 0; y < tch; y++)
        {
            for (int x = 0; x < tcw; x++)
            {
                double s = 0;
                for (int j = 0; j < K; j++)
                {
                    for (int i = 0; i < K; i++)
                    {
                        Color c = tpl.GetPixel(x * K + i, y * K + j);
                        s += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    }
                }
                ctpl[y * tcw + x] = (float)(s / (K * K));
                cmt += ctpl[y * tcw + x];
            }
        }
        cmt /= tcw * tch;

        double cvt = 0;
        for (int k = 0; k < ctpl.Length; k++) cvt += (ctpl[k] - cmt) * (ctpl[k] - cmt);
        double cst = Math.Sqrt(cvt);
        if (cst < 1) return result;

        int cx0 = (int)(cw * 0.02);
        int cx1 = Math.Min((int)(cw * 0.60), cw - tcw);
        int cy0 = (int)(ch * 0.06);
        int cy1 = Math.Min((int)(ch * 0.96), ch - tch);
        if (cx1 <= cx0 || cy1 <= cy0) return result;

        List<Hit> coarse = new List<Hit>();
        double cn = tcw * tch;

        for (int y = cy0; y <= cy1; y++)
        {
            for (int x = cx0; x <= cx1; x++)
            {
                double gs = 0;
                double gv2 = 0;
                double cross = 0;

                for (int j = 0; j < tch; j++)
                {
                    int rb = (y + j) * cw + x;
                    for (int i = 0; i < tcw; i++)
                    {
                        float g0 = cgray[rb + i];
                        gs += g0;
                        gv2 += g0 * g0;
                        cross += g0 * ctpl[j * tcw + i];
                    }
                }

                double mg = gs / cn;
                double vg = gv2 - cn * mg * mg;
                if (vg <= 1) continue;

                double sc = (cross - cn * mg * cmt) / (Math.Sqrt(vg) * cst);
                if (sc < 0.50) continue;

                Hit hit = new Hit();
                hit.Score = sc;
                hit.X = x * K + tpl.Width / 2;
                hit.Y = y * K + tpl.Height / 2;
                coarse.Add(hit);
            }
        }

        if (coarse.Count == 0) return result;

        coarse.Sort(delegate(Hit p, Hit q) { return q.Score.CompareTo(p.Score); });

        List<Hit> cand = new List<Hit>();
        foreach (Hit hit in coarse)
        {
            bool dup = false;
            foreach (Hit q in cand)
            {
                if (Math.Abs(q.X - hit.X) < tpl.Width && Math.Abs(q.Y - hit.Y) < tpl.Height) { dup = true; break; }
            }
            if (dup) continue;

            cand.Add(hit);
            if (cand.Count >= 10) break;
        }

        // 精修用的模板采样
        double[] tv = new double[TN * TN];
        double mt = 0;
        for (int j = 0; j < TN; j++)
        {
            for (int i = 0; i < TN; i++)
            {
                Color c = tpl.GetPixel(
                    (int)((i + 0.5) * tpl.Width / TN),
                    (int)((j + 0.5) * tpl.Height / TN));
                double g0 = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                tv[j * TN + i] = g0;
                mt += g0;
            }
        }
        mt /= TN * TN;

        double vt = 0;
        for (int k = 0; k < tv.Length; k++) vt += (tv[k] - mt) * (tv[k] - mt);
        double st = Math.Sqrt(vt);
        if (st < 1) return result;

        foreach (Hit hit in cand)
        {
            Hit fine = RefineHit(buf, w, h, stride, tv, mt, st, TN, tpl.Width, tpl.Height, hit);
            if (fine.Score >= 0.75) result.Add(fine);
        }

        result.Sort(delegate(Hit p, Hit q) { return p.Y.CompareTo(q.Y); });
        return result;
    }

    /// <summary>在粗定位结果附近逐像素精修，返回分数最高的位置。</summary>
    private static Hit RefineHit(byte[] buf, int w, int h, int stride, double[] tv, double mt, double st,
        int TN, int bw, int bh, Hit hit)
    {
        double best = -2;
        int bx = hit.X - bw / 2;
        int by = hit.Y - bh / 2;
        int px = bx;
        int py = by;
        double n = TN * TN;

        for (int y = by - 10; y <= by + 10; y++)
        {
            for (int x = bx - 10; x <= bx + 10; x++)
            {
                if (x < 0 || y < 0 || x + bw > w || y + bh > h) continue;

                double gs = 0;
                double gv2 = 0;
                double cross = 0;

                for (int j = 0; j < TN; j++)
                {
                    int rb = (y + (int)((j + 0.5) * bh / TN)) * stride;
                    for (int i = 0; i < TN; i++)
                    {
                        int idx = rb + (x + (int)((i + 0.5) * bw / TN)) * 4;
                        double g0 = 0.299 * buf[idx + 2] + 0.587 * buf[idx + 1] + 0.114 * buf[idx];
                        gs += g0;
                        gv2 += g0 * g0;
                        cross += g0 * tv[j * TN + i];
                    }
                }

                double mg = gs / n;
                double vg = gv2 - n * mg * mg;
                if (vg <= 1) continue;

                double sc = (cross - n * mg * mt) / (Math.Sqrt(vg) * st);
                if (sc > best)
                {
                    best = sc;
                    px = x;
                    py = y;
                }
            }
        }

        Hit result = new Hit();
        result.Score = best;
        result.X = px + bw / 2;
        result.Y = py + bh / 2;
        return result;
    }

    /// <summary>在左侧面板上滚鼠标滚轮。</summary>
    private static void ScrollFarmPanel(IntPtr hwnd, int notches)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return;

        int x = origin.Left + (int)(w * 0.22);
        int y = origin.Top + (int)(h * 0.55);

        POINT old;
        GetCursorPos(out old);

        SetCursorPos(x, y);
        Thread.Sleep(150);
        mouse_event(MOUSEEVENTF_WHEEL, 0, 0, unchecked((uint)(notches * 120)), UIntPtr.Zero);
        Thread.Sleep(300);
        SetCursorPos(old.X, old.Y);

        Log("Gift: 面板滚动 " + notches + " 格");
    }

    /// <summary>抓窗口客户区（不含边框），左侧坐标都按客户区算。</summary>
    private static bool CaptureClient(IntPtr hwnd, out int w, out int h, out int stride, out byte[] buf, out RECT origin)
    {
        w = 0;
        h = 0;
        stride = 0;
        buf = null;
        origin = new RECT();

        RECT rc;
        if (!GetClientRect(hwnd, out rc)) return false;

        POINT p0;
        p0.X = 0;
        p0.Y = 0;
        if (!ClientToScreen(hwnd, ref p0)) return false;

        w = rc.Right - rc.Left;
        h = rc.Bottom - rc.Top;
        if (w < 200 || h < 300) return false;

        origin.Left = p0.X;
        origin.Top = p0.Y;
        origin.Right = p0.X + w;
        origin.Bottom = p0.Y + h;

        try
        {
            using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(origin.Left, origin.Top, 0, 0, new Size(w, h));

                System.Drawing.Imaging.BitmapData bd = bmp.LockBits(
                    new Rectangle(0, 0, w, h),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    stride = bd.Stride;
                    buf = new byte[stride * h];
                    Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ---------------- 弹窗：点“我知道了” ----------------

    /// <summary>
    /// 领礼包时常弹两种提示：“需要周六，才能领取礼包”和“恭喜获得”，
    /// 底下都是一个 242,242,242 的浅灰圆角按钮，写着“我知道了”。
    /// 按颜色+尺寸+里面有没有字来找它，找到就点中间。
    /// </summary>
    private static bool FindGrayButton(byte[] buf, int w, int h, int stride, out POINT pt)
    {
        pt = new POINT();
        int bestDark = 0;
        int bestX = 0;
        int bestY = 0;

        for (int y = 6; y < h - 6; y += 2)
        {
            int rowBase = y * stride;
            int x = 4;

            while (x < w - 4)
            {
                if (!IsGrayBar(buf, rowBase, x)) { x++; continue; }

                int s = x;
                while (x < w - 4 && IsGrayBar(buf, rowBase, x)) x++;
                int e = x - 1;
                int len = e - s + 1;

                if (len < 150 || len > 460) continue;

                int cx = (s + e) / 2;

                int top = y;
                while (top > 0 && IsGrayBar(buf, (top - 1) * stride, cx)) top--;
                int bottom = y;
                while (bottom < h - 1 && IsGrayBar(buf, (bottom + 1) * stride, cx)) bottom++;

                int bh = bottom - top + 1;
                if (bh < 40 || bh > 96) continue;

                int dark = CountDark(buf, stride, s, top, e, bottom);
                if (dark < 120) continue;
                if (dark <= bestDark) continue;

                bestDark = dark;
                bestX = cx;
                bestY = (top + bottom) / 2;
            }
        }

        if (bestDark == 0) return false;

        pt.X = bestX;
        pt.Y = bestY;
        Log("Dialog: 找到“我知道了”按钮，文字像素约 " + bestDark);
        return true;
    }

    private static bool IsGrayBar(byte[] buf, int rowBase, int x)
    {
        int i = rowBase + x * 4;
        int b = buf[i];
        int g = buf[i + 1];
        int r = buf[i + 2];

        if (r < 236 || r > 248) return false;
        if (Math.Abs(r - g) > 3) return false;
        if (Math.Abs(g - b) > 3) return false;
        return true;
    }

    private static int CountDark(byte[] buf, int stride, int x0, int y0, int x1, int y1)
    {
        int n = 0;
        for (int y = y0; y <= y1; y += 2)
        {
            int rb = y * stride;
            for (int x = x0; x <= x1; x += 2)
            {
                int i = rb + x * 4;
                if (buf[i] < 140 && buf[i + 1] < 140 && buf[i + 2] < 140) n++;
            }
        }
        return n * 4;
    }

    /// <summary>有“我知道了”就点掉，返回点了几次。</summary>
    private static int DismissDialogs(IntPtr hwnd, int maxRounds)
    {
        int count = 0;

        for (int i = 0; i < maxRounds; i++)
        {
            int w, h, stride;
            byte[] buf;
            RECT origin;
            if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) break;

            POINT pt;
            if (!FindGrayButton(buf, w, h, stride, out pt)) break;

            int sx = origin.Left + pt.X;
            int sy = origin.Top + pt.Y;
            Log("Dialog: 点“我知道了” (" + sx + "," + sy + ")");
            ClickScreenPoint(sx, sy, hwnd);
            Thread.Sleep(700);
            count++;
        }

        return count;
    }

    // ---------------- 好友：挨个拜访、帮忙、偷取 ----------------

    /// <summary>点“好友”图标，挑最上面那个好友点“拜访”，然后靠底部好友条一路往下走。</summary>
    private static void VisitFriends()
    {
        if (SkipFriends) return;

        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;
        Thread.Sleep(300);
        DismissDialogs(hwnd, 2);

        int w, hgt, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out hgt, out stride, out buf, out origin)) return;

        // “好友”图标在右下角，别的地方同分的一律不算
        List<Hit> icons = PickFriendIcon(FindAllMatches(hwnd, "好友图标", 0.75), w, hgt);
        if (icons.Count == 0)
        {
            // 可能上回拜访完停在别人家：先点“回家”再找一次
            if (ClickFarmButtonBool("回家"))
            {
                Thread.Sleep(2200);
                DismissDialogs(hwnd, 2);
                if (!CaptureClient(hwnd, out w, out hgt, out stride, out buf, out origin)) return;
                icons = PickFriendIcon(FindAllMatches(hwnd, "好友图标", 0.75), w, hgt);
            }
        }

        if (icons.Count == 0)
        {
            Log("Friend: 没找到“好友”图标，跳过拜访");
            return;
        }

        Hit icon = icons[0];
        foreach (Hit h in icons)
            if (h.Score > icon.Score) icon = h;

        Log("Friend: 点“好友”图标 (" + icon.X + "," + icon.Y + ") 分数 " + icon.Score.ToString("0.00"));
        ClickScreenPoint(origin.Left + icon.X, origin.Top + icon.Y, hwnd);
        Thread.Sleep(1600);
        DismissDialogs(hwnd, 2);

        // 面板里最上面那个“拜访”（必须在右侧、中心是亮绿色）
        List<Hit> rawVisits = FindAllMatches(hwnd, "拜访按钮", 0.62);
        List<Hit> visits = new List<Hit>();

        if (rawVisits.Count > 0 && CaptureClient(hwnd, out w, out hgt, out stride, out buf, out origin))
        {
            foreach (Hit hit in rawVisits)
            {
                if (hit.X < w * 0.55) continue;

                int pi = (hit.Y * stride) + hit.X * 4;
                if (pi < 0 || pi + 3 >= buf.Length) continue;

                int pb = buf[pi];
                int pg = buf[pi + 1];
                int pr = buf[pi + 2];

                if (pg > 140 && pb < 90 && (pg - pr) > 10) visits.Add(hit);
            }
        }

        if (visits.Count == 0)
        {
            Log("Friend: 面板里没找到“拜访”");
            if (ClickFarmButtonBool("回家"))
            {
                Thread.Sleep(2000);
                DismissDialogs(hwnd, 2);
            }
            return;
        }

        Hit first = visits[0];
        foreach (Hit h in visits)
            if (h.Y < first.Y) first = h;

        if (!CaptureClient(hwnd, out w, out hgt, out stride, out buf, out origin)) return;

        Log("Friend: 拜访最上面那位 (" + first.X + "," + first.Y + ") 分数 " + first.Score.ToString("0.00"));
        ClickScreenPoint(origin.Left + first.X, origin.Top + first.Y, hwnd);
        Thread.Sleep(2600);
        DismissDialogs(hwnd, 2);

        for (int round = 0; round < 6; round++)
        {
            bool didFarm = ClickFarmButtonBool("一键务农");
            if (didFarm) Thread.Sleep(1600);

            bool didSteal = ClickFarmButtonBool("一键偷取");
            if (didSteal) Thread.Sleep(1600);

            DismissDialogs(hwnd, 2);

            if (!didFarm && !didSteal)
            {
                Log("Friend: 这家没有“一键务农/一键偷取”，停止拜访");
                break;
            }

            if (!ClickNextFriendCard(hwnd))
            {
                Log("Friend: 底部好友条没有下一位了，停止拜访");
                break;
            }

            Thread.Sleep(3200);
            DismissDialogs(hwnd, 2);
        }

        // 跑完回自己农场
        Log("Friend: 拜访结束，点“回家”");
        if (ClickFarmButtonBool("回家"))
        {
            Thread.Sleep(2200);
            DismissDialogs(hwnd, 2);
        }
    }

    /// <summary>只留下右下角那几个“好友”图标候选。</summary>
    private static List<Hit> PickFriendIcon(List<Hit> hits, int w, int h)
    {
        List<Hit> good = new List<Hit>();
        foreach (Hit hit in hits)
        {
            if (hit.X > w * 0.60 && hit.Y > h * 0.72) good.Add(hit);
        }
        return good;
    }

    /// <summary>点底部好友条里“当前高亮那位的下一张卡”。找不到绿色高亮就不点。</summary>
    private static bool ClickNextFriendCard(IntPtr hwnd)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return false;

        int y0 = (int)(h * 0.82);
        int y1 = h - 2;
        if (y1 - y0 < 40) return false;

        int minRun = (y1 - y0) / 3;
        int leftX = -1;
        int rightX = -1;

        for (int x = 0; x < w; x++)
        {
            int run = 0;
            for (int y = y0; y <= y1; y++)
            {
                int i = y * stride + x * 4;
                int b = buf[i];
                int g = buf[i + 1];
                int r = buf[i + 2];
                if (g > 170 && r < 170 && b < 120 && (g - r) > 40) run++;
            }

            if (run >= minRun)
            {
                if (leftX < 0) leftX = x;
                rightX = x;
            }
        }

        if (leftX < 0 || rightX <= leftX) return false;

        int cardW = rightX - leftX;
        if (cardW < w / 12 || cardW > w / 2) return false;

        int cx = rightX + cardW / 2 + 10;
        if (cx > w - 20) return false;

        int cy = (y0 + y1) / 2;

        Log("Friend: 底部好友条高亮 x" + leftX + "-" + rightX + "，点下一位 (" + cx + "," + cy + ")");
        ClickScreenPoint(origin.Left + cx, origin.Top + cy, hwnd);
        return true;
    }

    /// <summary>找一个模板就点；给了几次机会（农场刚切过去会淡入，第一次常认不出来）。</summary>
    private static bool ClickFarmButtonBool(string name)
    {
        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return false;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            double score;
            POINT pt;
            if (FindFarmTemplate(hwnd, name, out score, out pt))
            {
                Log("Farm: 点“" + name + "” (" + pt.X + "," + pt.Y + ") 分数 " + score.ToString("0.00"));
                ClickScreenPoint(pt.X, pt.Y, hwnd);
                return true;
            }

            Log("Farm: 第 " + attempt + " 次没看到“" + name + "”（" + score.ToString("0.00") + "）");
            if (attempt < 4) Thread.Sleep(1600);
        }

        Log("Farm: “" + name + "”确实没有，跳过");
        return false;
    }

    /// <summary>把一个模板按窗口宽度缩放后，在整页里找全部匹配（最多 maxCount 个）。</summary>
    private static List<Hit> FindAllMatches(IntPtr hwnd, string templateName, double threshold)
    {
        List<Hit> result = new List<Hit>();

        Bitmap tpl = LoadFarmTemplate(templateName);
        if (tpl == null)
        {
            Log("模板缺失 素材\\" + templateName + ".png");
            return result;
        }

        Bitmap scaled = null;

        try
        {
            int w, h, stride;
            byte[] buf;
            RECT origin;
            if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return result;

            double baseScale = w / 608.0;
            if (baseScale < 0.45) baseScale = 0.45;

            double[] scales = new double[] { baseScale, baseScale * 0.85, baseScale * 1.15 };

            foreach (double sc in scales)
            {
                int bw = (int)Math.Round(tpl.Width * sc);
                int bh = (int)Math.Round(tpl.Height * sc);
                if (bw < 24 || bh < 14) continue;

                if (scaled != null) { scaled.Dispose(); scaled = null; }

                scaled = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(tpl, 0, 0, bw, bh);
                }

                result = MatchInBuffer(buf, w, h, stride, scaled, threshold, 6);
                if (result.Count > 0) break;
            }
        }
        finally
        {
            if (scaled != null) scaled.Dispose();
            tpl.Dispose();
        }

        return result;
    }

    /// <summary>金字塔匹配：4×4 平均粗找 + 原图逐像素精修。</summary>
    private static List<Hit> MatchInBuffer(byte[] buf, int w, int h, int stride, Bitmap tpl, double threshold, int maxCount)
    {
        const int K = 4;
        const int TN = 17;

        List<Hit> result = new List<Hit>();

        int cw = w / K;
        int ch = h / K;
        int tcw = tpl.Width / K;
        int tch = tpl.Height / K;
        if (tcw < 4 || tch < 4 || cw < tcw + 10 || ch < tch + 10) return result;

        float[] cgray = new float[cw * ch];
        for (int y = 0; y < ch; y++)
        {
            for (int x = 0; x < cw; x++)
            {
                double s = 0;
                for (int j = 0; j < K; j++)
                {
                    int rb = (y * K + j) * stride;
                    for (int i = 0; i < K; i++)
                    {
                        int idx = rb + (x * K + i) * 4;
                        s += 0.299 * buf[idx + 2] + 0.587 * buf[idx + 1] + 0.114 * buf[idx];
                    }
                }
                cgray[y * cw + x] = (float)(s / (K * K));
            }
        }

        float[] ctpl = new float[tcw * tch];
        double cmt = 0;
        for (int y = 0; y < tch; y++)
        {
            for (int x = 0; x < tcw; x++)
            {
                double s = 0;
                for (int j = 0; j < K; j++)
                {
                    for (int i = 0; i < K; i++)
                    {
                        Color c = tpl.GetPixel(x * K + i, y * K + j);
                        s += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    }
                }
                ctpl[y * tcw + x] = (float)(s / (K * K));
                cmt += ctpl[y * tcw + x];
            }
        }
        cmt /= tcw * tch;

        double cvt = 0;
        for (int k = 0; k < ctpl.Length; k++) cvt += (ctpl[k] - cmt) * (ctpl[k] - cmt);
        double cst = Math.Sqrt(cvt);
        if (cst < 1) return result;

        int cx0 = (int)(cw * 0.02);
        int cx1 = Math.Min(cw - tcw, (int)(cw * 0.99));
        int cy0 = (int)(ch * 0.04);
        int cy1 = Math.Min(ch - tch, (int)(ch * 0.99));
        if (cx1 <= cx0 || cy1 <= cy0) return result;

        double cn = tcw * tch;
        List<Hit> coarse = new List<Hit>();

        for (int y = cy0; y <= cy1; y++)
        {
            for (int x = cx0; x <= cx1; x++)
            {
                double gs = 0, gv2 = 0, cross = 0;
                for (int j = 0; j < tch; j++)
                {
                    int rb = (y + j) * cw + x;
                    for (int i = 0; i < tcw; i++)
                    {
                        float g0 = cgray[rb + i];
                        gs += g0;
                        gv2 += g0 * g0;
                        cross += g0 * ctpl[j * tcw + i];
                    }
                }

                double mg = gs / cn;
                double vg = gv2 - cn * mg * mg;
                if (vg <= 1) continue;

                double sc = (cross - cn * mg * cmt) / (Math.Sqrt(vg) * cst);
                if (sc < 0.45) continue;

                Hit hit = new Hit();
                hit.Score = sc;
                hit.X = x * K + tpl.Width / 2;
                hit.Y = y * K + tpl.Height / 2;
                coarse.Add(hit);
            }
        }

        if (coarse.Count == 0) return result;

        coarse.Sort(delegate(Hit p, Hit q) { return q.Score.CompareTo(p.Score); });

        List<Hit> cand = new List<Hit>();
        foreach (Hit hit in coarse)
        {
            bool dup = false;
            foreach (Hit q in cand)
            {
                if (Math.Abs(q.X - hit.X) < tpl.Width * 0.8 && Math.Abs(q.Y - hit.Y) < tpl.Height * 0.8) { dup = true; break; }
            }
            if (dup) continue;

            cand.Add(hit);
            if (cand.Count >= maxCount * 2) break;
        }

        double[] tv = new double[TN * TN];
        double mt = 0;
        for (int j = 0; j < TN; j++)
        {
            for (int i = 0; i < TN; i++)
            {
                Color c = tpl.GetPixel(
                    (int)((i + 0.5) * tpl.Width / TN),
                    (int)((j + 0.5) * tpl.Height / TN));
                double g0 = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                tv[j * TN + i] = g0;
                mt += g0;
            }
        }
        mt /= TN * TN;

        double vt = 0;
        for (int k = 0; k < tv.Length; k++) vt += (tv[k] - mt) * (tv[k] - mt);
        double st = Math.Sqrt(vt);
        if (st < 1) return result;

        foreach (Hit hit in cand)
        {
            Hit fine = RefineHit(buf, w, h, stride, tv, mt, st, TN, tpl.Width, tpl.Height, hit);
            if (fine.Score >= threshold) result.Add(fine);
            if (result.Count >= maxCount) break;
        }

        return result;
    }

    private static Bitmap LoadFarmTemplate(string name)
    {
        try
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string path = Path.Combine(Path.Combine(dir, "素材"), name + ".png");
            if (!File.Exists(path)) return null;
            using (Bitmap raw = new Bitmap(path))
                return new Bitmap(raw);
        }
        catch
        {
            return null;
        }
    }

    private static uint GetWindowDpi(IntPtr hwnd)
    {
        try
        {
            return GetDpiForWindow(hwnd);
        }
        catch
        {
            return 96;
        }
    }

    private static void ClickByMouse(IntPtr hwnd, AutomationElement element)
    {
        System.Windows.Rect rect = element.Current.BoundingRectangle;
        if (rect.Width <= 0 || rect.Height <= 0) throw new InvalidOperationException("按钮位置无效");

        int x = (int)(rect.Left + rect.Width / 2);
        int y = (int)(rect.Top + rect.Height / 2);

        bool foreground = BringToFront(hwnd);
        Log("Click: 置前=" + foreground + "，坐标 " + x + "," + y);
        if (!foreground) throw new InvalidOperationException("窗口没能切到前台");

        POINT old;
        GetCursorPos(out old);

        SetCursorPos(x, y);
        Thread.Sleep(120);
        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(150);
        SetCursorPos(old.X, old.Y);
        Log("Click: 已发送点击");
    }

    /// <summary>把窗口可靠地切到前台（绕过 Windows 的前台锁）。</summary>
    private static bool BringToFront(IntPtr hwnd)
    {
        ShowWindow(hwnd, SW_RESTORE);
        bool direct = SetForegroundWindow(hwnd);
        Log("BringToFront: SetForegroundWindow=" + direct + "，当前前台=0x" + GetForegroundWindow().ToInt64().ToString("X"));
        if (direct && GetForegroundWindow() == hwnd) return true;

        IntPtr foreground = GetForegroundWindow();
        uint foregroundPid;
        uint foregroundThread = GetWindowThreadProcessId(foreground, out foregroundPid);
        uint currentThread = GetCurrentThreadId();
        bool attached = false;

        try
        {
            if (foregroundThread != 0 && foregroundThread != currentThread)
                attached = AttachThreadInput(currentThread, foregroundThread, true);
            Log("BringToFront: AttachThreadInput=" + attached);

            SetForegroundWindow(hwnd);
            Thread.Sleep(100);
        }
        finally
        {
            if (attached) AttachThreadInput(currentThread, foregroundThread, false);
        }

        bool ok = GetForegroundWindow() == hwnd;
        Log("BringToFront: 结果=" + ok + "，当前前台=0x" + GetForegroundWindow().ToInt64().ToString("X"));
        return ok;
    }

    // ---------------- 快捷方式 ----------------

    private static string EnsureShortcut(string lnkPath, string target, string iconSource)
    {
        bool existed = File.Exists(lnkPath);
        string previous = existed ? ReadShortcutTarget(lnkPath) : null;
        bool same = existed && previous != null &&
                    string.Equals(previous, target, StringComparison.OrdinalIgnoreCase);

        if (!same) WriteShortcut(lnkPath, target, iconSource);

        if (!existed) return "已创建桌面快捷方式：“QQ农场一键长草”";
        if (!same) return "已更新桌面快捷方式（目标已调整）";
        return "桌面快捷方式已存在，无需重复创建";
    }

    private static void WriteShortcut(string lnkPath, string target, string iconSource)
    {
        string dir = Path.GetDirectoryName(lnkPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) throw new InvalidOperationException("当前系统不支持创建快捷方式（WScript.Shell 不可用）。");

        object shell = Activator.CreateInstance(shellType);
        object shortcut = shellType.InvokeMember("CreateShortcut",
            BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });

        Type sc = shortcut.GetType();
        sc.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
        sc.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut,
            new object[] { Path.GetDirectoryName(target) });
        sc.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconSource + ",0" });
        sc.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "QQ农场一键长草" });
        sc.InvokeMember("WindowStyle", BindingFlags.SetProperty, null, shortcut, new object[] { 1 });
        sc.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    private static string ReadShortcutTarget(string lnkPath)
    {
        if (!File.Exists(lnkPath)) return null;
        try
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember("CreateShortcut",
                BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            object value = shortcut.GetType().InvokeMember("TargetPath",
                BindingFlags.GetProperty, null, shortcut, null);
            return value as string;
        }
        catch
        {
            return null;
        }
    }

    // ---------------- 定位微信 ----------------

    private static string LocateWeChat()
    {
        List<string> hits = new List<string>();

        // 1) 正在运行的微信
        try
        {
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    string name = p.ProcessName.ToLowerInvariant();
                    if (name != "wechat" && name != "weixin") continue;
                    string file = p.MainModule == null ? null : p.MainModule.FileName;
                    if (!string.IsNullOrEmpty(file) && IsWeChatExe(file)) hits.Add(file);
                }
                catch { }
            }
        }
        catch { }

        // 2) 安装/卸载信息（最可靠，覆盖自定义安装目录）
        CollectFromUninstall(RegistryHive.LocalMachine, RegistryView.Registry64, hits);
        CollectFromUninstall(RegistryHive.LocalMachine, RegistryView.Registry32, hits);
        CollectFromUninstall(RegistryHive.CurrentUser, RegistryView.Registry64, hits);
        CollectFromUninstall(RegistryHive.CurrentUser, RegistryView.Registry32, hits);

        // 3) Tencent 自己的注册表项
        CollectFromTencentKey(RegistryHive.LocalMachine, RegistryView.Registry64, hits);
        CollectFromTencentKey(RegistryHive.LocalMachine, RegistryView.Registry32, hits);
        CollectFromTencentKey(RegistryHive.CurrentUser, RegistryView.Registry64, hits);
        CollectFromTencentKey(RegistryHive.CurrentUser, RegistryView.Registry32, hits);

        // 4) 常见安装位置
        foreach (string path in GuessCommonPaths())
        {
            if (File.Exists(path)) hits.Add(path);
        }

        foreach (string hit in hits)
        {
            string normalized = NormalizeExe(hit);
            if (normalized != null) return normalized;
        }
        return null;
    }

    private static void CollectFromUninstall(RegistryHive hive, RegistryView view, List<string> hits)
    {
        try
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey uninstall = baseKey.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
            {
                if (uninstall == null) return;
                foreach (string subName in uninstall.GetSubKeyNames())
                {
                    using (RegistryKey app = uninstall.OpenSubKey(subName))
                    {
                        if (app == null) continue;
                        string display = app.GetValue("DisplayName") as string;
                        if (string.IsNullOrEmpty(display)) continue;
                        if (display.IndexOf("微信", StringComparison.Ordinal) < 0 &&
                            display.IndexOf("WeChat", StringComparison.OrdinalIgnoreCase) < 0 &&
                            display.IndexOf("Weixin", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        string icon = app.GetValue("DisplayIcon") as string;
                        if (!string.IsNullOrEmpty(icon)) hits.Add(icon);

                        string location = app.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(location))
                        {
                            hits.Add(Path.Combine(location.Trim().Trim('"'), "WeChat.exe"));
                            hits.Add(Path.Combine(location.Trim().Trim('"'), "Weixin.exe"));
                        }
                    }
                }
            }
        }
        catch { }
    }

    private static void CollectFromTencentKey(RegistryHive hive, RegistryView view, List<string> hits)
    {
        string[] subKeys = new string[] { @"SOFTWARE\Tencent\Weixin", @"SOFTWARE\Tencent\WeChat" };
        foreach (string subKey in subKeys)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subKey))
                {
                    if (key == null) continue;
                    object installPath = key.GetValue("InstallPath");
                    if (installPath != null && installPath is string)
                    {
                        string p = ((string)installPath).Trim().Trim('"');
                        hits.Add(Path.Combine(p, "Weixin.exe"));
                        hits.Add(Path.Combine(p, "WeChat.exe"));
                    }
                }
            }
            catch { }
        }
    }

    private static IEnumerable<string> GuessCommonPaths()
    {
        List<string> list = new List<string>();
        string[] subPaths = new string[]
        {
            @"Tencent\WeChat\WeChat.exe",
            @"Tencent\Weixin\Weixin.exe",
            @"Program Files\Tencent\WeChat\WeChat.exe",
            @"Program Files\Tencent\Weixin\Weixin.exe",
            @"Program Files (x86)\Tencent\WeChat\WeChat.exe",
            @"Program Files (x86)\Tencent\Weixin\Weixin.exe",
            @"WeChat\WeChat.exe",
            @"Weixin\Weixin.exe",
            @"微信\WeChat\WeChat.exe",
            @"微信\Weixin\Weixin.exe"
        };

        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                bool ready = false;
                try
                {
                    ready = drive.IsReady &&
                            (drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable);
                }
                catch { ready = false; }
                if (!ready) continue;

                foreach (string sub in subPaths)
                    list.Add(Path.Combine(drive.RootDirectory.FullName, sub));
            }
        }
        catch { }

        return list;
    }

    private static string NormalizeExe(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        string p = raw.Trim().Trim('"');

        // 去掉 ",0" 这样的图标索引
        int comma = p.LastIndexOf(',');
        if (comma > 2)
        {
            int index;
            if (int.TryParse(p.Substring(comma + 1).Trim(), out index)) p = p.Substring(0, comma);
        }

        p = Environment.ExpandEnvironmentVariables(p);
        if (p.Length == 0) return null;

        if (Directory.Exists(p))
        {
            string a = Path.Combine(p, "WeChat.exe");
            string b = Path.Combine(p, "Weixin.exe");
            if (File.Exists(a)) return Path.GetFullPath(a);
            if (File.Exists(b)) return Path.GetFullPath(b);
            return null;
        }

        if (File.Exists(p) && IsWeChatExe(p)) return Path.GetFullPath(p);
        return null;
    }

    private static bool IsWeChatExe(string path)
    {
        string name = Path.GetFileName(path);
        return string.Equals(name, "WeChat.exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Weixin.exe", StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- 启动微信 ----------------

    private static string Launch(string exe)
    {
        try
        {
            // 微信已经在运行：把已有窗口叫到最前面（登录窗口则由后续自动点击接管）
            IntPtr existing = FindLoginWindow();
            if (existing == IntPtr.Zero) existing = FindMainWindow();
            if (existing != IntPtr.Zero)
            {
                Log("Launch: 已有窗口 0x" + existing.ToInt64().ToString("X") + "，切到前台");
                ShowWindow(existing, SW_RESTORE);
                SetForegroundWindow(existing);
                return null;
            }

            Log("Launch: 启动 " + exe);
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = true;
            Process.Start(psi);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    // ---------------- 杂项 ----------------

    private static string ResolveFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Path.GetFullPath(folder);
    }

    private static void Popup(Options opt, string title, string text)
    {
        if (opt.Quiet) return;
        MessageBox.Show(text, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void ShowUsage()
    {
        string text =
            "QQ农场一键长草 v2.1\r\n\r\n" +
            "用法：\r\n" +
            "  QQ农场一键长草.exe                 建快捷方式 -> 打开微信 -> 进入 -> 发现 -> 小程序 -> QQ经典农场 -> 一键务农/偷取 -> 领礼包\r\n" +
            "  QQ农场一键长草.exe -v              完成后弹出提示\r\n" +
            "  QQ农场一键长草.exe -s              只建快捷方式，不打开微信\r\n" +
            "  QQ农场一键长草.exe -enter          只点当前窗口的“进入微信”\r\n" +
            "  QQ农场一键长草.exe -no-auto        打开微信但不自动点\r\n" +
            "  QQ农场一键长草.exe -no-discover    进微信后不点左侧的“发现”\r\n" +
            "  QQ农场一键长草.exe -no-miniprogram 只点“发现”，不再点“小程序”\r\n" +
            "  QQ农场一键长草.exe -no-farm        点开“小程序”后不点 QQ经典农场\r\n" +
            "  QQ农场一键长草.exe -no-gift        不点左侧面板，也不领礼包\r\n" +
            "  QQ农场一键长草.exe -wait 40        最长等待秒数（默认 25）\r\n" +
            "  QQ农场一键长草.exe -direct         快捷方式直接指向微信本体\r\n" +
            "  QQ农场一键长草.exe -r              删除桌面上的“QQ农场一键长草”快捷方式\r\n" +
            "  QQ农场一键长草.exe -path \"路径\"     手动指定微信 exe\r\n" +
            "  QQ农场一键长草.exe -out \"目录\"      把快捷方式建到指定目录\r\n";
        MessageBox.Show(text, "QQ农场一键长草 · 帮助", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---------------- Win32 ----------------

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
}
