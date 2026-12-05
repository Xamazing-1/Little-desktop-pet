// 小小桌宠 · 白名单好友发来视频后的“看一眼再回”
// 入口在 DouyinMonitor：预览是 [视频] 时不再跳过，而是抓链接、录屏、离线拆视频。
// 第一步不再下载原视频：打开视频页，把播放器铺满屏幕外窗口，一边录画面一边录系统声音。
// 拆解交给 runtime\video\videohelper.exe（Windows 自带 OCR + whisper），
// 主程序只负责：录屏、调度、把结果压成一小段视频小传喂给本地 Qwen。

using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        public string Title = "";
        public string Author = "";
        public string LocalPath = "";
        public string Context = "";
        public string MemoryLine = "";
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

        private async Task<VideoUnderstandingResult> DouyinUnderstandVideoAsync(string contact, string pageUrl, string incoming)
        {
            VideoUnderstandingResult r = new VideoUnderstandingResult();
            r.Url = DouyinShareLogic.NormalizeUrl(pageUrl);
            if (r.Url.Length == 0) r.Url = pageUrl ?? "";
            r.Title = DouyinShareLogic.CleanTitle(incoming ?? "");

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
                string id = VideoLogic.SafeVideoId(r.Url);
                string dir = DouyinVideoCacheDir();
                string recDir = Path.Combine(dir, id + ".rec");
                string rawWav = Path.Combine(dir, id + ".audio.wav");
                string probeTxt = Path.Combine(dir, id + ".probe.txt");
                string frames = Path.Combine(dir, id + ".frames");

                VideoPageInfo info = await DouyinRecordVideoAsync(r.Url, id, dir);
                if (info != null)
                {
                    r.Title = DouyinShareLogic.CleanTitle(info.Title);
                    r.Author = VideoLogic.CleanPromptText(info.Author, 40);
                }

                VideoProbeData data = null;
                if (Directory.Exists(recDir) && Directory.GetFiles(recDir, "rec_*.jpg").Length > 0)
                {
                    r.LocalPath = recDir;
                    r.Recorded = true;
                    data = await DouyinRunVideoProbeAsync(id, recDir, rawWav, probeTxt, frames);
                }
                if (data == null) data = new VideoProbeData();
                if (r.Title.Length == 0 && info != null) r.Title = DouyinShareLogic.CleanTitle(info.Title);
                if (r.Author.Length == 0 && info != null) r.Author = VideoLogic.CleanPromptText(info.Author, 40);

                r.Context = VideoLogic.BuildContext(data, r.Title, r.Author, r.Url, 760);
                r.MemoryLine = VideoLogic.BuildMemoryLine(data, r.Title, r.Url);
                try { DouyinWriteVideoNote(id, r, data); } catch { }
                DouyinTrimVideoCache(id);
                Log("douyin video understood contact=" + contact + " id=" + id
                    + " recorded=" + r.Recorded + " frames=" + data.Frames.Count
                    + " asr=" + data.Asr.Length + " ocrFrames=" + CountOcr(data));
                return r;
            }
            catch (Exception ex)
            {
                Log("douyin video understand fail " + ex.Message);
                r.Context = "对方发来一个抖音视频，但这边没加载出来，只看到分享文案。";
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

        // ------------------------------------------------------------ 抖音视频页：读标题 + 直链

        private sealed class VideoPageInfo
        {
            public string DirectUrl = "";
            public string Title = "";
            public string Author = "";
            public string Description = "";
            public double Duration;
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
                b.AppendLine();
                b.AppendLine("## 关键画面");
                for (int i = 0; i < data.Frames.Count; i++)
                {
                    VideoFrameNote f = data.Frames[i];
                    b.AppendLine("- " + f.Time.ToString("0.0") + "s " + f.Look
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
