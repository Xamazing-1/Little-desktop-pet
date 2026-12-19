// 小小桌宠 · 抖音私信记忆
// 抖音私信单独落盘，不和“主人本人”的 memory.txt 混在一起：
//   data\douyin_chat_history.txt       所有白名单私信（时间 / 联系人 / 方向 / 内容）
//   data\douyin_contacts\<联系人>.md   只关于该联系人的长期小记
// 自动回复会带上该联系人最近的私信和小记；本地聊天提到抖音/朋友时，也会带一小段摘要。
// 这样两边的“记忆”能接上，但不会把主人的私事发给抖音好友。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private string douyinHistoryPath;
        private string douyinContactDir;
        private bool douyinMemoryReady;
        private readonly object douyinHistoryGate = new object();
        private readonly object douyinContactGate = new object();
        private readonly Dictionary<string, DateTime> douyinContactMemAt =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> douyinContactMemBusy =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private void EnsureDouyinMemory()
        {
            if (douyinMemoryReady) return;
            try
            {
                string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
                douyinHistoryPath = Path.Combine(root, "douyin_chat_history.txt");
                douyinContactDir = Path.Combine(root, "douyin_contacts");
                douyinMemoryReady = true;
            }
            catch (Exception ex) { Log("douyin memory init fail " + ex.Message); }
        }

        // ------------------------------------------------------------ 聊天流水

        private void DouyinHistoryAppend(string contact, bool fromMe, string text, DateTime time)
        {
            EnsureDouyinMemory();
            if (string.IsNullOrEmpty(douyinHistoryPath)) return;
            string line = DouyinChatLog.FormatLine(time, contact, fromMe, text);
            if (line.Length == 0) return;
            try
            {
                lock (douyinHistoryGate)
                {
                    string dir = Path.GetDirectoryName(douyinHistoryPath);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    if (!File.Exists(douyinHistoryPath))
                        File.WriteAllText(douyinHistoryPath,
                            DouyinChatLog.Header + Environment.NewLine + DouyinChatLog.FormatHeader + Environment.NewLine,
                            new UTF8Encoding(false));
                    if (new FileInfo(douyinHistoryPath).Length > 512 * 1024)
                        DouyinHistoryTrimUnlocked();
                    File.AppendAllText(douyinHistoryPath, line + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { Log("douyin history append fail " + ex.Message); }
        }

        private void DouyinHistoryAppendMany(string contact, List<DouyinChatLine> lines)
        {
            if (lines == null || lines.Count == 0) return;
            EnsureDouyinMemory();
            if (string.IsNullOrEmpty(douyinHistoryPath)) return;
            try
            {
                lock (douyinHistoryGate)
                {
                    string dir = Path.GetDirectoryName(douyinHistoryPath);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    if (!File.Exists(douyinHistoryPath))
                        File.WriteAllText(douyinHistoryPath,
                            DouyinChatLog.Header + Environment.NewLine + DouyinChatLog.FormatHeader + Environment.NewLine,
                            new UTF8Encoding(false));
                    StringBuilder b = new StringBuilder();
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string line = DouyinChatLog.FormatLine(lines[i].Time, contact, lines[i].FromMe, lines[i].Text);
                        if (line.Length > 0) b.AppendLine(line);
                    }
                    if (b.Length > 0) File.AppendAllText(douyinHistoryPath, b.ToString(), new UTF8Encoding(false));
                    if (new FileInfo(douyinHistoryPath).Length > 512 * 1024)
                        DouyinHistoryTrimUnlocked();
                }
            }
            catch (Exception ex) { Log("douyin history append many fail " + ex.Message); }
        }

        private void DouyinHistoryTrimUnlocked()
        {
            try
            {
                string[] lines = ReadAllLinesRetry(douyinHistoryPath);
                int keep = 800;
                int start = Math.Max(0, lines.Length - keep);
                List<string> outLines = new List<string>();
                outLines.Add(DouyinChatLog.Header);
                outLines.Add(DouyinChatLog.FormatHeader);
                for (int i = start; i < lines.Length; i++)
                {
                    if (string.IsNullOrEmpty(lines[i]) || lines[i].StartsWith("#")) continue;
                    outLines.Add(lines[i]);
                }
                string tmp = douyinHistoryPath + ".tmp";
                File.WriteAllLines(tmp, outLines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(douyinHistoryPath)) File.Delete(douyinHistoryPath);
                File.Move(tmp, douyinHistoryPath);
            }
            catch (Exception ex) { Log("douyin history trim fail " + ex.Message); }
        }

        private List<DouyinChatLine> DouyinHistoryRecent(string contact, int max)
        {
            List<DouyinChatLine> r = new List<DouyinChatLine>();
            EnsureDouyinMemory();
            if (string.IsNullOrEmpty(douyinHistoryPath) || !File.Exists(douyinHistoryPath)) return r;
            try
            {
                lock (douyinHistoryGate)
                {
                    string[] lines = ReadAllLinesRetry(douyinHistoryPath);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        DouyinChatLine l = DouyinChatLog.ParseLine(lines[i]);
                        if (l == null) continue;
                        if (!string.Equals(l.Contact, (contact ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                        r.Add(l);
                    }
                }
            }
            catch (Exception ex) { Log("douyin history read fail " + ex.Message); }
            if (max > 0 && r.Count > max) r.RemoveRange(0, r.Count - max);
            return r;
        }

        /// <summary>把当前打开会话里最近 20 条补进历史；用尾部重叠判断，避免每次轮询重复写。</summary>
        private void DouyinHistoryCaptureConversation(string contact, List<DouyinTextMessage> msgs)
        {
            if (msgs == null || msgs.Count == 0) return;
            List<DouyinChatLine> page = new List<DouyinChatLine>();
            for (int i = msgs.Count - 1; i >= 0; i--) // DOM 最新在前，这里转成旧→新
            {
                DouyinTextMessage m = msgs[i];
                if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                DouyinChatLine l = new DouyinChatLine();
                l.Time = DateTime.Now.AddSeconds(-i);
                l.Contact = contact;
                l.FromMe = m.FromMe;
                l.Text = DouyinNormalizeMessageText(contact, m.Text);
                page.Add(l);
            }
            if (page.Count == 0) return;

            List<DouyinChatLine> old = DouyinHistoryRecent(contact, 40);
            // 旧记录里可能还保留“联系人：[分享视频]”的原始写法，比较前先归一化，
            // 否则一次重启就会把同一段聊天当成新消息重复落盘。
            for (int i = 0; i < old.Count; i++)
                old[i].Text = DouyinNormalizeMessageText(contact, old[i].Text);
            int appendStart = DouyinHistoryAppendStart(page, old);
            if (appendStart >= page.Count) return;
            List<DouyinChatLine> todo = new List<DouyinChatLine>();
            for (int i = appendStart; i < page.Count; i++) todo.Add(page[i]);
            if (todo.Count > 0) DouyinHistoryAppendMany(contact, todo);
            Log("douyin history append start=" + appendStart + " page=" + page.Count + " old=" + old.Count);
        }

        // 页面是旧→新，历史也是旧→新。找页面里和“历史尾部”最长的一段重合，
        // 只补它后面的新消息；这样即使页面比历史多出更早的消息，也不会整段重录。
        private static int DouyinHistoryAppendStart(List<DouyinChatLine> page, List<DouyinChatLine> old)
        {
            if (page == null || page.Count == 0 || old == null || old.Count == 0) return 0;
            int bestLen = 0;
            int bestEnd = -1;
            for (int end = page.Count - 1; end >= 0; end--)
            {
                int maxLen = Math.Min(old.Count, end + 1);
                for (int len = maxLen; len > bestLen; len--)
                {
                    bool same = true;
                    for (int k = 0; k < len; k++)
                    {
                        DouyinChatLine a = page[end - len + 1 + k];
                        DouyinChatLine b = old[old.Count - len + k];
                        if (a == null || b == null || a.FromMe != b.FromMe
                            || !string.Equals(a.Text, b.Text, StringComparison.Ordinal))
                        { same = false; break; }
                    }
                    if (!same) continue;
                    bestLen = len;
                    bestEnd = end;
                    break;
                }
            }
            return bestEnd >= 0 ? bestEnd + 1 : 0;
        }

        private static string DouyinNormalizeMessageText(string contact, string text)
        {
            string s = (text ?? "").Trim();
            string c = (contact ?? "").Trim();
            if (c.Length == 0) return s;
            string prefix = c + "：";
            if (!s.StartsWith(prefix, StringComparison.Ordinal)) return s;
            string rest = s.Substring(prefix.Length).Trim();
            // 引用分享卡片时抖音会写成“联系人：[分享视频]”，这不是第三个人在说话。
            if (rest.StartsWith("[分享", StringComparison.Ordinal)
                || rest.StartsWith("[视频]", StringComparison.Ordinal))
                return rest;
            return s;
        }

        private string DouyinHistoryTranscript(string contact, int max)
        {
            List<DouyinChatLine> lines = DouyinHistoryRecent(contact, max);
            if (lines.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
                sb.Append(lines[i].FromMe ? "我：" : "对方：")
                    .Append(DouyinNormalizeMessageText(contact, lines[i].Text)).Append('\n');
            return sb.ToString();
        }

        /// <summary>整理联系人小记时只看对方说的话，避免把主人/桌宠的内容记成对方的事。</summary>
        private string DouyinHistoryIncomingTranscript(string contact, int max)
        {
            List<DouyinChatLine> lines = DouyinHistoryRecent(contact, max);
            if (lines.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].FromMe) continue;
                sb.Append("对方：").Append(DouyinNormalizeMessageText(contact, lines[i].Text)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>自动回复只带该联系人自己的历史，最后一条如果就是当前 incoming，交给请求的 user 字段，避免重复。</summary>
        private ChatTurn[] DouyinHistoryTurnsForReply(string contact, string incoming, int max, bool skipCorrections = false)
        {
            List<DouyinChatLine> lines = DouyinHistoryRecent(contact, max + 1);
            if (lines.Count > 0)
            {
                DouyinChatLine last = lines[lines.Count - 1];
                string lastText = DouyinNormalizeMessageText(contact, last.Text);
                string incomingText = DouyinNormalizeMessageText(contact, incoming);
                // 视频回复的 incoming 会带「[视频]」前缀，历史里只有「[分享] xxx」；
                // 不剥掉就会把当前视频同时塞进历史和请求的 user 字段，模型容易把标题当台词。
                string incomingBare = incomingText.Replace("[视频]", "").Trim();
                if (!last.FromMe && (string.Equals(lastText, incomingText, StringComparison.Ordinal)
                    || string.Equals(lastText, incomingBare, StringComparison.Ordinal)))
                    lines.RemoveAt(lines.Count - 1);
            }
            List<ChatTurn> r = new List<ChatTurn>();
            for (int i = 0; i < lines.Count; i++)
            {
                string text = DouyinNormalizeMessageText(contact, lines[i].Text ?? "");
                // 启动问候不属于真实对话，重复发给模型只会让它学成一开口就刷屏。
                if (lines[i].FromMe && text.IndexOf("我来刷抖音啦", StringComparison.Ordinal) >= 0) continue;
                // 单独一个 @ 只是叫人，不是完整的一句话；不把它当成一轮回复目标。
                if (!lines[i].FromMe && Regex.IsMatch(text, @"^@[^\s]{1,20}$")) continue;
                // 视频回复只看这条视频，别把上一轮“胡男人/目份/错字”的纠错链再喂给模型。
                if (skipCorrections && DouyinHistoryLooksLikeCorrection(text)) continue;
                string role = lines[i].FromMe ? "assistant" : "user";
                if (r.Count > 0 && r[r.Count - 1].Role == role && r[r.Count - 1].Content == text) continue;
                r.Add(new ChatTurn(role, text));
            }
            return r.ToArray();
        }

        /// <summary>最近自己发出的私信，按时间顺序（最新的在最后）；用于小鱼干/投喂限流。</summary>
        private List<string> DouyinRecentOutgoingTexts(string contact, int max)
        {
            List<string> result = new List<string>();
            if (max < 1) return result;
            List<DouyinChatLine> lines = DouyinHistoryRecent(contact, max * 4 + 8);
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].FromMe) continue;
                string text = DouyinNormalizeMessageText(contact, lines[i].Text ?? "");
                if (text.Length == 0) continue;
                result.Add(text);
            }
            if (result.Count > max) result.RemoveRange(0, result.Count - max);
            return result;
        }

        private static bool DouyinHistoryLooksLikeCorrection(string text)
        {
            string s = text ?? "";
            return s.IndexOf("错字", StringComparison.Ordinal) >= 0
                || s.IndexOf("听岔", StringComparison.Ordinal) >= 0
                || s.IndexOf("目份", StringComparison.Ordinal) >= 0
                || s.IndexOf("胡男人", StringComparison.Ordinal) >= 0
                || s.IndexOf("不是胡", StringComparison.Ordinal) >= 0;
        }

        // ------------------------------------------------------------ 联系人长期小记

        private string DouyinContactMemoryPath(string contact)
        {
            EnsureDouyinMemory();
            if (string.IsNullOrEmpty(douyinContactDir)) return "";
            return DouyinChatLog.SafeContactFile(douyinContactDir, contact);
        }

        private string DouyinContactMemoryLoad(string contact, int maxChars)
        {
            string path = DouyinContactMemoryPath(contact);
            if (path.Length == 0 || !File.Exists(path)) return "";
            try
            {
                string[] lines = ReadAllLinesRetry(path);
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = StripFact(lines[i]);
                    if (s.Length == 0) continue;
                    if (b.Length > 0) b.Append("；");
                    b.Append(s);
                    if (maxChars > 0 && b.Length >= maxChars) break;
                }
                string r = b.ToString();
                if (maxChars > 0 && r.Length > maxChars) r = r.Substring(0, maxChars).Trim();
                return r;
            }
            catch (Exception ex) { Log("douyin contact memory read fail " + ex.Message); }
            return "";
        }

        private static string StripFact(string line)
        {
            string s = (line ?? "").Trim();
            if (s.Length == 0 || s.StartsWith("#")) return "";
            if (s.StartsWith("-")) s = s.Substring(1).Trim();
            if (s.StartsWith("["))
            {
                int end = s.IndexOf(']');
                if (end > 0) s = s.Substring(end + 1).Trim();
            }
            return DouyinChatLog.Sanitize(s, 80);
        }

        private void DouyinContactMemoryAppend(string contact, string[] facts, string now)
        {
            if (facts == null || facts.Length == 0) return;
            string path = DouyinContactMemoryPath(contact);
            if (path.Length == 0) return;
            try
            {
                lock (douyinContactGate)
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    HashSet<string> known = new HashSet<string>(StringComparer.Ordinal);
                    if (File.Exists(path))
                    {
                        string[] old = ReadAllLinesRetry(path);
                        for (int i = 0; i < old.Length; i++)
                        {
                            string f = StripFact(old[i]);
                            if (f.Length > 0) known.Add(f);
                        }
                    }
                    if (!File.Exists(path))
                        File.WriteAllText(path, "# 抖音联系人：" + contact + Environment.NewLine + Environment.NewLine,
                            new UTF8Encoding(false));
                    StringBuilder add = new StringBuilder();
                    for (int i = 0; i < facts.Length; i++)
                    {
                        string f = DouyinChatLog.Sanitize(facts[i], 60);
                        if (f.Length < 3 || known.Contains(f)) continue;
                        add.Append("- [").Append(now).Append("] ").Append(f).AppendLine();
                        known.Add(f);
                    }
                    if (add.Length > 0) File.AppendAllText(path, add.ToString(), new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { Log("douyin contact memory write fail " + ex.Message); }
        }

        /// <summary>回复发出去后，隔一段时间把这位联系人的私信整理成小记；失败不影响聊天。</summary>
        private void DouyinMaybeExtractContactMemory(string contact)
        {
            EnsureDouyinMemory();
            if (string.IsNullOrEmpty(douyinHistoryPath)) return;
            string transcript = DouyinHistoryIncomingTranscript(contact, 16);
            if (transcript.Length < 20) return;
            DateTime now = DateTime.Now;
            lock (douyinContactGate)
            {
                DateTime last;
                if (douyinContactMemAt.TryGetValue(contact, out last) && (now - last).TotalMinutes < 10) return;
                if (douyinContactMemBusy.Contains(contact)) return;
                douyinContactMemAt[contact] = now;
                douyinContactMemBusy.Add(contact);
            }
            Task.Run(new Action(delegate
            {
                try
                {
                    string err;
                    if (!AiEngine.EnsureStarted(out err)) { Log("douyin memory ai fail " + err); return; }
                    string system = "你是一个只做记忆整理的小本子，严格按用户给的格式输出，不聊天。";
                    string prompt = "只提取关于抖音联系人「" + contact + "」本人的长期有用信息：喜好、习惯、身体和心情、"
                        + "正在做的事、重要的人和计划、在意的点。不要提取桌宠或主人的信息，不要寒暄，不要编造。"
                        + "每条不超过 30 个字，每行一条，最多 4 条；没有就只写「无」。\n对话：\n" + transcript;
                    string json = ChatLogic.BuildRequestJson("local", system, new ChatTurn[0], prompt,
                        300, false, 0.2, ChatLogic.ChatTopP, ChatLogic.ChatTopK, 0.0);
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AiEngine.BaseUrl + "/v1/chat/completions");
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 60000;
                    req.Proxy = null;
                    req.KeepAlive = false;
                    byte[] body = Encoding.UTF8.GetBytes(json);
                    req.ContentLength = body.Length;
                    using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
                    string raw;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        raw = sr.ReadToEnd();
                    string content = ChatLogic.StripThink(ChatLogic.ResponseContent(raw));
                    string[] facts = ChatPersona.ParseMemoryLines(content);
                    for (int i = 0; i < facts.Length; i++)
                        facts[i] = ChatPersona.NormalizeMemory(facts[i], contact);
                    DouyinContactMemoryAppend(contact, facts, DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                    Log("douyin contact memory +" + facts.Length + " for " + contact);
                }
                catch (Exception ex) { Log("douyin contact memory fail " + ex.Message); }
                finally
                {
                    lock (douyinContactGate) douyinContactMemBusy.Remove(contact);
                }
            }));
        }

        // ------------------------------------------------------------ 本地聊天桥接

        private bool DouyinLocalContextRelevant(string userText)
        {
            string s = userText ?? "";
            if (s.IndexOf("抖音", StringComparison.Ordinal) >= 0
                || s.IndexOf("私信", StringComparison.Ordinal) >= 0
                || s.IndexOf("朋友", StringComparison.Ordinal) >= 0
                || s.IndexOf("好友", StringComparison.Ordinal) >= 0) return true;
            DouyinConfig c = DouyinCfg;
            for (int i = 0; i < c.Allowed.Count; i++)
                if (DouyinTextMentionsContact(s, c.Allowed[i])) return true;
            return false;
        }

        /// <summary>用户可能只叫昵称前半段，不一定说全名。</summary>
        private static bool DouyinTextMentionsContact(string text, string contact)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(contact)) return false;
            if (text.IndexOf(contact, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            int max = Math.Min(6, contact.Length);
            for (int len = 2; len <= max; len++)
            {
                string part = contact.Substring(0, len);
                if (text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>本地聊天时，若提到抖音/朋友，带一小段最近私信和联系人小记。</summary>
        private string DouyinBuildLocalContext(string userText)
        {
            if (!DouyinLocalContextRelevant(userText)) return "";
            EnsureDouyinMemory();
            bool hasHistory = !string.IsNullOrEmpty(douyinHistoryPath) && File.Exists(douyinHistoryPath);
            bool hasFacts = !string.IsNullOrEmpty(douyinContactDir) && Directory.Exists(douyinContactDir);
            if (!hasHistory && !hasFacts) return "";

            List<string> contacts = new List<string>();
            DouyinConfig c = DouyinCfg;
            for (int i = 0; i < c.Allowed.Count; i++) contacts.Add(c.Allowed[i]);

            StringBuilder sb = new StringBuilder();
            sb.Append("【抖音私信记忆】你最近用主人的抖音号和朋友聊过（这些是朋友的事，不是主人说的）：\n");
            for (int i = 0; i < contacts.Count && i < 2; i++)
            {
                string contact = contacts[i];
                List<DouyinChatLine> lines = DouyinHistoryRecent(contact, 4);
                string facts = DouyinContactMemoryLoad(contact, 160);
                if (lines.Count == 0 && facts.Length == 0) continue;
                sb.Append("「").Append(contact).Append("」");
                if (facts.Length > 0) sb.Append("，你记得：").Append(facts);
                sb.Append('\n');
                for (int k = 0; k < lines.Count; k++)
                {
                    string text = DouyinChatLog.Sanitize(lines[k].Text, 40);
                    sb.Append(lines[k].FromMe ? "我：" : "对方：").Append(text).Append('\n');
                }
            }
            string r = sb.ToString();
            if (r.IndexOf('「') < 0) return "";
            if (r.Length > 700) r = r.Substring(0, 700);
            return r + "主人主动问起时再自然提起，不要主动泄露主人的隐私。\n";
        }

        private void OpenDouyinChatMemory()
        {
            EnsureDouyinMemory();
            try
            {
                if (string.IsNullOrEmpty(douyinHistoryPath) || !File.Exists(douyinHistoryPath))
                {
                    Say("还没有抖音私信记忆呢，先和互关好友聊两句吧。", 6.0);
                    return;
                }
                System.Diagnostics.Process.Start("notepad.exe", "\"" + douyinHistoryPath + "\"");
            }
            catch (Exception ex)
            {
                Log("douyin history open fail " + ex.Message);
                Say("抖音聊天记忆打不开，文件在 data\\douyin_chat_history.txt。", 7.0);
            }
        }

        private void ClearDouyinChatMemory()
        {
            EnsureDouyinMemory();
            try { if (!string.IsNullOrEmpty(douyinHistoryPath) && File.Exists(douyinHistoryPath)) File.Delete(douyinHistoryPath); } catch { }
            try { if (!string.IsNullOrEmpty(douyinContactDir) && Directory.Exists(douyinContactDir)) Directory.Delete(douyinContactDir, true); } catch { }
            lock (douyinContactGate)
            {
                douyinContactMemAt.Clear();
                douyinContactMemBusy.Clear();
            }
        }
    }
}
