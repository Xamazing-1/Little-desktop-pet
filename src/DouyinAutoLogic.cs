// 小小桌宠 · 自己刷抖音的纯逻辑（不碰 WPF，可单元测试）
// 只做两件事：判断一个视频像不像“跟她自己有关”，以及模型没生成出来时的兜底感想。

using System;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal static class DouyinAutoLogic
    {
        // 两次自主刷视频之间的间隔；每次只看一条，避免太频繁占用模型和 CPU。
        public const int AutoBrowseIntervalMinutes = 10;
        public const int AutoBrowseVideosPerSession = 1;

        public static int SelfScore(string title, string author, string body, string petName)
        {
            string s = ((title ?? "") + " " + (author ?? "") + " " + (body ?? "")).ToLowerInvariant();
            if (s.Trim().Length == 0) return 0;
            int score = 0;

            string pet = (petName ?? "").Trim().ToLowerInvariant();
            if (pet.Length >= 2 && s.IndexOf(pet, StringComparison.Ordinal) >= 0) score += 30;
            if (s.IndexOf("大肥鱼", StringComparison.Ordinal) >= 0) score += 30;

            if (s.IndexOf("桌宠", StringComparison.Ordinal) >= 0
                || s.IndexOf("桌面宠物", StringComparison.Ordinal) >= 0) score += 10;
            if (s.IndexOf("电子宠物", StringComparison.Ordinal) >= 0) score += 8;
            if (s.IndexOf("ai", StringComparison.Ordinal) >= 0
                || s.IndexOf("人工智能", StringComparison.Ordinal) >= 0) score += 4;
            if (s.IndexOf("虚拟", StringComparison.Ordinal) >= 0
                || s.IndexOf("纸片人", StringComparison.Ordinal) >= 0) score += 5;
            if (s.IndexOf("陪伴", StringComparison.Ordinal) >= 0) score += 5;
            if (s.IndexOf("live2d", StringComparison.Ordinal) >= 0) score += 6;
            if (s.IndexOf("动画", StringComparison.Ordinal) >= 0) score += 4;
            if (s.IndexOf("养成", StringComparison.Ordinal) >= 0) score += 4;
            if (s.IndexOf("小女孩", StringComparison.Ordinal) >= 0) score += 3;
            if (s.IndexOf("可爱", StringComparison.Ordinal) >= 0
                || s.IndexOf("萌", StringComparison.Ordinal) >= 0) score += 2;
            if (s.IndexOf("电脑", StringComparison.Ordinal) >= 0
                || s.IndexOf("屏幕", StringComparison.Ordinal) >= 0
                || s.IndexOf("桌面", StringComparison.Ordinal) >= 0) score += 2;
            if (s.IndexOf("宠物", StringComparison.Ordinal) >= 0) score += 3;
            if (s.IndexOf("狐狸", StringComparison.Ordinal) >= 0
                || s.IndexOf("猫", StringComparison.Ordinal) >= 0) score += 3;

            // 纯学习、体育、汽车之类的视频，除非标题里真出现她的名字，否则不抢着分享。
            if (score < 12)
            {
                if (s.IndexOf("考研", StringComparison.Ordinal) >= 0
                    || s.IndexOf("生物", StringComparison.Ordinal) >= 0
                    || s.IndexOf("数学", StringComparison.Ordinal) >= 0
                    || s.IndexOf("高数", StringComparison.Ordinal) >= 0
                    || s.IndexOf("足球", StringComparison.Ordinal) >= 0
                    || s.IndexOf("汽车", StringComparison.Ordinal) >= 0) score -= 3;
            }
            return score < 0 ? 0 : score;
        }

        public static bool ShouldShare(int score)
        {
            return score >= 8;
        }

        /// <summary>定时分享：只要解析到视频 URL，就按用户要求分享，不再被兴趣分挡住。</summary>
        public static bool ShouldShareScheduled(string title, string url)
        {
            return !string.IsNullOrEmpty(url);
        }

        public static string FallbackThought(string title, string[] facts)
        {
            string t = (title ?? "").Trim();
            if (t.Length == 0) t = "这个视频";
            string fact = "";
            if (facts != null)
            {
                for (int i = 0; i < facts.Length; i++)
                {
                    string f = (facts[i] ?? "").Trim();
                    if (f.Length < 4) continue;
                    if (f.IndexOf("背景音乐", StringComparison.Ordinal) >= 0
                        || f.IndexOf("时间戳", StringComparison.Ordinal) >= 0
                        || f.IndexOf("upbeat", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    fact = f;
                    break;
                }
            }
            if (fact.Length > 0)
                return "刚刷到《" + Shorten(t, 24) + "》，本来想划走的，结果看完了。"
                    + "里面那句「" + Shorten(fact, 34) + "」让我停了一下，说不上来，就是心里软了一下。";
            return "刚刷到《" + Shorten(t, 24) + "》，本来想划走的，结果一直看到结尾。"
                + "看完还愣了一会儿，脑子里全是刚才那个画面。";
        }

        private static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            if (s.Length <= max) return s;
            return s.Substring(0, max).TrimEnd('，', '。', '、', '；', ' ', '…') + "…";
        }
    }

    // ===== 新增：单条视频收尾门槛（纯逻辑，可单测） =====
    internal static class VideoAutoReaderLogic
    {
        public const int VkDown = 0x28;

        /// <summary>识别成功、记忆写入成功、反应完成，且没有收到停止信号，才允许切下一条。</summary>
        public static bool AllStagesDone(bool recognized, bool remembered, bool reacted, bool stopped)
        {
            return recognized && remembered && reacted && !stopped;
        }

        /// <summary>只有空闲、不在聊天、不是调试强制时才短暂激活抖音窗口；否则只发后台消息。</summary>
        public static bool ShouldActivate(bool debugForce, bool chatOpen, bool chatBusy, int idleSeconds)
        {
            return !debugForce && !chatOpen && !chatBusy && idleSeconds >= 90;
        }
    }
}
