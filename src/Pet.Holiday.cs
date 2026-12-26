// 小小桌宠 · 抖音节日祝福（WPF 部分）
// 到了节日白天，给白名单里的联系人各发一句祝福；每个节日每人只发一次，记录在 data\douyin_holidays.ini。
// 启动时刚好是节日就代替普通的“我来刷抖音啦”；运行中跨到节日由 Tick 里的定时检查触发。

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private sealed class HolidaySendResult
        {
            public bool AnySent;
            public bool AnyFailed;
        }

        private bool holidayGreetingBusy;
        private DateTime nextHolidayCheckAt = DateTime.MinValue;
        private DateTime holidayFailedDate = DateTime.MinValue;
        private DateTime holidayRetryAt = DateTime.MinValue;
        private int holidayFailedRounds;

        private string HolidayStorePath()
        {
            return Path.Combine(AppDir, "data", "douyin_holidays.ini");
        }

        /// <summary>启动时调用：今天正好是节日且在发送时段内，就发节日祝福并跳过普通启动问候。</summary>
        private async Task<bool> TrySendStartupHolidayGreetingAsync()
        {
            DouyinConfig cfg = DouyinCfg;
            if (!cfg.AutoSend || !cfg.HolidayGreeting || cfg.Allowed.Count == 0) return false;
            DateTime now = DateTime.Now;
            if (!HolidayLogic.InSendWindow(now)) return false;
            HolidayInfo holiday = HolidayLogic.GetHoliday(now);
            if (holiday == null) return false;
            if (holidayGreetingBusy) return false;

            string storePath = HolidayStorePath();
            HashSet<string> sent = HolidayLogic.LoadSent(storePath, now);
            bool anyUnsent = false;
            for (int i = 0; i < cfg.Allowed.Count; i++)
            {
                if (!sent.Contains(HolidayLogic.BuildSentKey(now, holiday.Id, cfg.Allowed[i])))
                {
                    anyUnsent = true;
                    break;
                }
            }
            if (!anyUnsent)
            {
                Log("douyin startup holiday greeting already sent id=" + holiday.Id);
                return true;
            }

            holidayGreetingBusy = true;
            try
            {
                HolidaySendResult result = await SendHolidayGreetingsCoreAsync(holiday, storePath);
                Log("douyin startup holiday greeting id=" + holiday.Id
                    + " sent=" + result.AnySent + " failed=" + result.AnyFailed);
                if (result.AnyFailed) MarkHolidayAttemptFailed();
                return true;
            }
            finally
            {
                holidayGreetingBusy = false;
            }
        }

        /// <summary>由 Pet.Tick 每帧调用，内部节流；到点且今天有节日、还没发完才动手。</summary>
        private void MaybeRunHolidayGreeting()
        {
            if (holidayGreetingBusy || closingApp) return;
            DateTime now = DateTime.Now;
            if (nextHolidayCheckAt != DateTime.MinValue && now < nextHolidayCheckAt) return;
            nextHolidayCheckAt = now.AddSeconds(35);

            DouyinConfig cfg = DouyinCfg;
            if (!cfg.AutoSend || !cfg.HolidayGreeting || cfg.Allowed.Count == 0) return;
            if (!HolidayLogic.InSendWindow(now)) return;
            HolidayInfo holiday = HolidayLogic.GetHoliday(now);
            if (holiday == null) return;
            if (holidayFailedDate.Date == now.Date
                && (holidayFailedRounds >= 3 || now < holidayRetryAt)) return;

            string storePath = HolidayStorePath();
            HashSet<string> sent = HolidayLogic.LoadSent(storePath, now);
            bool anyUnsent = false;
            for (int i = 0; i < cfg.Allowed.Count; i++)
            {
                if (!sent.Contains(HolidayLogic.BuildSentKey(now, holiday.Id, cfg.Allowed[i])))
                {
                    anyUnsent = true;
                    break;
                }
            }
            if (!anyUnsent) return;

            if (selfStudyActive) return;
            if (IsChatOpen() || chatBusy || memoryBusy || personaBusy) return;
            if (farmBusy || autoDouyinBusy || douyinVideoBusy) return;
            // 使用者正开着抖音主窗口看东西时先不打扰；关掉或收进最小化后再发。
            if (douyinWin != null && douyinWin.WindowState != WindowState.Minimized) return;

            RunHolidayGreetingAsync(holiday, storePath);
        }

        private async void RunHolidayGreetingAsync(HolidayInfo holiday, string storePath)
        {
            if (holidayGreetingBusy || closingApp) return;
            if (!HolidayLogic.InSendWindow(DateTime.Now)) return;
            holidayGreetingBusy = true;
            bool anySent = false;
            bool anyFailed = false;
            try
            {
                if (!HolidayLogic.InSendWindow(DateTime.Now) || closingApp) return;
                if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
                {
                    OpenDouyin(true);
                    bool ready = await DouyinWaitReadyAsync(20);
                    if (!ready)
                    {
                        Log("douyin holiday greeting not ready id=" + holiday.Id);
                        anyFailed = true;
                        return;
                    }
                }
                if (closingApp) return;
                this.now = DateTime.Now;
                Say("今天是" + holiday.Name + "，我给白名单里的朋友发句祝福～", 6.0);
                HolidaySendResult result = await SendHolidayGreetingsCoreAsync(holiday, storePath);
                anySent = result.AnySent;
                anyFailed = result.AnyFailed;
            }
            catch (Exception ex)
            {
                anyFailed = true;
                Log("douyin holiday greeting fail " + ex.Message);
            }
            finally
            {
                holidayGreetingBusy = false;
                nextHolidayCheckAt = DateTime.Now.AddSeconds(60);
                if (anyFailed) MarkHolidayAttemptFailed();
                Log("douyin holiday greeting done id=" + (holiday == null ? "" : holiday.Id)
                    + " sent=" + anySent + " failed=" + anyFailed);
            }
        }

        private async Task<HolidaySendResult> SendHolidayGreetingsCoreAsync(HolidayInfo holiday, string storePath)
        {
            HolidaySendResult result = new HolidaySendResult();
            if (holiday == null) return result;
            DouyinConfig cfg = DouyinCfg;
            if (!cfg.AutoSend || !cfg.HolidayGreeting || cfg.Allowed.Count == 0) return result;

            DateTime now = DateTime.Now;
            HashSet<string> sent = HolidayLogic.LoadSent(storePath, now);
            List<string> allowed = new List<string>(cfg.Allowed);
            for (int i = 0; i < allowed.Count; i++)
            {
                if (closingApp) break;
                string contact = allowed[i];
                DouyinConfig live = DouyinCfg;
                if (!live.AutoSend || !live.HolidayGreeting || !live.IsAllowed(contact)) continue;
                string key = HolidayLogic.BuildSentKey(now, holiday.Id, contact);
                if (sent.Contains(key)) continue;

                string text = HolidayLogic.BuildGreeting(holiday, i + rnd.Next(4));
                bool ok = await DouyinSendAsync(contact, text, false, false);
                Log("douyin holiday greeting " + holiday.Id + " " + contact + " ok=" + ok + " text=" + text);
                if (ok)
                {
                    sent.Add(key);
                    HolidayLogic.SaveSent(storePath, sent);
                    result.AnySent = true;
                    try
                    {
                        // 告诉监听器这是自己刚发的，别把预览变化当成对方的新消息再回一句。
                        DouyinAutoState st = StateOf(contact);
                        st.Preview = text;
                        st.Pending = false;
                    }
                    catch { }
                }
                else
                {
                    result.AnyFailed = true;
                }
                await Task.Delay(1200);
            }
            return result;
        }

        private void MarkHolidayAttemptFailed()
        {
            DateTime now = DateTime.Now;
            if (holidayFailedDate.Date != now.Date)
            {
                holidayFailedDate = now.Date;
                holidayFailedRounds = 0;
            }
            holidayFailedRounds++;
            holidayRetryAt = now.AddMinutes(10);
            Log("douyin holiday greeting retry after 10m round=" + holidayFailedRounds);
        }
    }
}