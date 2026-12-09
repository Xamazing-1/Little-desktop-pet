// 小小桌宠 · 内存软关闭（WPF 部分）
// 进程私有内存或系统可用内存到高水位时，不退出程序：收进托盘、停动画、
// 关掉自动抖音和聊天，释放帧缓存；等内存连续几次回到低水位再自己出来。

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private DispatcherTimer memoryGuardTimer;
        private bool softClosed;
        private bool softCloseRestoreVisible;
        private DateTime softCloseStartedAt = DateTime.MinValue;
        private int softCloseRecoverStreak;

        private void StartMemoryGuard()
        {
            if (memoryGuardTimer != null)
            {
                if (!memoryGuardTimer.IsEnabled) memoryGuardTimer.Start();
                return;
            }
            memoryGuardTimer = new DispatcherTimer(DispatcherPriority.Background);
            memoryGuardTimer.Interval = TimeSpan.FromSeconds(MemoryGuardLogic.CheckIntervalSeconds);
            memoryGuardTimer.Tick += delegate { MemoryGuardTick(); };
            memoryGuardTimer.Start();
            Log("memory guard start high=" + (MemoryGuardLogic.SoftClosePrivateBytes / (1024 * 1024))
                + "MB low=" + (MemoryGuardLogic.SoftRecoverPrivateBytes / (1024 * 1024)) + "MB");
        }

        private void StopMemoryGuard()
        {
            try { if (memoryGuardTimer != null) memoryGuardTimer.Stop(); } catch { }
            memoryGuardTimer = null;
        }

        private void MemoryGuardTick()
        {
            try
            {
                long privateBytes = PrivateMemoryBytes();
                long available = AvailablePhysicalBytes();
                if (!softClosed)
                {
                    if (MemoryGuardLogic.ShouldSoftClose(privateBytes, available))
                        EnterSoftClose(privateBytes, available);
                    return;
                }

                if (MemoryGuardLogic.CanRecover(privateBytes, available))
                    softCloseRecoverStreak++;
                else
                    softCloseRecoverStreak = 0;

                if (MemoryGuardLogic.ShouldRecover(softCloseRecoverStreak))
                    ExitSoftClose(false, privateBytes, available);
            }
            catch (Exception ex)
            {
                Log("memory guard fail " + ex.Message);
            }
        }

        private void EnterSoftClose(long privateBytes, long availableBytes)
        {
            if (softClosed) return;
            softClosed = true;
            softCloseStartedAt = DateTime.Now;
            softCloseRecoverStreak = 0;
            softCloseRestoreVisible = IsVisible && WindowState != WindowState.Minimized;
            Log("soft close mem=" + (privateBytes / (1024 * 1024)) + "MB avail="
                + (availableBytes / (1024 * 1024)) + "MB visible=" + softCloseRestoreVisible);

            try { if (IsChatOpen()) HideChat(); } catch { }
            try { StopAutoDouyin(); } catch { }
            try { if (timer != null) timer.Stop(); } catch { }

            // 帧缓存是最大的一块可回收内存；先清掉，再让后台做一次 GC。
            try { frames.Clear(); } catch { }
            try { charImage.Source = null; } catch { }
            try { currentFrame = ""; } catch { }
            try { particles.Clear(); } catch { }
            try { state = St.Idle; } catch { }
            UpdateTrayTip();

            if (notify != null)
            {
                try
                {
                    notify.ShowBalloonTip(5000, "小小桌宠",
                        "内存有点紧，我先缩起来歇一会儿。等宽裕了我再出来。", System.Windows.Forms.ToolTipIcon.None);
                }
                catch { }
            }

            // 不阻塞 UI：GC 放后台，软关闭期间窗口已隐藏，慢一点没关系。
            Task.Run(new Action(delegate
            {
                try
                {
                    long before = PrivateMemoryBytes() / (1024 * 1024);
                    GC.Collect(2, GCCollectionMode.Forced, false, true);
                    GC.WaitForPendingFinalizers();
                    long after = PrivateMemoryBytes() / (1024 * 1024);
                    Log("soft close gc " + before + "->" + after + "MB");
                }
                catch { }
            }));
        }

        private void ExitSoftClose(bool manual, long privateBytes, long availableBytes)
        {
            if (!softClosed && !manual) return;
            softClosed = false;
            softCloseRecoverStreak = 0;
            Log("soft recover manual=" + manual + " mem=" + (privateBytes / (1024 * 1024))
                + "MB avail=" + (availableBytes / (1024 * 1024)) + "MB");

            try
            {
                lastClockTicks = 0;
                if (timer != null)
                {
                    SetState(St.Idle, 0);
                    timer.Start();
                    SyncTimerInterval();
                }
                SetImage("idle");
            }
            catch (Exception ex) { Log("soft recover ui fail " + ex.Message); }

            if (softCloseRestoreVisible || manual)
            {
                try
                {
                    if (!IsVisible) Show();
                    Activate();
                }
                catch { }
                try { Say("我回来啦，刚刚缩起来歇了一会儿。", 5.0); } catch { }
            }

            if (DouyinCfg.AutoBrowse) StartAutoDouyinTimer();
            UpdateTrayTip();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        /// <summary>系统可用物理内存；读不到时返回 0，调用方只按进程内存判断。</summary>
        private static long AvailablePhysicalBytes()
        {
            try
            {
                MEMORYSTATUSEX m = new MEMORYSTATUSEX();
                m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (!GlobalMemoryStatusEx(ref m)) return 0;
                return (long)m.ullAvailPhys;
            }
            catch { return 0; }
        }

        private string SoftCloseStatusText()
        {
            if (!softClosed) return "";
            double minutes = softCloseStartedAt == DateTime.MinValue
                ? 0.0 : Math.Max(0.0, (DateTime.Now - softCloseStartedAt).TotalMinutes);
            return " · 内存紧张已缩起 " + minutes.ToString("0") + " 分钟";
        }
    }
}
