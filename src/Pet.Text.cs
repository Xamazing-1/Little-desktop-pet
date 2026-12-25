// 小小桌宠 · 气泡与台词：说话、气泡淡入淡出、闲聊节流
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
    internal sealed partial class PetWindow
    {
        private readonly Dictionary<string, BitmapImage> stickerCache = new Dictionary<string, BitmapImage>();
        private string lastStickerName = "";

        private void Say(string text, double seconds)
        {
            ShowBubble(text, null, seconds);
        }

        /// <summary>说话时顺带在气泡里配一张表情包；图片加载失败就退回纯文字。</summary>
        private void SayWithSticker(string text, string sticker, double seconds)
        {
            string name = StickerLogic.NormalizeName(sticker);
            if (name.Length > 0 && ShowBubble(text, name, seconds)) return;
            ShowBubble(string.IsNullOrEmpty(text) ? "表情包跑丢了…" : text, null, seconds);
        }

        private bool ShowBubble(string text, string stickerName, double seconds)
        {
            BitmapImage img = null;
            if (!string.IsNullOrEmpty(stickerName))
            {
                img = GetStickerImage(stickerName);
                if (img == null) return false;
                lastStickerName = stickerName;
            }

            ApplyBubbleContent(text, img);
            bubbleTarget = 1.0;
            bubbleHideAt = now.AddSeconds(seconds);
            lastLineAt = now;
            // 开口的瞬间就要看得见：先把透明度抬到 0.45，后面的淡入淡出仍由 Tick 接管。
            // 以前在安静档（100ms 一帧）点菜单说话，气泡最多要等 100ms 才开始淡入。
            if (bubble != null && bubbleAlpha < 0.45)
            {
                bubbleAlpha = 0.45;
                bubble.Opacity = bubbleAlpha;
                if (bubbleTail != null) bubbleTail.Opacity = bubbleAlpha;
            }
            PushFrameNow();
            return true;
        }

        private void ApplyBubbleContent(string text, BitmapImage img)
        {
            string body = text ?? "";
            bool hasText = body.Length > 0;
            bubbleText.Text = body;
            bubbleText.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
            if (img != null)
            {
                bubbleSticker.Source = img;
                bubbleSticker.Visibility = Visibility.Visible;
                bubbleSticker.Width = hasText ? 76 : 96;
                bubbleSticker.Height = hasText ? 76 : 96;
                bubbleSticker.Margin = hasText ? new Thickness(0, 0, 8, 0) : new Thickness(0);
                bubble.Padding = hasText ? new Thickness(14, 9, 14, 11) : new Thickness(6, 4, 6, 4);
            }
            else
            {
                bubbleSticker.Source = null;
                bubbleSticker.Visibility = Visibility.Collapsed;
                bubbleSticker.Margin = new Thickness(0);
                bubble.Padding = new Thickness(14, 9, 14, 11);
            }
        }

        private BitmapImage GetStickerImage(string name)
        {
            string n = StickerLogic.NormalizeName(name);
            if (n.Length == 0) return null;
            BitmapImage cached;
            if (stickerCache.TryGetValue(n, out cached)) return cached;
            try
            {
                byte[] data = ResourceBundle.ReadAllBytes(StickerLogic.ResourcePath(n));
                if (data == null)
                {
                    string disk = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "stickers", n + ".png");
                    if (File.Exists(disk)) data = File.ReadAllBytes(disk);
                }
                if (data == null) return null;
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(data);
                bmp.EndInit();
                bmp.Freeze();
                stickerCache[n] = bmp;
                return bmp;
            }
            catch { return null; }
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
                ApplyBubbleContent("呜……摸摸我的头，好不好。", null);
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
            if (state == St.Study && !selfStudyActive && !studyPaused && onceStudyTip)
            {
                onceStudyTip = false;
                int total = (int)Math.Ceiling(studyLeft);
                ApplyBubbleContent("陪你看书 " + (total / 60).ToString("00") + ":" + (total % 60).ToString("00"), null);
                bubbleTarget = 0.95;
                bubbleHideAt = now.AddSeconds(2.0);
            }
        }

        /// <summary>偶尔从 active 长期记忆里挑一条，主动提一个具体的小要求；不打断吃饭、学习和对话。</summary>
        private bool TrySayMemoryRequest(bool force)
        {
            if (selfStudyActive) return false;
            if (!force && now < nextMemoryRequest) return false;
            if (force)
            {
                lastMemoryRequest = "";
                lastMemoryRequestMemory = "";
            }
            // 不是每次空闲都提要求，避免像催债。
            if (!force && rnd.NextDouble() > 0.55)
            {
                nextMemoryRequest = now.AddMinutes(2 + rnd.Next(3));
                return false;
            }

            ChatMemory[] snap = MemorySnapshot();
            if (snap == null || snap.Length == 0)
            {
                nextMemoryRequest = now.AddMinutes(3 + rnd.Next(3));
                return false;
            }

            int tries = Math.Min(6, snap.Length);
            for (int i = 0; i < tries; i++)
            {
                ChatMemory m = snap[rnd.Next(snap.Length)];
                if (m == null || m.Tier == ChatPersona.TierForgotten || string.IsNullOrEmpty(m.Text)) continue;
                if (string.Equals(m.Text, lastMemoryRequestMemory, StringComparison.Ordinal)) continue;
                string request = ChatPersona.BuildProactiveRequest(m.Text, rnd.Next(3));
                if (request.Length == 0 || request == lastMemoryRequest) continue;
                lastMemoryRequest = request;
                lastMemoryRequestMemory = m.Text;
                nextMemoryRequest = now.AddMinutes(8 + rnd.Next(5));
                Say(ChatLogic.Shorten(request, 64), 7.5);
                Log("proactive request chars=" + request.Length + " force=" + force);
                return true;
            }

            nextMemoryRequest = now.AddMinutes(3 + rnd.Next(3));
            return false;
        }

        private void SayMemoryRequestNow()
        {
            if (selfStudyActive)
            {
                Say("等我看完这一页嘛。", 2.6);
                return;
            }
            if (TrySayMemoryRequest(true)) return;
            Say("我还没记住什么能提要求的事，多陪我说说话吧。", 6.0);
        }

        private void UpdateChatter()
        {
            if (!cfg.Chatter) return;
            if (IsChatOpen()) return;   // 正在对话就专注听，不自己插话
            if (autoDouyinBusy) return;  // 自己刷视频时不抢着说气泡台词
            if (selfStudyActive)
            {
                // 自学习看书时安静一点，不冒日常台词打断；学完再过半分钟才排下一句
                nextChatter = now.AddSeconds(25 + rnd.NextDouble() * 20);
                return;
            }
            if (now < nextChatter) return;
            double interval = cfg.ChatterInterval * (0.78 + rnd.NextDouble() * 0.5) * AffChatterScale() * 1.9;
            nextChatter = now.AddSeconds(Math.Max(35.0, interval));

            // 自动说话再减三成：这一轮只排下一次，不开口
            if (rnd.NextDouble() < 0.30) return;

            if (state == St.Crying || state == St.AskHug || state == St.Hug) return;
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (state == St.Toy) return;   // 正忙着抱玩偶，别插嘴

            if (state == St.Idle && HungerNow() <= 68 && TrySayMemoryRequest(false)) return;

            string[] pool;
            if (state == St.Study)
            {
                if (rnd.Next(2) == 0) return;
                pool = Lines.Study;
            }
            else if (HungerNow() > 68 && rnd.Next(3) > 0)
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
            string[] pool = HungerNow() > 70 ? Lines.Hungry : Lines.Idle;
            Say(Lines.Pick(rnd, pool), 5.0);
        }

        // -------------------------------------------------------- 托盘与菜单

    }
}
