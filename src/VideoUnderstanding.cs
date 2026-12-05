// 小小桌宠 · 白名单好友发来视频后的“看一眼再回”
// 入口在 DouyinMonitor：预览是 [视频] 时不再跳过，而是抓链接、下载、离线拆视频。
// 拆解本身交给 runtime\video\videohelper.exe（Windows 自带 Media Foundation + OCR + 语音识别），
// 主程序只负责：拿链接、下载、调度、把结果压成一小段视频小传喂给本地 Qwen。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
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
        public bool Downloaded;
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
                string mp4 = Path.Combine(dir, id + ".mp4");
                string probeTxt = Path.Combine(dir, id + ".probe.txt");
                string frames = Path.Combine(dir, id + ".frames");

                VideoPageInfo info = null;
                if (!File.Exists(mp4) || new FileInfo(mp4).Length < 32 * 1024)
                {
                    info = await DouyinProbeVideoPageAsync(r.Url);
                    if (info != null)
                    {
                        r.Title = DouyinShareLogic.CleanTitle(info.Title);
                        r.Author = VideoLogic.CleanPromptText(info.Author, 40);
                        if (info.DirectUrl.Length > 0 && info.DirectUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        {
                            r.Downloaded = await DouyinDownloadVideoAsync(info.DirectUrl, mp4);
                        }
                    }
                }

                VideoProbeData data = null;
                if (File.Exists(mp4) && new FileInfo(mp4).Length > 32 * 1024)
                {
                    r.LocalPath = mp4;
                    data = await DouyinRunVideoProbeAsync(mp4, probeTxt, frames);
                }
                if (data == null) data = new VideoProbeData();
                if (r.Title.Length == 0 && info != null) r.Title = DouyinShareLogic.CleanTitle(info.Title);
                if (r.Author.Length == 0 && info != null) r.Author = VideoLogic.CleanPromptText(info.Author, 40);

                r.Context = VideoLogic.BuildContext(data, r.Title, r.Author, r.Url, 760);
                r.MemoryLine = VideoLogic.BuildMemoryLine(data, r.Title, r.Url);
                try { DouyinWriteVideoNote(id, r, data); } catch { }
                DouyinTrimVideoCache(id);
                Log("douyin video understood contact=" + contact + " id=" + id
                    + " downloaded=" + r.Downloaded + " frames=" + data.Frames.Count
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
        }

        private async Task<VideoPageInfo> DouyinProbeVideoPageAsync(string pageUrl)
        {
            if (string.IsNullOrEmpty(pageUrl)) return null;
            Window w = null;
            WebView2 web = null;
            try
            {
                CoreWebView2Environment env = await EnsureDouyinEnvAsync();
                w = new Window();
                w.Title = "抖音视频读取";
                w.Width = 960;
                w.Height = 720;
                w.Left = -32000;
                w.Top = -32000;
                w.WindowStyle = WindowStyle.ToolWindow;
                w.ResizeMode = ResizeMode.NoResize;
                w.ShowInTaskbar = false;
                w.ShowActivated = false;
                web = new WebView2();
                w.Content = web;
                w.Show();
                await web.EnsureCoreWebView2Async(env);
                if (web.CoreWebView2 == null) return null;

                string mediaUrl = "";
                web.CoreWebView2.WebResourceResponseReceived += delegate(object s, CoreWebView2WebResourceResponseReceivedEventArgs e)
                {
                    try
                    {
                        string u = e.Request == null ? "" : e.Request.Uri;
                        if (string.IsNullOrEmpty(u)) return;
                        string low = u.ToLowerInvariant();
                        if (low.IndexOf(".mp4", StringComparison.Ordinal) >= 0
                            || low.IndexOf(".m3u8", StringComparison.Ordinal) >= 0
                            || low.IndexOf("mime_type=video", StringComparison.Ordinal) >= 0)
                        {
                            if (mediaUrl.Length == 0) mediaUrl = u;
                        }
                    }
                    catch { }
                };
                web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
                {
                    try { e.Handled = true; } catch { }
                };
                web.CoreWebView2.Navigate(pageUrl);

                string src = "";
                string meta = "";
                for (int i = 0; i < 40; i++)
                {
                    await Task.Delay(500);
                    src = await DouyinEvalWebAsync(web, @"(function(){
                        try{var v=document.querySelector('video');return v?(v.currentSrc||v.src||''):'';}catch(e){return '';}
                    })()");
                    if (src.Length > 0 && src != "about:blank") break;
                }

                meta = await DouyinEvalWebB64Async(web, @"(function(){
                    try{
                        function txt(sels){
                            for(var i=0;i<sels.length;i++){
                                var el=document.querySelector(sels[i]);
                                if(!el) continue;
                                var t=(el.innerText||el.textContent||'').trim();
                                if(t) return t;
                            }
                            return '';
                        }
                        var v=document.querySelector('video');
                        var src=v?(v.currentSrc||v.src||''):'';
                        var title=txt(['[data-e2e=video-desc]','[data-e2e=feed-video-desc]','[data-e2e=video-title]','h1']);
                        if(!title){var m=document.querySelector('meta[property=""og:title""]');title=m?(m.content||''):'';}
                        if(!title) title=document.title||'';
                        var author=txt(['[data-e2e=video-author]','[data-e2e=author-name]','[data-e2e=user-name]']);
                        var desc=txt(['[data-e2e=video-desc]','[data-e2e=feed-video-desc]']);
                        var perf=[];
                        try{
                            var es=performance.getEntriesByType('resource');
                            for(var i=0;i<es.length && perf.length<8;i++){
                                var n=es[i].name||'';
                                if(n.indexOf('.mp4')>=0||n.indexOf('mime_type=video')>=0) perf.push(n);
                            }
                        }catch(e){}
                        return btoa(unescape(encodeURIComponent([src,title,author,desc,perf.join('|')].join('\n))));
                    }catch(e){return btoa('');}
                })()");

                VideoPageInfo info = new VideoPageInfo();
                string[] parts = (meta ?? "").Split('\n');
                string vSrc = parts.Length > 0 ? parts[0].Trim() : "";
                info.Title = parts.Length > 1 ? parts[1].Trim() : "";
                info.Author = parts.Length > 2 ? parts[2].Trim() : "";
                info.Description = parts.Length > 3 ? parts[3].Trim() : "";
                string perf = parts.Length > 4 ? parts[4].Trim() : "";

                if (vSrc.StartsWith("http", StringComparison.OrdinalIgnoreCase)) info.DirectUrl = vSrc;
                if (info.DirectUrl.Length == 0 && mediaUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)) info.DirectUrl = mediaUrl;
                if (info.DirectUrl.Length == 0 && perf.Length > 0)
                {
                    string[] ps = perf.Split('|');
                    for (int i = 0; i < ps.Length; i++)
                        if (ps[i].StartsWith("http", StringComparison.OrdinalIgnoreCase)) { info.DirectUrl = ps[i]; break; }
                }
                Log("douyin video probe title=" + info.Title + " direct=" + (info.DirectUrl.Length > 0 ? "yes" : "no"));
                return info;
            }
            catch (Exception ex)
            {
                Log("douyin video probe fail " + ex.Message);
                return null;
            }
            finally
            {
                try { if (w != null) w.Close(); } catch { }
                try { if (web != null) web.Dispose(); } catch { }
            }
        }

        // ------------------------------------------------------------ 下载

        private async Task<bool> DouyinDownloadVideoAsync(string directUrl, string savePath)
        {
            string tmp = savePath + ".part";
            try
            {
                string cookie = "";
                try
                {
                    if (douyinMonitorWeb != null && douyinMonitorWeb.CoreWebView2 != null)
                    {
                        List<CoreWebView2Cookie> list = await douyinMonitorWeb.CoreWebView2.CookieManager.GetCookiesAsync("https://www.douyin.com/");
                        StringBuilder b = new StringBuilder();
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (b.Length > 0) b.Append("; ");
                            b.Append(list[i].Name).Append('=').Append(list[i].Value);
                        }
                        cookie = b.ToString();
                    }
                }
                catch { }

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(directUrl);
                req.Method = "GET";
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
                req.Referer = "https://www.douyin.com/";
                req.Accept = "*/*";
                req.Proxy = null;
                req.KeepAlive = false;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (cookie.Length > 0) req.Headers[HttpRequestHeader.Cookie] = cookie;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return false;
                    long len = resp.ContentLength;
                    if (len > 200L * 1024 * 1024) { Log("douyin video too large " + len); return false; }
                    string ct = resp.ContentType ?? "";
                    if (ct.IndexOf("text", StringComparison.OrdinalIgnoreCase) >= 0
                        || ct.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                    using (Stream rs = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[81920];
                        long total = 0;
                        while (true)
                        {
                            int n = rs.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            total += n;
                            if (total > 200L * 1024 * 1024) return false;
                            fs.Write(buf, 0, n);
                        }
                    }
                }
                if (!File.Exists(tmp) || new FileInfo(tmp).Length < 32 * 1024) return false;
                if (File.Exists(savePath)) File.Delete(savePath);
                File.Move(tmp, savePath);
                Log("douyin video downloaded bytes=" + new FileInfo(savePath).Length);
                return true;
            }
            catch (Exception ex)
            {
                Log("douyin video download fail " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        // ------------------------------------------------------------ 辅助进程

        private async Task<VideoProbeData> DouyinRunVideoProbeAsync(string mp4, string output, string frames)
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
                psi.Arguments = "--in " + Q(mp4) + " --out " + Q(output) + " --frames " + Q(frames);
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
            }
            catch { }
        }

        // 回复已经发出去之后，视频本身就没用了：删掉 mp4、抽帧目录和探针文本，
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
