// 小小桌宠 · 稳定性：模块隔离、熔断、降级、指标

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        // 一个模块连续失败 3 次就熔断 5 秒（跳过它、不影响别的模块）；
        // 全局累计 30 次异常就彻底降级：停掉动画循环，只留托盘和"重新运行"。
        private const int FailOpenThreshold = 3;
        private const int FailOpenMs = 5000;
        private const int DegradeTotalFails = 30;
        private const int MaxParticles = 140;      // 粒子上限：超过就不再生成，防卡死

        private sealed class ModuleGuard
        {
            public int ConsecutiveFails;
            public long OpenUntilTick;
            public int TotalFails;
            public string LastError = "";
        }

        private readonly Dictionary<string, ModuleGuard> guardMap = new Dictionary<string, ModuleGuard>();
        private int errorTotal;
        private int tickSamples;
        private bool degraded;
        private double tickCostMsEma = -1.0;
        private double tickCostMsMax;
        private int particlesPeak;
        // 可观测性：交互侧同步推帧次数、状态切换次数，每分钟随 metrics 打一行。
        // 推帧次数 / 分钟 应该在几十的量级，突然几百说明有地方在 tick 之外反复刷新布局。
        private int framePushes;
        private int actionsTotal;
        private DateTime nextMetricsAt = DateTime.MinValue;
        private bool faultMode;

        private ModuleGuard GuardOf(string name)
        {
            ModuleGuard g;
            if (!guardMap.TryGetValue(name, out g))
            {
                g = new ModuleGuard();
                guardMap[name] = g;
            }
            return g;
        }

        private bool ModuleBlocked(string name)
        {
            return GuardOf(name).OpenUntilTick > clock.ElapsedTicks;
        }

        private void ModuleOk(string name)
        {
            ModuleGuard g = GuardOf(name);
            if (g.ConsecutiveFails != 0) g.ConsecutiveFails = 0;
        }

        private void ModuleFail(string name, Exception ex)
        {
            ModuleGuard g = GuardOf(name);
            errorTotal++;
            g.TotalFails++;
            g.LastError = ex.GetType().Name + ": " + ex.Message;
            g.ConsecutiveFails++;
            if (g.ConsecutiveFails >= FailOpenThreshold)
            {
                g.ConsecutiveFails = 0;
                g.OpenUntilTick = clock.ElapsedTicks + (long)(FailOpenMs / 1000.0 * Stopwatch.Frequency);
                LogThrottled("fault-" + name, "fault " + name + " 熔断 5s：" + g.LastError, 1.0);
            }
            else
            {
                LogThrottled("fault-" + name, "fault " + name + "：" + g.LastError, 1.0);
            }
            if (errorTotal >= DegradeTotalFails) Degrade("累计异常 " + errorTotal + " 次");
        }

        // 降级：不是崩溃，是"先停下、把控制权交给用户"。任何一步失败都不能让降级本身抛异常
        private void Degrade(string why)
        {
            if (degraded) return;
            degraded = true;
            try
            {
                if (timer != null) timer.Stop();
                Log("DEGRADE " + why);
            }
            catch { }
            try
            {
                state = St.Idle;
                if (frames.ContainsKey("idle"))
                {
                    charImage.Source = frames["idle"];
                    currentFrame = "idle";
                }
                Say("我有点不对劲，先安静待着。右键可以让我重新试试。", 10.0);
            }
            catch { }
        }

        private void RecoverFromDegrade()
        {
            degraded = false;
            errorTotal = 0;
            guardMap.Clear();
            tickCostMsEma = -1.0;
            tickCostMsMax = 0;
            lastClockTicks = clock.ElapsedTicks;
            if (timer != null)
            {
                timer.Start();
                SyncTimerInterval();
            }
            Say("重新试一次，应该好了。", 4.0);
            Log("recover");
        }

        // 运行状态：给用户看的一行指标（内存/帧耗时/异常数/是否降级）
        private string StatusText()
        {
            long mem = 0;
            try { using (Process p = Process.GetCurrentProcess()) mem = p.PrivateMemorySize64 / (1024 * 1024); }
            catch { }
            double minutes = Math.Max(0.0, (now - startedAt).TotalSeconds) / 60.0;
            return AppInfo.Version + " · 运行 " + minutes.ToString("0") + " 分钟 · 内存 " + mem + " MB · 帧耗时 "
                + (tickCostMsEma < 0 ? 0.0 : tickCostMsEma).ToString("0.0") + " ms · 异常 "
                + errorTotal + " 次 · 素材 " + frames.Count + " 帧" + (degraded ? " · 已降级" : "")
                + SoftCloseStatusText();
        }

        private void ReportMetrics()
        {
            if (!DebugOn || now < nextMetricsAt) return;
            nextMetricsAt = now.AddSeconds(60);
            long mem = 0;
            try { using (Process p = Process.GetCurrentProcess()) mem = p.PrivateMemorySize64 / (1024 * 1024); }
            catch { }
            Log("metrics mem=" + mem + "MB tickAvg=" + (tickCostMsEma < 0 ? 0 : tickCostMsEma).ToString("0.00")
                + "ms tickMax=" + tickCostMsMax.ToString("0.00") + "ms particlesPeak=" + particlesPeak
                + " frames=" + frames.Count
                + " pushes=" + framePushes + " actions=" + actionsTotal
                + " hunger=" + HungerNow().ToString("0.0")
                + " errors=" + errorTotal + " degraded=" + degraded);
        }

        // 故障注入（debug.flag 里写 fault 时生效）：用来验证"某个模块坏了，整只不会被拖死"
        private void FaultIfInjected()
        {
            if (!faultMode) return;
            throw new InvalidOperationException("注入的粒子模块故障（debug.flag=fault）");
        }
    }
}
