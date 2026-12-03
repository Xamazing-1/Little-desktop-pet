// 小小桌宠 · 对话档案、长期记忆与清理（v1.2.1）
// 记忆按 7 天级 / 15 天级 / 暂时永久级 / 暂时遗忘 四级管理；
// 档案/记忆/聊天记录都放在 exe 同级的 data\ 下：
//   data\profile.ini        名字、对使用者的称呼、人设、是否完成初次设定、记忆计数
//   data\memory.txt         每 10 轮提取一次的长期记忆（最近提到 / 第一次 / 进入本级 / 梯度 / 次数 / 正文）
//   data\chat_history.txt   最近 60 轮对话，重启后还能接上
// 所有写盘都吞异常并记日志：数据坏了也不该让桌宠起不来。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private ChatProfile profile = new ChatProfile();
        private readonly List<ChatMemory> memories = new List<ChatMemory>();
        private readonly object memoryGate = new object();
        private string dataDir, profilePath, memoryPath, historyPath, corePath;
        private bool dataReady;
        private bool memoryBusy;
        private bool onboarding;
        private int onboardStep = -1;
        private string editField;          // "name" / "user" / "persona"

        private void InitChatData()
        {
            try
            {
                dataDir = Path.Combine(AppDir, "data");
                profilePath = Path.Combine(dataDir, "profile.ini");
                memoryPath = Path.Combine(dataDir, "memory.txt");
                historyPath = Path.Combine(dataDir, "chat_history.txt");
                corePath = Path.Combine(dataDir, "core.md");
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
                dataReady = true;
                LoadProfile();
                LoadMemories();
                LoadChatHistory();
                EnsureCoreCard();
            }
            catch (Exception ex)
            {
                dataReady = false;
                Log("chat data init fail " + ex.Message);
            }
        }

        // ------------------------------------------------------------ 档案

        private void LoadProfile()
        {
            profile = new ChatProfile();
            if (!File.Exists(profilePath)) return;
            string[] lines;
            try { lines = ReadAllLinesRetry(profilePath); }
            catch { return; }
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k == "pet_name") profile.PetName = ChatPersona.SafePetName(v);
                else if (k == "user_name") profile.UserName = ChatPersona.Clean(v, 16);
                else if (k == "persona") profile.Persona = ChatPersona.Clean(v, 120);
                else if (k == "onboarded") profile.Onboarded = v == "1";
                else if (k == "turns_since_memory")
                {
                    int n;
                    if (int.TryParse(v, out n)) profile.TurnsSinceMemory = Math.Max(0, n);
                }
            }
            profile.PetName = ChatPersona.SafePetName(profile.PetName);
            if (!profile.Onboarded)
            {
                // 旧版本没有档案：名字保留默认，等第一次对话再引导
                profile.PetName = ChatPersona.SafePetName(profile.PetName);
            }
        }

        private void SaveProfile()
        {
            if (!dataReady) return;
            try
            {
                string[] lines = new string[]
                {
                    "# 小小桌宠 · 对话档案（可直接编辑，重启生效）",
                    "[profile]",
                    "pet_name=" + ChatPersona.SafePetName(profile.PetName),
                    "user_name=" + ChatPersona.Clean(profile.UserName, 16),
                    "persona=" + ChatPersona.Clean(profile.Persona, 120),
                    "onboarded=" + (profile.Onboarded ? "1" : "0"),
                    "turns_since_memory=" + profile.TurnsSinceMemory,
                };
                string tmp = profilePath + ".tmp";
                File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
                if (File.Exists(profilePath)) File.Delete(profilePath);
                File.Move(tmp, profilePath);
            }
            catch (Exception ex) { Log("profile save fail " + ex.Message); }
        }

        // ------------------------------------------------------------ 记忆

        private void LoadMemories()
        {
            memories.Clear();
            if (!File.Exists(memoryPath)) return;
            string[] lines;
            try { lines = ReadAllLinesRetry(memoryPath); }
            catch { return; }
            DateTime now = DateTime.Now;
            for (int i = 0; i < lines.Length; i++)
            {
                ChatMemory m = ChatPersona.ParseMemoryLine(lines[i], now);
                if (m != null) memories.Add(m);
            }
            while (memories.Count > ChatPersona.MaxMemories) memories.RemoveAt(0);
            ChatPersona.AdvanceMemories(memories, now, new Random());
            // 启动时把过期、降级、清理后的状态写回，避免每次启动都重新算一遍
            SaveMemories();
        }

        private void SaveMemories()
        {
            if (!dataReady) return;
            try
            {
                List<string> lines = new List<string>();
                lines.Add("# 小小桌宠 · 关于使用者的长期记忆");
                lines.Add("# 格式：最近提到 \t 第一次提到 \t 进入本级时间 \t 梯度(0=7天 1=15天 2=暂时永久 3=暂时遗忘) \t 提到次数 \t 正文");
                lock (memoryGate)
                {
                    for (int i = 0; i < memories.Count; i++)
                    {
                        ChatMemory m = memories[i];
                        if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                        lines.Add(ChatPersona.FormatMemoryLine(m));
                    }
                }
                string tmp = memoryPath + ".tmp";
                File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(memoryPath)) File.Delete(memoryPath);
                File.Move(tmp, memoryPath);
            }
            catch (Exception ex) { Log("memory save fail " + ex.Message); }
        }

        private ChatMemory[] MemorySnapshot()
        {
            lock (memoryGate) return memories.ToArray();
        }

        // ------------------------------------------------------------ L0 核心卡

        /// <summary>没有核心卡时生成一份最小模板；不改已存在的用户文件。</summary>
        private void EnsureCoreCard()
        {
            if (!dataReady || File.Exists(corePath)) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("# 核心记忆（L0）\n");
                sb.Append("- 你希望她怎么称呼你：").Append(ChatPersona.SafeUserName(profile.UserName)).Append('\n');
                if (!string.IsNullOrEmpty(profile.Persona))
                    sb.Append("- 她的人设：").Append(ChatPersona.SafePersona(profile.Persona)).Append('\n');
                string text = ChatPersona.CleanCoreCard(sb.ToString());
                File.WriteAllText(corePath, text + "\n", new UTF8Encoding(false));
                Log("core card created chars=" + text.Length);
            }
            catch (Exception ex) { Log("core card create fail " + ex.Message); }
        }

        /// <summary>每次对话读一遍，用户改完 core.md 不需要重启。</summary>
        private string LoadCoreCard()
        {
            if (!dataReady) return "";
            try
            {
                if (!File.Exists(corePath)) EnsureCoreCard();
                if (!File.Exists(corePath)) return "";
                string raw = File.ReadAllText(corePath, Encoding.UTF8);
                string text = ChatPersona.CleanCoreCard(raw);
                if (raw.Length > ChatPersona.MaxCoreChars)
                    Log("core card truncated from " + raw.Length + " to " + text.Length);
                return text;
            }
            catch (Exception ex)
            {
                Log("core card read fail " + ex.Message);
                return "";
            }
        }

        private void OpenCoreCard()
        {
            if (!dataReady) { Say("聊天数据还没准备好。", 3.0); return; }
            EnsureCoreCard();
            try { System.Diagnostics.Process.Start("notepad.exe", "\"" + corePath + "\""); }
            catch (Exception ex)
            {
                Log("core card open fail " + ex.Message);
                Say("核心记忆打不开，文件在 data\\core.md。", 5.0);
            }
        }

        /// <summary>每 10 轮起一个后台线程提取记忆；不打断当前对话。</summary>
        private void MaybeStartMemory()
        {
            if (!dataReady || memoryBusy) return;
            if (!ChatPersona.ShouldRemember(profile.TurnsSinceMemory)) return;
            if (chatHistory.Count < 4) return;

            string transcript = BuildTranscript();
            string system = "你是一个只做记忆整理的小本子，严格按用户给的格式输出，不聊天。";
            string prompt = ChatPersona.BuildMemoryPrompt(profile, transcript);
            memoryBusy = true;
            Log("memory begin turns=" + profile.TurnsSinceMemory);
            Thread t = new Thread(delegate () { MemoryWorker(system, prompt); });
            t.IsBackground = true;
            t.Name = "pet-memory";
            t.Start();
        }

        private string BuildTranscript()
        {
            int n = chatHistory.Count;
            int start = Math.Max(0, n - 20);
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < n; i++)
            {
                ChatTurn t = chatHistory[i];
                if (t == null || string.IsNullOrEmpty(t.Content)) continue;
                sb.Append(t.Role == "user" ? "对方：" : "我：").Append(t.Content).Append('\n');
            }
            return sb.ToString();
        }

        private void MemoryWorker(string system, string prompt)
        {
            try
            {
                string err;
                if (!AiEngine.EnsureStarted(out err)) { Log("memory ai fail " + err); return; }
                string json = ChatLogic.BuildRequestJson("local", system, new ChatTurn[0], prompt,
                    900, false, 0.2, 0.9, 50, 0.0);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AiEngine.BaseUrl + "/v1/chat/completions");
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 90000;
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
                    facts[i] = ChatPersona.NormalizeMemory(facts[i], profile.UserName);
                Log("memory raw len=" + content.Length + " facts=" + facts.Length);
                if (facts.Length > 0)
                {
                    string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    List<ChatMemory> merged = ChatPersona.MergeMemories(MemorySnapshot(), facts, now);
                    lock (memoryGate)
                    {
                        memories.Clear();
                        memories.AddRange(merged);
                    }
                    SaveMemories();
                    Log("memory +" + facts.Length + " total=" + merged.Count
                        + " 7d=" + ChatPersona.CountTier(merged, ChatPersona.TierSevenDay)
                        + " 15d=" + ChatPersona.CountTier(merged, ChatPersona.TierFifteenDay)
                        + " perm=" + ChatPersona.CountTier(merged, ChatPersona.TierPermanent)
                        + " forgot=" + ChatPersona.CountTier(merged, ChatPersona.TierForgotten));
                }
                profile.TurnsSinceMemory = 0;
                SaveProfile();
            }
            catch (Exception ex)
            {
                Log("memory worker fail " + ex.Message);
            }
            finally
            {
                memoryBusy = false;
            }
        }

        // ------------------------------------------------------------ 聊天记录

        private void LoadChatHistory()
        {
            chatHistory.Clear();
            if (!File.Exists(historyPath)) return;
            string[] lines;
            try { lines = ReadAllLinesRetry(historyPath); }
            catch { return; }
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string role = line.Substring(0, tab);
                string text = line.Substring(tab + 1);
                if ((role == "user" || role == "assistant") && text.Length > 0)
                    chatHistory.Add(new ChatTurn(role, text));
            }
            while (chatHistory.Count > 60) chatHistory.RemoveAt(0);
        }

        private void AppendHistory(ChatTurn turn)
        {
            if (!dataReady || turn == null || string.IsNullOrEmpty(turn.Content)) return;
            try
            {
                string text = turn.Content.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
                File.AppendAllText(historyPath, turn.Role + "\t" + text + Environment.NewLine, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("history append fail " + ex.Message); }
        }

        private void RewriteHistory()
        {
            if (!dataReady) return;
            try
            {
                List<string> lines = new List<string>();
                lines.Add("# 小小桌宠 · 最近聊天记录（清除聊天记录会删掉）");
                int start = Math.Max(0, chatHistory.Count - 60);
                for (int i = start; i < chatHistory.Count; i++)
                {
                    ChatTurn t = chatHistory[i];
                    if (t == null || string.IsNullOrEmpty(t.Content)) continue;
                    string text = t.Content.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
                    lines.Add(t.Role + "\t" + text);
                }
                string tmp = historyPath + ".tmp";
                File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(historyPath)) File.Delete(historyPath);
                File.Move(tmp, historyPath);
            }
            catch (Exception ex) { Log("history rewrite fail " + ex.Message); }
        }

        // ------------------------------------------------------------ 初次设定 / 改设定

        private void StartOnboarding()
        {
            onboarding = true;
            onboardStep = 0;
            editField = null;
            Say("第一次见面，我还没有名字呢。你想叫我什么？", 30.0);
        }

        private void BeginProfileEdit(string field)
        {
            if (!profile.Onboarded) { ShowChat(); StartOnboarding(); return; }
            editField = field;
            onboarding = false;
            ShowChat();
            if (field == "name") Say("你想叫我什么？直接说就好，我记着。", 30.0);
            else if (field == "user") Say("那我该怎么称呼你？", 30.0);
            else Say("你希望我是什么样的人？温柔一点、活泼一点，还是嘴硬心软？", 30.0);
        }

        /// <summary>在发送前拦下：改设定 / 初次设定时，输入只用来填档案，不送模型。</summary>
        private bool HandleProfileInput(string text)
        {
            if (editField != null)
            {
                if (editField == "name")
                {
                    profile.PetName = ChatPersona.SafePetName(text);
                    Say("好，以后我就叫「" + profile.PetName + "」。", 6.0);
                }
                else if (editField == "user")
                {
                    profile.UserName = ChatPersona.SafeUserName(text);
                    Say("记住啦，我就叫你「" + profile.UserName + "」。", 6.0);
                }
                else
                {
                    profile.Persona = ChatPersona.SafePersona(text);
                    Say("嗯，我记住了。以后我就照这个样子陪着你。", 6.0);
                }
                editField = null;
                SaveProfile();
                UpdateTrayTip();
                return true;
            }

            if (!onboarding) return false;
            if (text.Length == 0) { Say("你还没说呢，我等着。", 8.0); return true; }

            if (onboardStep == 0)
            {
                profile.PetName = ChatPersona.SafePetName(text);
                onboardStep = 1;
                Say("「" + profile.PetName + "」，我喜欢。那我该怎么称呼你呢？", 30.0);
                return true;
            }
            if (onboardStep == 1)
            {
                profile.UserName = ChatPersona.SafeUserName(text);
                onboardStep = 2;
                Say("好，我就叫你「" + profile.UserName + "」。你希望我是什么样的人？温柔一点、活泼一点，还是嘴硬心软？", 30.0);
                return true;
            }
            profile.Persona = ChatPersona.SafePersona(text);
            profile.Onboarded = true;
            profile.TurnsSinceMemory = 0;
            onboarding = false;
            onboardStep = -1;
            SaveProfile();
            UpdateTrayTip();
            Say("记住啦。以后我就是「" + profile.PetName + "」，我陪你说话。", 8.0);
            return true;
        }

        // ------------------------------------------------------------ 清理

        private void ShowMemoryCount()
        {
            ChatMemory[] snap = MemorySnapshot();
            if (snap.Length == 0) { Say("我还没记住什么呢，多陪我说说话吧。", 6.0); return; }
            int seven = ChatPersona.CountTier(snap, ChatPersona.TierSevenDay);
            int fifteen = ChatPersona.CountTier(snap, ChatPersona.TierFifteenDay);
            int perm = ChatPersona.CountTier(snap, ChatPersona.TierPermanent);
            int forgot = ChatPersona.CountTier(snap, ChatPersona.TierForgotten);
            string last = "";
            DateTime lastTime = DateTime.MinValue;
            for (int i = 0; i < snap.Length; i++)
            {
                if (snap[i] == null || string.IsNullOrEmpty(snap[i].Text)) continue;
                DateTime t = ChatPersona.ParseTime(snap[i].LastSeen, DateTime.MinValue);
                if (string.IsNullOrEmpty(last) || t >= lastTime) { last = snap[i].Text; lastTime = t; }
            }
            string s = "我记着 " + snap.Length + " 件关于你的事：7天级 " + seven
                + " 件、15天级 " + fifteen + " 件、暂时永久 " + perm + " 件";
            if (forgot > 0) s += "，还有 " + forgot + " 件一时想不太起来";
            s += "。最近一件是：" + last;
            Say(s, 12.0);
        }

        private void ClearChatData()
        {
            if (memoryBusy) { Say("我还在整理记忆，等几秒再清。", 5.0); return; }
            MessageBoxResult r = MessageBox.Show(
                "会删掉所有聊天记录和关于你的记忆，名字、称呼、人设会保留。\n\n确定要清除吗？",
                "小小桌宠 · 清除聊天记录", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;

            chatHistory.Clear();
            lock (memoryGate) memories.Clear();
            profile.TurnsSinceMemory = 0;
            SaveProfile();
            try { if (File.Exists(historyPath)) File.Delete(historyPath); } catch { }
            try { if (File.Exists(memoryPath)) File.Delete(memoryPath); } catch { }
            try { if (File.Exists(corePath)) File.Delete(corePath); } catch { }
            EnsureCoreCard();
            Say("聊天记录和记忆都清掉了。我们重新开始。", 7.0);
        }

        private void ClearCache()
        {
            int n = 0;
            try
            {
                string[] files = new string[]
                {
                    Path.Combine(AppDir, "debug.log"),
                    Path.Combine(AppDir, "error.log.1"),
                    Path.Combine(dataDir, "profile.ini.tmp"),
                    Path.Combine(dataDir, "memory.txt.tmp"),
                    Path.Combine(dataDir, "chat_history.txt.tmp"),
                };
                for (int i = 0; i < files.Length; i++)
                {
                    try { if (File.Exists(files[i])) { File.Delete(files[i]); n++; } } catch { }
                }
            }
            catch { }
            Say("缓存清掉啦，一共 " + n + " 个临时文件。", 5.0);
        }

        private void ResetProfile()
        {
            MessageBoxResult r = MessageBox.Show("会重新问你的名字、称呼和人设，现有设定会被覆盖。\n\n继续吗？",
                "小小桌宠 · 重新设定", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            profile = new ChatProfile();
            profile.Onboarded = false;
            profile.TurnsSinceMemory = 0;
            SaveProfile();
            ShowChat();
            StartOnboarding();
        }
    }
}
