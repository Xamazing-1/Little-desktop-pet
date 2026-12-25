// 小小桌宠 · 自我更新
// 每 30 分钟去 GitHub 搜一轮 AI 记忆 / AI 情绪 / AI 架构的资料，交给本地模型提炼成短句，
// 再把能落地的部分应用到：聊天提示词、记忆/性格整理提示词、本地对话模型的小幅调参。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private SelfUpdateConfig selfUpdate;
        private WF.ToolStripMenuItem selfUpdateMenuItem;
        private WF.ToolStripMenuItem selfUpdateCodeMenuItem;
        private WF.ToolStripMenuItem selfUpdateAskMenuItem;
        private int selfUpdateBusy;
        private DateTime nextSelfUpdateAt = DateTime.MinValue;
        private bool selfUpdateManual;
        private bool selfUpdateForceProposal;
        private DispatcherTimer selfUpdateApplyTimer;

        private string SelfUpdateDataRoot
        {
            get { return string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir; }
        }

        private void InitSelfUpdate()
        {
            string root = SelfUpdateDataRoot;
            selfUpdate = SelfUpdateConfig.Load(root);
            ApplySelfUpdateRuntime(selfUpdate);
            DateTime now = DateTime.Now;
            try
            {
                SelfUpdateProposal pending = SelfUpdateProposal.Load(root);
                if (pending != null)
                {
                    bool expired = pending.CreatedAt != DateTime.MinValue && (now - pending.CreatedAt).TotalHours >= 24;
                    if (pending.Status == "accepted" || pending.Status == "rejected" || expired)
                        SelfUpdateProposal.Clear(root);
                }
            }
            catch { }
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
            if (!manual && (chatBusy || dragging
                || state == St.FeedBase || state == St.FeedReady || state == St.Chew))
            {
                nextSelfUpdateAt = now.AddMinutes(1);
                return;
            }
            if (Interlocked.CompareExchange(ref selfUpdateBusy, 1, 0) != 0) return;
            nextSelfUpdateAt = now.AddMinutes(SelfUpdateLogic.IntervalMinutes);
            try { StartSelfStudy(); }
            catch (Exception ex) { Log("selfupdate study begin fail " + ex.Message); }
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

        private void TriggerSelfUpdateProposalNow()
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
            selfUpdateForceProposal = true;
            nextSelfUpdateAt = DateTime.Now;
            Say("我去 GitHub 翻翻源码，看能不能给自己添点新本事。", 5.0);
            MaybeRunSelfUpdate();
        }

        private void ShowSelfUpdateReport()
        {
            string root = SelfUpdateDataRoot;
            SelfUpdateConfig c = selfUpdate ?? SelfUpdateConfig.Load(root);
            string text = SelfUpdateLogic.FormatUiSummary(c);
            SelfUpdateProposal pending = SelfUpdateProposal.Load(root);
            if (pending != null)
            {
                text += "\n\n待确认更新：" + pending.Title + "（" + SelfUpdateLogic.ProposalStatusText(pending.Status) + "）";
                if (!string.IsNullOrEmpty(pending.Summary)) text += "\n" + pending.Summary;
            }
            try
            {
                string hist = Path.Combine(SelfUpdateConfig.StateDir(root), "history.log");
                if (File.Exists(hist))
                {
                    string[] lines = File.ReadAllLines(hist, Encoding.UTF8);
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        if (lines[i].Trim().Length > 0)
                        {
                            text += "\n\n最近记录：" + lines[i].Trim();
                            break;
                        }
                    }
                }
            }
            catch { }
            string reportPath = SelfUpdateConfig.ReportPath(root);
            if (File.Exists(reportPath)) text += "\n\n详细记录：" + reportPath;
            MessageBox.Show(this, text, "小小桌宠 · 自我更新", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void SelfUpdateWorker()
        {
            string rootData = SelfUpdateDataRoot;
            bool forceProposal = selfUpdateForceProposal;
            selfUpdateForceProposal = false;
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
                List<string> codeBlocks = new List<string>();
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
                        pick.Topic = i < SelfUpdateLogic.TopicLabels.Length ? SelfUpdateLogic.TopicLabels[i] : "资料";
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
                        // 读仓库里的源码文件：先拿 git tree，再挑和记忆 / 情绪 / 架构 / 新功能相关的几份。
                        try
                        {
                            string treeJson = SelfUpdateHttpGet(SelfUpdateLogic.TreeUrl(pick), 15000, 900000);
                            List<GitHubCodeFile> files = SelfUpdateLogic.PickCodeFiles(treeJson, SelfUpdateLogic.MaxCodeFilesPerRepo);
                            for (int fi = 0; fi < files.Count; fi++)
                            {
                                try
                                {
                                    string code = SelfUpdateHttpGet(SelfUpdateLogic.ApiContentUrl(pick, files[fi].Path), 12000, 80000, "application/vnd.github.raw");
                                    string ce = SelfUpdateLogic.ExtractCodeExcerpt(code, SelfUpdateLogic.MaxCodeChars);
                                    if (ce.Length < 80) continue;
                                    string label = "【" + pick.FullName + " · " + files[fi].Path + "】\n";
                                    if (codeBlocks.Count < 8) codeBlocks.Add(label + ce);
                                    Log("selfupdate code " + pick.FullName + " " + files[fi].Path + " chars=" + ce.Length);
                                }
                                catch (Exception cex)
                                {
                                    Log("selfupdate code fail " + pick.FullName + " " + files[fi].Path + " " + cex.Message);
                                }
                            }
                        }
                        catch (Exception tex)
                        {
                            Log("selfupdate tree fail " + pick.FullName + " " + tex.Message);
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

                WriteSelfUpdateSources(rootData, picked, excerpts, codeBlocks);

                SelfUpdateLearning learn = null;
                string content = "";
                string aiErr = "";
                try
                {
                    if (AiEngine.EnsureStarted(out aiErr))
                    {
                        List<string> learningCode = new List<string>();
                        for (int ci = 0; ci < codeBlocks.Count && ci < 4; ci++)
                            learningCode.Add(SelfUpdateLogic.ExtractCodeExcerpt(codeBlocks[ci], 800));
                        string prompt = SelfUpdateLogic.BuildLearningPrompt(picked, excerpts, learningCode);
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
                if (cfg.CodeUpdatesEnabled)
                {
                    try { TryGenerateSelfUpdateProposal(rootData, cfg, picked, codeBlocks, forceProposal); }
                    catch (Exception pex)
                    {
                        Log("selfupdate proposal fail " + pex.Message);
                        AppendSelfUpdateHistory(rootData, "代码提案失败：" + pex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("selfupdate worker fail " + ex.Message);
                AppendSelfUpdateHistory(rootData, "失败：" + ex.Message);
                try { if (selfUpdate != null) selfUpdate.Save(rootData); } catch { }
            }
            finally
            {
                try { Dispatcher.BeginInvoke(new Action(delegate { EndSelfStudy(); })); }
                catch { }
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

        // ------------------------------------------------------------ 代码提案与编译

        private bool CanBuildSelfUpdateSource()
        {
            string srcDir = Path.Combine(AppDir, "src");
            return File.Exists(Path.Combine(srcDir, "build_single.ps1"))
                && File.Exists(Path.Combine(srcDir, "pack_assets.ps1"))
                && File.Exists(Path.Combine(srcDir, "SelfUpdateGenerated.cs"));
        }

        /// <summary>把读到的源码交给本地模型写一版小功能，写入 SelfUpdateGenerated.cs 试编译；
        /// 编译通过后把候选 exe 和源码存到 data\self_update\proposal，源码恢复原样，等抖音确认后再换。</summary>
        private void TryGenerateSelfUpdateProposal(string rootData, SelfUpdateConfig cfg,
            IList<GitHubRepoInfo> picked, IList<string> codeBlocks, bool force)
        {
            if (!CanBuildSelfUpdateSource())
            {
                Log("selfupdate proposal skip: 当前目录没有可编译的源码");
                return;
            }
            DateTime now = DateTime.Now;
            SelfUpdateProposal pending = SelfUpdateProposal.Load(rootData);
            if (pending != null)
            {
                bool active = (pending.Status == "ready" || pending.Status == "asked")
                    && (pending.CreatedAt == DateTime.MinValue || (now - pending.CreatedAt).TotalHours < 24);
                if (active)
                {
                    Log("selfupdate proposal skip: 已有待确认提案 " + pending.Title);
                    return;
                }
                SelfUpdateProposal.Clear(rootData);
                pending = null;
            }
            if (!force && !SelfUpdateLogic.NeedsProposal(cfg.LastProposalAt, now, SelfUpdateLogic.ProposalCooldownHours))
            {
                Log("selfupdate proposal skip: 冷却中");
                return;
            }
            if (codeBlocks == null || codeBlocks.Count == 0)
            {
                Log("selfupdate proposal skip: 没读到源码");
                return;
            }

            string srcFile = Path.Combine(AppDir, "src", "SelfUpdateGenerated.cs");
            string original = File.ReadAllText(srcFile, Encoding.UTF8);
            string proposalDir = SelfUpdateProposal.ProposalDir(rootData);
            if (!Directory.Exists(proposalDir)) Directory.CreateDirectory(proposalDir);
            string buildOutDir = Path.Combine(AppDir, "dist", "self_update");
            string builtExe = Path.Combine(buildOutDir, "小小桌宠.exe");
            string candidatePath = SelfUpdateProposal.CandidateExePath(rootData);
            string previousCode = "";
            string compileError = "";
            string firstTitle = "";
            string firstSummary = "";
            SelfUpdateCodeProposal accepted = null;
            string aiErr = "";
            string failure = "";
            try
            {
                if (!AiEngine.EnsureStarted(out aiErr))
                {
                    Log("selfupdate proposal ai not ready " + aiErr);
                    AppendSelfUpdateHistory(rootData, "代码提案跳过：本地模型没有启动");
                    return;
                }
                for (int attempt = 0; attempt < 3 && accepted == null; attempt++)
                {
                    try
                    {
                        string prompt = SelfUpdateLogic.BuildCodeProposalPrompt(picked, codeBlocks, previousCode, compileError);
                        string reqJson = ChatLogic.BuildRequestJson("local", SelfUpdateLogic.CodeProposalSystemPrompt,
                            new ChatTurn[0], prompt, 1300, false, 0.4, 0.9, 40, 0.0);
                        string raw = SelfUpdatePostLocal(reqJson);
                        SelfUpdateCodeProposal prop = SelfUpdateLogic.ParseCodeProposal(raw);
                        if (prop == null || prop.Title.Length == 0 || prop.Code.Length == 0)
                        {
                            Log("selfupdate proposal none attempt=" + attempt);
                            failure = "模型没有按格式给出代码";
                            break;
                        }
                        if (firstTitle.Length == 0)
                        {
                            firstTitle = prop.Title;
                            firstSummary = prop.Summary;
                        }
                        string reason;
                        if (!SelfUpdateLogic.ValidateGeneratedCode(prop.Code, out reason))
                        {
                            Log("selfupdate proposal reject attempt=" + attempt + " " + reason);
                            failure = "代码校验没通过：" + reason;
                            previousCode = prop.Code;
                            compileError = "代码校验没通过：" + reason;
                            continue;
                        }
                        File.WriteAllText(srcFile, prop.Code.TrimEnd() + "\n", new UTF8Encoding(false));
                        string buildErr;
                        bool built = RunSelfUpdateBuild(builtExe, out buildErr);
                        Log("selfupdate proposal build attempt=" + attempt + " ok=" + built);
                        if (built)
                        {
                            File.Copy(builtExe, candidatePath, true);
                            File.WriteAllText(SelfUpdateProposal.CodePath(rootData), prop.Code.TrimEnd() + "\n", new UTF8Encoding(false));
                            accepted = prop;
                            break;
                        }
                        previousCode = prop.Code;
                        compileError = buildErr;
                        failure = "编译没通过：" + buildErr;
                    }
                    catch (Exception aex)
                    {
                        Log("selfupdate proposal attempt fail " + aex.Message);
                        compileError = aex.Message;
                        failure = "生成代码出错：" + aex.Message;
                    }
                }
            }
            finally
            {
                try { File.WriteAllText(srcFile, original, new UTF8Encoding(false)); } catch { }
            }

            cfg.LastProposalAt = DateTime.Now;
            if (accepted == null)
            {
                cfg.Save(rootData);
                string failNote = string.IsNullOrEmpty(failure)
                    ? "代码提案未通过编译或资料不适合，未改动程序"
                    : "代码提案未通过：" + SelfUpdateLogic.CleanOneLine(failure, 120) + "，未改动程序";
                AppendSelfUpdateHistory(rootData, failNote);
                return;
            }

            if (firstTitle.Length > 0)
            {
                accepted.Title = firstTitle;
                if (firstSummary.Length > 0) accepted.Summary = firstSummary;
            }
            string title = SelfUpdateLogic.CleanProposalTitle(accepted.Title);
            string summary = SelfUpdateLogic.CleanProposalSummary(accepted.Summary);
            SelfUpdateProposal proposal = new SelfUpdateProposal();
            proposal.Status = "ready";
            proposal.CreatedAt = DateTime.Now;
            proposal.Title = title;
            proposal.Summary = summary;
            proposal.Question = SelfUpdateLogic.BuildDouyinProposalQuestion(title, summary);
            proposal.SourceRepo = (picked != null && picked.Count > 0 && picked[0] != null) ? picked[0].FullName : "";
            proposal.Save(rootData);
            cfg.ProposalsMade++;
            cfg.Save(rootData);
            AppendSelfUpdateHistory(rootData, "代码提案待确认：" + title + "（" + summary + "）");
            Log("selfupdate proposal ready title=" + title);
        }

        private bool RunSelfUpdateBuild(string candidateExe, out string error)
        {
            error = "";
            try
            {
                string outDir = Path.GetDirectoryName(candidateExe);
                if (Directory.Exists(outDir))
                {
                    try
                    {
                        string old = Path.Combine(outDir, "小小桌宠.exe");
                        if (File.Exists(old)) File.Delete(old);
                    }
                    catch { }
                }
                string script = Path.Combine(AppDir, "src", "build_single.ps1");
                string shell = ResolveBuildShell();
                ProcessStartInfo psi = new ProcessStartInfo(shell,
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -OutDir \"" + outDir + "\"");
                psi.WorkingDirectory = AppDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(180000))
                    {
                        try { p.Kill(); } catch { }
                        error = "编译超时";
                        return false;
                    }
                    string combined = ((outTask.Result ?? "") + "\n" + (errTask.Result ?? "")).Trim();
                    if (p.ExitCode != 0)
                    {
                        error = TailText(combined, 700);
                        return false;
                    }
                    if (!File.Exists(candidateExe) || new FileInfo(candidateExe).Length < 50L * 1024 * 1024)
                    {
                        error = "编译输出不完整";
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "无法启动编译脚本：" + ex.Message;
                return false;
            }
        }

        // 不能假设机器装了 PowerShell 7：正常从桌面启动时 PATH 里通常只有系统自带的 Windows PowerShell。
        private static string ResolveBuildShell()
        {
            try
            {
                string winPs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    @"WindowsPowerShell\v1.0\powershell.exe");
                if (File.Exists(winPs)) return winPs;
            }
            catch { }
            return "powershell.exe";
        }

        private static string TailText(string s, int max)
        {
            s = (s ?? "").Trim();
            if (max < 20) max = 20;
            if (s.Length <= max) return s;
            return s.Substring(s.Length - max);
        }

        /// <summary>主人同意后：把候选源码放回 src，启动一个隐藏脚本等当前进程退出后换上候选 exe 并重启。</summary>
        private void ScheduleSelfUpdateApply()
        {
            if (selfUpdateApplyTimer != null) return;
            selfUpdateApplyTimer = new DispatcherTimer();
            selfUpdateApplyTimer.Interval = TimeSpan.FromSeconds(3);
            selfUpdateApplyTimer.Tick += delegate
            {
                try { selfUpdateApplyTimer.Stop(); } catch { }
                selfUpdateApplyTimer = null;
                ApplySelfUpdateAndRestart();
            };
            selfUpdateApplyTimer.Start();
        }

        private void ApplySelfUpdateAndRestart()
        {
            string rootData = SelfUpdateDataRoot;
            string codePath = SelfUpdateProposal.CodePath(rootData);
            string candidate = SelfUpdateProposal.CandidateExePath(rootData);
            string srcFile = Path.Combine(AppDir, "src", "SelfUpdateGenerated.cs");
            if (!File.Exists(candidate) || !File.Exists(codePath) || !File.Exists(srcFile))
            {
                Log("selfupdate apply skip: 候选文件不存在");
                return;
            }
            try
            {
                File.Copy(codePath, srcFile, true);
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                int pid = Process.GetCurrentProcess().Id;
                string proposalDir = SelfUpdateProposal.ProposalDir(rootData);
                if (!Directory.Exists(proposalDir)) Directory.CreateDirectory(proposalDir);
                string backup = Path.Combine(proposalDir, "backup.exe");
                string scriptPath = Path.Combine(proposalDir, "apply_update.ps1");
                string logPath = SelfUpdateProposal.ApplyLogPath(rootData);
                StringBuilder sc = new StringBuilder();
                sc.AppendLine("param([int]$WaitPid,[string]$Candidate,[string]$Target,[string]$Backup,[string]$Launch,[string]$LogPath)");
                sc.AppendLine("function Write-Log($m) { try { Add-Content -LiteralPath $LogPath -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $m) -Encoding UTF8 } catch {} }");
                sc.AppendLine("try {");
                sc.AppendLine("  $deadline = (Get-Date).AddSeconds(25)");
                sc.AppendLine("  while ((Get-Process -Id $WaitPid -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 400 }");
                sc.AppendLine("  Start-Sleep -Milliseconds 600");
                sc.AppendLine("  if (Test-Path -LiteralPath $Target) { Copy-Item -LiteralPath $Target -Destination $Backup -Force }");
                sc.AppendLine("  Copy-Item -LiteralPath $Candidate -Destination $Target -Force");
                sc.AppendLine("  Write-Log 'updated'");
                sc.AppendLine("  Start-Process -FilePath $Launch -WorkingDirectory (Split-Path -Parent $Launch)");
                sc.AppendLine("} catch {");
                sc.AppendLine("  Write-Log ('fail ' + $_.Exception.Message)");
                sc.AppendLine("  try { if (Test-Path -LiteralPath $Launch) { Start-Process -FilePath $Launch -WorkingDirectory (Split-Path -Parent $Launch) } } catch {}");
                sc.AppendLine("}");
                File.WriteAllText(scriptPath, sc.ToString(), new UTF8Encoding(true));
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\""
                    + " -WaitPid " + pid
                    + " -Candidate \"" + candidate + "\""
                    + " -Target \"" + exePath + "\""
                    + " -Backup \"" + backup + "\""
                    + " -Launch \"" + exePath + "\""
                    + " -LogPath \"" + logPath + "\"");
                psi.WorkingDirectory = AppDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Log("selfupdate apply scheduled pid=" + pid);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    try { Application.Current.Shutdown(); } catch { }
                }));
            }
            catch (Exception ex)
            {
                Log("selfupdate apply fail " + ex.Message);
            }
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

        private void WriteSelfUpdateSources(string rootData, IList<GitHubRepoInfo> picked, IList<string> excerpts, IList<string> codeBlocks)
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
                if (codeBlocks != null && codeBlocks.Count > 0)
                {
                    sb.AppendLine("# 源码摘录（已截断）");
                    sb.AppendLine();
                    for (int i = 0; i < codeBlocks.Count; i++)
                    {
                        sb.AppendLine(codeBlocks[i]);
                        sb.AppendLine();
                    }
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