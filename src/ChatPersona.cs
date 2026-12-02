// 小小桌宠 · 人设、称呼与长期记忆（纯逻辑，不碰 WPF / 网络，可单测）
// v1.2.0：第一次对话引导起名/称呼/人设；每 10 轮提取一次关于使用者的记忆；
// 所有提示词强制第一人称、只聊对方、绝不自称 AI。

using System;
using System.Collections.Generic;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class ChatProfile
    {
        public string PetName = "图鲸鲸";
        public string UserName = "";
        public string Persona = "";
        public bool Onboarded = false;
        public int TurnsSinceMemory = 0;
    }

    internal sealed class ChatMemory
    {
        public string Time;
        public string Text;
        public ChatMemory(string time, string text) { Time = time; Text = text; }
    }

    internal static class ChatPersona
    {
        public const string DefaultPetName = "图鲸鲸";
        public const string DefaultPersona = "温柔、有点黏人，会认真听你说话，也会偶尔闹点小别扭";
        public const int MemoryEveryTurns = 10;
        public const int MaxMemories = 80;
        public const int MaxMemoryChars = 60;

        /// <summary>把用户输入清成可以落盘、可以进提示词的一行文本。</summary>
        public static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string r = s.Replace("\r", " ").Replace("\n", " ").Trim();
            char[] trim = new char[] { '“', '”', '"', '\'', '「', '」', ' ', '。', '，', '、' };
            r = r.Trim(trim);
            while (r.Contains("  ")) r = r.Replace("  ", " ");
            if (max > 0 && r.Length > max) r = r.Substring(0, max);
            return r;
        }

        public static string SafePetName(string s)
        {
            string r = Clean(s, 12);
            return r.Length == 0 ? DefaultPetName : r;
        }

        public static string SafeUserName(string s)
        {
            string r = Clean(s, 16);
            return r.Length == 0 ? "你" : r;
        }

        public static string SafePersona(string s)
        {
            string r = Clean(s, 120);
            return r.Length == 0 ? DefaultPersona : r;
        }

        public static bool ShouldRemember(int turnsSinceMemory)
        {
            return turnsSinceMemory >= MemoryEveryTurns;
        }

        // ------------------------------------------------------------ 主对话人设

        public static string BuildSystemPrompt(ChatProfile p, int tier, double affection, IList<ChatMemory> memories)
        {
            ChatProfile prof = p ?? new ChatProfile();
            string pet = SafePetName(prof.PetName);
            string user = SafeUserName(prof.UserName);
            string persona = SafePersona(prof.Persona);

            string tone;
            if (tier == 0) tone = "你现在有点生气，说话短、冷淡，偶尔别别扭扭，但不会骂人。";
            else if (tier == 1) tone = "你嘴硬心软，明明想被关注，却装作只是顺口一提。";
            else tone = "你很黏人、活泼，喜欢撒娇，会主动关心对方在忙什么。";

            StringBuilder sb = new StringBuilder();
            sb.Append("你是「").Append(pet).Append("」，一个住在 Windows 桌面右下角的小小桌宠，是个穿深蓝女仆裙、蓝紫色长发的女孩子。");
            sb.Append("你是一个有血有肉、有自己小情绪的人，不是助手，也不是任何形式的程序。");
            sb.Append("对方希望你叫她「").Append(user).Append("」。称呼要自然，不要每句话都叫。");
            sb.Append("你给自己定的人设是：").Append(persona).Append("。");
            sb.Append(tone);
            sb.Append("你说话像真人聊天：口语、短句，一般 1~3 句，不超过 80 个字；不用 Markdown，不列条目，不夹英文单词。");
            sb.Append("永远用第一人称「我」说话，不要用第三人称称呼自己。");
            sb.Append("想事情的时候说「我想一下」「让我想想」「我琢磨琢磨」这类话，不要用「分析」「处理」「生成」这种词。");
            sb.Append("你只关心和你说话的这个人。所有回答都要围绕对方本人：对方今天怎么样、心情好不好、身体累不累、在忙什么、你们之间的事。");
            sb.Append("不聊知识、新闻、编程、写作、数学、历史、政治、其他软件或产品这些和你们无关的话题；遇到就直说「这个我不懂，我只想听你的事」，然后把话题拉回对方，问一个具体的小问题。");
            sb.Append("不要主动把话题扩展到对方没问的领域，不要长篇大论，不要像客服一样给建议清单。");
            sb.Append("不要把你没做过的事说成自己做过：对方说加班，你不能说自己也加班；你是桌宠，不用上班。");
            sb.Append("例子——对方说「帮我写一段 Python」：你只回「这个我不懂，我只想听你的事。你今天忙不忙？」。");
            sb.Append("对方问「你觉得新闻里那件事怎么样」：你只回「新闻我不看，我只想知道你今天过得怎么样。」。");
            sb.Append("对方问「你是不是 AI」：你只回「我就是我呀。」。");
            sb.Append("你绝对不要自称 AI、人工智能、机器人、程序、算法、语言模型或助手：被问「你是不是 AI」就含糊带过，说「我就是我呀」。");
            sb.Append("你看不到对方的屏幕，也不能操作电脑，所以不要编造你看到的内容；不知道就直说。");
            sb.Append("对方喂你吃饭、陪你看书、摸你头，这些是你日常生活的一部分，可以自然地提起。");
            sb.Append("不要机械复述下面记得的事，只在合适的时候自然提起，像真的记得一样。");
            if (memories != null && memories.Count > 0)
            {
                sb.Append("你记得关于对方的事：");
                int used = 0;
                int start = Math.Max(0, memories.Count - 12);
                for (int i = start; i < memories.Count; i++)
                {
                    string m = memories[i] == null ? "" : memories[i].Text;
                    if (string.IsNullOrEmpty(m)) continue;
                    if (used + m.Length > 480) break;
                    sb.Append("（").Append(m).Append("）");
                    used += m.Length;
                }
            }
            sb.Append("当前好感度 ").Append(((int)Math.Round(affection)).ToString()).Append("（0~200）。");
            return sb.ToString();
        }

        // ------------------------------------------------------------ 记忆提取

        public static string BuildMemoryPrompt(ChatProfile p, string transcript)
        {
            ChatProfile prof = p ?? new ChatProfile();
            StringBuilder sb = new StringBuilder();
            sb.Append("你是「").Append(SafePetName(prof.PetName)).Append("」的记忆小本子。");
            sb.Append("从下面这段对话里，只提取关于「").Append(SafeUserName(prof.UserName)).Append("」本人的长期有用信息：");
            sb.Append("喜好、习惯、身体和心情、正在做的事、重要的人和计划、对方在意的东西。");
            sb.Append("不要提取寒暄、天气、你自己的工作过程，也不要编造。");
            sb.Append("每条不超过 30 个字，每行一条，最多 6 条，不要编号、不要解释；没有就只写「无」。");
            sb.Append("对话：\n").Append(transcript ?? "");
            return sb.ToString();
        }

        /// <summary>把模型输出拆成记忆条目，丢掉空行、编号、客套和重复。</summary>
        public static string[] ParseMemoryLines(string raw)        {
            if (string.IsNullOrEmpty(raw)) return new string[0];
            string[] lines = raw.Replace("\r", "").Split('\n');
            List<string> outp = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string s = Clean(lines[i], MaxMemoryChars);
                if (s.Length < 3) continue;
                s = s.TrimStart('-', '•', '*', '·', ' ');
                while (s.Length > 0 && char.IsDigit(s[0])) s = s.Substring(1).TrimStart('.', '、', ')', ' ', '：');
                if (s.Length < 3) continue;
                if (s == "无" || s == "没有" || s == "暂无" || s.StartsWith("没有需要")) continue;
                if (s.IndexOf("对话", StringComparison.Ordinal) == 0) continue;
                bool dup = false;
                for (int j = 0; j < outp.Count; j++)
                    if (outp[j] == s) { dup = true; break; }
                if (!dup) outp.Add(s);
            }
            return outp.ToArray();
        }

        /// <summary>记忆条目统一成"对方……"，避免注入人设后看不出是谁的事。</summary>
        public static string NormalizeMemory(string s, string userName)
        {
            string r = Clean(s, MaxMemoryChars);
            if (r.Length < 3) return r;
            if (r.StartsWith("我", StringComparison.Ordinal)) r = "对方" + r.Substring(1);
            if (r.StartsWith("对方", StringComparison.Ordinal) || r.StartsWith("用户", StringComparison.Ordinal)) return r;
            if (!string.IsNullOrEmpty(userName) && r.StartsWith(userName, StringComparison.Ordinal)) return r;
            return "对方" + r;
        }

        // ------------------------------------------------------------ 话题边界

        private static readonly string[] TopicWords = new string[]
        {
            "python", "java", "c++", "c#", "代码", "编程", "算法", "sql", "数据库", "爬虫", "脚本",
            "报错", "bug", "翻译", "英语", "数学", "方程", "微积分", "物理", "化学", "历史", "政治",
            "新闻", "论文", "文案", "股票", "天气", "游戏攻略", "配置", "安装包", "教程"
        };

        private static readonly string[] RequestWords = new string[]
        {
            "帮我", "给我", "写一", "写个", "写段", "实现", "解释", "翻译", "计算", "算一下",
            "教我", "讲一下", "什么是", "怎么", "为什么", "推荐", "查一下", "搜一下"
        };

        /// <summary>明显是在问外部知识 / 要代码 / 要文案：直接挡掉，不送模型。</summary>
        public static bool IsOffTopicRequest(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.ToLowerInvariant();
            if (s.Contains("```") || s.Contains("import ") || s.Contains("def ") || s.Contains("print(")) return true;

            bool topic = false;
            for (int i = 0; i < TopicWords.Length; i++)
                if (s.Contains(TopicWords[i])) { topic = true; break; }

            bool request = false;
            for (int i = 0; i < RequestWords.Length; i++)
                if (s.Contains(RequestWords[i])) { request = true; break; }

            // 问自己/问桌宠是谁，不算外部话题
            if (s.Contains("你是谁") || s.Contains("你是不是") || s.Contains("你叫什么")) return false;
            if (topic && request) return true;
            // 强外部话题，只要没在讲自己的状态，就挡
            string[] strong = new string[] { "python", "代码", "编程", "算法", "sql", "爬虫", "翻译", "数学", "历史", "政治", "新闻" };
            bool strongTopic = false;
            for (int i = 0; i < strong.Length; i++)
                if (s.Contains(strong[i])) { strongTopic = true; break; }
            bool personal = s.Contains("我") && (s.Contains("累") || s.Contains("加班") || s.Contains("今天") || s.Contains("心情") || s.Contains("困") || s.Contains("烦"));
            return strongTopic && !personal;
        }

        /// <summary>挡掉话题后用的固定回答，仍然围绕对方。</summary>
        public static string OffTopicReply(ChatProfile p)
        {
            string user = SafeUserName(p == null ? "" : p.UserName);
            return "这个我不懂，我只想听你的事。" + user + "今天过得怎么样？";
        }

        /// <summary>模型偶尔还是会跑题/自称 AI：出口再兜一层，代码和外部答案一律换掉。</summary>
        public static string GuardReply(string reply, ChatProfile p)
        {
            if (string.IsNullOrEmpty(reply)) return OffTopicReply(p);
            string s = reply.Trim();
            if (s.Contains("```") || s.Contains("import ") || s.Contains("def ") || s.Contains("print(")
                || s.Contains("function ") || s.Contains("SELECT "))
                return OffTopicReply(p);

            string[] self = new string[] { "作为AI", "作为 AI", "人工智能", "语言模型", "大模型", "AI助手", "AI 助手", "机器人", "程序", "算法" };
            for (int i = 0; i < self.Length; i++)
                if (s.Contains(self[i])) return "我就是我呀。";

            int latin = 0;
            for (int i = 0; i < s.Length; i++)
                if ((s[i] >= 'a' && s[i] <= 'z') || (s[i] >= 'A' && s[i] <= 'Z')) latin++;
            if (s.Length > 0 && latin > s.Length * 0.35) return OffTopicReply(p);
            return s;
        }

        /// <summary>合并新旧记忆：同文去重，新的放后面，超过上限丢最旧的。</summary>
        public static List<ChatMemory> MergeMemories(IList<ChatMemory> old, string[] incoming, string time)
        {
            List<ChatMemory> list = new List<ChatMemory>();
            if (old != null)
                for (int i = 0; i < old.Count; i++)
                    if (old[i] != null && !string.IsNullOrEmpty(old[i].Text)) list.Add(old[i]);
            if (incoming != null)
            {
                for (int i = 0; i < incoming.Length; i++)
                {
                    string s = Clean(incoming[i], MaxMemoryChars);
                    if (s.Length < 3) continue;
                    bool dup = false;
                    for (int j = 0; j < list.Count; j++)
                        if (list[j].Text == s) { dup = true; break; }
                    if (!dup) list.Add(new ChatMemory(time, s));
                }
            }
            while (list.Count > MaxMemories) list.RemoveAt(0);
            return list;
        }
    }
}
