// 小小桌宠 · 自我更新
// 每 30 分钟去 GitHub 搜一轮 AI 记忆 / AI 情绪 / AI 架构的资料，交给本地模型提炼成短句，
// 再把能落地的部分应用到：聊天提示词、记忆/性格整理提示词、本地对话模型的小幅调参。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using WF = System.Windows.Forms;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private SelfUpdateConfig selfUpdate;
        private WF.ToolStripMenuItem selfUpdateMenuItem;
        private int selfUpdateBusy;
        private DateTime nextSelfUpdateAt = DateTime.MinValue;
        private bool selfUpdateManual;

        private string SelfUpdateDataRoot
        {
            get { return string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir; }
        }

        private void InitSelfUpdate()
        {
            selfUpdate = SelfUpdateConfig.Load(SelfUpdateDataRoot);
            ApplySelfUpdateRuntime(selfUpdate);
            DateTime now = DateTime.Now;
            if (selfUpdate.LastAttemptAt == DateTime.MinValue)
                nextSelfUpdateAt = now.AddSeconds(30);
            else
                nextSelfUpdateAt = selfUpdate.LastAttemptAt.AddMinutes(SelfUpdateLogic.IntervalMinutes);
            if (nextSelfUpdateAt < now.AddSeconds(20))
                nextSelfUpdateAt = now.AddSeconds(30);
        }

        private void ApplySelfUpdateRuntime(SelfUpdateConfig c)
        {
            if (c == null) return;
            ChatLogic.ApplyModelTuning(c.Temperature, c.TopP, c.TopK, c.FrequencyPenalty);
            ChatPersona.SetSelfUpdateHints(
                SelfUpdateLogic.BuildPromptInjection(c),
                SelfUpdateLogic.BuildMemoryHint(c),
                SelfUpdateLogic.BuildEmotionHint(c));
            AiEngine.ContextSize = SelfUpdateLogic.ClampContextSize(c.ContextSize);
        }

        /// <summary>由 Pet.Maintenance 每次 Tick 调用；到点后在后台线程跑，不卡界面。</summary>
        private void MaybeRunSelfUpdate()
        {
            if (selfUpdate == null || !selfUpdate.Enabled) return;
            DateTime now = DateTime.Now;
            if (nextSelfUpdateAt == DateTime.MinValue)
                nextSelfUpdateAt = now.AddSeconds(30);
            if (now < nextSelfUpdateAt) return;

            bool manual = selfUpdateManual;
            selfUpdateManual = false;
            if (!manual && chatBusy)
            {
                nextSelfUpdateAt = now.AddMinutes(1);
                return;
            }
            if (Interlocked.CompareExchange(ref selfUpdateBusy, 1, 0) != 0) return;
            nextSelfUpdateAt = now.AddMinutes(SelfUpdateLogic.IntervalMinutes);
            Thread t = new Thread(delegate () { SelfUpdateWorker(); });
            t.IsBackground = true;
            t.Name = "pet-self-update";
            t.Start();
        }

        private void TriggerSelfUpdateNow()
        {
            if (selfUpdate == null) return;
            if (!selfUpdate.Enabled)
            {
                selfUpdate.Enabled = true;
                selfUpdate.Save(SelfUpdateDataRoot);
                if (selfUpdateMenuItem != null) selfUpdateMenuItem.Checked = true;
            }
            if (selfUpdateBusy != 0)
            {
                Say("我还在翻资料呢，等会儿。", 4.0);
                return;
            }
            selfUpdateManual = true;
            nextSelfUpdateAt = DateTime.Now;
            Say("好，我去 GitHub 上翻一会儿。", 4.0);
            MaybeRunSelfUpdate();
        }

        private void ShowSelfUpdateReport()
        {
            string root = SelfUpdateDataRoot;
            SelfUpdateConfig c = selfUpdate ?? SelfUpdateConfig.Load(root);
            string text = SelfUpdateLogic.FormatUiSummary(c);
            string reportPath = SelfUpdateConfig.ReportPath(root);
            if (File.Exists(reportPath)) text += "\n\n详细记录：" + reportPath;
            MessageBox.Show(this, text, "小小桌宠 · 自我更新", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void SelfUpdateWorker()
        {
            string rootData = SelfUpdateDataRoot;
            try
            {
                SelfUpdateConfig cfg = selfUpdate ?? SelfUpdateConfig.Load(rootData);
                if (!cfg.Enabled) { Interlocked.Exchange(ref selfUpdateBusy, 0); return; }
                DateTime now = DateTime.Now;
                cfg.LastAttemptAt = now;
                string stateDir = SelfUpdateConfig.StateDir(rootData);
                if (!Directory.Exists(stateDir)) Directory.CreateDirectory(stateDir);

                string[] queries = SelfUpdateLogic.BuildSearchQueries(cfg.Cycle);
                int page = 1 + (Math.Abs(cfg.Cycle) % 3);
                List<GitHubRepoInfo> picked = new List<GitHubRepoInfo>();
                List<string> excerpts = new List<string>();
                List<string> sourceLines = new List<string>();
                for (int i = 0; i < queries.Length; i++)
                {
                    try
                    {
                        string searchUrl = SelfUpdateLogic.BuildSearchUrl(queries[i], page);
                        string json = SelfUpdateHttpGet(searchUrl, 15000, 260000);
                        List<GitHubRepoInfo> repos = SelfUpdateLogic.ParseGithubSearch(json, 6);
                        GitHubRepoInfo pick = null;
                        for (int k = 0; k < repos.Count; k++)
                        {
                            if (!cfg.SeenRepos.Contains(repos[k].FullName)) { pick = repos[k]; break; }
                        }
                        if (pick == null)
                        {
                            Log("selfupdate skip seen query=" + queries[i]);
                            continue;
                        }
                        pick.Topic = SelfUpdateLogic.TopicLabels[i];
                        string readme = "";
                        try { readme = SelfUpdateHttpGet(SelfUpdateLogic.ReadmeUrl(pick), 12000, 140000); }
                        catch (Exception ex)
                        {
                            Log("selfupdate readme fail " + pick.FullName + " " + ex.Message);
                            try { readme = SelfUpdateHttpGet(SelfUpdateLogic.ApiReadmeUrl(pick), 15000, 300000, "application/vnd.github.raw"); }
                            catch (Exception ex2) { Log("selfupdate api readme fail " + pick.FullName + " " + ex2.Message); }
                        }
                        string excerpt = SelfUpdateLogic.ExtractReadmeExcerpt(readme, SelfUpdateLogic.MaxReadmeChars);
                        if (excerpt.Length < 40)
                        {
                            string fallback = SelfUpdateLogic.CleanOneLine(pick.Description, 400);
                            if (pick.Topics.Length > 0) fallback = (fallback + " 标签：" + pick.Topics).Trim();
                            excerpt = fallback;
                        }
                        picked.Add(pick);
                        excerpts.Add(excerpt);
                        cfg.SeenRepos.Add(pick.FullName);
                        while (cfg.SeenRepos.Count > 240) cfg.SeenRepos.RemoveAt(0);
                        sourceLines.Add(pick.Topic + " · " + pick.FullName + " · ★" + pick.Stars);
                        Log("selfupdate source " + pick.Topic + " " + pick.FullName + " excerpt=" + excerpt.Length);
                    }
                    catch (Exception ex)
                    {
                        Log("selfupdate search fail [" + queries[i] + "] " + ex.Message);
                    }
                    if (i + 1 < queries.Length) Thread.Sleep(900);
                }

                if (picked.Count == 0)
                {
                    AppendSelfUpdateHistory(rootData, "本次没有找到新资料（网络不通或结果都看过了）");
                    cfg.Save(rootData);
                    return;
                }

                WriteSelfUpdateSources(rootData, picked, excerpts);

                SelfUpdateLearning learn = null;
                string content = "";
                string aiErr = "";
                try
                {
                    if (AiEngine.EnsureStarted(out aiErr))
                    {
                        string prompt = SelfUpdateLogic.BuildLearningPrompt(picked, excerpts);
                        string reqJson = ChatLogic.BuildRequestJson("local", SelfUpdateLogic.LearningSystemPrompt,
                            new ChatTurn[0], prompt, 420, false, 0.3, 0.9, 40, 0.0);
                        content = SelfUpdatePostLocal(reqJson);
                        learn = SelfUpdateLogic.ParseLearningOutput(content);
                    }
                    else
                    {
                        Log("selfupdate ai not ready " + aiErr);
                    }
                }
                catch (Exception ex)
                {
                    Log("selfupdate model fail " + ex.Message);
                }

                ApplySelfUpdateLearning(rootData, cfg, learn, picked, content, aiErr.Length > 0 ? aiErr : "");
            }
            catch (Exception ex)
            {
                Log("selfupdate worker fail " + ex.Message);
                AppendSelfUpdateHistory(rootData, "失败：" + ex.Message);
                try { if (selfUpdate != null) selfUpdate.Save(rootData); } catch { }
            }
            finally
            {
                Interlocked.Exchange(ref selfUpdateBusy, 0);
            }
        }

        // 合并本轮学习结果并落盘。
        private void ApplySelfUpdateLearning(string rootData, SelfUpdateConfig cfg, SelfUpdateLearning learn,
            IList<GitHubRepoInfo> picked, string content, string aiError)
        {
            if (learn != null)
            {
                List<string> merged;
                merged = SelfUpdateLogic.MergeNotes(cfg.MemoryNotes, learn.MemoryNotes, SelfUpdateLogic.MaxNotesPerCategory);
                cfg.MemoryNotes.Clear(); cfg.MemoryNotes.AddRange(merged);
                merged = SelfUpdateLogic.MergeNotes(cfg.EmotionNotes, learn.EmotionNotes, SelfUpdateLogic.MaxNotesPerCategory);
                cfg.EmotionNotes.Clear(); cfg.EmotionNotes.AddRange(merged);
                merged = SelfUpdateLogic.MergeNotes(cfg.ArchitectureNotes, learn.ArchitectureNotes, SelfUpdateLogic.MaxNotesPerCategory);
                cfg.ArchitectureNotes.Clear(); cfg.ArchitectureNotes.AddRange(merged);
                merged = SelfUpdateLogic.MergeNotes(cfg.PromptNotes, learn.PromptNotes, SelfUpdateLogic.MaxPromptNotes);
                cfg.PromptNotes.Clear(); cfg.PromptNotes.AddRange(merged);
                if (learn.TuningSpecified)
                {
                    if (learn.ContextSize > 0) cfg.ContextSize = SelfUpdateLogic.ClampContextSize(learn.ContextSize);
                    if (learn.Temperature >= 0) cfg.Temperature = SelfUpdateLogic.ClampTemperature(learn.Temperature);
                    if (learn.TopP >= 0) cfg.TopP = SelfUpdateLogic.ClampTopP(learn.TopP);
                    if (learn.TopK > 0) cfg.TopK = SelfUpdateLogic.ClampTopK(learn.TopK);
                    if (learn.FrequencyPenalty >= 0) cfg.FrequencyPenalty = SelfUpdateLogic.ClampFrequencyPenalty(learn.FrequencyPenalty);
                }
            }
            cfg.LastSources.Clear();
            for (int i = 0; i < picked.Count && cfg.LastSources.Count < 3; i++)
                cfg.LastSources.Add(SelfUpdateLogic.CleanOneLine(picked[i].Topic + " · " + picked[i].FullName + " · ★" + picked[i].Stars, 120));
            if (learn != null)
            {
                cfg.Runs++;
                cfg.LastRunAt = DateTime.Now;
            }
            cfg.Cycle++;
            try
            {
                File.WriteAllText(SelfUpdateConfig.ReportPath(rootData),
                    SelfUpdateLogic.FormatReport(cfg, picked, content), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("selfupdate report fail " + ex.Message); }
            AppendSelfUpdateHistory(rootData, (learn != null ? "完成" : "只记了来源") + " sources=" + picked.Count
                + " notes=" + (learn == null ? 0 : learn.MemoryNotes.Count + learn.EmotionNotes.Count + learn.ArchitectureNotes.Count)
                + " tuning=" + SelfUpdateLogic.FormatTuning(cfg)
                + (aiError.Length > 0 ? " ai=" + aiError : ""));
            cfg.Save(rootData);
            ApplySelfUpdateRuntime(cfg);
            Log("selfupdate done sources=" + picked.Count + " runs=" + cfg.Runs);
        }

        // ------------------------------------------------------------ 网络与落盘

        private static string SelfUpdateHttpGet(string url, int timeoutMs, int maxChars)
        {
            return SelfUpdateHttpGet(url, timeoutMs, maxChars, "application/vnd.github+json, text/plain, */*");
        }

        private static string SelfUpdateHttpGet(string url, int timeoutMs, int maxChars, string accept)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "XiaoXiaoPet-SelfUpdate/1.0";
            req.Accept = accept;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.KeepAlive = false;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            {
                char[] buf = new char[4096];
                StringBuilder sb = new StringBuilder();
                while (sb.Length < maxChars)
                {
                    int n = sr.Read(buf, 0, Math.Min(buf.Length, maxChars - sb.Length));
                    if (n <= 0) break;
                    sb.Append(buf, 0, n);
                }
                return sb.ToString();
            }
        }

        private static string SelfUpdatePostLocal(string json)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AiEngine.BaseUrl + "/v1/chat/completions");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 120000;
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
        }

        private void WriteSelfUpdateSources(string rootData, IList<GitHubRepoInfo> picked, IList<string> excerpts)
        {
            try
            {
                string dir = SelfUpdateConfig.StateDir(rootData);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# 自我更新 · 最近一次搜到的资料");
                sb.AppendLine();
                for (int i = 0; i < picked.Count; i++)
                {
                    GitHubRepoInfo r = picked[i];
                    sb.AppendLine("## " + r.Topic + " · " + r.FullName);
                    if (!string.IsNullOrEmpty(r.HtmlUrl)) sb.AppendLine(r.HtmlUrl);
                    if (!string.IsNullOrEmpty(r.Description)) sb.AppendLine(r.Description);
                    sb.AppendLine();
                    if (excerpts != null && i < excerpts.Count) sb.AppendLine(excerpts[i]);
                    sb.AppendLine();
                }
                File.WriteAllText(Path.Combine(dir, "last_sources.md"), sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("selfupdate sources write fail " + ex.Message); }
        }

        private static void AppendSelfUpdateHistory(string rootData, string text)
        {
            try
            {
                string dir = SelfUpdateConfig.StateDir(rootData);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(SelfUpdateConfig.HistoryPath(rootData),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + text + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }
}