// 小小桌宠 · 抖音私信出口规则（纯逻辑，可单元测试）
// 小鱼干和投喂是聊天里的梗，但连着出现在每条自动回复和分享感想里会显得复读。
// 这里做两层限制：对方没提时，最近已经讨过就压住；真要删时摘掉讨要的那一小句。

using System;
using System.Collections.Generic;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal static class DouyinReplyLogic
    {
        // 最近多少条自己发出的私信里出现过小鱼干/投喂，就先不再主动提。
        public const int TreatQuietMessages = 15;

        private static readonly string[] TreatWords = new string[]
        {
            "小鱼干", "鱼干", "投喂", "投食", "喂食", "压惊"
        };

        private static readonly string[] AskCues = new string[]
        {
            "要", "吃", "喂", "塞", "给", "讨", "赏", "加量", "扣", "收", "奖励",
            "压惊", "壮胆", "损失费", "一口", "求", "拿来", "交出来", "来条", "来块"
        };

        public static bool ContainsTreat(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < TreatWords.Length; i++)
                if (text.IndexOf(TreatWords[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>句子里有讨要/撒娇要投喂的意思；只是提到小鱼干不算。</summary>
        public static bool IsTreatRequest(string text)
        {
            if (!ContainsTreat(text)) return false;
            for (int i = 0; i < AskCues.Length; i++)
                if (text.IndexOf(AskCues[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>recentOutgoing 按时间顺序传（最新的在最后）；只看最后 window 条。</summary>
        public static bool RecentOutgoingHasTreat(IList<string> recentOutgoing, int window)
        {
            if (recentOutgoing == null || recentOutgoing.Count == 0) return false;
            if (window < 1) window = 1;
            int start = recentOutgoing.Count - window;
            if (start < 0) start = 0;
            for (int i = recentOutgoing.Count - 1; i >= start; i--)
                if (ContainsTreat(recentOutgoing[i])) return true;
            return false;
        }

        public static string SanitizeTreat(string reply, string incoming, IList<string> recentOutgoing, string fallback)
        {
            return SanitizeTreat(reply, incoming, RecentOutgoingHasTreat(recentOutgoing, TreatQuietMessages), fallback);
        }

        /// <summary>
        /// 抖音私信出口：对方没提小鱼干/投喂，而最近自己已经说过，就把这次讨要的句子摘掉；
        /// 摘完没话说就换一句普通兜底。对方主动提起时照常接。
        /// </summary>
        public static string SanitizeTreat(string reply, string incoming, bool recentHasTreat, string fallback)
        {
            string r = (reply ?? "").Trim();
            if (r.Length == 0) return r;
            if (ContainsTreat(incoming)) return r;
            if (!IsTreatRequest(r)) return r;
            if (!recentHasTreat) return r;
            string stripped = StripTreatSentences(r);
            if (stripped.Length < 4) return fallback ?? "";
            return stripped;
        }

        public static string StripTreatSentences(string reply)
        {
            string s = (reply ?? "").Trim();
            if (s.Length == 0) return "";
            List<string> sentences = SplitSentences(s);
            StringBuilder outSb = new StringBuilder();
            for (int i = 0; i < sentences.Count; i++)
            {
                string sentence = sentences[i];
                if (!IsTreatRequest(sentence))
                {
                    AppendSentence(outSb, sentence);
                    continue;
                }
                // 含讨要的句子只摘掉那几个分句，保留同句里其它正常内容。
                List<string> clauses = SplitClauses(sentence);
                StringBuilder keep = new StringBuilder();
                bool any = false;
                for (int k = 0; k < clauses.Count; k++)
                {
                    string c = clauses[k];
                    if (IsTreatRequest(c)) continue;
                    if (any) keep.Append('，');
                    keep.Append(c);
                    any = true;
                }
                string remain = keep.ToString().Trim();
                if (any && VisibleLength(remain) >= 3 && !ContainsTreat(remain))
                    AppendSentence(outSb, EnsureSentenceEnd(remain, sentence));
            }
            string result = Tidy(outSb.ToString());
            if (IsTreatRequest(result)) return "";
            return result;
        }

        private static List<string> SplitSentences(string s)
        {
            List<string> list = new List<string>();
            StringBuilder cur = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\r') continue;
                if (c == '\n')
                {
                    AddSentence(list, cur.ToString());
                    cur.Length = 0;
                    continue;
                }
                cur.Append(c);
                if (IsSentenceEnd(c))
                {
                    while (i + 1 < s.Length && (IsSentenceEnd(s[i + 1]) || s[i + 1] == '”' || s[i + 1] == '\"' || s[i + 1] == '》'))
                    {
                        i++;
                        cur.Append(s[i]);
                    }
                    AddSentence(list, cur.ToString());
                    cur.Length = 0;
                }
            }
            AddSentence(list, cur.ToString());
            return list;
        }

        private static void AddSentence(List<string> list, string s)
        {
            string one = (s ?? "").Trim();
            if (one.Length > 0) list.Add(one);
        }

        private static bool IsSentenceEnd(char c)
        {
            return c == '。' || c == '！' || c == '？' || c == '!' || c == '?' || c == '…' || c == '～' || c == '~';
        }

        private static List<string> SplitClauses(string sentence)
        {
            List<string> list = new List<string>();
            string body = sentence.Trim();
            StringBuilder cur = new StringBuilder();
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (c == '，' || c == ',' || c == '；' || c == ';' || c == '：' || c == ':')
                {
                    string one = cur.ToString().Trim();
                    if (one.Length > 0) list.Add(one);
                    cur.Length = 0;
                    continue;
                }
                cur.Append(c);
            }
            string tail = cur.ToString().Trim();
            if (tail.Length > 0) list.Add(tail);
            return list;
        }

        private static string EnsureSentenceEnd(string remain, string original)
        {
            string r = (remain ?? "").Trim();
            if (r.Length == 0) return "";
            char last = r[r.Length - 1];
            if (IsSentenceEnd(last)) return r;
            char end = '。';
            string o = (original ?? "").TrimEnd();
            if (o.Length > 0)
            {
                char oc = o[o.Length - 1];
                if (oc == '”' || oc == '\"' || oc == '》') oc = o.Length > 1 ? o[o.Length - 2] : '。';
                if (IsSentenceEnd(oc)) end = oc;
            }
            if ((end == '？' || end == '?') && !LooksQuestion(r)) end = '。';
            return r + end;
        }

        private static bool LooksQuestion(string s)
        {
            string[] words = new string[] { "吗", "呢", "嘛", "么", "？", "?", "怎么", "为什么", "哪", "谁", "什么", "几", "多少", "是不是", "能不能", "要不要", "可不可以", "行不行", "好不好" };
            for (int i = 0; i < words.Length; i++)
                if (s.IndexOf(words[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static void AppendSentence(StringBuilder sb, string sentence)
        {
            string one = (sentence ?? "").Trim();
            if (one.Length == 0) return;
            sb.Append(one);
        }

        private static int VisibleLength(string s)
        {
            int n = 0;
            for (int i = 0; i < (s ?? "").Length; i++)
                if (char.IsLetterOrDigit(s[i])) n++;
            return n;
        }

        private static string Tidy(string s)
        {
            string r = (s ?? "").Trim();
            while (r.Length > 0 && (r[0] == '，' || r[0] == ',' || r[0] == '。' || r[0] == '；' || r[0] == ' '))
                r = r.Substring(1).TrimStart();
            r = r.Replace("，，", "，").Replace("，,", "，").Replace("，。", "。")
                .Replace("，！", "！").Replace("，？", "？").Replace("，…", "…");
            while (r.IndexOf("  ", StringComparison.Ordinal) >= 0)
                r = r.Replace("  ", " ");
            return r.Trim();
        }
    }
}