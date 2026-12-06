// 小小桌宠 · 反问与问答学习（纯逻辑，不碰 WPF / 网络，可单测）
// 她遇到不懂的词、陌生的事或不知道怎么接时，先问一句；用户回答后由 AskLearning 落盘。

using System;

namespace XiaoxiaoZhuochong
{
    internal static class AskLogic
    {
        // 模型被要求在提问时把标记放在最前面；这里也兼容几种常见写法。
        private static readonly string[] Markers = new string[]
        {
            "【问】", "[问]", "（问）", "(问)", "问：", "问:"
        };

        private static readonly string[] UncertainWords = new string[]
        {
            "不懂", "听不懂", "不明白", "没听懂", "没听明白", "不清楚", "没概念", "不知道",
            "没懂", "不太懂", "没反应过来", "不知道怎么回", "不知道怎么说",
            "想不出来", "没想好", "没明白"
        };

        private static readonly string[] CuriosityWords = new string[]
        {
            "你说的", "你刚才说", "你刚说", "这个词", "这句话", "什么是", "是什么",
            "啥意思", "什么意思", "指的是什么", "指的是啥", "能讲讲", "给我讲讲", "教教我"
        };

        public static bool HasMarker(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < Markers.Length; i++)
                if (text.IndexOf(Markers[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>找最早出现的标记，返回标记在原文里的位置和长度；没有返回 -1。</summary>
        private static int FindMarker(string text, out int length)
        {
            length = 0;
            if (string.IsNullOrEmpty(text)) return -1;
            int best = -1;
            for (int i = 0; i < Markers.Length; i++)
            {
                int p = text.IndexOf(Markers[i], StringComparison.Ordinal);
                if (p >= 0 && (best < 0 || p < best))
                {
                    best = p;
                    length = Markers[i].Length;
                }
            }
            return best;
        }

        /// <summary>去掉标记；模型有时把「【问】」放在前半句后面，也一并清掉。</summary>
        public static string StripMarker(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            for (int i = 0; i < Markers.Length; i++)
                s = s.Replace(Markers[i], "");
            return s.Trim();
        }

        private static bool ContainsAny(string text, string[] words)
        {
            if (string.IsNullOrEmpty(text) || words == null) return false;
            for (int i = 0; i < words.Length; i++)
                if (text.IndexOf(words[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>是不是一个“没懂/没概念”的问句；普通的“你今天怎么样？”不算。</summary>
        public static bool IsAskReply(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (HasMarker(text)) return true;
            string s = text.Trim();
            if (s.IndexOf('?') < 0 && s.IndexOf('？') < 0) return false;
            // 这是“把话拉回你”的挡话题回答，不是在追问陌生知识。
            if (s.IndexOf("我只想听你的事", StringComparison.Ordinal) >= 0) return false;
            return ContainsAny(s, UncertainWords) || ContainsAny(s, CuriosityWords);
        }

        /// <summary>从一段话里挑出真正带问号的那一句；没有问号时退回第一句。</summary>
        private static string QuestionSentence(string text, bool preferLast)
        {
            string s = (text ?? "").Trim();
            if (s.Length == 0) return "";
            int q = -1;
            if (preferLast)
            {
                for (int i = s.Length - 1; i >= 0; i--)
                    if (s[i] == '?' || s[i] == '？') { q = i; break; }
            }
            else
            {
                for (int i = 0; i < s.Length; i++)
                    if (s[i] == '?' || s[i] == '？') { q = i; break; }
            }
            if (q >= 0)
            {
                int start = 0;
                for (int i = q - 1; i >= 0; i--)
                    if (s[i] == '。' || s[i] == '！' || s[i] == '?' || s[i] == '？' || s[i] == '!')
                    {
                        start = i + 1;
                        break;
                    }
                string one = s.Substring(start, q - start + 1).Trim();
                if (one.Length >= 3) return one;
            }
            for (int i = 0; i < s.Length; i++)
                if (s[i] == '。' || s[i] == '！' || s[i] == '!' || s[i] == '?' || s[i] == '？')
                    return s.Substring(0, i + 1).Trim();
            return s;
        }

        /// <summary>从模型回复里取出要问的那句；不是提问返回空。</summary>
        public static string ExtractQuestion(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int markerLength;
            int markerAt = FindMarker(text, out markerLength);
            bool marked = markerAt >= 0;
            if (!marked && !IsAskReply(text)) return "";

            string s;
            if (marked)
            {
                // 标记后面的那半句才是真正的问题；标记前多半是“害/啊这/这个词听着怪怪的”。
                s = text.Substring(markerAt + markerLength).Trim();
                if (s.Length == 0) s = StripMarker(text);
                s = QuestionSentence(s, false);
            }
            else
            {
                // 没有标记时，真正的请求通常在最后一句；前面那句“我怎么听不懂”只是语气。
                s = QuestionSentence(text.Trim(), true);
            }

            s = ChatPersona.Clean(s, 80);
            if (s.Length < 3) return "";
            if (!s.EndsWith("?", StringComparison.Ordinal) && !s.EndsWith("？", StringComparison.Ordinal))
                s += "？";
            return s;
        }

        /// <summary>显示用：保留标记前的语气词，只接真正的那句问题，丢掉后面的碎碎念。</summary>
        public static string QuestionDisplay(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int markerLength;
            int markerAt = FindMarker(text, out markerLength);
            if (markerAt < 0) return text.Trim();
            string before = text.Substring(0, markerAt).Trim();
            string q = ExtractQuestion(text);
            if (q.Length == 0) q = StripMarker(text);
            if (before.Length == 0) return q;
            return before + q;
        }

        /// <summary>用户的这句话能不能当成刚才那个问题的回答来学；敷衍/拒绝/反问不算。</summary>
        public static bool IsUsableAnswer(string answer)
        {
            string s = ChatPersona.Clean(answer, 300);
            if (s.Length == 0) return false;
            if (s.Length == 1)
            {
                char c = s[0];
                return c == '是' || c == '对' || c == '不' || c == '没' || c == '有' || c == '好';
            }

            string[] refuse = new string[]
            {
                "不知道", "我不知道", "不清楚", "我也不清楚", "没什么", "算了", "随便",
                "不想说", "不告诉你", "你猜", "忘了", "我忘了", "没空", "别问",
                "不记得", "懒得说", "无语", "不聊这个"
            };
            for (int i = 0; i < refuse.Length; i++)
            {
                if (s == refuse[i]) return false;
                if (s.StartsWith(refuse[i] + "，", StringComparison.Ordinal)
                    || s.StartsWith(refuse[i] + "。", StringComparison.Ordinal)
                    || s.StartsWith(refuse[i] + " ", StringComparison.Ordinal)) return false;
            }

            // 用户把问题原样反问回来，不是回答，别当成知识记。
            if ((s.EndsWith("?", StringComparison.Ordinal) || s.EndsWith("？", StringComparison.Ordinal))
                && (s.StartsWith("你", StringComparison.Ordinal)
                    || s.Contains("为什么")
                    || s.Contains("怎么")
                    || s.Contains("关你")))
                return false;
            return true;
        }

        private static readonly string[] PersonalStateWords = new string[]
        {
            "加班", "好累", "累死", "心情", "困", "烦", "上班", "下班", "睡觉", "吃饭", "在忙"
        };

        private static readonly string[] ExplainStarts = new string[]
        {
            "就是", "是指", "指的是", "意思是", "因为", "比如", "例如", "可以", "能", "会",
            "用来", "用于", "先", "要", "需要", "简单说", "说白了", "相当于"
        };

        private static readonly string[] StopGrams = new string[]
        {
            "什么", "怎么", "这个", "那个", "一个", "一下", "意思", "是什", "么意", "为什",
            "可以", "能不", "不能", "的话", "自己", "给我", "讲讲", "说的", "刚才", "今天"
        };

        private static bool IsYesNoQuestion(string question)
        {
            string q = question ?? "";
            string[] marks = new string[]
            {
                "是不是", "有没有", "对不对", "能不能", "会不会", "要不要", "可不可以", "是否", "算不算"
            };
            for (int i = 0; i < marks.Length; i++)
                if (q.IndexOf(marks[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static bool IsShortYesNo(string answer)
        {
            string a = (answer ?? "").Trim();
            string[] words = new string[]
            {
                "是", "对", "不是", "不对", "没有", "有", "可以", "不行", "好", "不好", "能", "不能", "会", "不会"
            };
            for (int i = 0; i < words.Length; i++)
                if (a == words[i]) return true;
            return false;
        }

        private static bool HasMeaningfulOverlap(string question, string answer)
        {
            string q = (question ?? "").ToLowerInvariant();
            string a = (answer ?? "").ToLowerInvariant();
            if (q.Length < 2 || a.Length < 2) return false;

            // 英文/数字按词比，避免把 agent 里的 a 当成命中。
            int i = 0;
            while (i < q.Length)
            {
                while (i < q.Length && !char.IsLetterOrDigit(q[i])) i++;
                int start = i;
                while (i < q.Length && char.IsLetterOrDigit(q[i])) i++;
                if (i - start >= 2)
                {
                    string token = q.Substring(start, i - start);
                    if (a.IndexOf(token, StringComparison.Ordinal) >= 0) return true;
                }
            }

            // 中文用二元组；去掉“什么/怎么/这个”等高频虚词，防止假命中。
            for (int k = 0; k + 1 < q.Length; k++)
            {
                char c1 = q[k];
                char c2 = q[k + 1];
                if (!IsCjk(c1) || !IsCjk(c2)) continue;
                string gram = q.Substring(k, 2);
                bool stop = false;
                for (int s = 0; s < StopGrams.Length; s++)
                    if (gram == StopGrams[s]) { stop = true; break; }
                if (!stop && a.IndexOf(gram, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static bool IsCjk(char c)
        {
            return c >= '\u4e00' && c <= '\u9fff';
        }

        private static bool IsPersonalState(string answer)
        {
            string a = answer ?? "";
            for (int i = 0; i < PersonalStateWords.Length; i++)
                if (a.IndexOf(PersonalStateWords[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>
        /// 用户这句话是不是真的在回答刚才的问题。
        /// 只接得上话题、有解释意味或本身是明确的“是/不是”才算；
        /// 答非所问、开始讲自己今天怎么累，不写进长期记忆。
        /// </summary>
        public static bool LooksLikeAnswer(string question, string topic, string answer)
        {
            string a = ChatPersona.Clean(answer, 300);
            if (!IsUsableAnswer(a)) return false;
            if (a.Length <= 2)
                return IsShortYesNo(a) && IsYesNoQuestion(question);

            bool overlap = HasMeaningfulOverlap((question ?? "") + " " + (topic ?? ""), a);
            if (overlap) return true;

            for (int i = 0; i < ExplainStarts.Length; i++)
                if (a.StartsWith(ExplainStarts[i], StringComparison.Ordinal)) return true;

            // 没有共同词，又是在说自己的近况：多半是换了话题，不算回答。
            if (IsPersonalState(a)) return false;

            // 足够长的解释性回答，允许没有原词命中；短句必须有关联或解释开头。
            return a.Length >= 6;
        }

        /// <summary>把一次问答压成一条能进长期记忆的事实，正文不超过 max 字。</summary>
        public static string BuildFact(string question, string answer, int max)
        {
            string q = ChatPersona.Clean(question, 30);
            string a = ChatPersona.Clean(answer, 90);
            if (q.Length < 2 || a.Length < 1) return "";
            string fact = "对方回答过「" + q + "」：" + a;
            if (max > 0 && fact.Length > max) fact = fact.Substring(0, max);
            return fact;
        }

        /// <summary>本轮临时注入的“刚学会”提示，不写进长期记忆。</summary>
        public static string BuildContext(string question, string answer)
        {
            string q = ChatPersona.Clean(question, 60);
            string a = ChatPersona.Clean(answer, 120);
            if (q.Length == 0 || a.Length == 0) return "";
            return "【刚刚学会】你刚才问过：「" + q + "」。对方的回答是：「" + a
                + "」。这是你新学到的，别再装不懂，也不要重复问；合适的时候自然用上。";
        }
    }
}
