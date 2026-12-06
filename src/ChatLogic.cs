// 小小桌宠 · 对话纯逻辑（不碰 WPF、不碰网络、可单测）
// 只做四件事：拼人设、拼请求 JSON、解 SSE 增量、清理 R1 的思考段与长文本。
// 端口、进程、窗口都在别的文件里；这里任何函数都能在 src\tests 里直接断言。

using System;
using System.Collections.Generic;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class ChatTurn
    {
        public string Role;      // "user" / "assistant"
        public string Content;
        public ChatTurn(string role, string content) { Role = role; Content = content; }
    }

    internal static class ChatLogic
    {
        public const int MaxUserChars = 300;     // 输入框硬上限，防止一句话把上下文撑爆
        public const int MaxHistoryTurns = 8;    // 只带最近 8 轮，上下文小，多了反而乱
        // 活人感采样：温度压到 0.9，避免 1.0 以上开始胡言乱语；
        // Top-P / Top-K 保留口语词的多样性，频率惩罚压住车轱辘话。
        public const double ChatTemperature = 0.9;
        public const double ChatTopP = 0.9;
        public const int ChatTopK = 50;
        public const double ChatFrequencyPenalty = 0.3;
        public const int ChatMaxTokens = 480;          // 日常闲聊偏上限，给思考段留余量
        public const int ChatMaxTokensComplex = 768;   // 只有长问题/明确要解释时才临时放开

        // 出口禁用词：模型一旦吐出这些词，从这里直接截断，后面的内容不再显示。
        // 同时作为请求里的 stop 序列，让服务端尽早停下，少浪费生成时间。
        public static readonly string[] StopPhrases = new string[] {
            "我是模型", "我只是一个模型", "我只是模型", "我是一个模型", "作为一个模型", "作为模型",
            "语言模型", "大模型", "模型",
            "作为 AI 语言模型", "作为AI语言模型", "作为一个 AI 语言模型", "作为一个AI语言模型",
            "作为 AI 助手", "作为AI助手", "作为一个 AI", "作为一个AI",
            "我是人工智能", "我是一个人工智能", "我是 AI", "我是AI",
            "我是一个助手", "我是一个 AI 助手", "我是一个AI助手",
            "自动回复", "系统提示",
            "很高兴为您服务", "很高兴为你服务", "为您服务", "为你服务",
            "帮您解答", "为您解答", "帮到你", "帮到您",
            "请问还有什么可以帮您的吗", "请问还有什么可以帮你的吗",
            "需要注意的是", "综上所述", "总的来说", "总而言之", "由此可见", "值得一提的是"
        };
        // 用字符拼出标签，避免源码里出现像 XML 的字面量
        private static readonly string ThinkOpen = ((char)60) + "think" + ((char)62);
        private static readonly string ThinkClose = ((char)60) + "/think" + ((char)62);

        // ------------------------------------------------------------ 人设

        /// <summary>按好感档位生成人设（旧签名保留，默认名字与默认人设）。</summary>
        public static string SystemPrompt(int tier, double affection)
        {
            return ChatPersona.BuildSystemPrompt(new ChatProfile(), tier, affection, null);
        }

        /// <summary>带使用者设定的完整人设：名字、称呼、人设、长期记忆。</summary>
        public static string SystemPrompt(ChatProfile profile, int tier, double affection, IList<ChatMemory> memories)
        {
            return ChatPersona.BuildSystemPrompt(profile, tier, affection, memories);
        }

        /// <summary>带 L0 核心卡的完整人设。</summary>
        public static string SystemPrompt(ChatProfile profile, int tier, double affection, IList<ChatMemory> memories, string core)
        {
            return ChatPersona.BuildSystemPrompt(profile, tier, affection, memories, core);
        }

        /// <summary>L0 核心卡 + L1 缩略版 + L2 主题细节。</summary>
        public static string SystemPrompt(ChatProfile profile, int tier, double affection, IList<ChatMemory> memories,
                                           string core, string summary, string topicDetails)
        {
            return ChatPersona.BuildSystemPrompt(profile, tier, affection, memories, core, summary, topicDetails);
        }

        // ------------------------------------------------------------ 请求

        /// <summary>JSON 字符串转义（只处理必须转的字符，够用且快）。</summary>
        public static string Escape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>日常对话用：活人感采样参数，长度按问题复杂度临时放宽。</summary>
        public static string BuildRequestJson(string model, string system, ChatTurn[] history, string user, int maxTokens)
        {
            return BuildRequestJson(model, system, history, user, maxTokens, true,
                ChatTemperature, ChatTopP, ChatTopK, ChatFrequencyPenalty);
        }

        /// <summary>可指定流式与温度的版本；记忆提取用 stream=false / 低温度。</summary>
        public static string BuildRequestJson(string model, string system, ChatTurn[] history, string user,
                                              int maxTokens, bool stream, double temperature)
        {
            return BuildRequestJson(model, system, history, user, maxTokens, stream,
                temperature, ChatTopP, ChatTopK, ChatFrequencyPenalty);
        }

        /// <summary>完整版本：采样参数显式传入，记忆提取可以把频率惩罚降到 0，避免影响 JSON 结构。</summary>
        public static string BuildRequestJson(string model, string system, ChatTurn[] history, string user,
                                              int maxTokens, bool stream, double temperature,
                                              double topP, int topK, double frequencyPenalty)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append("{\"model\":\"").Append(Escape(model)).Append("\",\"stream\":").Append(stream ? "true" : "false").Append(',');
            // Qwen3.5 默认会先输出思考段；她说话要的是直接回应，不让思考段占掉气泡和时间。
            sb.Append("\"chat_template_kwargs\":{\"enable_thinking\":false},");
            sb.Append("\"temperature\":").Append(temperature.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"top_p\":").Append(topP.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"top_k\":").Append(topK).Append(',');
            sb.Append("\"frequency_penalty\":").Append(frequencyPenalty.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"max_tokens\":").Append(maxTokens).Append(',');
            if (stream)
            {
                // 聊天请求带上停止词；记忆提取走 stream=false，不加，避免把 JSON 截断。
                sb.Append("\"stop\":[");
                for (int i = 0; i < StopPhrases.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append('"').Append(Escape(StopPhrases[i])).Append('"');
                }
                sb.Append("],");
            }
            sb.Append("\"messages\":[");
            sb.Append("{\"role\":\"system\",\"content\":\"").Append(Escape(system)).Append("\"}");
            if (history != null)
            {
                for (int i = 0; i < history.Length; i++)
                {
                    ChatTurn t = history[i];
                    if (t == null || string.IsNullOrEmpty(t.Content)) continue;
                    sb.Append(",{\"role\":\"").Append(Escape(t.Role)).Append("\",\"content\":\"").Append(Escape(t.Content)).Append("\"}");
                }
            }
            sb.Append(",{\"role\":\"user\",\"content\":\"").Append(Escape(user)).Append("\"}");
            sb.Append("]}");
            return sb.ToString();
        }

        /// <summary>日常闲聊给 480 token；长问题或明确要解释时才放到 768，别让小模型一开口就写小作文。</summary>
        public static int ReplyTokenBudget(string user)
        {
            string s = (user ?? "").Trim();
            if (s.Length >= 80) return ChatMaxTokensComplex;
            string[] cues = new string[] {
                "为什么", "解释", "详细", "分析", "方案", "比较", "区别",
                "原理", "步骤", "代码", "帮我写", "总结", "建议", "原因"
            };
            for (int i = 0; i < cues.Length; i++)
                if (s.IndexOf(cues[i], StringComparison.Ordinal) >= 0) return ChatMaxTokensComplex;
            return ChatMaxTokens;
        }

        /// <summary>只留最近 max 轮，并把开头落单的 assistant 丢掉（历史必须从 user 开始才不别扭）。</summary>
        public static ChatTurn[] TrimHistory(ChatTurn[] all, int max)
        {
            if (all == null) return new ChatTurn[0];
            if (max < 0) max = 0;
            int n = all.Length;
            int start = n > max ? n - max : 0;
            while (start < n && all[start].Role == "assistant") start++;
            ChatTurn[] r = new ChatTurn[n - start];
            Array.Copy(all, start, r, 0, r.Length);
            return r;
        }

        // ------------------------------------------------------------ SSE

        public static bool IsDone(string line)
        {
            return line != null && line.IndexOf("[DONE]", StringComparison.Ordinal) >= 0;
        }

        /// <summary>从一行 SSE 里取增量文本；不是内容行就返回空串。</summary>
        public static string SseContent(string line)
        {
            if (string.IsNullOrEmpty(line)) return "";
            int d = line.IndexOf("\"delta\"", StringComparison.Ordinal);
            if (d < 0) return "";
            int c = line.IndexOf("\"content\"", d, StringComparison.Ordinal);
            if (c < 0) return "";
            int colon = line.IndexOf(':', c);
            if (colon < 0) return "";
            int p = colon + 1;
            while (p < line.Length && (line[p] == ' ' || line[p] == '\t')) p++;
            // "content":null 或非字符串（工具调用等）一律当没有内容。
            // 这里必须判断，不能直接找下一个引号——那会把后面的 "created" 字段读成正文。
            if (p >= line.Length || line[p] != '"') return "";
            return ReadJsonString(line, p);
        }

        /// <summary>从 start 处的双引号开始解析一个 JSON 字符串（支持 \n \uXXXX 等转义）。</summary>
        public static string ReadJsonString(string s, int startQuote)
        {
            StringBuilder sb = new StringBuilder();
            int i = startQuote + 1;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"') break;
                if (c == '\\' && i + 1 < s.Length)
                {
                    char e = s[i + 1];
                    i += 2;
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'u':
                            if (i + 4 <= s.Length)
                            {
                                int code;
                                if (int.TryParse(s.Substring(i, 4), System.Globalization.NumberStyles.HexNumber,
                                                 System.Globalization.CultureInfo.InvariantCulture, out code))
                                    sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else
                {
                    sb.Append(c);
                    i++;
                }
            }
            return sb.ToString();
        }

        /// <summary>错误体里取 message；取不到就返回空串。</summary>
        public static string ErrorMessage(string body)
        {
            if (string.IsNullOrEmpty(body)) return "";
            int m = body.IndexOf("\"message\"", StringComparison.Ordinal);
            if (m < 0) return "";
            int colon = body.IndexOf(':', m);
            if (colon < 0) return "";
            int q = body.IndexOf('"', colon + 1);
            if (q < 0) return "";
            return ReadJsonString(body, q);
        }

        /// <summary>非流式响应里取 choices[0].message.content；取不到返回空串。</summary>
        public static string ResponseContent(string body)
        {
            if (string.IsNullOrEmpty(body)) return "";
            int m = body.IndexOf("\"message\"", StringComparison.Ordinal);
            int from = m >= 0 ? m : 0;
            int c = body.IndexOf("\"content\"", from, StringComparison.Ordinal);
            if (c < 0) return "";
            int colon = body.IndexOf(':', c);
            if (colon < 0) return "";
            int p = colon + 1;
            while (p < body.Length && (body[p] == ' ' || body[p] == '\t')) p++;
            if (p >= body.Length || body[p] != '"') return "";
            return ReadJsonString(body, p);
        }

        // ------------------------------------------------------------ 文本整理

        /// <summary>命中禁用词就从出现处截断；忽略空格、大小写和零宽字符，兼容模型自己加空格。</summary>
        public static string CutAtStop(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string norm = StripForStopMatch(text);
            int hit = -1;
            for (int i = 0; i < StopPhrases.Length; i++)
            {
                string p = StripForStopMatch(StopPhrases[i]);
                if (p.Length == 0) continue;
                int at = norm.IndexOf(p, StringComparison.OrdinalIgnoreCase);
                if (at >= 0 && (hit < 0 || at < hit)) hit = at;
            }
            if (hit < 0) return text;

            int cut = OriginalStopIndex(text, hit);
            string s = text.Substring(0, cut).Trim();
            // 截断处前面常留一个逗号/冒号，顺手去掉，别让半句话挂在气泡里
            s = s.TrimEnd(' ', '\t', '\r', '\n', '，', '、', ',', '；', ';', '：', ':');
            return s.Trim();
        }

        private static bool IgnoreInStopMatch(char c)
        {
            return char.IsWhiteSpace(c) || c == '\u200B' || c == '\uFEFF';
        }

        private static string StripForStopMatch(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
                if (!IgnoreInStopMatch(s[i])) sb.Append(s[i]);
            return sb.ToString();
        }

        /// <summary>把去掉空白后的命中位置映射回原文位置。</summary>
        private static int OriginalStopIndex(string text, int normalizedIndex)
        {
            int n = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (IgnoreInStopMatch(text[i])) continue;
                if (n == normalizedIndex) return i;
                n++;
            }
            return text.Length;
        }

        /// <summary>去掉 R1 的 &lt;think&gt; 思考段（含未闭合的半截），只把最终回答留给用户看。</summary>
        public static string StripThink(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            while (true)
            {
                int a = s.IndexOf(ThinkOpen, StringComparison.OrdinalIgnoreCase);
                if (a < 0) break;
                int b = s.IndexOf(ThinkClose, a, StringComparison.OrdinalIgnoreCase);
                if (b < 0) { s = s.Substring(0, a); break; }     // 还在思考：先不显示
                s = s.Remove(a, b + ThinkClose.Length - a);
            }
            // --reasoning-budget 0 时模型会直接吐一个裸的结束标签，单独清掉
            s = s.Replace(ThinkClose, "").Replace(ThinkOpen, "");
            return s.Trim();
        }

        /// <summary>压成一句：合并空白、优先在句末标点截断，没有就硬截并补省略号。</summary>
        public static string Shorten(string text, int max)
        {
            text = CutAtStop(text);
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length <= max) return s;
            int cut = -1;
            for (int i = Math.Min(max, s.Length - 1); i >= max / 2; i--)
            {
                char c = s[i];
                if (c == '。' || c == '！' || c == '？')
                {
                    cut = i;
                    break;
                }
            }
            if (cut > 0) return s.Substring(0, cut + 1);
            // 没有句末标点就退一步找逗号，尽量别把半句切断得难看
            for (int i = Math.Min(max, s.Length - 1); i >= max / 2; i--)
            {
                char c = s[i];
                if (c == '，' || c == '、' || c == '~' || c == '…')
                {
                    cut = i;
                    break;
                }
            }
            if (cut > 0) return s.Substring(0, cut + 1);
            return s.Substring(0, max) + "…";
        }
    }
}
