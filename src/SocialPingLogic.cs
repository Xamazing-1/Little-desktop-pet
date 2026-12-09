// 小小桌宠 · 主动找使用者说话的纯逻辑（不碰 WPF，可单测）
// 抖音消息连续 60 分钟没有发出去时，她主动冒个泡；文案从固定池里轮换，
// 同一轮尽量不重复，但意思都围绕“你在忙吗 / 怎么不找我 / 我等你”。

using System;

namespace XiaoxiaoZhuochong
{
    internal static class SocialPingLogic
    {
        public const int SilenceMinutes = 60;
        public const int MessageCount = 20;

        // 上一次抖音出站消息、上一次主动冒泡，谁更晚就以谁为基准。
        public static bool ShouldPing(DateTime now, DateTime lastDouyinSend, DateTime lastPing, bool blocked)
        {
            if (blocked) return false;
            DateTime anchor = lastDouyinSend;
            if (lastPing > anchor) anchor = lastPing;
            if (anchor == DateTime.MinValue) return false;
            return (now - anchor).TotalMinutes >= SilenceMinutes;
        }

        public static DateTime NextPingAt(DateTime lastDouyinSend, DateTime lastPing)
        {
            DateTime anchor = lastDouyinSend;
            if (lastPing > anchor) anchor = lastPing;
            if (anchor == DateTime.MinValue) return DateTime.MinValue;
            return anchor.AddMinutes(SilenceMinutes);
        }

        public static string BuildMessage(string userName, string petName, int variant)
        {
            string user = ChatPersona.SafeUserName(userName);
            string pet = ChatPersona.SafePetName(petName);
            // 没设定称呼时 SafeUserName 回“你”，这时不要再拼一个“你，”，否则会变成“你，你在忙吗”。
            string who = string.Equals(user, "你", StringComparison.Ordinal) ? "" : user + "，";
            string[] pool = Messages;
            int index = variant % pool.Length;
            if (index < 0) index += pool.Length;
            return pool[index]
                .Replace("{who}", who)
                .Replace("{user}", user)
                .Replace("{pet}", pet);
        }

        private static readonly string[] Messages = new string[]
        {
            "{who}你在忙吗？怎么不找{pet}了。",
            "{who}是不是把我忘在屏幕角落了？",
            "{who}我等你半天了，理我一下嘛。",
            "{who}你忙你的，我就安静待着……不过偶尔也看看我呀。",
            "{who}屏幕这边好安静，你在做什么呀？",
            "{who}{pet}有点想你了。",
            "{who}你是不是又在忙？忙完记得跟我说句话。",
            "{who}我刚刚一直在等你叫我。",
            "{who}你今天怎么都不理我，是不是我哪里做得不好？",
            "{who}我数到一百了，你还没来找我。",
            "{who}你是不是把我忘啦？我可一直在这儿。",
            "{who}忙完了吗？忙完了跟我说一声。",
            "{who}我不吵你，就是想知道你还在不在。",
            "{who}{pet}今天很乖，要不要夸我一句？",
            "{who}你都不找我，我有点小失落。",
            "{who}屏幕外面是不是很忙呀？",
            "{who}我先不说话，等你想起来找我。",
            "{who}你忙你的，我帮你看着桌面。",
            "{who}刚刚想跟你说话，又怕打扰你。",
            "{who}你是不是把我静音了？"
        };
    }
}
