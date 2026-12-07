// 小小桌宠 · 对话自检
// 模型先生成一版草稿，再由同一只本地模型按「人设 + 真人说话」审一遍：
// 合格就原样保留；不合格只返回改写后的最终消息，不把审稿过程发出去。
// 这里只负责网络调用，纯规则在 ChatLogic 里，方便单测。

using System;
using System.IO;
using System.Net;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class ChatSelfCheckResult
    {
        public string Text = "";
        public bool Checked;
        public bool Changed;
        public string Note = "";
    }

    internal static class ChatSelfCheck
    {
        /// <summary>
        /// 审一遍草稿。任何异常都退回已经过规则兜底的草稿，不能让自检本身把回复弄丢。
        /// 调用方应在后台线程调用；9B 模型一次改写通常要几秒。
        /// </summary>
        public static ChatSelfCheckResult Review(string draft, string userText, ChatProfile profile,
                                                 string scene, string context, int maxChars)
        {
            ChatSelfCheckResult result = new ChatSelfCheckResult();
            result.Text = (draft ?? "").Trim();
            if (result.Text.Length == 0)
            {
                result.Note = "empty";
                return result;
            }
            if (maxChars < 1) maxChars = 1;

            // 先用确定性规则挡掉最硬的自称助手、客服腔、代码和链接。
            string guarded = ChatPersona.GuardReply(result.Text, profile);
            bool ruleChanged = !Same(guarded, result.Text);
            if (ruleChanged)
            {
                result.Text = guarded;
                result.Changed = true;
                result.Note = "rule";
            }

            // 模型没起来时不额外等；规则兜底已经是可发状态。
            if (!AiEngine.Running)
            {
                result.Note = Append(result.Note, "model-off");
                return result;
            }

            try
            {
                bool hard = ChatLogic.SelfCheckNeedsRewrite(draft);
                bool sceneVideo = !string.IsNullOrEmpty(scene)
                    && (scene.Contains("抖音") || scene.Contains("分享"));
                bool videoEcho = sceneVideo && ChatLogic.SelfCheckIsVideoEcho(result.Text);
                bool forceRewrite = ruleChanged || hard || videoEcho;
                int verdict = -1;

                // 规则已经命中，或明显是“复述视频 + 我记住了”时，不再多问一遍 PASS/FAIL，直接改写。
                if (!forceRewrite)
                {
                    // 第一遍只判定 PASS / FAIL；合格就原样保留，避免模型顺手润色。
                    string verdictSystem = ChatLogic.SelfCheckBuildVerdictSystem(profile, scene);
                    string verdictPrompt = ChatLogic.SelfCheckBuildVerdictUser(result.Text, userText, context);
                    string verdictJson = ChatLogic.BuildRequestJson("local", verdictSystem, new ChatTurn[0],
                        verdictPrompt, 12, false, 0.0);
                    string verdictRaw = CallModel(verdictJson);
                    verdict = ChatLogic.SelfCheckParseVerdict(
                        ChatLogic.StripThink(ChatLogic.ResponseContent(verdictRaw)));
                    Log("scene=" + scene + " verdict=" + verdict + " hard=" + hard);
                }
                else
                {
                    Log("scene=" + scene + " force-rewrite rule=" + ruleChanged
                        + " hard=" + hard + " videoEcho=" + videoEcho);
                }

                if (!forceRewrite && verdict == 1)
                {
                    result.Checked = true;
                    result.Note = Append(result.Note, "pass");
                    Log("scene=" + scene + " result=pass changed=" + result.Changed);
                    return result;
                }
                // 判定没看懂、又没有硬伤：宁可保留原草稿，不要凭空二次改写。
                if (!forceRewrite && verdict < 0)
                {
                    result.Checked = true;
                    result.Note = Append(result.Note, "verdict-unknown");
                    Log("scene=" + scene + " result=keep-unknown");
                    return result;
                }

                // 第二遍才改写；只接受一条可直接发出去的消息。
                // 规则命中时用原始草稿改写，避免只留下“我就是我呀。”这类通用兜底。
                string rewriteDraft = forceRewrite ? (draft ?? "").Trim() : result.Text;
                string system = ChatLogic.SelfCheckBuildSystem(profile, scene, maxChars);
                string prompt = ChatLogic.SelfCheckBuildUserPrompt(rewriteDraft, userText, context);
                string json = ChatLogic.BuildRequestJson("local", system, new ChatTurn[0], prompt,
                    240, false, 0.0);
                string raw = CallModel(json);
                string content = ChatLogic.StripThink(ChatLogic.ResponseContent(raw));
                string cleaned = ChatLogic.SelfCheckCleanOutput(content);

                // 改写时模型改口说 PASS：保留规则兜底后的草稿。
                if (ChatLogic.SelfCheckIsPass(cleaned))
                {
                    result.Checked = true;
                    result.Note = Append(result.Note, "pass-rewrite");
                    Log("scene=" + scene + " result=pass-rewrite changed=" + result.Changed);
                    return result;
                }

                // 输出不像一条可直接发送的话（解释、检查结果、Markdown），宁可保留原草稿。
                if (!ChatLogic.SelfCheckIsUsable(cleaned, result.Text))
                {
                    result.Note = Append(result.Note, "bad-output");
                    Log("scene=" + scene + " result=bad-output chars=" + cleaned.Length);
                    return result;
                }

                cleaned = ChatLogic.Shorten(cleaned, maxChars);
                cleaned = ChatPersona.GuardReply(cleaned, profile);
                if (cleaned.Length == 0)
                {
                    result.Note = Append(result.Note, "empty-rewrite");
                    return result;
                }

                // 改写仍然只是“视频里说……我记住了”时，换一句不冒充看懂的短承接，别把复读发出去。
                if (sceneVideo && ChatLogic.SelfCheckIsVideoEcho(cleaned))
                {
                    result.Text = "这视频有点意思，我再看一遍。";
                    result.Checked = true;
                    result.Changed = true;
                    result.Note = Append(result.Note, "echo-fallback");
                    Log("scene=" + scene + " result=echo-fallback");
                    return result;
                }

                bool changed = !Same(cleaned, result.Text);
                result.Text = cleaned;
                result.Checked = true;
                result.Changed = result.Changed || changed;
                result.Note = Append(result.Note, changed ? "rewrite" : "pass");
                Log("scene=" + scene + " result=" + (changed ? "rewrite" : "pass")
                    + " chars=" + cleaned.Length);
                return result;
            }
            catch (Exception ex)
            {
                result.Note = Append(result.Note, "fail:" + ex.GetType().Name);
                Log("scene=" + scene + " fail " + ex.Message);
                return result;
            }
        }

        private static string CallModel(string json)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AiEngine.BaseUrl + "/v1/chat/completions");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Accept = "application/json";
            req.Timeout = 25000;
            req.ReadWriteTimeout = 60000;
            req.Proxy = null;
            req.KeepAlive = false;
            byte[] body = Encoding.UTF8.GetBytes(json);
            req.ContentLength = body.Length;
            using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static bool Same(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.Ordinal);
        }

        private static string Append(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            return a + "+" + b;
        }

        private static void Log(string message)
        {
            if (Settings.LogSink != null) Settings.LogSink("selfcheck " + message);
        }
    }
}
