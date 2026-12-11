// 小小桌宠 · QQ农场一键长草（微信版）
// 把小工具整个嵌在 exe 里：第一次用到时解到本机缓存，之后直接跑缓存里的副本。
// 自动化要占鼠标去点微信和小程序，跑的时候先把她藏到托盘，别挡着游戏画面。
// 小工具是独立进程，几秒钟到几分钟都有，全部在后台等，不卡桌宠。

using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        // 解包位置带小工具版本号：换了新版就换目录，不会继续用旧缓存
        private static readonly string FarmRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "XiaoxiaoZhuochong", "farm", FarmLogic.PayloadVersion);
        private static readonly string FarmExePath = Path.Combine(FarmRoot, FarmLogic.ExeName);
        private static readonly string FarmDataDir = Path.Combine(AppDir, "data", "farm");
        private static readonly string FarmLogPath = Path.Combine(FarmDataDir, "farm.log");

        private Process farmProc;
        private bool farmBusy;
        private bool farmWasVisible;

        private void StartFarmRun()
        {
            StartFarm(false);
        }

        private void StartFarmEnterOnly()
        {
            StartFarm(true);
        }

        private void StartFarm(bool enterOnly)
        {
            if (farmBusy)
            {
                FarmTell("农场的活还没干完，等我一下～", true);
                return;
            }

            farmBusy = true;
            farmWasVisible = IsVisible && WindowState != WindowState.Minimized;
            // 正在自己刷抖音的话先收工，别和农场抢鼠标；农场跑完不会自动续上，
            // 下次排期到了再按 10 分钟的节奏继续。
            autoDouyinStopRequested = true;

            if (enterOnly)
            {
                FarmSay("好，我去点一下「进入微信」。", 5.0);
            }
            else
            {
                // 输入条和农场都是独立小窗，先收起来，别挡着微信和游戏画面
                try { HideChat(); } catch { }
                try { HideToTray(); } catch { }
                FarmBalloon("我去微信里打理农场啦，几分钟就好～");
            }

            Log("farm start enterOnly=" + enterOnly);
            FarmRunAsync(enterOnly);
        }

        private async void FarmRunAsync(bool enterOnly)
        {
            int code;
            try
            {
                code = await Task.Run(delegate { return RunFarmProcess(enterOnly); });
            }
            catch (Exception ex)
            {
                Log("farm run fail " + ex.Message);
                code = FarmLogic.ExitStartFailed;
            }

            farmBusy = false;
            if (!enterOnly && farmWasVisible)
            {
                try { ShowFromTray(); } catch { }
            }

            string line = FarmLogic.ResultLine(code, enterOnly);
            Log("farm done code=" + code + " line=" + line);
            FarmTell(line, true);
        }

        /// <summary>解包（需要时）并跑一遍小工具，返回它的退出码。后台线程调用。</summary>
        private int RunFarmProcess(bool enterOnly)
        {
            string detail;
            if (!EnsureFarmPayload(out detail))
            {
                Log("farm payload fail " + detail);
                return FarmLogic.ExitPayloadMissing;
            }

            try { Directory.CreateDirectory(FarmDataDir); } catch { }
            string shortcutDir = Path.Combine(FarmRoot, FarmLogic.ShortcutDir);
            try { Directory.CreateDirectory(shortcutDir); } catch { }

            ProcessStartInfo psi = new ProcessStartInfo(FarmExePath);
            psi.Arguments = FarmLogic.BuildArgs(enterOnly, FarmLogPath, shortcutDir);
            psi.WorkingDirectory = FarmRoot;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;

            Process p;
            try
            {
                p = Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log("farm process start fail " + ex.Message);
                return FarmLogic.ExitStartFailed;
            }
            if (p == null) return FarmLogic.ExitStartFailed;

            farmProc = p;
            try { p.WaitForExit(); }
            catch (Exception ex) { Log("farm wait fail " + ex.Message); }

            int code;
            try { code = p.ExitCode; }
            catch { code = FarmLogic.ExitStartFailed; }
            try { p.Dispose(); } catch { }
            farmProc = null;
            return code;
        }

        /// <summary>
        /// 把小工具从 assets.pak 里解出来：exe 放缓存根目录，六个模板放 素材\。
        /// 只按长度判断要不要重写，够快也够稳；解包目录带版本号，换版本来就不会撞上旧文件。
        /// </summary>
        private bool EnsureFarmPayload(out string detail)
        {
            detail = "";
            try
            {
                byte[] exeData = ResourceBundle.ReadAllBytes(FarmLogic.ExeEntry);
                if (exeData == null || exeData.Length == 0)
                {
                    detail = "内嵌小工具缺失";
                    return false;
                }

                Directory.CreateDirectory(FarmRoot);

                bool exeOk = false;
                try
                {
                    FileInfo fi = new FileInfo(FarmExePath);
                    exeOk = fi.Exists && fi.Length == exeData.Length;
                }
                catch { }
                if (!exeOk) WriteBytesAtomic(FarmExePath, exeData);

                string tplDir = Path.Combine(FarmRoot, FarmLogic.TemplateDir);
                Directory.CreateDirectory(tplDir);
                for (int i = 0; i < FarmLogic.TemplateNames.Length; i++)
                {
                    string name = FarmLogic.TemplateNames[i];
                    string file = Path.Combine(tplDir, name + ".png");
                    bool ok = false;
                    try
                    {
                        FileInfo fi = new FileInfo(file);
                        ok = fi.Exists && fi.Length > 0;
                    }
                    catch { }
                    if (ok) continue;

                    byte[] data = ResourceBundle.ReadAllBytes(FarmLogic.TemplateEntry(name));
                    if (data == null || data.Length == 0)
                    {
                        detail = "模板缺失：" + name;
                        return false;
                    }
                    WriteBytesAtomic(file, data);
                }
                return true;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }

        private static void WriteBytesAtomic(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        private void StopFarmRun()
        {
            Process p = farmProc;
            farmProc = null;
            farmBusy = false;
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    Log("farm stop on exit");
                    p.Kill();
                }
            }
            catch { }
        }

        private void OpenFarmLog()
        {
            try
            {
                if (!File.Exists(FarmLogPath))
                {
                    FarmTell("还没去农场呢，日志是空的。", false);
                    return;
                }
                Process.Start("notepad.exe", "\"" + FarmLogPath + "\"");
            }
            catch (Exception ex)
            {
                Log("farm log open fail " + ex.Message);
            }
        }

        private void ShowFarmHelp()
        {
            string text =
                "「QQ农场一键长草（微信版）」会让桌宠自己在微信里把农场打理一遍：\n\n" +
                "打开微信 → 点「进入微信」→ 发现 → 小程序 → 我的小程序 → QQ经典农场\n" +
                "→ 一键务农 → 一键偷取 → 左侧面板领礼包（弹窗点「我知道了」）\n" +
                "→ 好友 → 顶部好友逐个「拜访」→ 回家\n\n" +
                "第一次用之前，先在微信里登录，并打开过一次「QQ经典农场」小程序，\n" +
                "让它在「发现 → 小程序 → 我的小程序」里能找到。\n\n" +
                "跑的时候她会躲进托盘，鼠标先别抢；中途想停，直接退出桌宠就会把\n" +
                "小工具一起收掉。\n\n" +
                "运行日志：data\\farm\\farm.log（右键菜单「看看运行日志…」可直接打开）";
            try
            {
                MessageBox.Show(this, text, "QQ农场一键长草（微信版）", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Log("farm help fail " + ex.Message);
            }
        }

        private void FarmSay(string text, double seconds)
        {
            try
            {
                this.now = DateTime.Now;   // 藏在托盘时 Tick 不刷新 now，先说准气泡计时
                Say(text, seconds);
            }
            catch { }
        }

        private void FarmTell(string text, bool balloon)
        {
            FarmSay(text, 9.0);
            if (balloon) FarmBalloon(text);
        }

        private void FarmBalloon(string text)
        {
            if (notify == null) return;
            try
            {
                notify.ShowBalloonTip(6000, "小小桌宠", text, System.Windows.Forms.ToolTipIcon.None);
            }
            catch { }
        }
    }
}
