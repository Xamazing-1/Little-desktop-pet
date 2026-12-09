// 小小桌宠 · 白名单好友发来视频后的“看一眼再回”
// 入口在 DouyinMonitor：预览是 [视频] 时不再跳过，而是抓链接、录屏、离线拆视频。
// 第一步不再下载原视频：打开视频详情页做网页录屏，保留标题/话题/文案，
// 观看前先截详情页判断类型，再一边录网页画面一边录系统声音。
// 拆解交给 runtime\video\videohelper.exe（Windows 自带 OCR + whisper），
// 关键帧再交给本地 Qwen2.5-VL 补一层人物/动物/动作/场景描述；
// 主程序只负责：录屏、调度、把结果压成一小段视频小传喂给本地 Qwen。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace XiaoxiaoZhuochong
{
    internal sealed class VideoUnderstandingResult
    {
        public string Url = "";
        public string Id = "";
        public string Title = "";
        public string Author = "";
        public string LocalPath = "";
        public string Context = "";
        public string MemoryLine = "";
        public string Category = "";
        public string DetailSummary = "";
        public string DetailScreenshot = "";
        public readonly List<string> Tags = new List<string>();
        public readonly List<string> MatchedKeywords = new List<string>();
        public bool PreferenceMatch;
        public bool Recorded;
    }

    internal sealed partial class PetWindow
    {
        private readonly object douyinVideoGate = new object();
        private bool douyinVideoBusy;
        private string douyinMonitorPendingVideoUrl = "";
        private string douyinVideoCacheDir;

        private string DouyinVideoCacheDir()
        {
            if (!string.IsNullOrEmpty(douyinVideoCacheDir)) return douyinVideoCacheDir;
            string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
            douyinVideoCacheDir = Path.Combine(root, "douyin_videos");
            try { if (!Directory.Exists(douyinVideoCacheDir)) Directory.CreateDirectory(douyinVideoCacheDir); } catch { }
            return douyinVideoCacheDir;
        }

        // ------------------------------------------------------------ 入口：理解一个视频

        private async Task<VideoUnderstandingResult> DouyinUnderstandVideoAsync(string contact, string pageUrl, string incoming,
            bool silent = false, int maxSeconds = 95)
        {
            VideoUnderstandingResult r = new VideoUnderstandingResult();
            bool modal = string.Equals(pageUrl, "modal", StringComparison.OrdinalIgnoreCase);
            r.Url = modal ? "" : DouyinShareLogic.NormalizeUrl(pageUrl);
            if (r.Url.Length == 0 && !modal) r.Url = pageUrl ?? "";
            string seedTitle = incoming ?? "";
            bool looksLikeShareTitle = seedTitle.IndexOf("[分享]", StringComparison.Ordinal) >= 0
                || seedTitle.IndexOf("[视频]", StringComparison.Ordinal) >= 0
                || (seedTitle.Length > 0 && seedTitle.Length <= 30
                    && seedTitle.IndexOf("哈哈", StringComparison.Ordinal) < 0
                    && seedTitle.IndexOf("不是", StringComparison.Ordinal) < 0
                    && seedTitle.IndexOf("怎么", StringComparison.Ordinal) < 0
                    && seedTitle.IndexOf('？') < 0 && seedTitle.IndexOf('?') < 0
                    && seedTitle.IndexOf('。') < 0);
            r.Title = looksLikeShareTitle ? DouyinShareLogic.CleanTitle(seedTitle) : "";

            lock (douyinVideoGate)
            {
                if (douyinVideoBusy)
                {
                    r.Context = "对方发来一个抖音视频，但上一个视频还在处理，先只看到分享文案。";
                    return r;
                }
                douyinVideoBusy = true;
            }

            try
            {
                string id = modal ? ("modal_" + VideoLogic.SafeVideoId(incoming ?? "")) : VideoLogic.SafeVideoId(r.Url);
                r.Id = id;
                if (modal) r.Url = "douyin-modal:" + id;
                string dir = DouyinVideoCacheDir();
                string recDir = Path.Combine(dir, id + ".rec");
                string rawWav = Path.Combine(dir, id + ".audio.wav");
                string probeTxt = Path.Combine(dir, id + ".probe.txt");
                string frames = Path.Combine(dir, id + ".frames");

                VideoPageInfo info = modal
                    ? await DouyinRecordCurrentVideoAsync(id, dir, silent, maxSeconds)
                    : await DouyinRecordVideoAsync(r.Url, id, dir, silent, maxSeconds);
                if (info != null)
                {
                    if (!modal) r.Title = DouyinShareLogic.CleanTitle(info.Title);
                    r.Author = VideoLogic.CleanPromptText(info.Author, 40);
                    r.Category = info.Category ?? "";
                    r.DetailSummary = info.DetailSummary ?? "";
                    r.DetailScreenshot = info.DetailScreenshot ?? "";
                    r.PreferenceMatch = info.PreferenceMatch;
                    for (int i = 0; i < info.Tags.Count; i++) r.Tags.Add(info.Tags[i]);
                    for (int i = 0; i < info.MatchedKeywords.Count; i++) r.MatchedKeywords.Add(info.MatchedKeywords[i]);
                }

                // 同一个作者可能分享很多条视频，不能只用“无法沟通”这类作者名做 modal ID；
                // 用标题、作者、时长合成稳定指纹，避免第二条视频被当成已学过直接跳过。
                if (modal && info != null)
                {
                    string fp = (info.Title ?? "") + "|" + (info.Author ?? "") + "|"
                        + info.Duration.ToString("0.###", CultureInfo.InvariantCulture);
                    string key = VideoLogic.SafeVideoId((incoming ?? "") + "|" + fp);
                    if (key.Length > 0) r.Url = "douyin-modal:" + key;
                    // 弹层里的 info.Title 常常是聊天联系人名，不是视频标题；
                    // 保留 incoming 里的分享作者名，至少不会把小传写成对方的昵称。
                }

                VideoProbeData data = null;
                if (Directory.Exists(recDir) && Directory.GetFiles(recDir, "rec_*.jpg").Length > 0)
                {
                    r.LocalPath = recDir;
                    r.Recorded = true;
                    data = await DouyinRunVideoProbeAsync(id, recDir, rawWav, probeTxt, frames);
                }
                if (data == null) data = new VideoProbeData();
                await DouyinEnrichVideoVisionAsync(data);
                if (r.Title.Length == 0 && info != null) r.Title = DouyinShareLogic.CleanTitle(info.Title);
                if (r.Author.Length == 0 && info != null) r.Author = VideoLogic.CleanPromptText(info.Author, 40);

                r.Context = VideoLogic.BuildContext(data, r.Title, r.Author, r.Url, 760,
                    info != null ? info.Description : "", r.Category, string.Join(" ", r.Tags.ToArray()));
                r.MemoryLine = VideoLogic.BuildMemoryLine(data, r.Title, r.Url);
                try { DouyinWriteVideoNote(id, r, data); } catch { }
                DouyinTrimVideoCache(id);
                Log("douyin video understood contact=" + contact + " id=" + id
                    + " recorded=" + r.Recorded + " frames=" + data.Frames.Count
                    + " asr=" + data.Asr.Length + " ocrFrames=" + CountOcr(data));
                if (modal)
                {
                    await DouyinMonitorCloseVideoAsync();
                    await DouyinMonitorRestoreChatAsync();
                }
                return r;
            }
            catch (Exception ex)
            {
                Log("douyin video understand fail " + ex.Message);
                r.Context = "对方发来一个抖音视频，但这边没加载出来，只看到分享文案。";
                if (modal)
                {
                    try { Task closeTask = DouyinMonitorCloseVideoAsync(); if (closeTask == null) { } } catch { }
                    try { Task restoreTask = DouyinMonitorRestoreChatAsync(); if (restoreTask == null) { } } catch { }
                }
                return r;
            }
            finally
            {
                lock (douyinVideoGate) douyinVideoBusy = false;
            }
        }

        private static int CountOcr(VideoProbeData d)
        {
            int n = 0;
            if (d == null) return 0;
            for (int i = 0; i < d.Frames.Count; i++) if (d.Frames[i].Ocr.Length > 0) n++;
            return n;
        }

        // ------------------------------------------------------------ 视觉模型：给关键帧补画面语义

        private async Task DouyinEnrichVideoVisionAsync(VideoProbeData data)
        {
            if (data == null || data.Frames.Count == 0 || !VisionEngine.Enabled) return;
            if (!VisionEngine.Available)
            {
                Log("douyin vision skipped: models\\vision 下没有主模型/mmproj");
                return;
            }

            List<VideoFrameNote> picked = new List<VideoFrameNote>();
            int total = data.Frames.Count;
            int limit = VisionEngine.MaxFrames <= 0 ? 1 : VisionEngine.MaxFrames;
            if (limit > 3) limit = 3;
            for (int i = 0; i < total && picked.Count < limit; i++)
            {
                int idx;
                if (limit == 1) idx = total / 2;
                else if (picked.Count == 0) idx = 0;
                else if (picked.Count == 1 && limit >= 2) idx = total / 2;
                else idx = total - 1;
                if (idx < 0) idx = 0;
                if (idx >= total) idx = total - 1;
                VideoFrameNote f = data.Frames[idx];
                if (f == null || string.IsNullOrEmpty(f.Path) || !File.Exists(f.Path)) continue;
                if (picked.Contains(f)) continue;
                picked.Add(f);
            }

            if (picked.Count == 0)
            {
                Log("douyin vision skipped: 没有可读的关键帧");
                return;
            }

            try
            {
                bool ok = await Task.Run(new Func<bool>(VisionEngine.EnsureStarted));
                if (!ok)
                {
                    Log("douyin vision model not ready: " + VisionEngine.LastError);
                    return;
                }

                List<string> caps = new List<string>();
                for (int i = 0; i < picked.Count; i++)
                {
                    VideoFrameNote f = picked[i];
                    string path = f.Path;
                    string cap = await Task.Run(new Func<string>(delegate
                    {
                        return VisionEngine.DescribeImage(path);
                    }));
                    if (cap.Length < 4) continue;
                    f.Vision = cap;
                    bool dup = false;
                    for (int k = 0; k < caps.Count; k++)
                        if (caps[k] == cap) { dup = true; break; }
                    if (!dup) caps.Add(cap);
                    // 第一帧已经能说清人物/场景时不再看第二帧：视频回复优先快，
                    // 两帧各十几秒，等两帧足够让好友觉得桌宠“卡住了”。
                    if (caps.Count == 1 && cap.Length >= 26 && i + 1 < picked.Count) break;
                }
                if (caps.Count > 0)
                {
                    data.Vision = VideoLogic.CleanPromptText(string.Join("；", caps.ToArray()), 240);
                    Log("douyin vision ok frames=" + caps.Count + " chars=" + data.Vision.Length);
                }
                else
                {
                    Log("douyin vision returned empty");
                }
            }
            catch (Exception ex)
            {
                Log("douyin vision fail " + ex.Message);
            }
        }

        // ------------------------------------------------------------ 抖音视频页：读标题 + 直链

        private sealed class VideoPageInfo
        {
            public string DirectUrl = "";
            public string Title = "";
            public string Author = "";
            public string Description = "";
            public double Duration;
            public string Category = "";
            public string DetailSummary = "";
            public string DetailScreenshot = "";
            public readonly List<string> Tags = new List<string>();
            public readonly List<string> MatchedKeywords = new List<string>();
            public bool PreferenceMatch;
        }

        // ------------------------------------------------------------ 辅助进程

        private async Task<VideoProbeData> DouyinRunVideoProbeAsync(string id, string recDir, string audio, string output, string frames)
        {
            string helper = Path.Combine(AppDir, "runtime", "video", "videohelper.exe");
            if (!File.Exists(helper)) return new VideoProbeData();
            try
            {
                if (File.Exists(output)) File.Delete(output);
                if (Directory.Exists(frames)) Directory.Delete(frames, true);
                Directory.CreateDirectory(frames);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = helper;
                psi.Arguments = "--frames-in " + Q(recDir)
                    + " --out " + Q(output) + " --frames " + Q(frames);
                if (File.Exists(audio)) psi.Arguments += " --audio " + Q(audio);
                psi.WorkingDirectory = Path.GetDirectoryName(helper);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                bool ok = await Task.Run(new Func<bool>(delegate
                {
                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return false;
                        if (!p.WaitForExit(180000))
                        {
                            try { p.Kill(); } catch { }
                            return false;
                        }
                        return p.ExitCode == 0;
                    }
                }));
                if (!ok) Log("douyin video helper failed");
                return VideoLogic.ParseProbeFile(output);
            }
            catch (Exception ex)
            {
                Log("douyin video helper fail " + ex.Message);
                return new VideoProbeData();
            }
        }

        private static string Q(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
        }

        // ------------------------------------------------------------ 落盘 / 清理

        private void DouyinWriteVideoNote(string id, VideoUnderstandingResult r, VideoProbeData data)
        {
            try
            {
                string dir = DouyinVideoCacheDir();
                string path = Path.Combine(dir, id + ".md");
                StringBuilder b = new StringBuilder();
                b.AppendLine("# 抖音视频 " + id);
                b.AppendLine();
                b.AppendLine("- 链接：" + r.Url);
                if (r.Title.Length > 0) b.AppendLine("- 标题：" + r.Title);
                if (r.Author.Length > 0) b.AppendLine("- 作者：" + r.Author);
                if (r.LocalPath.Length > 0) b.AppendLine("- 本地：" + r.LocalPath);
                b.AppendLine("- 时长：" + data.Duration.ToString("0.##") + " 秒");
                b.AppendLine("- 语音：" + (data.Asr.Length > 0 ? data.Asr : "无"));
                List<string> ocrLines = new List<string>();
                for (int i = 0; i < data.Frames.Count && ocrLines.Count < 6; i++)
                {
                    string text = VideoLogic.CleanPromptText(data.Frames[i].Ocr, 120);
                    if (text.Length >= 2) ocrLines.Add(text);
                }
                if (ocrLines.Count > 0) b.AppendLine("- 画面文字：" + string.Join("；", ocrLines.ToArray()));
                if (data.Vision.Length > 0) b.AppendLine("- 画面（补充）：" + data.Vision);
                b.AppendLine();
                b.AppendLine("## 关键画面");
                for (int i = 0; i < data.Frames.Count; i++)
                {
                    VideoFrameNote f = data.Frames[i];
                    b.AppendLine("- " + f.Time.ToString("0.0") + "s " + f.Look
                        + (f.Vision.Length > 0 ? "；画面：" + f.Vision : "")
                        + (f.Ocr.Length > 0 ? "；文字：" + f.Ocr : ""));
                }
                File.WriteAllText(path, b.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void DouyinTrimVideoCache(string keepId)
        {
            try
            {
                string dir = DouyinVideoCacheDir();
                List<string> files = new List<string>(Directory.GetFiles(dir, "*.mp4"));
                files.Sort(delegate(string a, string b)
                {
                    return File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a));
                });
                for (int i = 0; i < files.Count; i++)
                {
                    if (files.Count - i <= 10) break;
                    if (Path.GetFileNameWithoutExtension(files[i]) == keepId) continue;
                    try { File.Delete(files[i]); } catch { }
                }
                List<string> recs = new List<string>(Directory.GetDirectories(dir, "*.rec"));
                recs.Sort(delegate(string a, string b)
                {
                    return Directory.GetLastWriteTime(b).CompareTo(Directory.GetLastWriteTime(a));
                });
                for (int i = 0; i < recs.Count; i++)
                {
                    if (recs.Count - i <= 10) break;
                    if (Path.GetFileNameWithoutExtension(recs[i]) == keepId) continue;
                    try { Directory.Delete(recs[i], true); } catch { }
                    try { File.Delete(recs[i].Substring(0, recs[i].Length - 4) + ".audio.wav"); } catch { }
                }
                // 详情页截图只留最近 10 张，避免 data\douyin_videos 越攒越大。
                List<string> shots = new List<string>(Directory.GetFiles(dir, "*.detail.jpg"));
                shots.Sort(delegate(string a, string b)
                {
                    return File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a));
                });
                for (int i = 0; i < shots.Count; i++)
                {
                    if (shots.Count - i <= 10) break;
                    if (Path.GetFileNameWithoutExtension(shots[i]).Replace(".detail", "") == keepId) continue;
                    try { File.Delete(shots[i]); } catch { }
                }
            }
            catch { }
        }

        // 回复已经发出去之后，录屏本身就没用了：删掉录屏帧目录、录音和探针文本，
        // 只留一份很小的 .md 文字小记，避免缓存越攒越大。删除失败不影响回复。
        private void DouyinDeleteVideoFiles(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            try
            {
                VideoLogic.DeleteVideoCache(DouyinVideoCacheDir(), id);
                Log("douyin video cleaned id=" + id);
            }
            catch { }
        }

        // ------------------------------------------------------------ WebView2 小工具

        private static async Task<string> DouyinEvalWebAsync(WebView2 web, string js)
        {
            try
            {
                if (web == null || web.CoreWebView2 == null) return "";
                return Unquote(await web.CoreWebView2.ExecuteScriptAsync(js));
            }
            catch { return ""; }
        }

        private static async Task<string> DouyinEvalWebB64Async(WebView2 web, string js)
        {
            string s = await DouyinEvalWebAsync(web, js);
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch { return ""; }
        }
    }
}
