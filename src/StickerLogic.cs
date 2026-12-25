// 小小桌宠 · 聊天表情包：目录、标签解析、指令识别和心情匹配
// 只用纯文本逻辑，测试和自更新生成代码都可以直接调用。

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XiaoxiaoZhuochong
{
    internal static class StickerLogic
    {
        public sealed class StickerDef
        {
            public readonly string Name;
            public readonly string Label;
            public StickerDef(string name, string label) { Name = name; Label = label; }
        }

        private sealed class Alias
        {
            public readonly string Word;
            public readonly string Name;
            public Alias(string word, string name) { Word = word; Name = name; }
        }

        private static readonly StickerDef[] All = new StickerDef[]
        {
            new StickerDef("happy", "开心"),
            new StickerDef("love", "喜欢"),
            new StickerDef("shy", "害羞"),
            new StickerDef("sad", "委屈"),
            new StickerDef("angry", "生气"),
            new StickerDef("cheer", "加油"),
            new StickerDef("sleepy", "困困"),
            new StickerDef("curious", "疑问"),
            new StickerDef("hug", "抱抱")
        };

        private static readonly Alias[] Aliases = BuildAliases();

        private static Alias[] BuildAliases()
        {
            List<Alias> list = new List<Alias>();
            AddAliases(list, "happy", "开心", "高兴", "快乐", "笑嘻嘻", "笑", "哈哈", "兴奋", "开心点");
            AddAliases(list, "love", "喜欢", "心动", "爱你", "爱心", "比心", "花痴", "爱你哟");
            AddAliases(list, "shy", "害羞", "脸红", "不好意思", "羞涩", "娇羞");
            AddAliases(list, "sad", "委屈", "难过", "伤心", "哭哭", "想哭", "哭了", "可怜", "呜呜", "失落", "难受");
            AddAliases(list, "angry", "生气", "气呼呼", "气鼓鼓", "愤怒", "恼火", "火大", "哼");
            AddAliases(list, "cheer", "加油", "打气", "鼓励", "冲鸭", "努力", "振作");
            AddAliases(list, "sleepy", "困困", "睡觉", "晚安", "打哈欠", "想睡", "好困", "困了", "疲惫");
            AddAliases(list, "curious", "疑问", "好奇", "问号", "疑惑", "不懂", "纳闷");
            AddAliases(list, "hug", "抱抱", "拥抱", "贴贴", "求抱", "抱一下", "贴贴抱抱");
            list.Sort(delegate (Alias a, Alias b) { return b.Word.Length.CompareTo(a.Word.Length); });
            return list.ToArray();
        }

        private static void AddAliases(List<Alias> list, string name, params string[] words)
        {
            for (int i = 0; i < words.Length; i++) list.Add(new Alias(words[i], name));
        }

        private static readonly Regex TagRegex = new Regex(
            @"[\[【（(]\s*(?:表情包?|贴纸|sticker|emoji)\s*[:：]\s*([^\]】）)\r\n]{1,12}?)\s*[\]】）)]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static StickerDef[] Catalog { get { return (StickerDef[])All.Clone(); } }

        public static string[] ValidNames()
        {
            string[] names = new string[All.Length];
            for (int i = 0; i < All.Length; i++) names[i] = All[i].Name;
            return names;
        }

        public static bool IsValid(string name)
        {
            return NormalizeName(name).Length > 0;
        }

        public static string LabelOf(string name)
        {
            string n = NormalizeName(name);
            for (int i = 0; i < All.Length; i++)
                if (All[i].Name == n) return All[i].Label;
            return "";
        }

        /// <summary>把英文名、中文名或常见说法统一成表情包的英文文件名；认不出返回空字符串。</summary>
        public static string NormalizeName(string raw)
        {
            string s = (raw ?? "").Trim().Trim('[', ']', '【', '】', '(', ')', '（', '）', '"', '\'', '“', '”').Trim();
            if (s.Length == 0) return "";
            string lower = s.ToLowerInvariant();
            for (int i = 0; i < All.Length; i++)
                if (All[i].Name == lower || All[i].Label == s) return All[i].Name;
            for (int i = 0; i < Aliases.Length; i++)
                if (string.Equals(Aliases[i].Word, s, StringComparison.OrdinalIgnoreCase)) return Aliases[i].Name;
            for (int i = 0; i < Aliases.Length; i++)
                if (Aliases[i].Word.Length >= 2 && s.IndexOf(Aliases[i].Word, StringComparison.OrdinalIgnoreCase) >= 0)
                    return Aliases[i].Name;
            return "";
        }

        /// <summary>在模型回复里找 [表情:开心] 这类标记，去掉标记后返回干净正文，并向 sticker 输出英文名。</summary>
        public static string ExtractStickerTag(string reply, out string cleanText)
        {
            string raw = reply ?? "";
            string found = "";
            string cleaned = TagRegex.Replace(raw, delegate (Match m)
            {
                if (found.Length == 0) found = NormalizeName(m.Groups[1].Value);
                return "";
            });
            cleanText = CleanText(cleaned);
            return found;
        }

        public static string StripTags(string reply)
        {
            string clean;
            ExtractStickerTag(reply, out clean);
            return clean;
        }

        private static string CleanText(string raw)
        {
            string s = (raw ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            s = Regex.Replace(s, @"[ \t]{2,}", " ");
            s = Regex.Replace(s, @"\s+([，。！？、；：,.!?])", "$1");
            return s.Trim();
        }

        /// <summary>判断这句话是不是在要表情包，比如「发个表情包」「来张你的表情包」「斗图吗」。</summary>
        public static bool IsStickerRequest(string input)
        {
            string s = (input ?? "").Trim();
            if (s.Length == 0 || s.Length > 24) return false;
            if (s.IndexOf("什么", StringComparison.Ordinal) >= 0
                || s.IndexOf("怎么", StringComparison.Ordinal) >= 0
                || s.IndexOf("为什么", StringComparison.Ordinal) >= 0
                || s.IndexOf("啥", StringComparison.Ordinal) >= 0) return false;
            if (s.IndexOf("斗图", StringComparison.Ordinal) >= 0) return true;
            bool hasSticker = s.IndexOf("表情包", StringComparison.Ordinal) >= 0
                || s.IndexOf("表情", StringComparison.Ordinal) >= 0
                || s.IndexOf("贴纸", StringComparison.Ordinal) >= 0;
            if (!hasSticker) return false;
            string[] verbs = new string[] { "发", "来", "整", "给", "要", "换", "看", "求", "甩", "丢", "再来" };
            for (int i = 0; i < verbs.Length; i++)
                if (s.IndexOf(verbs[i], StringComparison.Ordinal) >= 0) return true;
            return s.EndsWith("表情包", StringComparison.Ordinal) || s.EndsWith("表情", StringComparison.Ordinal);
        }

        /// <summary>用户要表情包时挑一张：句子里点了哪种情绪就发哪种，没点就随机，尽量不和上一张重复。</summary>
        public static string PickForRequest(string text, string lastSticker, Random rnd)
        {
            string s = text ?? "";
            for (int i = 0; i < Aliases.Length; i++)
            {
                if (Aliases[i].Word.Length < 2) continue;
                if (s.IndexOf(Aliases[i].Word, StringComparison.OrdinalIgnoreCase) >= 0)
                    return Aliases[i].Name;
            }
            string last = NormalizeName(lastSticker);
            Random r = rnd ?? new Random();
            string pick = All[r.Next(All.Length)].Name;
            for (int i = 0; i < 4 && pick == last && All.Length > 1; i++)
                pick = All[r.Next(All.Length)].Name;
            return pick;
        }

        /// <summary>模型回复里没有写标记时，只从很明显的话里补一张，避免每句话都跟表情包。</summary>
        public static string GuessForReply(string reply)
        {
            string s = reply ?? "";
            if (s.Length == 0 || s.Length > 160) return "";
            if (s.IndexOf("抱抱", StringComparison.Ordinal) >= 0
                || s.IndexOf("贴贴", StringComparison.Ordinal) >= 0
                || s.IndexOf("摸摸头", StringComparison.Ordinal) >= 0) return "hug";
            if (s.IndexOf("晚安", StringComparison.Ordinal) >= 0
                || s.IndexOf("早点睡", StringComparison.Ordinal) >= 0) return "sleepy";
            if (s.IndexOf("加油", StringComparison.Ordinal) >= 0
                || s.IndexOf("别放弃", StringComparison.Ordinal) >= 0) return "cheer";
            if (s.IndexOf("呜呜", StringComparison.Ordinal) >= 0
                || s.IndexOf("委屈", StringComparison.Ordinal) >= 0) return "sad";
            if (s.IndexOf("嘿嘿", StringComparison.Ordinal) >= 0
                || s.IndexOf("嘻嘻", StringComparison.Ordinal) >= 0) return "happy";
            return "";
        }

        public sealed class DouyinStickerPlan
        {
            public string Sticker = "";
            public string CleanReply = "";
            public bool StickerOnly = false;
            public bool Proactive = false;
        }

        public const double DouyinProactiveChance = 0.4;
        public const int DouyinMinTurnsBetween = 2;
        public const int DouyinCooldownSeconds = 45;

        /// <summary>抖音闲聊时按对方的话和回复语气猜一张，比本地回复的触发词宽一点。</summary>
        public static string GuessForDouyin(string incoming, string reply)
        {
            string g = GuessForReply(reply);
            if (g.Length > 0) return g;
            string s = ((incoming ?? "") + " " + (reply ?? "")).Trim();
            if (s.Length == 0) return "";
            if (s.IndexOf("想你", StringComparison.Ordinal) >= 0
                || s.IndexOf("爱你", StringComparison.Ordinal) >= 0
                || s.IndexOf("喜欢你", StringComparison.Ordinal) >= 0) return "love";
            if (s.IndexOf("生气", StringComparison.Ordinal) >= 0
                || s.IndexOf("气死", StringComparison.Ordinal) >= 0
                || s.IndexOf("烦死", StringComparison.Ordinal) >= 0) return "angry";
            if (s.IndexOf("害羞", StringComparison.Ordinal) >= 0
                || s.IndexOf("脸红", StringComparison.Ordinal) >= 0) return "shy";
            if (s.IndexOf("抱抱", StringComparison.Ordinal) >= 0
                || s.IndexOf("贴贴", StringComparison.Ordinal) >= 0) return "hug";
            if (s.IndexOf("晚安", StringComparison.Ordinal) >= 0
                || s.IndexOf("去睡", StringComparison.Ordinal) >= 0
                || s.IndexOf("好困", StringComparison.Ordinal) >= 0) return "sleepy";
            if (s.IndexOf("哈哈", StringComparison.Ordinal) >= 0
                || s.IndexOf("开心", StringComparison.Ordinal) >= 0
                || s.IndexOf("高兴", StringComparison.Ordinal) >= 0) return "happy";
            if (s.IndexOf("加油", StringComparison.Ordinal) >= 0
                || s.IndexOf("别难过", StringComparison.Ordinal) >= 0
                || s.IndexOf("别放弃", StringComparison.Ordinal) >= 0) return "cheer";
            if (s.IndexOf("委屈", StringComparison.Ordinal) >= 0
                || s.IndexOf("呜呜", StringComparison.Ordinal) >= 0
                || s.IndexOf("难过", StringComparison.Ordinal) >= 0) return "sad";
            if (s.IndexOf("疑问", StringComparison.Ordinal) >= 0
                || s.IndexOf("好奇", StringComparison.Ordinal) >= 0
                || s.IndexOf("怎么回事", StringComparison.Ordinal) >= 0) return "curious";
            return "";
        }

        private static string AvoidRepeat(string pick, string last, Random rnd)
        {
            string p = NormalizeName(pick);
            string l = NormalizeName(last);
            if (p.Length == 0 || p != l || All.Length < 2) return p;
            Random r = rnd ?? new Random();
            int idx = 0;
            for (int i = 0; i < All.Length; i++)
                if (All[i].Name == p) { idx = i; break; }
            int offset = 1 + r.Next(All.Length - 1);
            return All[(idx + offset) % All.Length].Name;
        }

        /// <summary>
        /// 抖音私信的发图计划：先摘掉回复里的 [表情:…] 标记；对方明确要表情包就只发图；
        /// 平时优先用标记 / 自更新扩展 / 语气明显的话，否则按概率主动挑一张，并限制冷却和连续条数。
        /// </summary>
        public static DouyinStickerPlan PlanDouyinReply(string incoming, string reply, string lastSticker,
            int turnsSinceSticker, double secondsSinceSticker, double roll, string generatedPick, Random rnd)
        {
            DouyinStickerPlan plan = new DouyinStickerPlan();
            string clean;
            string tag = ExtractStickerTag(reply ?? "", out clean);
            plan.CleanReply = clean;
            string inText = (incoming ?? "").Trim();
            if (IsStickerRequest(inText))
            {
                plan.Sticker = PickForRequest(inText, lastSticker, rnd);
                plan.CleanReply = "";
                plan.StickerOnly = true;
                plan.Proactive = false;
                return plan;
            }
            string pick = tag;
            if (pick.Length == 0) pick = NormalizeName(generatedPick);
            bool explicitPick = pick.Length > 0;
            if (pick.Length == 0) pick = GuessForDouyin(inText, clean);
            bool cue = pick.Length > 0;
            bool cooldownOk = turnsSinceSticker >= DouyinMinTurnsBetween
                && (secondsSinceSticker >= DouyinCooldownSeconds || secondsSinceSticker < 0);
            if (cue)
            {
                if (!cooldownOk) return plan;
                plan.Sticker = AvoidRepeat(pick, lastSticker, rnd);
                plan.Proactive = !explicitPick;
                return plan;
            }
            if (cooldownOk && roll < DouyinProactiveChance)
            {
                plan.Sticker = AvoidRepeat(PickForRequest("", lastSticker, rnd), lastSticker, rnd);
                plan.Proactive = true;
            }
            return plan;
        }

        /// <summary>运行时从资源包取表情图片的相对路径。</summary>
        public static string ResourcePath(string name)
        {
            string n = NormalizeName(name);
            return n.Length == 0 ? "" : "stickers/" + n + ".png";
        }

        public static string BuildPromptHint()
        {
            return "【表情包】想配一张表情包时，在回复最后加 [表情:开心] 这样的标记，可选：开心、喜欢、害羞、委屈、生气、加油、困困、疑问、抱抱。一次最多一个，不用每句都发；不想发就别写，也不要用别的格式写。";
        }

        public static string NamesHint()
        {
            return "happy=开心，love=喜欢，shy=害羞，sad=委屈，angry=生气，cheer=加油，sleepy=困困，curious=疑问，hug=抱抱";
        }
    }
}