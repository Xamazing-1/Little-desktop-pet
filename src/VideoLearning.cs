// 小小桌宠 · 抖音视频学习
// 视频理解完成后，把“看懂了什么”写成 data\video_learning\*.md，并在本地聊天时按话题带回来。
// 这里是独立的视频知识层，不把好友视频混进联系人小记，也不把好友的事冒充成主人的事。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private sealed class LearnedVideo
        {
            public string Id = "";
            public string Title = "";
            public string Author = "";
            public string Url = "";
            public string Source = "";
            public string Contact = "";
            public string LearnedAt = "";
            public string Context = "";
            public string Category = "";
            public string Tags = "";
            public string[] Facts = new string[0];
        }

        private readonly object videoLearnGate = new object();
        private List<LearnedVideo> learnedVideos;
        private bool videoLearnLoaded;

        private string VideoLearnDirPath()
        {
            string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
            string dir = Path.Combine(root, "video_learning");
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        /// <summary>第一次用时把已有笔记读进内存；笔记坏了只跳过那一篇，不影响聊天。</summary>
        private void EnsureVideoLearning()
        {
            lock (videoLearnGate)
            {
                if (videoLearnLoaded) return;
                videoLearnLoaded = true;
                learnedVideos = new List<LearnedVideo>();
                try
                {
                    string[] files = Directory.GetFiles(VideoLearnDirPath(), "*.md");
                    for (int i = 0; i < files.Length; i++)
                    {
                        try
                        {
                            LearnedVideo n = ParseVideoNote(files[i]);
                            if (n != null) learnedVideos.Add(n);
                        }
                        catch { }
                    }
                }
                catch { }
                learnedVideos.Sort(delegate(LearnedVideo a, LearnedVideo b)
                {
                    return string.Compare(b.LearnedAt, a.LearnedAt, StringComparison.Ordinal);
                });
            }
        }

        private static string VideoNoteValue(string line, string key)
        {
            string prefix = "- " + key + "：";
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) return "";
            return line.Substring(prefix.Length).Trim();
        }

        private LearnedVideo ParseVideoNote(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            LearnedVideo n = new LearnedVideo();
            n.Id = Path.GetFileNameWithoutExtension(path);
            List<string> facts = new List<string>();
            StringBuilder context = new StringBuilder();
            int section = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string s = (lines[i] ?? "").Trim();
                if (s.Length == 0) continue;
                if (s == "## 知识点") { section = 1; continue; }
                if (s == "## 视频理解") { section = 2; continue; }
                if (s.StartsWith("# ", StringComparison.Ordinal)) continue;
                if (section == 0)
                {
                    string v;
                    v = VideoNoteValue(s, "学习时间"); if (v.Length > 0) { n.LearnedAt = v; continue; }
                    v = VideoNoteValue(s, "来源"); if (v.Length > 0) { n.Source = v; continue; }
                    v = VideoNoteValue(s, "会话"); if (v.Length > 0) { n.Contact = v; continue; }
                    v = VideoNoteValue(s, "标题"); if (v.Length > 0) { n.Title = v; continue; }
                    v = VideoNoteValue(s, "作者"); if (v.Length > 0) { n.Author = v; continue; }
                    v = VideoNoteValue(s, "类型"); if (v.Length > 0) { n.Category = v; continue; }
                    v = VideoNoteValue(s, "标签"); if (v.Length > 0) { n.Tags = v; continue; }
                    v = VideoNoteValue(s, "链接"); if (v.Length > 0) { n.Url = v; continue; }
                }
                else if (section == 1)
                {
                    if (!s.StartsWith("- ", StringComparison.Ordinal)) continue;
                    string f = s.Substring(2).Trim();
                    if (f.Length < 3) continue;
                    if (f.StartsWith("（这次没提炼", StringComparison.Ordinal)) continue;
                    facts.Add(f);
                }
                else
                {
                    context.AppendLine(s);
                }
            }
            n.Facts = facts.ToArray();
            n.Context = context.ToString().Trim();
            if (n.LearnedAt.Length == 0)
                n.LearnedAt = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm");
            if (n.Title.Length == 0 && n.Context.Length == 0 && n.Url.Length == 0) return null;
            return n;
        }

        private void SaveVideoNote(LearnedVideo n)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("# 抖音视频学习笔记");
            b.AppendLine();
            b.Append("- 学习时间：").AppendLine(n.LearnedAt);
            b.Append("- 来源：").AppendLine(n.Source);
            if (!string.IsNullOrEmpty(n.Contact)) b.Append("- 会话：").AppendLine(n.Contact);
            b.Append("- 标题：").AppendLine(n.Title);
            if (!string.IsNullOrEmpty(n.Author)) b.Append("- 作者：").AppendLine(n.Author);
            if (!string.IsNullOrEmpty(n.Category)) b.Append("- 类型：").AppendLine(n.Category);
            if (!string.IsNullOrEmpty(n.Tags)) b.Append("- 标签：").AppendLine(n.Tags);
            b.Append("- 链接：").AppendLine(n.Url);
            b.AppendLine();
            b.AppendLine("## 知识点");
            if (n.Facts == null || n.Facts.Length == 0)
            {
                b.AppendLine("- （这次没提炼出额外知识点，保留下面的理解原文）");
            }
            else
            {
                for (int i = 0; i < n.Facts.Length; i++)
                    b.Append("- ").AppendLine(n.Facts[i]);
            }
            b.AppendLine();
            b.AppendLine("## 视频理解");
            b.AppendLine(string.IsNullOrEmpty(n.Context) ? "没有读到具体内容。" : n.Context);
            File.WriteAllText(Path.Combine(VideoLearnDirPath(), n.Id + ".md"), b.ToString(), new UTF8Encoding(false));
        }

        private bool VideoLearningHasUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            EnsureVideoLearning();
            lock (videoLearnGate)
            {
                for (int i = 0; i < learnedVideos.Count; i++)
                {
                    if (string.Equals(learnedVideos[i].Url, url, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 把一个已经理解完的视频沉淀成学习笔记。fromMe=false 表示好友发来的视频；
        /// 好友视频只进视频知识层，不冒充成主人自己的经历。
        /// </summary>
        private async Task<bool> VideoLearningRecordAsync(VideoUnderstandingResult vr, string contact, bool fromMe)
        {
            return await VideoLearningRecordCoreAsync(vr, contact, fromMe, false);
        }

        /// <summary>自己刷推荐页看到的视频：记成“我自己刷到”，不是主人或好友分享。</summary>
        private async Task<bool> VideoLearningRecordSelfAsync(VideoUnderstandingResult vr)
        {
            return await VideoLearningRecordCoreAsync(vr, "", false, true);
        }

        private async Task<bool> VideoLearningRecordCoreAsync(VideoUnderstandingResult vr,
            string contact, bool fromMe, bool selfWatched)
        {
            if (vr == null) return false;
            string url = (vr.Url ?? "").Trim();
            if (url.Length == 0) return false;
            if (VideoLearningHasUrl(url)) return false;

            string rawContext = vr.Context ?? "";
            if (!vr.Recorded
                && (rawContext.IndexOf("没加载出来", StringComparison.Ordinal) >= 0
                    || rawContext.IndexOf("只看到分享文案", StringComparison.Ordinal) >= 0
                    || rawContext.IndexOf("没读到具体内容", StringComparison.Ordinal) >= 0))
            {
                Log("video learn skipped: no content " + url);
                return false;
            }

            string context = rawContext;
            if (fromMe)
            {
                context = context.Replace("对方刚分享", "主人刚分享");
                context = context.Replace("对方发来", "主人发来");
            }
            else if (selfWatched)
            {
                context = context.Replace("对方刚分享", "我自己刚刷到");
                context = context.Replace("对方发来", "我自己刚刷到");
            }
            context = VideoLearnTrim(context, 1400);
            string title = VideoLogic.CleanVideoTitle(vr.Title);
            if (title.Length == 0) title = "未命名视频";
            string author = VideoLogic.CleanPromptText(vr.Author, 40);
            string[] facts = await VideoLearningDistillAsync(title, author, context);

            LearnedVideo n = new LearnedVideo();
            n.Title = title;
            n.Author = author;
            n.Url = url;
            n.Source = selfWatched ? "自己刷到" : (fromMe ? "主人分享" : "抖音好友分享");
            n.Contact = contact ?? "";
            n.Category = VideoLogic.CleanPromptText(vr.Category, 20);
            n.Tags = VideoLogic.CleanPromptText(string.Join(" ", vr.Tags.ToArray()), 100);
            n.LearnedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            n.Context = context;
            n.Facts = facts;
            n.Id = VideoLogic.SafeVideoId(url);
            if (n.Id.Length == 0) n.Id = "video_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

            lock (videoLearnGate)
            {
                for (int i = 0; i < learnedVideos.Count; i++)
                {
                    if (string.Equals(learnedVideos[i].Url, url, StringComparison.OrdinalIgnoreCase))
                        return false;
                }
                string path = Path.Combine(VideoLearnDirPath(), n.Id + ".md");
                if (File.Exists(path))
                    n.Id = n.Id + "_" + DateTime.Now.ToString("HHmmss");
                SaveVideoNote(n);
                learnedVideos.Add(n);
                learnedVideos.Sort(delegate(LearnedVideo a, LearnedVideo b)
                {
                    return string.Compare(b.LearnedAt, a.LearnedAt, StringComparison.Ordinal);
                });
            }

            VideoLearningRememberFact(n, fromMe, contact, selfWatched);
            Log("video learned title=" + n.Title + " facts=" + facts.Length + " source=" + n.Source);
            return true;
        }

        private LearnedVideo VideoLearningFindByUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (videoLearnGate)
            {
                for (int i = 0; i < learnedVideos.Count; i++)
                    if (string.Equals(learnedVideos[i].Url, url, StringComparison.OrdinalIgnoreCase))
                        return learnedVideos[i];
            }
            return null;
        }

        /// <summary>让本地对话组件把视频理解原文压成几条以后聊天能用的知识点；失败就只留原文。</summary>
        private async Task<string[]> VideoLearningDistillAsync(string title, string author, string context)
        {
            if (string.IsNullOrEmpty(context) || context.Length < 24) return new string[0];
            try
            {
                string system = "你是一个视频学习笔记助手，只根据给定材料提炼，不聊天，不编造。";
                string prompt = "下面是对一个抖音视频的理解材料。请提炼 3-6 条以后聊天时可以自然引用的知识点、观点或事实。"
                    + "先根据标题、页面文案、语音转写和画面文字提炼；画面描述只作补充，不能盖过文字里的信息。"
                    + "每条不超过 40 个字，每行一条；不要编号，不要解释；材料没提到的不要写。"
                    + "不要写「视频介绍了…」「视频是测试…」这类空话，每条都要有具体内容。"
                    + "\n标题：" + title
                    + "\n作者：" + author
                    + "\n材料：\n" + context;
                string content = await Task.Run(new Func<string>(delegate
                {
                    string err;
                    if (!AiEngine.EnsureStarted(out err)) { Log("video learn ai fail " + err); return ""; }
                    string json = ChatLogic.BuildRequestJson("local", system, new ChatTurn[0], prompt,
                        500, false, 0.2, ChatLogic.ChatTopP, ChatLogic.ChatTopK, 0.0);
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AiEngine.BaseUrl + "/v1/chat/completions");
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 30000;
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
                    return ChatLogic.StripThink(ChatLogic.ResponseContent(raw));
                }));
                string[] parsed = ChatPersona.ParseMemoryLines(content);
                List<string> clean = new List<string>();
                for (int i = 0; i < parsed.Length && clean.Count < 6; i++)
                {
                    string f = VideoLogic.CleanPromptText(parsed[i], 60);
                    if (f.Length < 4) continue;
                    if (f == "无" || f == "没有" || f.StartsWith("没有需要", StringComparison.Ordinal)) continue;
                    bool dup = false;
                    for (int k = 0; k < clean.Count; k++)
                        if (clean[k] == f) { dup = true; break; }
                    if (!dup) clean.Add(f);
                }
                return clean.ToArray();
            }
            catch (Exception ex)
            {
                Log("video learn distill fail " + ex.Message);
                return new string[0];
            }
        }

        /// <summary>往长期记忆里放一条索引；视频细节留在学习笔记里，避免把 memory.txt 撑大。</summary>
        private void VideoLearningRememberFact(LearnedVideo n, bool fromMe, string contact, bool selfWatched)
        {
            if (!dataReady || n == null) return;
            try
            {
                List<string> facts = new List<string>();
                string pet = (profile != null && !string.IsNullOrEmpty(profile.PetName)) ? profile.PetName : "桌宠";
                if (selfWatched)
                    facts.Add(pet + "自己刷抖音时看过视频《" + n.Title + "》");
                else if (fromMe)
                    facts.Add("对方分享过抖音视频《" + n.Title + "》");
                else
                    facts.Add("抖音好友「" + (contact ?? "") + "」分享过视频《" + n.Title + "》");
                if (n.Facts != null && n.Facts.Length > 0)
                    facts.Add("视频《" + n.Title + "》里提到：" + n.Facts[0]);

                string[] incoming = new string[facts.Count];
                for (int i = 0; i < facts.Count; i++)
                {
                    // 自己刷到的是她的经历，不是“对方”的经历；不要套 NormalizeMemory 的对方前缀。
                    incoming[i] = selfWatched
                        ? VideoLearnTrim(facts[i], ChatPersona.MaxMemoryChars)
                        : (fromMe
                            ? ChatPersona.NormalizeMemory(facts[i], profile.UserName)
                            : VideoLearnTrim(facts[i], ChatPersona.MaxMemoryChars));
                }
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                List<ChatMemory> merged = ChatPersona.MergeMemories(MemorySnapshot(), incoming, now);
                lock (memoryGate)
                {
                    memories.Clear();
                    memories.AddRange(merged);
                }
                SaveMemories();
                EnsureLayeredMemory();
                Log("video memory indexed title=" + n.Title);
            }
            catch (Exception ex) { Log("video memory index fail " + ex.Message); }
        }

        private static bool VideoLearningIntent(string text)
        {
            return VideoLogic.VideoRecallIntent(text);
        }

        private static int VideoLearningScore(string userText, LearnedVideo n)
        {
            if (string.IsNullOrEmpty(userText) || n == null) return 0;
            string text = userText.ToLowerInvariant();
            string title = (n.Title ?? "").ToLowerInvariant();
            string author = (n.Author ?? "").ToLowerInvariant();
            string body = (n.Title + " " + n.Author + " " + n.Category + " " + n.Tags + " " + n.Context + " " + string.Join(" ", n.Facts ?? new string[0])).ToLowerInvariant();
            int score = 0;
            if (!string.IsNullOrEmpty(n.Url) && text.IndexOf(n.Url.ToLowerInvariant(), StringComparison.Ordinal) >= 0) score += 100;
            if (title.Length >= 2 && text.IndexOf(title, StringComparison.Ordinal) >= 0) score += 40;
            if (author.Length >= 2 && text.IndexOf(author, StringComparison.Ordinal) >= 0) score += 15;

            HashSet<string> grams = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < text.Length && grams.Count < 80; i++)
            {
                char a = text[i];
                char b = text[i + 1];
                if (!char.IsLetterOrDigit(a) || !char.IsLetterOrDigit(b)) continue;
                grams.Add(text.Substring(i, 2));
            }
            foreach (string g in grams)
            {
                if (title.IndexOf(g, StringComparison.Ordinal) >= 0) score += 3;
                else if (body.IndexOf(g, StringComparison.Ordinal) >= 0) score += 1;
            }
            return score;
        }

        private static string VideoLearnTrim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            if (max > 0 && s.Length > max) s = s.Substring(0, max).Trim() + "…";
            return s;
        }

        /// <summary>本地聊天时按这句话找相关视频笔记；没提到相关话题就不占上下文。</summary>
        private string VideoLearningBuildContext(string userText)
        {
            EnsureVideoLearning();
            List<LearnedVideo> snapshot;
            lock (videoLearnGate) snapshot = new List<LearnedVideo>(learnedVideos);
            if (snapshot.Count == 0) return "";

            List<KeyValuePair<int, LearnedVideo>> scored = new List<KeyValuePair<int, LearnedVideo>>();
            for (int i = 0; i < snapshot.Count; i++)
            {
                int score = VideoLearningScore(userText, snapshot[i]);
                if (score > 0) scored.Add(new KeyValuePair<int, LearnedVideo>(score, snapshot[i]));
            }
            // 只说“看美女”“你怎么不回复”这类短句时，不能被标题里的“美女/怎么”两个字
            // 误判成视频追问；要么有明确视频意图，要么匹配分数足够高。
            scored.Sort(delegate(KeyValuePair<int, LearnedVideo> a, KeyValuePair<int, LearnedVideo> b)
            {
                return b.Key.CompareTo(a.Key);
            });
            int bestScore = scored.Count > 0 ? scored[0].Key : 0;
            if (!VideoLogic.VideoRecallShouldAttach(userText, bestScore)) return "";

            List<LearnedVideo> picked = new List<LearnedVideo>();
            for (int i = 0; i < scored.Count && picked.Count < 3; i++) picked.Add(scored[i].Value);
            if (picked.Count == 0 && VideoLearningIntent(userText))
            {
                for (int i = 0; i < snapshot.Count && picked.Count < 2; i++) picked.Add(snapshot[i]);
            }
            if (picked.Count == 0) return "";

            StringBuilder sb = new StringBuilder();
            sb.Append("【我看过的抖音视频·学习笔记】\n");
            for (int i = 0; i < picked.Count; i++)
            {
                LearnedVideo n = picked[i];
                string displayTitle = VideoLogic.CleanVideoTitle(n.Title);
                if (displayTitle.Length == 0) displayTitle = "未命名视频";
                sb.Append("- 《").Append(displayTitle).Append("》");
                if (!string.IsNullOrEmpty(n.Category)) sb.Append("（").Append(n.Category).Append("）");
                if (!string.IsNullOrEmpty(n.Author)) sb.Append("（").Append(n.Author).Append("）");
                if (!string.IsNullOrEmpty(n.Source))
                {
                    sb.Append("（").Append(n.Source);
                    if (!string.IsNullOrEmpty(n.Contact)) sb.Append("：").Append(n.Contact);
                    sb.Append("）");
                }
                if (!string.IsNullOrEmpty(n.LearnedAt)) sb.Append(" 学习于 ").Append(n.LearnedAt);
                string detail = "";
                if (n.Facts != null && n.Facts.Length > 0)
                {
                    for (int k = 0; k < n.Facts.Length && k < 3; k++)
                    {
                        // 旧笔记里可能留下“包含 upbeat 背景音乐”“时间戳从 00:00…”这类
                        // 非内容条目，不再带进上下文；也不因过滤后为空就退回未清洗原文。
                        if (VideoLogic.IsVideoNoiseFact(n.Facts[k])) continue;
                        detail = detail.Length == 0 ? n.Facts[k] : detail + "；" + n.Facts[k];
                    }
                }
                else detail = n.Context;
                detail = VideoLearnTrim(detail, 280);
                if (detail.Length > 0) sb.Append("：").Append(detail);
                sb.Append('\n');
            }
            sb.Append("这些是我自己看过并记下的。聊到视频、抖音或相关话题时可以自然提起；不要编造笔记里没有的细节，也不要把没看过的视频说成看过。");
            string result = sb.ToString();
            if (result.Length > 1600) result = result.Substring(0, 1600) + "…";
            return result;
        }

        /// <summary>
        /// 最近 2~3 条视频见识的短摘要：不要求这句话提到视频，也让她在合适的话题里
        /// 能想起自己刷到过、分享过或使用者发来的内容；带“不要硬提”的边界。
        /// </summary>
        private string VideoLearningRecentDigest(int maxItems)
        {
            EnsureVideoLearning();
            List<LearnedVideo> snapshot;
            lock (videoLearnGate) snapshot = new List<LearnedVideo>(learnedVideos);
            if (snapshot.Count == 0) return "";
            snapshot.Sort(delegate(LearnedVideo a, LearnedVideo b)
            {
                return string.Compare(b.LearnedAt ?? "", a.LearnedAt ?? "", StringComparison.Ordinal);
            });

            StringBuilder sb = new StringBuilder();
            sb.Append("【最近记下的视频见识】\n");
            int count = 0;
            for (int i = 0; i < snapshot.Count && count < Math.Max(1, maxItems); i++)
            {
                LearnedVideo n = snapshot[i];
                if (n == null) continue;
                string title = VideoLogic.CleanVideoTitle(n.Title);
                if (title.Length == 0) continue;
                sb.Append("- ");
                if (!string.IsNullOrEmpty(n.Source)) sb.Append(n.Source).Append("：");
                sb.Append("《").Append(VideoLearnTrim(title, 40)).Append("》");
                if (!string.IsNullOrEmpty(n.Category)) sb.Append("（").Append(VideoLearnTrim(n.Category, 12)).Append("）");
                string fact = "";
                if (n.Facts != null)
                {
                    for (int k = 0; k < n.Facts.Length; k++)
                    {
                        if (VideoLogic.IsVideoNoiseFact(n.Facts[k])) continue;
                        fact = n.Facts[k];
                        break;
                    }
                }
                if (fact.Length == 0) fact = n.Context ?? "";
                fact = VideoLearnTrim(fact, 90);
                if (fact.Length > 0) sb.Append("：").Append(fact);
                sb.Append('\n');
                count++;
            }
            if (count == 0) return "";
            sb.Append("这些是最近刷到、分享过或使用者发来的视频里记下的；只在聊到相关话题时自然提起，不要每句都扯视频，也不要编造没看过的内容。");
            string result = sb.ToString();
            return result.Length > 700 ? result.Substring(0, 700) + "…" : result;
        }

        private void VideoLearningClear()
        {
            try
            {
                string dir = VideoLearnDirPath();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (Exception ex) { Log("video learn clear fail " + ex.Message); }
            lock (videoLearnGate)
            {
                learnedVideos = new List<LearnedVideo>();
                videoLearnLoaded = false;
            }
        }
    }
}
