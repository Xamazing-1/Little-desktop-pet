// QQ农场一键长草 v2.14 (WeChat Launcher)
// 功能：定位微信 -> 建桌面快捷方式 -> 启动微信 -> 点“进入微信” -> 点“发现” -> 点“小程序”
//
// v2.2 拜访修正：打开好友面板后先等滑入动画/列表渲染稳定，并把鼠标挪开避免悬停高亮
//                和按钮提示挡住模板；连续两次抓到同样数量和同样的最上面一行才认；
//                第一排漏了会降阈值补一次；点完还在面板会重点一次；某家没按钮不结束，
//                继续看下一位；底部好友条高亮不动了才停。
//
// v2.3 收尾：全部动作做完后回到农场主页，右上角出现「进入牧场」就点进去；
//            整条流程走完弹一句「已完成所有指令」（安静模式交给桌宠的气泡说）。
//
// v2.4 退出牧场：进到牧场（就是有“← 宠物”和“看护/旅行”那一屏）以后，左上角返回箭头出现就点一下，
//            退回来再收尾；箭头没出现就跳过，不算失败。
// v2.5 游历结算：小程序刚打开时如果弹出“游历结算”，认到标题就点下面那颗“领取”，领完再往下走。
// v2.7 旅行页返回：不只是牧场，宠物“旅行”那一屏也有「← 宠物」，两张模板都认；开头先试着退回主页再干活。
//
// v2.13 牧场好友拜访：「一键偷取」（戴墨镜的手）出现时优先点——先偷取，再点「一键收获」「一键清理」；
//            没出现就照旧跳过、看下一位。
//
// v2.14 运行提速：模板匹配拆成「抓一帧 → 在这一帧里测模板」，好友拜访每进一家只截一次屏、
//            一次按优先级测完好几个按钮（牧场：一键偷取 → 一键收获 → 一键清理；农场：一键务农 → 一键偷取）；
//            一家都没扫到只等 1.2 秒再补一次（原来每颗按钮各试 3 次、每次隔 1.6 秒）；窗口已在前台时不再重复置前。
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
[assembly: AssemblyVersion("2.14.0.0")]
[assembly: AssemblyFileVersion("2.14.0.0")]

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
    public string ShotPath;
    public string Probe;
    public bool WelfareOnly;
    public bool RanchEndOnly;
    public bool MailOnly;
    public bool MailForce;
    public bool RanchVisitOnly;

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
                case "shot":
                    if (i + 1 < args.Length) o.ShotPath = args[++i];
                    break;
                case "probe":
                    if (i + 1 < args.Length) o.Probe = args[++i];
                    break;
                case "welfare":
                case "welfare-only":
                    o.WelfareOnly = true;
                    break;
                case "ranch-end":
                case "end-ranch":
                    o.RanchEndOnly = true;
                    break;
                case "ranch-visit":
                    o.RanchVisitOnly = true;
                    break;
                case "mail":
                case "mail-only":
                    o.MailOnly = true;
                    break;
                case "mail-force":
                    o.MailForce = true;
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
    private const int VK_MENU = 0x12;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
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
        // 系统缩放 150% 时，不做这一步会被 Windows 虚拟化坐标：读到的客户区只有 405x766，
        // 于是误以为窗口太小去改尺寸，模板也跟着错位。声明 DPI 感知后拿到真实像素。
        try { SetProcessDPIAware(); } catch { }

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
            if (!string.IsNullOrEmpty(opt.Probe))
            {
                IntPtr probeHwnd = FindFarmWindow();
                if (probeHwnd == IntPtr.Zero)
                {
                    Log("Probe: 没找到游戏窗口");
                    return 3;
                }

                BringToFront(probeHwnd);
                Thread.Sleep(500);

                foreach (string nm in opt.Probe.Split(','))
                {
                    double sc;
                    POINT p;
                    FindFarmTemplate(probeHwnd, nm.Trim(), out sc, out p);
                    Log("Probe: " + nm.Trim() + " = " + sc.ToString("0.000") + " @ (" + p.X + "," + p.Y + ")");
                }

                return 0;
            }

            // 调试用：把工具自己看到的那一帧存成 PNG
            if (!string.IsNullOrEmpty(opt.ShotPath))
            {
                IntPtr shotHwnd = FindFarmWindow();
                if (shotHwnd == IntPtr.Zero)
                {
                    Log("Shot: 没找到游戏窗口");
                    return 3;
                }

                BringToFront(shotHwnd);
                Thread.Sleep(700);
                bool saved = SaveClientShot(shotHwnd, opt.ShotPath);
                Log("Shot: 保存=" + saved + " -> " + opt.ShotPath);
                return saved ? 0 : 1;
            }

            // 调试用：只跑收尾那一步“侧栏 → 一键领取”
            if (opt.WelfareOnly)
            {
                FinalWelfareClaim();
                return 0;
            }

            // 调试用：只跑最后一步“进入牧场（图2）→ 一键收获/一键清理（图4/图5）”
            if (opt.RanchEndOnly)
            {
                FinalRanchHarvest();
                return 0;
            }

            // 调试用：只跑“进牧场 → 牧场里拜访好友（含优先偷取）→ 回主页”
            if (opt.RanchVisitOnly)
            {
                EnterRanch();
                return 0;
            }

            // 调试用：只跑“菜单红点 → 邮件 → 一键开启”这一步；-mail 按正常规则看红点，-mail-force 不看红点也继续
            if (opt.MailOnly || opt.MailForce)
            {
                FinalMailClaim(opt.MailForce);
                return 0;
            }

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

                        // 宽屏版窗口先关掉，好从头点一个小尺寸的
                        if (!opt.NoFarm) CloseFarmWindowIfTooWide();

                        // 小程序窗口如果是开着的，就停在它上面，不再去点侧栏
                        if (!opt.NoFarm && FindFarmWindow() != IntPtr.Zero)
                        {
                            Log("Farm: 启动时小程序已经开着，直接切到前台");
                            BringToFront(FindFarmWindow());
                            farmAlreadyOpen = true;
                            // 如果它正停在“暂无法打开小程序”，顺手点一下“再次尝试”
                            // 窗口刚恢复时可能还是黑屏，多给一点时间等它真正画出来
                            WaitFarmThenAct(90, 2);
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

            // 整条流程走完，给一句明确的收尾（安静模式下由桌宠的气泡说同一句）
            if (exitCode == 0) Popup(opt, "QQ农场一键长草", "已完成所有指令");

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
        // 宽屏版窗口缩不回来，先关掉，后面当“没开”处理，重新点开一个标准尺寸的
        CloseFarmWindowIfTooWide();

        // 先记下当前有哪些微信窗口，等下只要“冒出新窗口”就知道是小程序开着
        HashSet<IntPtr> before = SnapshotWeChatWindows();

        // 上次已经开着小程序窗口：直接切到前台，不重复点
        IntPtr existing = FindFarmWindow();
        if (existing != IntPtr.Zero)
        {
            Log("Farm: QQ经典农场 已经开着，直接切到前台");
            BringToFront(existing);
            WaitFarmThenAct(20, 1);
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
            WaitFarmThenAct(90, 3);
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
                WaitFarmThenAct(90, 3);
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
                    WaitFarmThenAct(90, 3);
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
    /// <summary>等游戏画面出来；等不到也照样往下走，后面每个动作自己会再找窗口。</summary>
    private static void WaitFarmThenAct(int seconds, int retries)
    {
        WatchFarmWindow(seconds, retries);

        if (FindFarmWindow() == IntPtr.Zero)
        {
            Log("Farm: 没等到游戏窗口，后面的动作先退出");
            return;
        }

        ClickFarmQuickActions();
    }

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
                if (++misses > 10)
                {
                    Log("Farm: 游戏窗口不见了，停止观察");
                    return false;
                }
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
            if (mean < 25)
            {
                // 窗口刚出来但还没渲染，整片是黑的；别把它当成游戏画面
                Log("Farm: 画面还是黑的（亮度 " + mean.ToString("0") + "），继续等");
                Thread.Sleep(1200);
                continue;
            }
            if (mean < 175 || white < 0.72)
            {
                Log("Farm: 已经是游戏画面（亮度 " + mean.ToString("0") + "，白色占比 " + white.ToString("0.00") + "）");
                return true;
            }

            Thread.Sleep(1200);
        }

        Log("Farm: 观察时间到，画面仍是白屏（白色占比高）");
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
        if (FarmWindow != IntPtr.Zero && IsWindow(FarmWindow) && IsWindowVisible(FarmWindow) && IsWeChatProcess(FarmWindow))
        {
            NormalizeFarmWindow(FarmWindow);
            return FarmWindow;
        }

        IntPtr result = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;
            if (!IsWeChatProcess(hWnd)) return true;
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
        if (result == IntPtr.Zero) Log("Farm: 没找到游戏窗口，当前微信窗口=" + DescribeWeChatWindows());
        return result;
    }

    /// <summary>把微信名下的可见窗口列出来，排查“明明开着却找不到”用。</summary>
    private static string DescribeWeChatWindows()
    {
        StringBuilder sb = new StringBuilder();
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;

            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            string pn;
            try { pn = Process.GetProcessById((int)pid).ProcessName; }
            catch { return true; }
            if (pn.ToLowerInvariant() != "wechat" && pn.ToLowerInvariant() != "weixin" && pn.ToLowerInvariant() != "wechatappex") return true;

            int len = GetWindowTextLength(hWnd);
            StringBuilder t = new StringBuilder(len + 1);
            GetWindowText(hWnd, t, t.Capacity);

            RECT r;
            GetWindowRect(hWnd, out r);
            sb.Append("[0x").Append(hWnd.ToInt64().ToString("X")).Append(' ')
              .Append(pn).Append(' ').Append((r.Right - r.Left)).Append('x').Append((r.Bottom - r.Top))
              .Append(" “").Append(t).Append("”] ");
            return true;
        }, IntPtr.Zero);

        return sb.Length == 0 ? "（没有）" : sb.ToString();
    }

    /// <summary>这个窗口是不是微信（含小程序宿主 WeChatAppEx）开的，避免把标题里带“农场”的其他窗口认成游戏窗。</summary>
    private static bool IsWeChatProcess(IntPtr hWnd)
    {
        uint pid;
        GetWindowThreadProcessId(hWnd, out pid);
        if (pid == 0) return false;

        try
        {
            string n = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
            return n == "wechat" || n == "weixin" || n == "wechatappex";
        }
        catch { return false; }
    }

    /// <summary>有的小程序会切成“PC 宽屏版”，宽到 981 就再也缩不回来，只能关掉重开。</summary>
    private static void CloseFarmWindowIfTooWide()
    {
        IntPtr h = FindFarmWindow();
        if (h == IntPtr.Zero) return;

        RECT rc;
        if (!GetClientRect(h, out rc)) return;

        int w = rc.Right - rc.Left;
        if (w <= 700) return;

        Log("Farm: 游戏窗口是宽屏版（" + w + " 宽），先关掉重开一个标准尺寸的");
        PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);  // WM_CLOSE
        Thread.Sleep(2800);

        FarmWindow = IntPtr.Zero;
        LastNormalize = DateTime.MinValue;
    }

    private static DateTime LastNormalize = DateTime.MinValue;

    /// <summary>
    /// 小程序会按窗口大小重排界面：窗口一变宽，界面就从单栏变成带左侧栏的 PC 版，
    /// 608 宽裁的模板全对不上。所以每次发现尺寸跑偏就调回 608x1147。
    /// </summary>
    private static void NormalizeFarmWindow(IntPtr hwnd)
    {
        RECT rc;
        if (!GetClientRect(hwnd, out rc)) return;

        int cw = rc.Right - rc.Left;
        int ch = rc.Bottom - rc.Top;
        if (cw >= 585 && cw <= 645 && ch >= 1080) return;

        // 调一次要等一两秒，短时间内不重复折腾
        if ((DateTime.Now - LastNormalize).TotalMilliseconds < 2000) return;
        LastNormalize = DateTime.Now;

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

        // 最大化状态下直接改尺寸不生效，先还原成普通窗口
        ShowWindow(hwnd, SW_RESTORE);
        Thread.Sleep(250);

        SetWindowPos(hwnd, IntPtr.Zero, x, y, tw, th, 0x0444);
        Thread.Sleep(700);

        RECT after;
        if (GetClientRect(hwnd, out after))
        {
            int aw = after.Right - after.Left;
            if (aw > 700)
            {
                // 还没到位就再试一次，并确认前台窗口是它自己
                SetWindowPos(hwnd, IntPtr.Zero, x, y, tw, th, 0x0444);
                Thread.Sleep(500);
                GetClientRect(hwnd, out after);
                aw = after.Right - after.Left;
            }
            Log("Farm: 调整后客户区 " + aw + "x" + (after.Bottom - after.Top));
        }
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
        ClaimTravelSettle();
        LeaveRanch(2);


        ClickFarmButton("一键务农");
        Thread.Sleep(1800);
        ClickFarmButton("一键偷取");
        Thread.Sleep(1500);
        OpenGiftPanelAndClaim();
        Thread.Sleep(1200);
        VisitFriends();
        Thread.Sleep(1000);

        // 领完礼包有时会被带到“宠物/旅行”页，先退回农场主页再找「进入牧场」
        LeaveRanch(3);
        EnterRanch();

        // 全部动作做完、回到农场主页（图1）以后：点侧栏按钮（图2）打开福利面板（图3），
        // 把“有N个礼包可领取”弹窗里的“一键领取”（图4）点掉
        FinalWelfareClaim();

        // 最后一步：此时又在农场主页（图1），点右上角「进入牧场」（图2）进牧场（图3），
        // 「一键收获」（图4）或「一键清理」（图5）出现（单个或两个同时）就点，点完退回主页
        FinalRanchHarvest();

        // 再追加一步：回到主页（图1）后，左侧菜单按钮上有红点才点 → 左侧菜单（图2）
        // → 信封图标（图3）→ 邮箱（图4）→ 一键开启（图5）；没红点就不点
        FinalMailClaim(false);
    }

    /// <summary>
    /// 全部动作做完以后回到农场主页，右上角那块「进入牧场」出现就点一下。
    /// 这是整条指令的最后一步：没出现就只记日志，不算失败。
    /// </summary>
    private static void EnterRanch()
    {
        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;

        // 刚点完“回家”有一段入场动画，先把鼠标挪开再等画面稳定
        POINT oldCursor = ParkCursor(hwnd);
        try
        {
            for (int attempt = 1; attempt <= 6; attempt++)
            {
                DismissDialogs(hwnd, 1);

                double score;
                POINT pt;
                bool found = FindFarmTemplate(hwnd, "进入牧场", out score, out pt, 0.62, 1.0, 0.0, 0.42);
                Log("Ranch: 进入牧场 匹配分 " + score.ToString("0.00"));

                if (found)
                {
                    // 这个按钮固定在右上角；别的地方同分的一律不点
                    POINT rel = pt;
                    ScreenToClient(hwnd, ref rel);
                    RECT size;
                    GetClientRect(hwnd, out size);
                    int cw = size.Right - size.Left;
                    int chh = size.Bottom - size.Top;
                    if (rel.X < cw * 0.62 || rel.Y > chh * 0.42)
                    {
                        Log("Ranch: 那个位置不像“进入牧场”（" + rel.X + "," + rel.Y + "），先不点");
                        found = false;
                    }
                }

                if (found)
                {
                    Log("Ranch: 点“进入牧场” (" + pt.X + "," + pt.Y + ")");
                    ClickScreenPoint(pt.X, pt.Y, hwnd);
                    Thread.Sleep(2600);
                    DismissDialogs(hwnd, 2);
                    Log("Ranch: 已经进牧场，先点“一键收获”“一键清理”");
                    RanchOneKeyActions(hwnd);
                    Log("Ranch: 接着在牧场里拜访好友");
                    VisitFriends(true);
                    Log("Ranch: 牧场这边做完了，准备退出去");
                    LeaveRanch(5);
                    return;
                }

                if (attempt < 6) Thread.Sleep(1600);
            }

            Log("Ranch: 没出现“进入牧场”，跳过");
        }
        finally
        {
            RestoreCursor(oldCursor);
        }
    }

    /// <summary>牧场里那两颗圆按钮：一键收获、一键清理，出现才点，没出现就跳过。返回点到了几次。</summary>
    private static int RanchOneKeyActions(IntPtr hwnd)
    {
        int clicked = 0;
        foreach (string name in new string[] { "一键收获", "一键清理" })
        {
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                DismissDialogs(hwnd, 1);

                double score;
                POINT pt;
                bool found = FindFarmTemplate(hwnd, name, out score, out pt);
                Log("Ranch: " + name + " 匹配分 " + score.ToString("0.00"));

                if (found)
                {
                    Log("Ranch: 点“" + name + "” (" + pt.X + "," + pt.Y + ")");
                    ClickScreenPoint(pt.X, pt.Y, hwnd);
                    Thread.Sleep(2200);
                    DismissDialogs(hwnd, 2);
                    clicked++;
                    break;
                }

                if (attempt < 3) Thread.Sleep(900);
            }
        }
        return clicked;
    }

    /// <summary>
    /// 牧场 / 旅行那一屏左上角有个“← 宠物”的返回箭头，出现就点一下退回来。
    /// 两屏背景不一样，用两张模板：牧场那张带树枝和“宠物”两个字，旅行那张只有箭头。
    /// 牧场模板点箭头本体（中心往左 35px，随窗口缩放），旅行模板直接点中心。
    /// maxAttempts 是找几次；没出现就只记日志，不算失败。
    /// </summary>
    private static void LeaveRanch(int maxAttempts)
    {
        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;

        POINT oldCursor = ParkCursor(hwnd);
        try
        {
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                DismissDialogs(hwnd, 1);

                double score;
                POINT pt;
                bool found = FindFarmTemplate(hwnd, "牧场返回", out score, out pt);
                string which = "牧场返回";
                Log("Back: 牧场返回 匹配分 " + score.ToString("0.00"));

                if (!found)
                {
                    which = "旅行返回";
                    found = FindFarmTemplate(hwnd, which, out score, out pt);
                    Log("Back: 旅行返回 匹配分 " + score.ToString("0.00"));
                }

                // 新版牧场右上角是「返回农场」，不是左上角的箭头
                if (!found)
                {
                    which = "返回农场";
                    found = FindFarmTemplate(hwnd, which, out score, out pt);
                    Log("Back: 返回农场 匹配分 " + score.ToString("0.00"));
                }

                if (found)
                {
                    int dx = 0;
                    if (which == "牧场返回")
                    {
                        int cw = 608;
                        RECT rc;
                        if (GetClientRect(hwnd, out rc) && rc.Right - rc.Left > 0) cw = rc.Right - rc.Left;
                        dx = (int)Math.Round(35.0 * cw / 608.0);
                    }
                    Log("Back: 点" + which + " (" + (pt.X - dx) + "," + pt.Y + ")");
                    ClickScreenPoint(pt.X - dx, pt.Y, hwnd);
                    Thread.Sleep(2400);
                    DismissDialogs(hwnd, 2);
                    Log("Back: 已经退出宠物/牧场页，回到农场主页");
                    return;
                }

                if (attempt < maxAttempts) Thread.Sleep(1500);
            }

            Log("Back: 没看到返回箭头，跳过");
        }
        finally
        {
            RestoreCursor(oldCursor);
        }
    }



    /// <summary>
    /// 小程序刚打开时偶尔会弹“游历结算”那张卡：上面写着游历结算，下面一颗绿色“领取”。
    /// 先认标题（游历结算），认到再找“领取”按钮点掉；没有这张卡就直接往下走。
    /// </summary>
    private static void ClaimTravelSettle()
    {
        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;

        POINT oldCursor = ParkCursor(hwnd);
        try
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                double ts;
                POINT tp;
                bool hasCard = FindFarmTemplate(hwnd, "游历结算", out ts, out tp);
                Log("Settle: 游历结算 匹配分 " + ts.ToString("0.00"));

                if (hasCard)
                {
                    Thread.Sleep(300);
                    double bs;
                    POINT bp;
                    if (FindFarmTemplate(hwnd, "游历领取", out bs, out bp))
                    {
                        Log("Settle: 点“领取” (" + bp.X + "," + bp.Y + ")");
                        ClickScreenPoint(bp.X, bp.Y, hwnd);
                        Thread.Sleep(1600);
                        DismissDialogs(hwnd, 2);
                        Log("Settle: 游历奖励领了，继续后面的事");
                    }
                    else
                    {
                        Log("Settle: 有结算卡但没认出“领取”，跳过");
                    }
                    return;
                }

                if (attempt < 3) Thread.Sleep(800);
            }

            Log("Settle: 没有游历结算卡，跳过");
        }
        finally
        {
            RestoreCursor(oldCursor);
        }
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

    /// <summary>在农场窗口里找指定模板图标，返回最佳位置与分数。可限定只在一小块区域里找。</summary>
    private static bool FindFarmTemplate(IntPtr hwnd, string name, out double best, out POINT pt)
    {
        return FindFarmTemplate(hwnd, name, out best, out pt, 0.0, 1.0, 0.0, 1.0);
    }

    private static bool FindFarmTemplate(IntPtr hwnd, string name, out double best, out POINT pt,
        double fx0, double fx1, double fy0, double fy1)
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
            int w, h, stride;
            byte[] buf;
            RECT origin;
            if (!CaptureFarmFrame(hwnd, out w, out h, out stride, out buf, out origin)) return false;
            return MatchFarmTemplate(name, tpl, buf, w, h, stride, origin, fx0, fx1, fy0, fy1, out best, out pt);
        }
        finally
        {
            tpl.Dispose();
        }
    }

    /// <summary>把游戏窗口置前、摆正到 608 宽并抓一帧；抓不到返回 false。</summary>
    private static bool CaptureFarmFrame(IntPtr hwnd, out int w, out int h, out int stride, out byte[] buf, out RECT origin)
    {
        w = 0;
        h = 0;
        stride = 0;
        buf = null;
        origin = new RECT();

        if (!BringToFront(hwnd)) return false;
        if (GetForegroundWindow() != hwnd) return false;
        NormalizeFarmWindow(hwnd);
        Thread.Sleep(150);

        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return false;
        if (w < 300 || h < 400)
        {
            w = 0;
            h = 0;
            stride = 0;
            buf = null;
            origin = new RECT();
            return false;
        }
        return true;
    }

    /// <summary>在已经抓好的这一帧里找一张模板（区域按窗口比例给）；返回是否达到阈值，best 是原始最高分。</summary>
    private static bool MatchFarmTemplate(string name, Bitmap tpl, byte[] buf, int w, int h, int stride, RECT origin,
        double fx0, double fx1, double fy0, double fy1, out double best, out POINT pt)
    {
        best = 0;
        pt = new POINT();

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
        // 左边距只留 1%：宠物页的返回箭头贴着左上角，留 5% 会被裁掉一半
        int x0 = (int)(w * 0.01);
        int x1 = w - bw - 1;
        int y0 = (int)(h * 0.02);
        int y1 = h - bh - 1;

        // 调用方可能只关心某一块区域（比如“进入牧场”固定在右上角）
        if (fx0 > 0 || fx1 < 1 || fy0 > 0 || fy1 < 1)
        {
            x0 = Math.Max(x0, (int)(w * fx0));
            x1 = Math.Min(x1, (int)(w * fx1) - bw);
            y0 = Math.Max(y0, (int)(h * fy0));
            y1 = Math.Min(y1, (int)(h * fy1) - bh);
        }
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

        // “进入牧场”是白字带描边的小按钮，画面稍有位移分数就掉到 0.6 左右，
        // 单独给它一个低一点的阈值，其余模板仍然 0.68
        return best >= (name == "进入牧场" ? 0.55 : 0.68);
    }

    /// <summary>
    /// 一次截屏，把 names 里的模板按顺序一起测（顺序就是优先级）：返回第一张过线的名字，没找到返回 null。
    /// 每个模板的原始分数写进 scores（和 names 一一对应），日志里能看清每张差多少；整轮只置前、抓图一次。
    /// </summary>
    private static string FindPriorityFarmTemplate(IntPtr hwnd, string[] names, out double[] scores, out int hitIndex, out POINT hitPoint)
    {
        scores = new double[names.Length];
        hitIndex = -1;
        hitPoint = new POINT();

        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureFarmFrame(hwnd, out w, out h, out stride, out buf, out origin)) return null;

        for (int i = 0; i < names.Length; i++)
        {
            Bitmap tpl = LoadFarmTemplate(names[i]);
            if (tpl == null)
            {
                Log("Farm: 缺少模板 素材\\" + names[i] + ".png");
                continue;
            }
            try
            {
                double best;
                POINT pt;
                bool found = MatchFarmTemplate(names[i], tpl, buf, w, h, stride, origin, 0.0, 1.0, 0.0, 1.0, out best, out pt);
                scores[i] = best;
                if (found && hitIndex < 0)
                {
                    hitIndex = i;
                    hitPoint = pt;
                }
            }
            finally
            {
                tpl.Dispose();
            }
        }

        return hitIndex >= 0 ? names[hitIndex] : null;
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

    // ---------------- 收尾：侧栏 → 一键领取 ----------------

    /// <summary>
    /// 全部动作做完、回到农场主页（图1）以后：
    /// 点标题栏左上角的侧栏按钮（图2），窗口会变宽、左侧滑出“福利”面板（图3），
    /// 弹窗“有N个礼包可领取”里的“一键领取”（图4）出现就点，点完按“我知道了”关掉领奖弹窗，
    /// 最后把侧栏收起来，回到图1 那个界面。
    /// 出现才点：没弹窗（比如今天已经领过）就只记日志，不会乱点。
    /// </summary>
    private static void FinalWelfareClaim()
    {
        if (SkipGift) return;

        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;
        Thread.Sleep(400);
        DismissDialogs(hwnd, 2);

        if (IsGiftPanelOpen(hwnd))
        {
            Log("Welfare: 福利面板已经开着");
        }
        else
        {
            Log("Welfare: 点标题栏侧栏按钮（图2）");
            ClickFarmHeaderToggle(hwnd);
            Thread.Sleep(1500);

            if (!IsGiftPanelOpen(hwnd))
            {
                Log("Welfare: 侧栏没打开，再点一次");
                ClickFarmHeaderToggle(hwnd);
                Thread.Sleep(1500);
            }
        }

        if (!IsGiftPanelOpen(hwnd))
        {
            Log("Welfare: 侧栏打不开，跳过一键领取");
            return;
        }

        // 侧栏打开后窗口会变宽到 1229（图3）。这期间千万不要再调用 FindFarmWindow，
        // 否则 NormalizeFarmWindow 会把窗口往 608 缩、把侧栏挤没。
        bool claimed = false;
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            if (ClickOneKeyClaim(hwnd))
            {
                claimed = true;
                break;
            }
            Thread.Sleep(800);
        }

        if (!claimed) Log("Welfare: 没看到“一键领取”，跳过（可能今天已经领过了）");

        // 点完“一键领取”会弹「恭喜获得」，按“我知道了”关掉
        int d = DismissDialogs(hwnd, 3);
        if (d > 0) Log("Welfare: 关掉 " + d + " 个领奖弹窗");

        // 收起侧栏，回到图1
        if (IsGiftPanelOpen(hwnd))
        {
            Log("Welfare: 收起侧栏");
            ClickFarmHeaderToggle(hwnd);
            Thread.Sleep(800);

            if (IsGiftPanelOpen(hwnd))
            {
                ClickFarmHeaderToggle(hwnd);
                Thread.Sleep(800);
            }
        }

        Log("Welfare: 收尾完成");
    }

    /// <summary>在左侧栏里找“一键领取”并点一下，返回有没有点到。</summary>
    private static bool ClickOneKeyClaim(IntPtr hwnd)
    {
        Bitmap tpl = LoadFarmTemplate("一键领取");
        if (tpl == null)
        {
            Log("Welfare: 缺少模板 素材\\一键领取.png");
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

            List<Hit> hits = FindGiftButtons(buf, w, h, stride, tpl);
            if (hits.Count == 0)
            {
                Log("Welfare: 这一屏没找到“一键领取”");
                return false;
            }

            Hit hit = hits[0];
            int cx = origin.Left + hit.X;
            int cy = origin.Top + hit.Y;
            Log("Welfare: 点“一键领取”（图4） (" + cx + "," + cy + ") 分数 " + hit.Score.ToString("0.00"));
            ClickScreenPoint(cx, cy, hwnd);
            Thread.Sleep(1600);
            return true;
        }
        finally
        {
            tpl.Dispose();
        }
    }

    // ---------------- 最后一步：进入牧场 → 一键收获 / 一键清理 ----------------

    /// <summary>
    /// 整条流程的最后一步：做完福利侧栏、回到农场主页（图1）以后，
    /// 点右上角的「进入牧场」（图2）进牧场（图3）；
    /// 牧场里出现「一键收获」（图4）或「一键清理」（图5）——只有一个就点一个，
    /// 两个同时出现就两个都点——出现才点，没出现只记日志跳过。
    /// 点完点「返回农场」退回主页（图1），再让主流程报「已完成所有指令」。
    /// </summary>
    private static void FinalRanchHarvest()
    {
        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;

        POINT oldCursor = ParkCursor(hwnd);
        try
        {
            bool entered = false;
            for (int attempt = 1; attempt <= 4; attempt++)
            {
                DismissDialogs(hwnd, 1);

                double score;
                POINT pt;
                bool found = FindFarmTemplate(hwnd, "进入牧场", out score, out pt, 0.62, 1.0, 0.0, 0.42);
                Log("RanchEnd: 进入牧场（图2） 匹配分 " + score.ToString("0.00"));

                if (found)
                {
                    // 这个按钮固定在右上角；别的地方同分的一律不点
                    POINT rel = pt;
                    ScreenToClient(hwnd, ref rel);
                    RECT size;
                    GetClientRect(hwnd, out size);
                    int cw = size.Right - size.Left;
                    int chh = size.Bottom - size.Top;
                    if (rel.X < cw * 0.62 || rel.Y > chh * 0.42)
                    {
                        Log("RanchEnd: 那个位置不像“进入牧场”（" + rel.X + "," + rel.Y + "），先不点");
                        found = false;
                    }
                }

                if (found)
                {
                    Log("RanchEnd: 点“进入牧场” (" + pt.X + "," + pt.Y + ")");
                    ClickScreenPoint(pt.X, pt.Y, hwnd);
                    Thread.Sleep(2600);
                    DismissDialogs(hwnd, 2);
                    entered = true;
                    break;
                }

                if (attempt < 4) Thread.Sleep(1200);
            }

            if (!entered)
            {
                Log("RanchEnd: 没出现“进入牧场”，跳过");
                return;
            }

            Log("RanchEnd: 进牧场了，看“一键收获”（图4）和“一键清理”（图5）");
            int clicked = RanchOneKeyActions(hwnd);

            // 刚进牧场那一屏偶尔还在转场/加载，两张都没认到就等一会儿再找一轮
            if (clicked == 0)
            {
                Thread.Sleep(1800);
                Log("RanchEnd: 再等一会儿找第二轮");
                clicked = RanchOneKeyActions(hwnd);
            }

            if (clicked == 0) Log("RanchEnd: 没看到“一键收获”/“一键清理”，跳过");

            // 点完退回农场主页（图1）
            LeaveRanch(3);
            Log("RanchEnd: 最后一步完成");
        }
        finally
        {
            RestoreCursor(oldCursor);
        }
    }

    // ---------------- 收尾：菜单红点 → 左侧菜单 → 邮件 → 一键开启 ----------------

    /// <summary>
    /// 全部动作做完、回到农场主页（图1）以后再来一步：
    /// 左侧棕色菜单按钮（图1）右上角有红点才点（没红点就不点）→ 左侧菜单展开（图2）
    /// → 点信封图标（图3）→ 邮箱弹窗（图4）→ 点「一键开启」（图5）领邮件奖励
    /// → 点空白关掉「恭喜获得」→ 关邮箱 → 收起左侧菜单，回到农场主页（图1）。
    /// ignoreRedDot 只有调试参数 -mail-force 才为 true（真机验步骤用，不要求红点）。
    /// </summary>
    private static void FinalMailClaim(bool ignoreRedDot)
    {
        if (SkipGift) return;

        IntPtr hwnd = FindFarmWindow();
        if (hwnd == IntPtr.Zero) return;
        if (!BringToFront(hwnd)) return;

        POINT oldCursor = ParkCursor(hwnd);
        try
        {
            DismissDialogs(hwnd, 1);

            // 1) 图1：左侧菜单按钮（棕色圆钮 + 三条横线）。菜单展开时它变橙色，分数只有 0.755
            double score;
            POINT pt;
            bool found = FindFarmTemplate(hwnd, "菜单按钮", out score, out pt, 0.0, 0.30, 0.25, 0.55);
            Log("Mail: 菜单按钮（图1） 匹配分 " + score.ToString("0.00"));
            if (!found || score < 0.85)
            {
                Log("Mail: 农场主页没看到菜单按钮，跳过");
                return;
            }

            // 2) 看红点：按钮右上角那一小块里数红色像素（真机有红点 240 个，没红点 0 个）
            int w, h, stride;
            byte[] buf;
            RECT origin;
            if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin))
            {
                Log("Mail: 抓不到画面，跳过");
                return;
            }
            double s = w / 608.0;
            int bx = pt.X - origin.Left;
            int by = pt.Y - origin.Top;
            int red = CountRedPixels(buf, w, h, stride,
                bx + (int)Math.Round(-2 * s), by + (int)Math.Round(-30 * s),
                bx + (int)Math.Round(22 * s), by + (int)Math.Round(-4 * s));
            Log("Mail: 菜单按钮红点像素 " + red);
            if (!ignoreRedDot && red < 40)
            {
                Log("Mail: 菜单按钮没有红点，不点，跳过");
                return;
            }

            // 3) 点图1菜单按钮 → 左侧菜单展开（图2）
            Log("Mail: 点菜单按钮（图1） (" + pt.X + "," + pt.Y + ")");
            ClickScreenPoint(pt.X, pt.Y, hwnd);
            Thread.Sleep(1200);

            // 4) 图2 里找信封图标（图3）：只在上半段找，免得撞到下面几颗长得像的圆图标
            double es;
            POINT ep;
            bool efound = FindFarmTemplate(hwnd, "信封图标", out es, out ep, 0.0, 0.30, 0.30, 0.52);
            Log("Mail: 信封图标（图3） 匹配分 " + es.ToString("0.00"));
            if (!efound)
            {
                Log("Mail: 左侧菜单里没看到信封图标，收起菜单");
                ClickScreenPoint(pt.X, pt.Y, hwnd);
                Thread.Sleep(900);
                return;
            }

            Log("Mail: 点信封图标（图3） (" + ep.X + "," + ep.Y + ")");
            ClickScreenPoint(ep.X, ep.Y, hwnd);
            Thread.Sleep(1800);

            // 5) 图4「邮箱」里找「一键开启」（图5）；认到了才点，才继续往下关
            double bs;
            POINT bp;
            bool bfound = FindFarmTemplate(hwnd, "一键开启", out bs, out bp);
            Log("Mail: 一键开启（图5） 匹配分 " + bs.ToString("0.00"));

            if (bfound)
            {
                Log("Mail: 点一键开启（图5） (" + bp.X + "," + bp.Y + ")");
                ClickScreenPoint(bp.X, bp.Y, hwnd);
                Thread.Sleep(1800);

                // 点完弹「恭喜获得」（写着“点击空白处关闭”）：点邮箱列表下方那块空白
                if (CaptureClient(hwnd, out w, out h, out stride, out buf, out origin))
                {
                    Log("Mail: 点空白处关掉「恭喜获得」");
                    ClickScreenPoint(origin.Left + (int)Math.Round(w * 0.494),
                        origin.Top + (int)Math.Round(h * 0.679), hwnd);
                    Thread.Sleep(1000);
                }

                // 6) 关掉「邮箱」弹窗：点右上角 X（约 95.2% 宽、12.4% 高处）
                if (CaptureClient(hwnd, out w, out h, out stride, out buf, out origin))
                {
                    Log("Mail: 关掉邮箱弹窗");
                    ClickScreenPoint(origin.Left + (int)Math.Round(w * 0.952),
                        origin.Top + (int)Math.Round(h * 0.124), hwnd);
                    Thread.Sleep(1200);
                }
            }
            else
            {
                Log("Mail: 没看到一键开启（图5），跳过");
            }

            // 7) 收起左侧菜单：菜单按钮回到棕色（主页图1）就说明已经收好，否则再点一下
            double cs;
            POINT cp;
            bool cfound = FindFarmTemplate(hwnd, "菜单按钮", out cs, out cp, 0.0, 0.30, 0.25, 0.55);
            Log("Mail: 菜单按钮（图1） 匹配分 " + cs.ToString("0.00"));
            if (!(cfound && cs >= 0.85))
            {
                Log("Mail: 点菜单按钮收起左侧菜单");
                ClickScreenPoint(pt.X, pt.Y, hwnd);
                Thread.Sleep(1000);
            }

            Log("Mail: 最后一步完成");
        }
        finally
        {
            RestoreCursor(oldCursor);
        }
    }

    /// <summary>数一块矩形里“红点红”的像素：R 高、G/B 低、R 明显大于 G。</summary>
    private static int CountRedPixels(byte[] buf, int w, int h, int stride, int x0, int y0, int x1, int y1)
    {
        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (x1 > w - 1) x1 = w - 1;
        if (y1 > h - 1) y1 = h - 1;
        int n = 0;
        for (int y = y0; y <= y1; y++)
        {
            int rb = y * stride;
            for (int x = x0; x <= x1; x++)
            {
                int idx = rb + x * 4;
                int b = buf[idx];
                int g = buf[idx + 1];
                int r = buf[idx + 2];
                if (r >= 170 && g <= 110 && b <= 110 && (r - g) >= 80) n++;
            }
        }
        return n;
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
    /// <summary>把 CaptureClient 抓到的这一帧存成 PNG，排查“人眼看到 A、程序看到 B”用。</summary>
    private static bool SaveClientShot(IntPtr hwnd, string path)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return false;

        using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            System.Drawing.Imaging.BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.WriteOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        return true;
    }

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

    /// <summary>
    /// 点“好友”图标，等面板停稳后挑最上面那个好友点“拜访”，然后靠底部好友条一路往下走。
    /// v2.2：先等面板滑入/列表渲染稳定，鼠标挪开避免悬停和提示挡住按钮；
    /// 第一排被挡会降阈值补一次；点完还在面板会重点一次；某家没按钮不结束，继续看下一位。
    /// </summary>
    private static void VisitFriends()
    {
        VisitFriends(false);
    }

    private static void VisitFriends(bool ranchMode)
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

        // “好友”图标在右下角，别的地方同分的一律不算。
        // 牧场里那颗常年带红点、样式还会变，模板只有 0.57，干脆按固定位置点（右下角 88% / 94.4%）
        List<Hit> icons = ranchMode
            ? new List<Hit>()
            : PickFriendIcon(FindAllMatches(hwnd, "好友图标", 0.75), w, hgt);
        if (!ranchMode && icons.Count == 0)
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

        if (!ranchMode && icons.Count == 0)
        {
            Log("Friend: 没找到“好友”图标，跳过拜访");
            return;
        }

        Hit icon = null;
        int friendX, friendY;

        if (ranchMode)
        {
            friendX = (int)(w * 0.88);
            friendY = (int)(hgt * 0.944);
            Log("Friend: 牧场里按位置点“好友” (" + friendX + "," + friendY + ")");
        }
        else
        {
            icon = icons[0];
            foreach (Hit h in icons)
                if (h.Score > icon.Score) icon = h;

            friendX = icon.X;
            friendY = icon.Y;
            Log("Friend: 点“好友”图标 (" + icon.X + "," + icon.Y + ") 分数 " + icon.Score.ToString("0.00"));
        }

        // 鼠标先挪到左上角：悬停高亮和按钮提示都会让模板分掉下来
        POINT oldCursor = ParkCursor(hwnd);

        try
        {
            ClickScreenPoint(origin.Left + friendX, origin.Top + friendY, hwnd);
            Thread.Sleep(1200);
            DismissDialogs(hwnd, 2);

            // 等面板完全展开：连续两次抓到同样数量、同样最上面一行，才算停稳
            List<Hit> visits = WaitVisitButtons(hwnd, 6500);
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

            LogVisits(visits);

            Hit first = visits[0];
            foreach (Hit h in visits)
                if (h.Y < first.Y) first = h;

            if (!CaptureClient(hwnd, out w, out hgt, out stride, out buf, out origin)) return;

            Log("Friend: 拜访最上面那位 (" + first.X + "," + first.Y + ") 分数 " + first.Score.ToString("0.00"));
            ClickScreenPoint(origin.Left + first.X, origin.Top + first.Y, hwnd);
            Thread.Sleep(2300);
            DismissDialogs(hwnd, 2);

            // 点完还停在好友面板，说明这一下没点中（按钮刚移位/被挡），重点一次
            if (IsFriendPanelOpen(hwnd))
            {
                Log("Friend: 点完还在好友面板，重点一次");
                ClickScreenPoint(origin.Left + first.X, origin.Top + first.Y, hwnd);
                Thread.Sleep(2300);
                DismissDialogs(hwnd, 2);
            }

            for (int round = 0; round < 6; round++)
            {
                // 农场好友家「一键务农 → 一键偷取」；牧场好友家优先「一键偷取」，再「一键收获」「一键清理」
                string[] buttons = ranchMode
                    ? new string[] { "一键偷取", "一键收获", "一键清理" }
                    : new string[] { "一键务农", "一键偷取" };

                int clicked = ClickFriendButtons(hwnd, buttons);
                if (clicked == 0)
                {
                    // 这家可能已经做过或还没加载完，但别就此收工——先看下一位
                    Log(ranchMode
                        ? "Friend: 这家没有“一键偷取/一键收获/一键清理”，看下一位"
                        : "Friend: 这家没有“一键务农/一键偷取”，看下一位");
                }

                if (!ClickNextFriendCard(hwnd))
                {
                    Log("Friend: 底部好友条没有下一位了，停止拜访");
                    break;
                }

                Thread.Sleep(2200);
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
        finally
        {
            RestoreCursor(oldCursor);
        }
    }

    /// <summary>
    /// 好友家这一屏的按钮，按 buttons 的先后顺序当优先级（牧场好友家是一键偷取 → 一键收获 → 一键清理）。
    /// 一次截屏把还没点过的模板一起测，命中分数最高的先点；每颗按钮每家最多点一次。
    /// 第一遍一个都没扫到时，隔 1.2 秒再扫一遍（刚进好友家偶尔还在淡入），还是没有就跳过这一家。
    /// 返回这一家一共点了几个。
    /// </summary>
    private static int ClickFriendButtons(IntPtr hwnd, string[] buttons)
    {
        bool[] done = new bool[buttons.Length];
        int clicked = 0;

        for (int pass = 0; pass < buttons.Length + 2; pass++)
        {
            List<string> remain = new List<string>();
            List<int> remainIdx = new List<int>();
            for (int i = 0; i < buttons.Length; i++)
            {
                if (done[i]) continue;
                remain.Add(buttons[i]);
                remainIdx.Add(i);
            }
            if (remain.Count == 0) break;

            double[] scores;
            int hit;
            POINT pt;
            string hitName = FindPriorityFarmTemplate(hwnd, remain.ToArray(), out scores, out hit, out pt);

            StringBuilder sb = new StringBuilder();
            sb.Append("Friend: 扫一扫 ");
            for (int i = 0; i < remain.Count; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append("“").Append(remain[i]).Append("” ").Append(scores[i].ToString("0.00"));
            }
            sb.Append(hitName == null ? " → 都没出现" : " → 命中“" + hitName + "”");
            Log(sb.ToString());

            if (hitName == null)
            {
                if (pass == 0)
                {
                    Thread.Sleep(1200);
                    continue;
                }
                break;
            }

            int bi = remainIdx[hit];
            done[bi] = true;
            Log("Friend: 点“" + hitName + "” (" + pt.X + "," + pt.Y + ") 分数 " + scores[hit].ToString("0.00"));
            ClickScreenPoint(pt.X, pt.Y, hwnd);
            clicked++;
            Thread.Sleep(1400);
            DismissDialogs(hwnd, 2);
        }

        return clicked;
    }

    /// <summary>等好友面板稳定：连续两次数量一致、最上面一行位置差不超过 4 像素。</summary>
    private static List<Hit> WaitVisitButtons(IntPtr hwnd, int timeoutMs)
    {
        DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
        List<Hit> last = new List<Hit>();
        int lastTop = -1;
        int same = 0;

        while (true)
        {
            List<Hit> visits = FindVisitButtons(hwnd, 0.62);
            int top = TopYOf(visits);

            if (visits.Count >= 2 && last.Count == visits.Count && Math.Abs(top - lastTop) <= 4)
            {
                same++;
                if (same >= 1) return visits;
            }
            else
            {
                same = 0;
            }

            last = visits;
            lastTop = top;

            if (DateTime.Now >= deadline) return visits;
            Thread.Sleep(320);
        }
    }

    /// <summary>右半边、中心是亮绿色的“拜访”按钮。第一排漏了会降阈值在它上方补一次。</summary>
    private static List<Hit> FindVisitButtons(IntPtr hwnd, double threshold)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return new List<Hit>();

        List<Hit> visits = FilterVisitHits(FindAllMatches(hwnd, "拜访按钮", threshold), w, h, stride, buf);

        if (visits.Count > 0)
        {
            int top = TopYOf(visits);
            // 第一排“拜访”大约在 0.36h；现在最上面一个明显更低，说明第一排可能被挡了
            // 用 0.33h 而不是 0.44h：第二排刚好落在 0.44h 上方时也要补扫
            if (top > (int)(h * 0.33))
            {
                List<Hit> low = FilterVisitHits(FindAllMatches(hwnd, "拜访按钮", 0.48), w, h, stride, buf);
                foreach (Hit hit in low)
                {
                    if (hit.Y >= top) continue;
                    if (ContainsNear(visits, hit)) continue;
                    visits.Add(hit);
                    Log("Friend: 低分补到“拜访” (" + hit.X + "," + hit.Y + ") 分数 " + hit.Score.ToString("0.00"));
                }
                visits.Sort(delegate(Hit p, Hit q) { return p.Y.CompareTo(q.Y); });
            }
        }

        return visits;
    }

    /// <summary>只留右侧、中心是亮绿色的命中。</summary>
    private static List<Hit> FilterVisitHits(List<Hit> raw, int w, int h, int stride, byte[] buf)
    {
        List<Hit> visits = new List<Hit>();
        foreach (Hit hit in raw)
        {
            if (hit.X < w * 0.55) continue;
            if (hit.Y < (int)(h * 0.24)) continue;   // 面板标题/页签区域，不可能是拜访按钮

            int pi = (hit.Y * stride) + hit.X * 4;
            if (pi < 0 || pi + 3 >= buf.Length) continue;

            int pb = buf[pi];
            int pg = buf[pi + 1];
            int pr = buf[pi + 2];

            if (pg > 140 && pb < 90 && (pg - pr) > 10) visits.Add(hit);
        }
        return visits;
    }

    private static int TopYOf(List<Hit> hits)
    {
        int top = int.MaxValue;
        foreach (Hit h in hits)
            if (h.Y < top) top = h.Y;
        return top == int.MaxValue ? -1 : top;
    }

    private static bool ContainsNear(List<Hit> hits, Hit hit)
    {
        foreach (Hit h in hits)
            if (Math.Abs(h.X - hit.X) < 20 && Math.Abs(h.Y - hit.Y) < 12) return true;
        return false;
    }

    private static void LogVisits(List<Hit> visits)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("Friend: 面板里找到 ").Append(visits.Count).Append(" 个“拜访”：");
        for (int i = 0; i < visits.Count && i < 8; i++)
        {
            if (i > 0) sb.Append("；");
            sb.Append("(").Append(visits[i].X).Append(",").Append(visits[i].Y).Append(") ")
              .Append(visits[i].Score.ToString("0.00"));
        }
        Log(sb.ToString());
    }

    /// <summary>好友面板还开着的话，右侧会有一排亮“拜访”。</summary>
    private static bool IsFriendPanelOpen(IntPtr hwnd)
    {
        return FindVisitButtons(hwnd, 0.62).Count >= 2;
    }

    /// <summary>把鼠标挪到客户区左上角（没有按钮的地方），返回原来的位置。</summary>
    private static POINT ParkCursor(IntPtr hwnd)
    {
        POINT old;
        GetCursorPos(out old);
        try
        {
            POINT p;
            p.X = 8;
            p.Y = 8;
            if (ClientToScreen(hwnd, ref p)) SetCursorPos(p.X, p.Y);
            Thread.Sleep(220);
        }
        catch { }
        return old;
    }

    private static void RestoreCursor(POINT p)
    {
        try { SetCursorPos(p.X, p.Y); }
        catch { }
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

    /// <summary>
    /// 点底部好友条里“当前高亮那位的下一张卡”。找不到绿色高亮就不点。
    /// v2.2：点完看高亮有没有往右挪；没挪说明到头了，返回 false，别在原地反复点。
    /// </summary>
    private static bool ClickNextFriendCard(IntPtr hwnd)
    {
        int w, h, stride;
        byte[] buf;
        RECT origin;
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return false;

        int y0 = (int)(h * 0.82);
        int y1 = h - 2;
        if (y1 - y0 < 40) return false;

        int leftX, rightX;
        if (!FindFriendHighlight(buf, h, stride, y0, y1, out leftX, out rightX)) return false;

        int cardW = rightX - leftX;
        if (cardW < w / 12 || cardW > w / 2) return false;

        int cx = rightX + cardW / 2 + 10;
        if (cx > w - 20) return false;

        int cy = (y0 + y1) / 2;

        Log("Friend: 底部好友条高亮 x" + leftX + "-" + rightX + "，点下一位 (" + cx + "," + cy + ")");
        ClickScreenPoint(origin.Left + cx, origin.Top + cy, hwnd);

        // 点完高亮应该往右挪；没挪就是到头了/这张卡不能切
        Thread.Sleep(1500);
        if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return true;
        y0 = (int)(h * 0.82);
        y1 = h - 2;

        int nLeft, nRight;
        if (!FindFriendHighlight(buf, h, stride, y0, y1, out nLeft, out nRight)) return true;

        if (nLeft <= leftX + 8 && nLeft >= leftX - 8)
        {
            Thread.Sleep(900);
            if (!CaptureClient(hwnd, out w, out h, out stride, out buf, out origin)) return true;
            y0 = (int)(h * 0.82);
            y1 = h - 2;
            if (!FindFriendHighlight(buf, h, stride, y0, y1, out nLeft, out nRight)) return true;
            if (nLeft <= leftX + 8 && nLeft >= leftX - 8)
            {
                Log("Friend: 好友条高亮没有动，可能到头了");
                return false;
            }
        }

        return true;
    }

    /// <summary>找底部好友条高亮卡片的左右边缘（亮绿描边）。</summary>
    private static bool FindFriendHighlight(byte[] buf, int h, int stride, int y0, int y1, out int leftX, out int rightX)
    {
        leftX = -1;
        rightX = -1;

        int minRun = (y1 - y0) / 3;
        for (int x = 0; x < (stride / 4); x++)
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

        return leftX >= 0 && rightX > leftX;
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

    // 模板读一次就缓存（一张几十 KB），后面每次要用直接 Clone 一份，省掉反复读盘解码
    private static readonly Dictionary<string, Bitmap> FarmTemplateCache = new Dictionary<string, Bitmap>();

    private static Bitmap LoadFarmTemplate(string name)
    {
        try
        {
            Bitmap cached;
            if (FarmTemplateCache.TryGetValue(name, out cached)) return new Bitmap(cached);

            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string path = Path.Combine(Path.Combine(dir, "素材"), name + ".png");
            if (!File.Exists(path)) return null;
            using (Bitmap raw = new Bitmap(path))
            {
                Bitmap copy = new Bitmap(raw);
                FarmTemplateCache[name] = new Bitmap(copy);
                return copy;
            }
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
        // 已经在前台而且没最小化：不用再折腾窗口，省得闪屏、刷日志
        if (GetForegroundWindow() == hwnd && !IsIconic(hwnd)) return true;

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

        if (!ok)
        {
            // 前台锁连 AttachThreadInput 都过不去时：轻敲一次 ALT 解锁，再抢一次，最后用 TOPMOST 兜底
            keybd_event((byte)VK_MENU, 0, 0, UIntPtr.Zero);
            keybd_event((byte)VK_MENU, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            Thread.Sleep(80);
            SetForegroundWindow(hwnd);
            Thread.Sleep(120);
            ok = GetForegroundWindow() == hwnd;
            Log("BringToFront: ALT 后=" + ok);

            if (!ok)
            {
                SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                SetForegroundWindow(hwnd);
                SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                Thread.Sleep(150);
                ok = GetForegroundWindow() == hwnd;
                Log("BringToFront: TOPMOST 后=" + ok);
            }
        }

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
            "QQ农场一键长草 v2.6\r\n\r\n" +
            "用法：\r\n" +
            "  QQ农场一键长草.exe                 建快捷方式 -> 打开微信 -> 进入 -> 发现 -> 小程序 -> QQ经典农场 -> 游历结算领取（有就领） -> 一键务农/偷取 -> 领礼包 -> 拜访好友 -> 回家 -> 进入牧场 -> 一键收获/一键清理（有才点） -> 好友挨个拜访（好友牧场里也点收获/清理） -> 返回农场 -> 提示“已完成所有指令”\r\n" +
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
    private static extern bool IsIconic(IntPtr hWnd);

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
    private static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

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
    private static extern bool ScreenToClient(IntPtr hWnd, ref POINT point);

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

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
