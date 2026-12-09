// 小小桌宠 · 对话档案、记忆分层、性格成长与清理（v1.6.2）
// L0 核心卡（core.md）、L1 缩略版（memory\summary.md）、L2 主题档案（memory\full\*.md）；
// 旧的 memory.txt 继续负责梯度、遗忘和“最近记得什么”，L1/L2 从它派生，不另造一份真相。
// 档案/记忆/聊天记录都放在 exe 同级的 data\ 下：
//   data\profile.ini        名字、对使用者的称呼、基础人设、性格成长、是否完成初次设定、记忆/成长计数
//   data\core.md            L0 核心卡，每轮注入
//   data\memory.txt         每 10 轮提取一次的长期记忆（最近提到 / 第一次 / 进入本级 / 梯度 / 次数 / 正文）
//   data\memory\summary.md  L1 缩略版，自动从 active 记忆生成
//   data\memory\full\*.md   L2 主题档案，按 identity/projects/prefs/people/health/other 归档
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
        private readonly object memoryFileGate = new object();
        private string dataDir, profilePath, memoryPath, historyPath, corePath;
        private string memoryDir, summaryPath, fullDir, archivePath;
        private bool dataReady;
        private bool memoryBusy;
        private bool personaBusy;
        private int memoryMaintenanceBusy;
        private DateTime nextMemoryMaintenanceAt = DateTime.MinValue;
        private volatile int personaVersion;
        private readonly object profileGate = new object();
        private AsyncTextFileWriter historyWriter;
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
                memoryDir = Path.Combine(dataDir, "memory");
                summaryPath = Path.Combine(memoryDir, "summary.md");
                fullDir = Path.Combine(memoryDir, "full");
                archivePath = Path.Combine(memoryDir, "archive.md");
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
                dataReady = true;
                LoadProfile();
                LoadMemories();
                LoadChatHistory();
                EnsureCoreCard();
                EnsureLayeredMemory();
                nextMemoryMaintenanceAt = DateTime.Now.AddHours(6);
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
                else if (k == "persona_growth") profile.PersonaGrowth = ChatPersona.SafePersonaGrowth(v);
                else if (k == "turns_since_persona")
                {
                    int n;
                    if (int.TryParse(v, out n)) profile.TurnsSincePersona = Math.Max(0, n);
                }
                else if (k == "onboarded") profile.Onboarded = v == "1";
                else if (k == "turns_since_memory")
                {
                    int n;
                    if (int.TryParse(v, out n)) profile.TurnsSinceMemory = Math.Max(0, n);
                }
                else if (k == "pending_question") profile.PendingQuestion = ChatPersona.Clean(v, 80);
                else if (k == "pending_question_topic") profile.PendingQuestionTopic = ChatPersona.Clean(v, 80);
                else if (k == "pending_question_time") profile.PendingQuestionTime = ChatPersona.Clean(v, 20);
            }
            // 隔了两天的追问就不接着问了，避免一开机拿旧问题硬套新回答。
            if (!string.IsNullOrEmpty(profile.PendingQuestionTime))
            {
                DateTime asked = ChatPersona.ParseTime(profile.PendingQuestionTime, DateTime.MinValue);
                if (asked == DateTime.MinValue || (DateTime.Now - asked).TotalHours > 48)
                {
                    profile.PendingQuestion = "";
                    profile.PendingQuestionTopic = "";
                    profile.PendingQuestionTime = "";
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
            lock (profileGate)
            {
                try
                {
                    string[] lines = new string[]
                    {
                        "# 小小桌宠 · 对话档案（可直接编辑，重启生效）",
                        "[profile]",
                        "pet_name=" + ChatPersona.SafePetName(profile.PetName),
                        "user_name=" + ChatPersona.Clean(profile.UserName, 16),
                        "persona=" + ChatPersona.Clean(profile.Persona, 120),
                        "persona_growth=" + ChatPersona.SafePersonaGrowth(profile.PersonaGrowth),
                        "turns_since_persona=" + profile.TurnsSincePersona,
                        "onboarded=" + (profile.Onboarded ? "1" : "0"),
                        "turns_since_memory=" + profile.TurnsSinceMemory,
                        "pending_question=" + ChatPersona.Clean(profile.PendingQuestion, 80),
                        "pending_question_topic=" + ChatPersona.Clean(profile.PendingQuestionTopic, 80),
                        "pending_question_time=" + profile.PendingQuestionTime,
                    };
                    string tmp = profilePath + ".tmp";
                    File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
                    if (File.Exists(profilePath)) File.Delete(profilePath);
                    File.Move(tmp, profilePath);
                }
                catch (Exception ex) { Log("profile save fail " + ex.Message); }
            }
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
            List<ChatMemory> loaded = new List<ChatMemory>();
            for (int i = 0; i < lines.Length; i++)
            {
                ChatMemory m = ChatPersona.ParseMemoryLine(lines[i], now);
                if (m != null) loaded.Add(m);
            }
            List<MemoryArchiveItem> archived;
            loaded = MemoryLifecycle.Maintain(loaded, now,
                MemoryLifecycle.DefaultForgottenKeep, MemoryLifecycle.DefaultForgottenRetentionDays,
                ChatPersona.MaxMemories, out archived);
            lock (memoryGate)
            {
                memories.Clear();
                memories.AddRange(loaded);
            }
            ArchiveMemories(archived);
            // 启动时把过期、降级、清理后的状态写回，避免每次启动都重新算一遍
            SaveMemories();
            Log("memory load active=" + loaded.Count + " archived=" + (archived == null ? 0 : archived.Count));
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

        /// <summary>把从 active 列表移出的记忆追加到 data\memory\archive.md；归档自身也去重+限行。</summary>
        private void ArchiveMemories(List<MemoryArchiveItem> items)
        {
            if (items == null || items.Count == 0 || string.IsNullOrEmpty(archivePath)) return;
            lock (memoryFileGate)
            {
                try
                {
                    if (!Directory.Exists(memoryDir)) Directory.CreateDirectory(memoryDir);
                    List<string> lines = new List<string>();
                    if (File.Exists(archivePath))
                    {
                        try { lines.AddRange(ReadAllLinesRetry(archivePath)); }
                        catch { }
                    }
                    for (int i = 0; i < items.Count; i++)
                    {
                        string line = MemoryLifecycle.FormatArchiveLine(items[i], DateTime.Now);
                        if (!string.IsNullOrEmpty(line)) lines.Add(line);
                    }
                    MemoryLifecycle.CompactArchiveLines(lines, MemoryLifecycle.ArchiveMaxLines);
                    List<string> output = new List<string>();
                    output.Add("# 小小桌宠 · 记忆归档（不注入提示词，只用于追查/腾空间）");
                    output.Add("# 时间\t原因\t最近提到\t第一次\t进入本级\t梯度\t次数\t正文");
                    output.AddRange(lines);
                    string tmp = archivePath + ".tmp";
                    File.WriteAllLines(tmp, output.ToArray(), new UTF8Encoding(false));
                    if (File.Exists(archivePath)) File.Delete(archivePath);
                    File.Move(tmp, archivePath);
                    Log("memory archived=" + items.Count + " lines=" + lines.Count);
                }
                catch (Exception ex) { Log("memory archive fail " + ex.Message); }
            }
        }

        private void ArchiveRemoved(IList<ChatMemory> before, IList<ChatMemory> after, string reason)
        {
            if (before == null || before.Count == 0) return;
            HashSet<ChatMemory> kept = new HashSet<ChatMemory>();
            if (after != null)
                for (int i = 0; i < after.Count; i++) if (after[i] != null) kept.Add(after[i]);
            List<MemoryArchiveItem> removed = new List<MemoryArchiveItem>();
            for (int i = 0; i < before.Count; i++)
            {
                ChatMemory m = before[i];
                if (m != null && !kept.Contains(m)) removed.Add(new MemoryArchiveItem(reason, m));
            }
            ArchiveMemories(removed);
        }

        /// <summary>每 6 小时检查一次：过期遗忘、超量、重复条目归档；后台线程，不占 UI。</summary>
        private void MaybeMaintainMemories()
        {
            if (!dataReady || memoryBusy) return;
            DateTime now = DateTime.Now;
            if (nextMemoryMaintenanceAt == DateTime.MinValue) { nextMemoryMaintenanceAt = now.AddHours(6); return; }
            if (now < nextMemoryMaintenanceAt) return;
            if (Interlocked.CompareExchange(ref memoryMaintenanceBusy, 1, 0) != 0) return;
            nextMemoryMaintenanceAt = now.AddHours(6);
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    ChatMemory[] snap = MemorySnapshot();
                    List<MemoryArchiveItem> archived;
                    List<ChatMemory> kept = MemoryLifecycle.Maintain(snap, DateTime.Now,
                        MemoryLifecycle.DefaultForgottenKeep,
                        MemoryLifecycle.DefaultForgottenRetentionDays,
                        ChatPersona.MaxMemories, out archived);
                    lock (memoryGate)
                    {
                        memories.Clear();
                        memories.AddRange(kept);
                    }
                    SaveMemories();
                    ArchiveMemories(archived);
                    EnsureLayeredMemory();
                    Log("memory maintain active=" + kept.Count + " archived=" + (archived == null ? 0 : archived.Count));
                }
                catch (Exception ex) { Log("memory maintain fail " + ex.Message); }
                finally { Interlocked.Exchange(ref memoryMaintenanceBusy, 0); }
            });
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

        // ------------------------------------------------------------ L1 / L2 记忆分层

        private string TopicPath(string topic)
        {
            return Path.Combine(fullDir, topic + ".md");
        }

        /// <summary>启动或记忆更新后调用：把 active 记忆归档到 L2，并重写 L1 缩略版。</summary>
        private void EnsureLayeredMemory()
        {
            if (!dataReady) return;
            try
            {
                if (!Directory.Exists(memoryDir)) Directory.CreateDirectory(memoryDir);
                if (!Directory.Exists(fullDir)) Directory.CreateDirectory(fullDir);
                SyncMemoryArchive();
                RebuildMemorySummary();
            }
            catch (Exception ex) { Log("layered memory fail " + ex.Message); }
        }

        /// <summary>L2 只追加：把 memory.txt 里的条目按主题写进 full/*.md，重复正文不再写。</summary>
        private void SyncMemoryArchive()
        {
            ChatMemory[] snap = MemorySnapshot();
            if (snap.Length == 0) return;
            lock (memoryFileGate)
            {
                Dictionary<string, HashSet<string>> known = new Dictionary<string, HashSet<string>>();
                for (int i = 0; i < snap.Length; i++)
                {
                    ChatMemory m = snap[i];
                    if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                    string topic = ChatPersona.ClassifyMemoryTopic(m.Text);
                    HashSet<string> set;
                    if (!known.TryGetValue(topic, out set))
                    {
                        set = LoadArchiveSet(TopicPath(topic));
                        known[topic] = set;
                    }
                    string fact = ChatPersona.Clean(m.Text, ChatPersona.MaxMemoryChars);
                    if (set.Contains(fact)) continue;
                    try
                    {
                        string path = TopicPath(topic);
                        if (!File.Exists(path))
                            File.WriteAllText(path, "# " + topic + "\n\n", new UTF8Encoding(false));
                        string stamp = string.IsNullOrEmpty(m.LastSeen) ? DateTime.Now.ToString("yyyy-MM-dd HH:mm") : m.LastSeen;
                        File.AppendAllText(path, "- [" + stamp + "] " + fact + "\n", new UTF8Encoding(false));
                        set.Add(fact);
                    }
                    catch (Exception ex) { Log("l2 append fail " + topic + " " + ex.Message); }
                }
            }
        }

        private HashSet<string> LoadArchiveSet(string path)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (!File.Exists(path)) return set;
            try
            {
                string[] lines = ReadAllLinesRetry(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string fact = ChatPersona.ExtractArchivedFact(lines[i]);
                    if (fact.Length > 0) set.Add(fact);
                }
            }
            catch (Exception ex) { Log("l2 read fail " + ex.Message); }
            return set;
        }

        /// <summary>L1 缩略版是派生文件：active 记忆变了就重写；没有 active 记忆就删掉。</summary>
        private void RebuildMemorySummary()
        {
            string summary = ChatPersona.BuildMemorySummary(MemorySnapshot(), ChatPersona.MaxSummaryChars);
            lock (memoryFileGate)
            {
                try
                {
                    if (summary.Length == 0)
                    {
                        if (File.Exists(summaryPath)) File.Delete(summaryPath);
                        return;
                    }
                    if (!Directory.Exists(memoryDir)) Directory.CreateDirectory(memoryDir);
                    string tmp = summaryPath + ".tmp";
                    File.WriteAllText(tmp, summary + "\n", new UTF8Encoding(false));
                    if (File.Exists(summaryPath)) File.Delete(summaryPath);
                    File.Move(tmp, summaryPath);
                }
                catch (Exception ex) { Log("l1 write fail " + ex.Message); }
            }
        }

        /// <summary>每次对话读一遍 L1；文件不在就重建。</summary>
        private string LoadMemorySummary()
        {
            if (!dataReady) return "";
            try
            {
                if (!File.Exists(summaryPath)) RebuildMemorySummary();
                if (!File.Exists(summaryPath)) return "";
                string raw = File.ReadAllText(summaryPath, Encoding.UTF8);
                if (raw.Length > ChatPersona.SummaryCompactThreshold)
                    Log("l1 summary large chars=" + raw.Length);
                return ChatPersona.CleanSummary(raw);
            }
            catch (Exception ex)
            {
                Log("l1 read fail " + ex.Message);
                return "";
            }
        }

        private HashSet<string> ActiveFacts(ChatMemory[] snap)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (snap == null) return set;
            for (int i = 0; i < snap.Length; i++)
            {
                ChatMemory m = snap[i];
                if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                if (m.Tier == ChatPersona.TierForgotten) continue;
                set.Add(m.Text);
            }
            return set;
        }

        /// <summary>从 L2 文件读主题细节，并且只保留仍然 active 的事实，遗忘的事不会被翻出来。</summary>
        private string LoadTopicDetails(string topic, HashSet<string> activeFacts, int maxChars)
        {
            string path = TopicPath(topic);
            if (!File.Exists(path)) return "";
            StringBuilder sb = new StringBuilder();
            int used = 0;
            int count = 0;
            try
            {
                string[] lines = ReadAllLinesRetry(path);
                for (int i = 0; i < lines.Length && count < ChatPersona.MaxTopicFacts; i++)
                {
                    string fact = ChatPersona.ExtractArchivedFact(lines[i]);
                    if (fact.Length == 0 || !activeFacts.Contains(fact)) continue;
                    string piece = "（" + fact + "）";
                    if (used + piece.Length > maxChars) break;
                    sb.Append(piece);
                    used += piece.Length;
                    count++;
                }
            }
            catch (Exception ex) { Log("l2 detail fail " + topic + " " + ex.Message); }
            return sb.ToString();
        }

        /// <summary>按对方这句话挑主题，带一小块 L2；没点主题就不带，省上下文。</summary>
        private string BuildMemoryDetails(string userText, ChatMemory[] snap)
        {
            if (snap == null) snap = MemorySnapshot();
            string[] topics = ChatPersona.SelectMemoryTopics(userText, snap, 2);
            if (topics.Length == 0) return "";
            HashSet<string> active = ActiveFacts(snap);
            StringBuilder sb = new StringBuilder();
            int remaining = ChatPersona.MaxTopicDetailChars;
            for (int i = 0; i < topics.Length && remaining > 0; i++)
            {
                string topic = topics[i];
                string chunk = LoadTopicDetails(topic, active, remaining);
                if (chunk.Length == 0)
                    chunk = ChatPersona.BuildTopicDetails(topic, snap, remaining);
                if (chunk.Length == 0) continue;
                string head = "【" + ChatPersona.TopicLabel(topic) + "】";
                if (head.Length + chunk.Length > remaining) continue;
                sb.Append(head).Append('\n').Append(chunk).Append('\n');
                remaining -= head.Length + chunk.Length + 1;
            }
            return ChatPersona.CleanTopicDetails(sb.ToString());
        }

        /// <summary>每 10 轮起一个后台线程提取记忆；不打断当前对话。</summary>
        private void MaybeStartMemory()        {
            if (!dataReady || memoryBusy || personaBusy) return;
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
                    ChatMemory[] before = MemorySnapshot();
                    List<ChatMemory> merged = ChatPersona.MergeMemories(before, facts, now);
                    List<MemoryArchiveItem> archived;
                    merged = MemoryLifecycle.Maintain(merged, DateTime.Now,
                        MemoryLifecycle.DefaultForgottenKeep,
                        MemoryLifecycle.DefaultForgottenRetentionDays,
                        ChatPersona.MaxMemories, out archived);
                    lock (memoryGate)
                    {
                        memories.Clear();
                        memories.AddRange(merged);
                    }
                    SaveMemories();
                    ArchiveRemoved(before, merged, "提取合并时淘汰");
                    ArchiveMemories(archived);
                    EnsureLayeredMemory();
                    Log("memory +" + facts.Length + " total=" + merged.Count
                        + " 7d=" + ChatPersona.CountTier(merged, ChatPersona.TierSevenDay)
                        + " 15d=" + ChatPersona.CountTier(merged, ChatPersona.TierFifteenDay)
                        + " perm=" + ChatPersona.CountTier(merged, ChatPersona.TierPermanent)
                        + " forgot=" + ChatPersona.CountTier(merged, ChatPersona.TierForgotten)
                        + " archived=" + (archived == null ? 0 : archived.Count));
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

        // ------------------------------------------------------------ 慢慢长出来的性格

        /// <summary>每 6 轮起一个后台线程，从最近对话里整理她自己的性格变化；不打断当前对话。</summary>
        private void MaybeStartPersonaGrowth()
        {
            if (!CanStartPersonaGrowth()) return;
            if (!ChatPersona.ShouldGrowPersona(profile.TurnsSincePersona)) return;
            if (chatHistory.Count < 4) return;
            StartPersonaGrowth(BuildTranscript(), "local");
        }

        private bool CanStartPersonaGrowth()
        {
            return dataReady && !personaBusy && !memoryBusy;
        }

        private void StartPersonaGrowth(string transcript, string source)
        {
            if (!CanStartPersonaGrowth()) return;
            string system = "你是一个只整理角色性格成长的小本子，严格按用户给的格式输出，不聊天。";
            string prompt = ChatPersona.BuildPersonaGrowthPrompt(profile, transcript, source);
            int version = personaVersion;
            personaBusy = true;
            Log("persona growth begin turns=" + profile.TurnsSincePersona + " source=" + source);
            Thread t = new Thread(delegate () { PersonaGrowthWorker(system, prompt, version, source); });
            t.IsBackground = true;
            t.Name = "pet-persona-growth";
            t.Start();
        }

        /// <summary>抖音私信也算一轮相处；成功后累计，到 6 轮就从这位联系人的最近私信里提炼。</summary>
        private void DouyinPersonaTurn(string contact)
        {
            if (!dataReady || string.IsNullOrEmpty(contact)) return;
            profile.TurnsSincePersona++;
            SaveProfile();
            DouyinMaybeStartPersonaGrowth(contact);
        }

        private void DouyinMaybeStartPersonaGrowth(string contact)
        {
            if (!CanStartPersonaGrowth()) return;
            if (!ChatPersona.ShouldGrowPersona(profile.TurnsSincePersona)) return;
            List<DouyinChatLine> lines = DouyinHistoryRecent(contact, 18);
            if (lines.Count < 4) return;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                DouyinChatLine l = lines[i];
                if (l == null || string.IsNullOrEmpty(l.Text)) continue;
                string text = ChatPersona.Clean(l.Text, 100);
                if (text.Length == 0) continue;
                // 启动问候不是相处，不要拿它来改性格。
                if (text.IndexOf("我来刷抖音啦", StringComparison.Ordinal) >= 0) continue;
                // 联系人名字不进提示词，避免成长记录里带出具体的人。
                text = text.Replace(contact, "对方");
                sb.Append(l.FromMe ? "我：" : "对方：").Append(text).Append('\n');
            }
            if (sb.Length == 0) return;
            StartPersonaGrowth(sb.ToString(), "douyin");
        }

        private void PersonaGrowthWorker(string system, string prompt, int version, string source)
        {
            try
            {
                string err;
                if (!AiEngine.EnsureStarted(out err)) { Log("persona growth ai fail " + err); return; }
                string json = ChatLogic.BuildRequestJson("local", system, new ChatTurn[0], prompt,
                    260, false, 0.35, 0.9, 50, 0.0);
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

                if (version != personaVersion)
                {
                    Log("persona growth stale, drop source=" + source);
                    return;
                }
                string content = ChatLogic.StripThink(ChatLogic.ResponseContent(raw));
                string[] traits = ChatPersona.ParsePersonaTraits(content);
                Log("persona growth raw len=" + content.Length + " traits=" + traits.Length + " source=" + source);
                if (traits.Length > 0)
                {
                    string before = profile.PersonaGrowth ?? "";
                    string after = ChatPersona.MergePersonaGrowth(before, traits);
                    if (!string.Equals(before, after, StringComparison.Ordinal))
                    {
                        profile.PersonaGrowth = after;
                        SaveProfile();
                        Log("persona growth updated items=" + ChatPersona.CountPersonaGrowthItems(after)
                            + " chars=" + ChatPersona.PersonaGrowthForPrompt(after).Length + " source=" + source);
                    }
                }
                profile.TurnsSincePersona = 0;
                SaveProfile();
            }
            catch (Exception ex)
            {
                Log("persona growth worker fail " + ex.Message + " source=" + source);
            }
            finally
            {
                personaBusy = false;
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
                if (historyWriter != null)
                    historyWriter.Append(historyPath, turn.Role + "\t" + text + Environment.NewLine);
                else
                    File.AppendAllText(historyPath, turn.Role + "\t" + text + Environment.NewLine, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("history append fail " + ex.Message); }
        }

        private void RewriteHistory()
        {
            if (!dataReady) return;
            try
            {
                if (historyWriter != null) historyWriter.Flush(3000);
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
                    // 基础人设换了，旧聊天长出来的性子就不再适用，重新慢慢长。
                    profile.PersonaGrowth = "";
                    profile.TurnsSincePersona = 0;
                    personaVersion++;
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
            profile.PersonaGrowth = "";
            profile.Onboarded = true;
            profile.TurnsSinceMemory = 0;
            profile.TurnsSincePersona = 0;
            personaVersion++;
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
            string summary = LoadMemorySummary();
            if (summary.Length > 0) s += "；L1 概览 " + summary.Length + " 字";
            try
            {
                if (Directory.Exists(fullDir))
                {
                    int topics = Directory.GetFiles(fullDir, "*.md").Length;
                    if (topics > 0) s += "，L2 " + topics + " 个主题";
                }
            }
            catch { }
            Say(s, 12.0);
        }

        private void ShowPersonaGrowth()
        {
            string basePersona = ChatPersona.SafePersona(profile.Persona);
            string growth = ChatPersona.PersonaGrowthForPrompt(profile.PersonaGrowth);
            string s = "最开始的人设：" + basePersona + "\n\n";
            if (growth.Length == 0) s += "还没长出新的性子，多陪我说说话，我会慢慢变的。";
            else s += "相处中慢慢长出来的：\n· " + growth.Replace("；", "\n· ");
            MessageBox.Show(this, s, "小小桌宠 · 慢慢长成的样子", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ClearChatData()
        {
            if (memoryBusy || personaBusy) { Say("我还在整理记忆，等几秒再清。", 5.0); return; }
            MessageBoxResult r = MessageBox.Show(
                "会删掉所有聊天记录和关于你的记忆，名字、称呼、人设会保留；相处中长出来的性格会重新开始。\n\n确定要清除吗？",
                "小小桌宠 · 清除聊天记录", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;

            chatHistory.Clear();
            lock (memoryGate) memories.Clear();
            profile.TurnsSinceMemory = 0;
            // 成长记录是从聊天里长出来的，聊天清掉就重新开始；基础人设保留。
            profile.PersonaGrowth = "";
            profile.TurnsSincePersona = 0;
            personaVersion++;
            SaveProfile();
            StopDouyinMonitor();
            if (historyWriter != null) historyWriter.Flush(3000);
            try { if (File.Exists(historyPath)) File.Delete(historyPath); } catch { }
            try { if (File.Exists(memoryPath)) File.Delete(memoryPath); } catch { }
            try { if (File.Exists(corePath)) File.Delete(corePath); } catch { }
            try { if (Directory.Exists(memoryDir)) Directory.Delete(memoryDir, true); } catch { }
            ClearDouyinChatMemory();
            VideoLearningClear();
            ImageLearningClear();
            AskLearningClear();
            EnsureCoreCard();
            EnsureLayeredMemory();
            if (DouyinCfg.AutoReply || DouyinCfg.VideoLearn) StartDouyinMonitor();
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
                    Path.Combine(dataDir, "douyin_chat_history.txt.tmp"),
                    Path.Combine(memoryDir, "summary.md.tmp"),
                };
                for (int i = 0; i < files.Length; i++)
                {
                    try { if (File.Exists(files[i])) { File.Delete(files[i]); n++; } } catch { }
                }
            }
            catch { }
            int extra = CleanTempFilesOnce(DateTime.Now.AddDays(-1)).Total;
            Say("缓存清掉啦，一共 " + (n + extra) + " 个临时文件。", 5.0);
        }

        private void ResetProfile()
        {
            MessageBoxResult r = MessageBox.Show("会重新问你的名字、称呼和人设，现有设定会被覆盖。\n\n继续吗？",
                "小小桌宠 · 重新设定", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            ClearPendingQuestion();
            profile = new ChatProfile();
            profile.Onboarded = false;
            profile.TurnsSinceMemory = 0;
            profile.TurnsSincePersona = 0;
            personaVersion++;
            SaveProfile();
            ShowChat();
            StartOnboarding();
        }
    }
}
