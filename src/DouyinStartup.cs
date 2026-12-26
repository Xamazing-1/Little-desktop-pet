// 小小桌宠 · 启动时的抖音动作
// 启动后把抖音窗口开在后台（最小化），给白名单好友发一句“我来刷抖音啦”，
// 然后启动白名单未读消息的补回：第一次轮询不再把已有未读全部当旧消息忽略。

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private bool douyinStartupStarted;
        private readonly HashSet<string> douyinStartupUnread =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> douyinStartupVideoPreviews =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private async void DouyinStartupAsync()
        {
            if (douyinStartupStarted) return;
            douyinStartupStarted = true;
            try
            {
                // 打开但立刻最小化：不抢桌宠焦点，也不在任务栏露出来。
                OpenDouyin(true);
                bool ready = await DouyinWaitReadyAsync(30);
                if (!ready)
                {
                    Log("douyin startup not ready, skip greeting");
                }
                else if (System.IO.File.Exists(System.IO.Path.Combine(AppDir, "no_greeting.flag")))
                {
                    Log("douyin startup greeting skipped by no_greeting.flag");
                }
                else if (DouyinCfg.AutoSend && DouyinCfg.Allowed.Count > 0)
                {
                    // 先把未读标记抓下来。下面发问候会逐个打开会话，抖音会把对应会话标成已读；
                    // 不先抓，监听器启动后就看不到这些未读了。
                    if (DouyinCfg.AutoReply || DouyinCfg.VideoLearn) await DouyinCaptureStartupUnreadAsync();
                    bool holidayHandled = await TrySendStartupHolidayGreetingAsync();
                    if (holidayHandled)
                    {
                        Log("douyin startup greeting replaced by holiday greeting");
                    }
                    else
                    {
                        string greeting = DouyinPreferenceLogic.PickGreeting(DouyinCfg.LastGreeting, rnd);
                        bool greetingSent = false;
                        for (int i = 0; i < DouyinCfg.Allowed.Count; i++)
                        {
                            string name = DouyinCfg.Allowed[i];
                            if (douyinStartupVideoPreviews.Contains(name))
                            {
                                // 最新一条如果是视频卡片，别用问候把它顶成文字预览，
                                // 否则启动后的轮询会认不出这条视频。
                                Log("douyin startup greeting skipped, latest is video: " + name);
                                continue;
                            }
                            bool ok = await DouyinSendAsync(name, greeting, false, false);
                            if (ok) greetingSent = true;
                            Log("douyin startup greeting " + name + " ok=" + ok + " text=" + greeting);
                            await Task.Delay(800);
                        }
                        if (greetingSent)
                        {
                            DouyinConfig c = DouyinCfg;
                            c.LastGreeting = greeting;
                            c.Save();
                        }
                    }
                }
                else
                {
                    Log("douyin startup greeting skipped: autoSend=" + DouyinCfg.AutoSend
                        + " allowed=" + DouyinCfg.Allowed.Count);
                }
            }
            catch (Exception ex)
            {
                Log("douyin startup greeting fail " + ex.Message);
            }
            finally
            {
                if (DouyinCfg.AutoReply || DouyinCfg.VideoLearn) StartDouyinMonitor(true, true);
                StartAutoDouyinTimer();
            }
        }

        private async Task DouyinCaptureStartupUnreadAsync()
        {
            try
            {
                await OpenDouyinMessagesAsync(false);
                for (int i = 0; i < 20; i++)
                {
                    string count = await DouyinEvalAsync("document.querySelectorAll('[data-e2e=\"conversation-item\"]').length");
                    if (count != "" && count != "0") break;
                    await Task.Delay(400);
                }
                string raw = await DouyinEvalB64Async(DouyinMonitorListJs);
                List<DouyinConversation> list = ParseDouyinConversations(raw);
                for (int i = 0; i < list.Count; i++)
                {
                    DouyinConversation it = list[i];
                    if (it.Unread && DouyinCfg.IsAllowed(it.Name)) douyinStartupUnread.Add(it.Name);
                    if (DouyinCfg.IsAllowed(it.Name) && VideoLogic.LooksLikeVideoPreview(it.Preview))
                        douyinStartupVideoPreviews.Add(it.Name);
                }
                Log("douyin startup unread captured=" + douyinStartupUnread.Count
                    + " videoPreviews=" + douyinStartupVideoPreviews.Count);
            }
            catch (Exception ex)
            {
                Log("douyin startup unread capture fail " + ex.Message);
            }
        }

        private async Task<bool> DouyinWaitReadyAsync(int seconds)
        {
            for (int i = 0; i < seconds * 2; i++)
            {
                if (douyinWeb != null && douyinWeb.CoreWebView2 != null) return true;
                await Task.Delay(500);
            }
            return false;
        }
    }
}
