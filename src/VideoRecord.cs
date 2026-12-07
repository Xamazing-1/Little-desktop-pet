// 小小桌宠 · 视频理解第一步：录屏，不再下载原视频
// 打开抖音视频页，把播放器铺满一个屏幕外的 WebView2 窗口，
// 一边采集 WebView 画面（JPEG 序列），一边用 WASAPI loopback 录系统声音。
// 录完把帧序列和 wav 交给 videohelper，由它做抽关键帧、OCR 和语音转写。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using NAudio.Wave;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private async Task<VideoPageInfo> DouyinRecordVideoAsync(string pageUrl, string id, string dir,
            bool silent = false, int maxSeconds = 95)
        {
            return await DouyinRecordVideoCoreAsync(pageUrl, id, dir, false, silent, maxSeconds);
        }

        private async Task<VideoPageInfo> DouyinRecordCurrentVideoAsync(string id, string dir,
            bool silent = false, int maxSeconds = 95)
        {
            return await DouyinRecordVideoCoreAsync("", id, dir, true, silent, maxSeconds);
        }

        private async Task<VideoPageInfo> DouyinRecordVideoCoreAsync(string pageUrl, string id, string dir,
            bool reuse, bool silent, int maxSeconds)
        {
            if (reuse && (douyinMonitorWeb == null || douyinMonitorWeb.CoreWebView2 == null)) return null;
            if (!reuse && string.IsNullOrEmpty(pageUrl)) return null;
            string recDir = Path.Combine(dir, id + ".rec");
            string rawWav = Path.Combine(dir, id + ".audio.wav");
            string manifest = Path.Combine(recDir, "manifest.txt");
            try { if (Directory.Exists(recDir)) Directory.Delete(recDir, true); } catch { }
            try { if (File.Exists(rawWav)) File.Delete(rawWav); } catch { }
            Directory.CreateDirectory(recDir);

            Window w = null;
            WebView2 web = null;
            WasapiLoopbackCapture audio = null;
            WaveFileWriter audioWriter = null;
            object audioLock = new object();
            bool audioStopped = false;
            try
            {
                CoreWebView2Environment env = await EnsureDouyinEnvAsync();
                if (reuse)
                {
                    web = douyinMonitorWeb;
                    try
                    {
                        if (douyinMonitorWin != null)
                        {
                            douyinMonitorWin.Left = 0;
                            douyinMonitorWin.Top = 0;
                            douyinMonitorWin.Width = 540;
                            douyinMonitorWin.Height = 960;
                            douyinMonitorWin.Opacity = 0.02;
                            douyinMonitorWin.Topmost = false;
                            douyinMonitorWin.Show();
                        }
                    }
                    catch { }
                }
                else
                {
                    w = new Window();
                    w.Title = "抖音视频录屏";
                    w.Width = 540;
                    w.Height = 960;
                    w.Left = 0;
                    w.Top = 0;
                    w.Opacity = 0.02;
                    w.WindowStyle = WindowStyle.None;
                    w.ResizeMode = ResizeMode.NoResize;
                    w.ShowInTaskbar = false;
                    w.ShowActivated = false;
                    w.Topmost = true;
                    web = new WebView2();
                    w.Content = web;
                    w.Show();
                    await web.EnsureCoreWebView2Async(env);
                    if (web.CoreWebView2 == null) return null;

                    web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
                    {
                        try { e.Handled = true; } catch { }
                    };
                    web.CoreWebView2.Navigate(pageUrl);
                }

                string src = "";
                for (int i = 0; i < 40; i++)
                {
                    await Task.Delay(500);
                    src = await DouyinEvalWebAsync(web, @"(function(){
                        try{var v=document.querySelector('video');return v?(v.currentSrc||v.src||''):'';}catch(e){return '';}
                    })()");
                    if (src.Length > 0 && src != "about:blank") break;
                }

                VideoPageInfo info = await DouyinReadVideoMetaAsync(web);
                if (info == null) info = new VideoPageInfo();

                double duration = await DouyinEvalNumberAsync(web, "document.querySelector('video')?document.querySelector('video').duration:0");
                bool durationKnown = !(double.IsNaN(duration) || double.IsInfinity(duration) || duration <= 0 || duration > 600);
                if (!durationKnown) duration = 60;
                info.Duration = duration;

                int vw = (int)await DouyinEvalNumberAsync(web, "document.querySelector('video')?document.querySelector('video').videoWidth:0");
                int vh = (int)await DouyinEvalNumberAsync(web, "document.querySelector('video')?document.querySelector('video').videoHeight:0");
                int targetW = 540, targetH = 960;
                if (vw > 0 && vh > 0)
                {
                    if (vw >= vh) { targetW = 960; targetH = Math.Max(360, (int)Math.Round(960.0 * vh / vw)); }
                    else { targetH = 960; targetW = Math.Max(360, (int)Math.Round(960.0 * vw / vh)); }
                }
                try
                {
                    if (w != null) w.Dispatcher.Invoke(new Action(delegate { w.Width = targetW; w.Height = targetH; }));
                }
                catch { }
                await Task.Delay(400);

                if (!silent)
                {
                    try
                    {
                        audio = new WasapiLoopbackCapture();
                        audioWriter = new WaveFileWriter(rawWav, audio.WaveFormat);
                        audio.DataAvailable += delegate(object s, WaveInEventArgs e)
                        {
                            lock (audioLock)
                            {
                                if (audioStopped || audioWriter == null) return;
                                try { audioWriter.Write(e.Buffer, 0, e.BytesRecorded); } catch { }
                            }
                        };
                        audio.StartRecording();
                        Log("douyin video record audio on " + audio.WaveFormat);
                    }
                    catch (Exception ex)
                    {
                        Log("douyin video record audio fail " + ex.Message);
                        try { if (audio != null) audio.Dispose(); } catch { }
                        try { if (audioWriter != null) audioWriter.Dispose(); } catch { }
                        audio = null;
                        audioWriter = null;
                    }
                }

                // 播放器铺满窗口，去掉页面其余部分，录屏里只留视频画面。
                // 弹层本身已经全屏时不要再拆 DOM：把 video 挪出 React 容器会导致 CapturePreview 录到黑屏。
                string prep = reuse
                    ? @"(function(){
                        try{
                            var v=document.querySelector('[class*=""commonModalFullScreen""] video, video');
                            if(!v) return '';
                            v.controls=false;
                            v.loop=false;
                            v.muted=false;
                            v.volume=1;
                            try{ v.currentTime=0; }catch(e){}
                            try{ v.play(); }catch(e){}
                            return 'ok';
                        }catch(e){return '';}
                    })()"
                    : @"(function(){
                        try{
                            var v=document.querySelector('video');
                            if(!v) return '';
                            document.documentElement.style.background='#000';
                            document.body.style.background='#000';
                            document.body.style.overflow='hidden';
                            v.controls=false;
                            v.loop=false;
                            v.muted=false;
                            v.volume=1;
                            v.style.position='fixed';
                            v.style.left='0';
                            v.style.top='0';
                            v.style.width='100vw';
                            v.style.height='100vh';
                            v.style.objectFit='contain';
                            v.style.background='#000';
                            v.style.zIndex='2147483647';
                            try{ v.currentTime=0; }catch(e){}
                            try{ v.play(); }catch(e){}
                            return 'ok';
                        }catch(e){return '';}
                    })()";
                if (silent)
                {
                    // 自己刷推荐页时静音观看，不突然外放；没有音频轨，后面只能靠画面/OCR。
                    prep = prep.Replace("v.muted=false", "v.muted=true").Replace("v.volume=1", "v.volume=0");
                }
                await DouyinEvalUserGestureAsync(web, prep);
                await Task.Delay(300);
                Log("douyin video prep done reuse=" + reuse + " modal=" + (reuse ? "yes" : "no"));

                List<string> lines = new List<string>();
                lines.Add("DURATION\t" + duration.ToString("0.###", CultureInfo.InvariantCulture));
                Stopwatch sw = Stopwatch.StartNew();
                int idx = 0;
                double lastT = 0;
                int hardLimitMs = Math.Max(5000, maxSeconds) * 1000;
                while (sw.ElapsedMilliseconds < hardLimitMs && idx < 400)
                {
                    string state = await DouyinEvalWebAsync(web, @"(function(){
                        try{
                            var v=document.querySelector('video');
                            if(!v) return '';
                            return JSON.stringify({t:v.currentTime||0,d:v.duration||0,e:!!v.ended,p:!!v.paused});
                        }catch(e){return '';}
                    })()");
                    double t = DouyinJsonNumber(state, "t");
                    double d = DouyinJsonNumber(state, "d");
                    if (t > lastT) lastT = t;
                    if (state.IndexOf("\"e\":true", StringComparison.Ordinal) >= 0) break;
                    if (duration > 0.5 && t >= duration - 0.12) break;

                    try
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
                            byte[] bytes = ms.ToArray();
                            if (bytes.Length > 1024)
                            {
                                string name = "rec_" + idx.ToString("0000") + ".jpg";
                                File.WriteAllBytes(Path.Combine(recDir, name), bytes);
                                lines.Add(t.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + name);
                                idx++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("douyin video record frame fail " + ex.Message);
                    }
                    await Task.Delay(180);
                }

                lock (audioLock) { audioStopped = true; }
                try { if (audio != null) audio.StopRecording(); } catch { }
                Thread.Sleep(120);
                try { if (audio != null) audio.Dispose(); } catch { }
                try { if (audioWriter != null) audioWriter.Dispose(); } catch { }
                audio = null;
                audioWriter = null;

                if (!durationKnown && lastT > 0) duration = lastT;
                info.Duration = duration;
                if (lines.Count > 0) lines[0] = "DURATION\t" + duration.ToString("0.###", CultureInfo.InvariantCulture);

                if (!File.Exists(rawWav) || new FileInfo(rawWav).Length < 1024)
                {
                    try { if (File.Exists(rawWav)) File.Delete(rawWav); } catch { }
                }
                File.WriteAllLines(manifest, lines.ToArray(), new UTF8Encoding(false));
                Log("douyin video recorded id=" + id + " frames=" + idx + " duration=" + duration.ToString("0.##", CultureInfo.InvariantCulture));
                return info;
            }
            catch (Exception ex)
            {
                Log("douyin video record fail " + ex.Message);
                return null;
            }
            finally
            {
                lock (audioLock) { audioStopped = true; }
                try { if (audio != null) audio.StopRecording(); } catch { }
                try { if (audio != null) audio.Dispose(); } catch { }
                try { if (audioWriter != null) audioWriter.Dispose(); } catch { }
                try { if (!reuse && w != null) w.Close(); } catch { }
                try { if (!reuse && web != null) web.Dispose(); } catch { }
                if (reuse)
                {
                    try
                    {
                        if (douyinMonitorWin != null)
                        {
                            douyinMonitorWin.Left = -32000;
                            douyinMonitorWin.Top = -32000;
                            douyinMonitorWin.Width = 1000;
                            douyinMonitorWin.Height = 760;
                            douyinMonitorWin.Opacity = 1;
                            douyinMonitorWin.Topmost = false;
                        }
                    }
                    catch { }
                }
            }
        }

        private static async Task<VideoPageInfo> DouyinReadVideoMetaAsync(WebView2 web)
        {
            string meta = await DouyinEvalWebB64Async(web, @"(function(){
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
                    return btoa(unescape(encodeURIComponent([src,title,author,desc].join('\n'))));
                }catch(e){return btoa('');}
            })()");
            string[] parts = (meta ?? "").Split('\n');
            VideoPageInfo info = new VideoPageInfo();
            if (parts.Length > 0) info.DirectUrl = parts[0].Trim();
            if (parts.Length > 1) info.Title = parts[1].Trim();
            if (parts.Length > 2) info.Author = parts[2].Trim();
            if (parts.Length > 3) info.Description = parts[3].Trim();
            return info;
        }

        private static async Task<double> DouyinEvalNumberAsync(WebView2 web, string js)
        {
            string s = await DouyinEvalWebAsync(web, js);
            double d;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return 0;
        }

        private static async Task DouyinEvalUserGestureAsync(WebView2 web, string js)
        {
            try
            {
                if (web == null || web.CoreWebView2 == null) return;
                string expr = "{\"expression\":" + DouyinJsonQuote(js) + ",\"userGesture\":true,\"awaitPromise\":true}";
                await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", expr);
            }
            catch { }
        }

        private static string DouyinJsonQuote(string s)
        {
            StringBuilder b = new StringBuilder();
            b.Append('"');
            for (int i = 0; i < (s ?? "").Length; i++)
            {
                char c = s[i];
                if (c == '\\') b.Append("\\\\");
                else if (c == '"') b.Append("\\\"");
                else if (c == '\r') b.Append("\\r");
                else if (c == '\n') b.Append("\\n");
                else if (c == '\t') b.Append("\\t");
                else b.Append(c);
            }
            b.Append('"');
            return b.ToString();
        }

        private static double DouyinJsonNumber(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return 0;
            string pat = "\"" + key + "\":";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return 0;
            i += pat.Length;
            int j = i;
            while (j < json.Length && (char.IsDigit(json[j]) || json[j] == '.' || json[j] == '-' || json[j] == 'e' || json[j] == 'E' || json[j] == '+')) j++;
            double d;
            if (double.TryParse(json.Substring(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return 0;
        }
    }
}
