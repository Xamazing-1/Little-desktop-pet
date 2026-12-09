// 小小桌宠 · 主动冒泡与最近学习摘要（WPF 部分）
// 抖音 60 分钟没有出站消息时，她会主动跟使用者说一句；文案轮换，
// 同一轮不连续重复。聊天、刷视频、记忆提取期间不插嘴。

using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using WF = System.Windows.Forms;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private DateTime lastDouyinSendAt = DateTime.MinValue;
        private DateTime nextSocialPingAt = DateTime.MinValue;
        private DateTime lastSocialPingAt = DateTime.MinValue;
        private DateTime lastUserChatAt = DateTime.MinValue;
        private string lastSocialPingText = "";
        private int lastSocialPingVariant = -1;
        private readonly List<int> socialPingDeck = new List<int>();

        /// <summary>任何一条抖音出站消息确认发出去后，都把 60 分钟计时重新起算。</summary>
        private void MarkDouyinMessageSent()
        {
            DateTime now = DateTime.Now;
            lastDouyinSendAt = now;
            nextSocialPingAt = now.AddMinutes(SocialPingLogic.SilenceMinutes);
        }

        /// <summary>本地聊天也算陪伴：刚聊过就先不冒“你怎么不找我”的泡。</summary>
        private void MarkUserChatActivity()
        {
            lastUserChatAt = DateTime.Now;
        }

        private void UpdateSocialPing()
        {
            DateTime now = DateTime.Now;
            if (nextSocialPingAt == DateTime.MinValue)
            {
                if (lastDouyinSendAt == DateTime.MinValue) lastDouyinSendAt = now;
                nextSocialPingAt = SocialPingLogic.NextPingAt(lastDouyinSendAt, lastSocialPingAt);
                if (nextSocialPingAt == DateTime.MinValue) nextSocialPingAt = now.AddMinutes(SocialPingLogic.SilenceMinutes);
                return;
            }
            if (now < nextSocialPingAt) return;
            if (softClosed) return;
            if (IsChatOpen() || autoDouyinBusy) return;
            if (chatBusy || memoryBusy || personaBusy || douyinVideoBusy) return;
            if (state == St.Crying || state == St.AskHug) return;

            // 刚跟使用者聊过，先给 10 分钟缓冲；别一关对话面板就催“怎么不找我”。
            if (lastUserChatAt != DateTime.MinValue)
            {
                DateTime userQuietAt = lastUserChatAt.AddMinutes(10);
                if (now < userQuietAt)
                {
                    nextSocialPingAt = userQuietAt;
                    return;
                }
            }

            string text = NextSocialPingText();
            if (text.Length == 0) return;
            this.now = DateTime.Now;     // 隐藏到托盘时 Tick 还没更新 now，先对齐再 Say，气泡计时才准
            Say(text, 9.0);
            try
            {
                ChatTurn turn = new ChatTurn("assistant", text);
                chatHistory.Add(turn);
                AppendHistory(turn);
            }
            catch (Exception ex) { Log("social ping history fail " + ex.Message); }

            lastSocialPingAt = now;
            lastSocialPingText = text;
            nextSocialPingAt = now.AddMinutes(SocialPingLogic.SilenceMinutes);
            Log("social ping chars=" + text.Length);

            // 她可能正藏在托盘里：气泡看不见，补一个托盘气泡，别让这句话白说。
            if ((!IsVisible || WindowState == WindowState.Minimized) && notify != null)
            {
                try
                {
                    notify.ShowBalloonTip(6000, "小小桌宠", text, WF.ToolTipIcon.None);
                }
                catch { }
            }
        }

        private string NextSocialPingText()
        {
            if (socialPingDeck.Count == 0) RefillSocialPingDeck();
            if (socialPingDeck.Count == 0) return "";
            int variant = socialPingDeck[0];
            socialPingDeck.RemoveAt(0);
            lastSocialPingVariant = variant;
            string text = SocialPingLogic.BuildMessage(
                profile == null ? "" : profile.UserName,
                profile == null ? "" : profile.PetName, variant);
            if (text == lastSocialPingText && socialPingDeck.Count > 0)
            {
                variant = socialPingDeck[0];
                socialPingDeck.RemoveAt(0);
                lastSocialPingVariant = variant;
                text = SocialPingLogic.BuildMessage(
                    profile == null ? "" : profile.UserName,
                    profile == null ? "" : profile.PetName, variant);
            }
            return text ?? "";
        }

        private void RefillSocialPingDeck()
        {
            socialPingDeck.Clear();
            for (int i = 0; i < SocialPingLogic.MessageCount; i++) socialPingDeck.Add(i);
            for (int i = socialPingDeck.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                int t = socialPingDeck[i];
                socialPingDeck[i] = socialPingDeck[j];
                socialPingDeck[j] = t;
            }
            // 新一轮第一句不要和上一轮最后一句撞车。
            if (socialPingDeck.Count > 1 && socialPingDeck[0] == lastSocialPingVariant)
            {
                int t = socialPingDeck[0];
                socialPingDeck[0] = socialPingDeck[1];
                socialPingDeck[1] = t;
            }
        }

        /// <summary>自动分享感想时带入最近聊过什么，让她的第一反应和平时说话接得上。</summary>
        private string RecentChatDigest(int maxTurns, int maxChars)
        {
            if (chatHistory.Count == 0) return "";
            int start = Math.Max(0, chatHistory.Count - Math.Max(1, maxTurns));
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < chatHistory.Count; i++)
            {
                ChatTurn t = chatHistory[i];
                if (t == null || string.IsNullOrEmpty(t.Content)) continue;
                string content = t.Content.Trim();
                if (content.StartsWith("【已分享到抖音】", StringComparison.Ordinal)) continue;
                string who = t.Role == "user"
                    ? ChatPersona.SafeUserName(profile == null ? "" : profile.UserName)
                    : ChatPersona.SafePetName(profile == null ? "" : profile.PetName);
                string line = who + "：" + ChatLogic.Shorten(content, 70);
                if (sb.Length + line.Length + 1 > maxChars) break;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            return sb.ToString();
        }
    }
}
