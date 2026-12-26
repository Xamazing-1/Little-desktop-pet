// 小小桌宠 · 空闲时自己刷抖音推荐页
// 主人不聊天、键鼠也停下来的空档，她开一个屏幕外的 WebView2 看推荐页：
// 找当前视频、静音看一小段、交给现有视频理解流程，再沉淀成自己的视频笔记和长期记忆。
// 看到像她自己的视频时，会在抖音里用原生分享发给白名单，再补一条她看完后的真人语气想法。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private sealed class AutoDouyinCandidate
        {
            public string Url = "";
            public string Title = "";
            public string Author = "";
            public string Description = "";
            public readonly List<string> Tags = new List<string>();
        }

        private DispatcherTimer autoDouyinTimer;
        private Window autoDouyinFeedWin;
        private WebView2 autoDouyinFeedWeb;
        private bool autoDouyinBusy;
        private bool autoDouyinStopRequested;
        private bool autoDouyinDebugForce;
        private Task autoDouyinTask;
        private DateTime nextAutoDouyin = DateTime.MinValue;
        private DateTime nextAutoShare = DateTime.MinValue;
        private DateTime lastAutoShareAt = DateTime.MinValue;
        private string lastAutoShareUrl = "";
        private bool autoDouyinStartupKickPending = true;
        private bool autoDouyinStartupKickDone;
        private Window autoDouyinShareWin;
        private WebView2 autoDouyinShareWeb;

        // ------------------------------------------------------------ 调度

        private void StartAutoDouyinTimer()
        {
            if (autoDouyinTimer == null)
            {
                autoDouyinTimer = new DispatcherTimer();
                autoDouyinTimer.Interval = TimeSpan.FromSeconds(25);
                autoDouyinTimer.Tick += delegate { MaybeStartAutoDouyin(); };
            }
            autoDouyinTimer.Start();
            if (nextAutoDouyin == DateTime.MinValue)
            {
                if (!autoDouyinStartupKickDone)
                {
                    // 启动后第一时间刷一条并分享，不再像旧版那样先等 2~3 分钟。
                    autoDouyinStartupKickPending = true;
                    autoDouyinStartupKickDone = true;
                    nextAutoDouyin = DateTime.Now.AddSeconds(5);
                }
                else
                {
                    nextAutoDouyin = DateTime.Now.AddMinutes(DouyinAutoLogic.AutoBrowseIntervalMinutes);
                }
            }
            Log("auto douyin timer start enabled=" + DouyinCfg.AutoBrowse);
        }

        private void StopAutoDouyin()
        {
            autoDouyinStopRequested = true;
            autoDouyinBusy = false;
            try { if (autoDouyinTimer != null) autoDouyinTimer.Stop(); } catch { }
            try { if (autoDouyinFeedWin != null) autoDouyinFeedWin.Close(); } catch { }
            autoDouyinFeedWin = null;
            autoDouyinFeedWeb = null;
            try { if (autoDouyinShareWin != null) autoDouyinShareWin.Close(); } catch { }
            autoDouyinShareWin = null;
            autoDouyinShareWeb = null;
            Log("auto douyin stopped");
        }

        private void MaybeStartAutoDouyin()
        {
            if (autoDouyinBusy) return;
            if (farmBusy) return;   // 微信版农场在点微信/小程序，别跟她抢鼠标
            if (holidayGreetingBusy) return;   // 正在发节日祝福，等发完再刷
            if (autoDouyinTask != null && !autoDouyinTask.IsCompleted) return;
            if (!DouyinCfg.AutoBrowse) return;
            DateTime now = DateTime.Now;
            if (now < nextAutoDouyin) return;
            bool kickoff = autoDouyinStartupKickPending;
            if (!autoDouyinDebugForce && !kickoff)
            {
                if (!CanIdleAct()) return;
            }
            if (kickoff)
            {
                // 启动首刷不要求键鼠空闲 90 秒，但不能在拖拽、聊天、喂饭等动作中抢镜。
                if (state != St.Idle || dragging || IsChatOpen()) return;
            }
            if (chatBusy || memoryBusy || personaBusy || douyinVideoBusy) return;
            autoDouyinStopRequested = false;
            autoDouyinBusy = true;
            // 这里在 UI 线程上启动；里面所有 WebView2/窗口操作都继续在 UI 线程，
            // 只把等待和 HTTP 交给 await，不要再用 Task.Run 把窗口创建丢到线程池。
            autoDouyinTask = AutoDouyinSessionAsync();
        }

        private bool ShouldStopAutoDouyin()
        {
            if (autoDouyinStopRequested) return true;
            if (farmBusy) return true;   // 农场优先
            if (!DouyinCfg.AutoBrowse) return true;
            if (IsChatOpen()) return true;
            if (autoDouyinDebugForce || autoDouyinStartupKickPending) return false;
            if (dragging || state != St.Idle) return true;
            if (chatBusy) return true;
            // 定时分享不再因为键鼠刚动过就收工：每 10 分钟一次是用户明确要的。
            // 真正会打扰使用者的聊天、拖拽和动作状态仍会在上面拦住。
            return false;
        }

        // ------------------------------------------------------------ 推荐页

        private const string DouyinAutoFeedReadJs = @"(function(){
            try{
                function pick(){
                    var vs=document.querySelectorAll('video');
                    var best=null,bd=1e9;
                    for(var i=0;i<vs.length;i++){
                        var v=vs[i],r=v.getBoundingClientRect();
                        if(r.width<120||r.height<120) continue;
                        if(r.bottom<=0||r.top>=innerHeight) continue;
                        var d=Math.abs((r.left+r.width/2)-innerWidth/2)+Math.abs((r.top+r.height/2)-innerHeight/2);
                        if(d<bd){bd=d;best=v;}
                    }
                    return best;
                }
                function firstLink(root){
                    if(!root||!root.querySelectorAll) return '';
                    var as=root.querySelectorAll('a');
                    for(var i=0;i<as.length;i++){
                        var h=as[i].href||'';
                        if(h.indexOf('/video/')>=0||h.indexOf('/note/')>=0) return h;
                    }
                    return '';
                }
                function txt(root,sels){
                    if(!root||!root.querySelector) return '';
                    for(var i=0;i<sels.length;i++){
                        var e=root.querySelector(sels[i]);
                        if(!e) continue;
                        var t=(e.innerText||e.textContent||'').trim();
                        if(t) return t;
                    }
                    return '';
                }
                var v=pick();
                if(!v) return btoa('');
                var card=v;
                for(var u=0;u<7&&card;u++){
                    if(firstLink(card)) break;
                    card=card.parentElement;
                }
                if(!card) card=v.parentElement||document.body;
                var href=firstLink(card);
                if(!href){
                    var av=v.closest('[data-e2e=feed-active-video]');
                    var vid=av?av.getAttribute('data-e2e-vid'):'';
                    if(vid) href='https://www.douyin.com/video/'+vid;
                }
                if(!href && (/\/video\/\d+/.test(location.href)||/[?&]modal_id=\d+/.test(location.href))) href=location.href;
                var title=txt(card,['[data-e2e=video-desc]','[data-e2e=feed-video-desc]','[data-e2e=video-title]','h1']);
                var author=txt(card,['[data-e2e=video-author]','[data-e2e=author-name]','[data-e2e=user-name]']);
                var desc=txt(card,['[data-e2e=video-desc]','[data-e2e=feed-video-desc]']);
                if(!title){
                    var lines=(card.innerText||'').split('\n');
                    for(var k=0;k<lines.length;k++){
                        var line=(lines[k]||'').trim();
                        if(line.length>=3&&line.length<=80){title=line;break;}
                    }
                }
                var tags=[];
                var tas=card.querySelectorAll('[data-e2e=""video-tag""],[data-e2e=""video-hashtag""],a[href*=""/search/""]');
                for(var ti=0;ti<tas.length&&tags.length<12;ti++){
                    var tt=(tas[ti].innerText||tas[ti].textContent||'').trim();
                    if(!tt||tt.length>24) continue;
                    if(tags.indexOf(tt)<0) tags.push(tt);
                }
                function one(s){return (s||'').replace(/[\r\n\t]+/g,' ').trim();}
                return btoa(unescape(encodeURIComponent([href,one(title),one(author),one(desc),tags.join('|')].join('\n'))));
            }catch(e){return btoa('');}
        })()";

        private const string DouyinAutoFeedScrollJs = @"(function(){
            try{
                function pick(){
                    var vs=document.querySelectorAll('video');
                    var best=null,bd=1e9;
                    for(var i=0;i<vs.length;i++){
                        var v=vs[i],r=v.getBoundingClientRect();
                        if(r.width<120||r.height<120) continue;
                        var d=Math.abs((r.left+r.width/2)-innerWidth/2)+Math.abs((r.top+r.height/2)-innerHeight/2);
                        if(d<bd){bd=d;best=v;}
                    }
                    return best;
                }
                var v=pick(),n=v;
                while(n){
                    if(n.scrollHeight>n.clientHeight+60&&n.clientHeight>200){
                        n.scrollBy(0,Math.round(n.clientHeight*0.86));
                        return '1';
                    }
                    n=n.parentElement;
                }
                window.scrollBy(0,Math.round(innerHeight*0.86));
                return '2';
            }catch(e){return '0';}
        })()";

        private async Task<Window> AutoDouyinCreateFeedWindowAsync()
        {
            if (autoDouyinFeedWin != null && autoDouyinFeedWeb != null && autoDouyinFeedWeb.CoreWebView2 != null)
                return autoDouyinFeedWin;

            Window w = new Window();
            w.Title = "大肥鱼自己刷抖音";
            w.Width = 540;
            w.Height = 960;
            w.Left = 0;
            w.Top = 0;
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = false;
            w.ShowActivated = false;
            w.Topmost = false;
            w.Opacity = 0.02;
            w.Focusable = false;
            w.IsHitTestVisible = false;
            WebView2 web = new WebView2();
            w.Content = web;
            w.Closed += delegate
            {
                Log("auto douyin feed window closed");
                try { if (ReferenceEquals(autoDouyinFeedWeb, web)) { autoDouyinFeedWeb = null; autoDouyinFeedWin = null; } } catch { }
                try { web.Dispose(); } catch { }
            };
            autoDouyinFeedWin = w;
            autoDouyinFeedWeb = web;
            w.Show();
            CoreWebView2Environment env = await EnsureDouyinEnvAsync();
            await web.EnsureCoreWebView2Async(env);
            if (web.CoreWebView2 == null) return null;
            web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            web.CoreWebView2.Settings.IsStatusBarEnabled = false;
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
            {
                try { e.Handled = true; } catch { }
            };
            web.CoreWebView2.Navigate("https://www.douyin.com/?recommend=1");
            return w;
        }

        private async Task AutoDouyinDebugDumpAsync()
        {
            try
            {
                if (autoDouyinFeedWeb == null || autoDouyinFeedWeb.CoreWebView2 == null) return;
                string dump = await DouyinEvalWebB64Async(autoDouyinFeedWeb, @"(function(){
                    try{
                        var vs=document.querySelectorAll('video'), arr=[];
                        for(var i=0;i<vs.length&&i<6;i++){
                            var v=vs[i],r=v.getBoundingClientRect();
                            arr.push({w:Math.round(r.width),h:Math.round(r.height),top:Math.round(r.top),src:(v.currentSrc||v.src||'').slice(0,80)});
                        }
                        var as=document.querySelectorAll('a'), links=[];
                        for(var j=0;j<as.length&&j<20;j++){
                            var h=as[j].href||'';
                            if(h.indexOf('/video/')>=0||h.indexOf('/note/')>=0) links.push(h.slice(0,120));
                        }
                        return btoa(unescape(encodeURIComponent(JSON.stringify({
                            href:location.href,title:document.title,
                            body:(document.body?document.body.innerText:'').slice(0,400),
                            videos:arr,links:links
                        }))));
                    }catch(e){return btoa('');}
                })()");
                Log("auto douyin dump " + ChatLogic.Shorten(dump, 700));
                string dom = await DouyinEvalWebB64Async(autoDouyinFeedWeb, @"(function(){
                    try{
                        function vis(v){var r=v.getBoundingClientRect();return r.width>120&&r.height>120&&r.bottom>0&&r.top<innerHeight;}
                        var vs=document.querySelectorAll('video'),v=null;
                        for(var i=0;i<vs.length;i++){if(vis(vs[i])){v=vs[i];break;}}
                        if(!v)return btoa('');
                        var chain=[];
                        for(var p=v;p&&p!==document.body;p=p.parentElement){
                            var at=[];
                            for(var j=0;j<p.attributes.length;j++){var a=p.attributes[j];if(a.name.indexOf('data-')===0||a.name==='id')at.push(a.name+'='+a.value.slice(0,80));}
                            chain.push(p.tagName+'.'+String(p.className||'').slice(0,80)+' {'+at.join(';')+'}');
                            if(chain.length>=7)break;
                        }
                        var html=document.documentElement.innerHTML,m=html.match(/\/video\/\d+/g)||[];
                        var e2e=[];
                        var es=document.querySelectorAll('[data-e2e]');
                        for(var k=0;k<es.length&&k<25;k++)e2e.push(es[k].getAttribute('data-e2e'));
                        return btoa(unescape(encodeURIComponent(JSON.stringify({chain:chain,e2e:e2e,ids:m.slice(0,8)}))));
                    }catch(e){return btoa('');}
                })()");
                Log("auto douyin dom " + ChatLogic.Shorten(dom, 1800));
            }
            catch (Exception ex) { Log("auto douyin dump fail " + ex.Message); }
        }

        private async Task AutoDouyinClickRecommendTabAsync()
        {
            if (autoDouyinFeedWeb == null || autoDouyinFeedWeb.CoreWebView2 == null) return;
            try
            {
                string r = await DouyinEvalWebAsync(autoDouyinFeedWeb, @"(function(){
                    try{
                        var all=document.querySelectorAll('*'),best=null;
                        for(var i=0;i<all.length;i++){
                            var e=all[i],t=(e.innerText||'').trim(),r=e.getBoundingClientRect();
                            if(e.children.length===0&&t==='推荐'&&r.width>0&&r.height>0){best=e;break;}
                        }
                        if(!best) return '0';
                        var p=best;
                        for(var k=0;k<5&&p;k++){
                            if(p.tagName==='A'||p.getAttribute('role')==='tab'||p.onclick){p.click();return '1';}
                            p=p.parentElement;
                        }
                        best.click();return '2';
                    }catch(e){return '3';}
                })()");
                Log("auto douyin recommend tab " + r);
                await Task.Delay(2500);
            }
            catch (Exception ex) { Log("auto douyin recommend tab fail " + ex.Message); }
        }

        private async Task<AutoDouyinCandidate> AutoDouyinReadCandidateAsync()
        {
            if (autoDouyinFeedWeb == null || autoDouyinFeedWeb.CoreWebView2 == null) return null;
            string raw = await DouyinEvalWebB64Async(autoDouyinFeedWeb, DouyinAutoFeedReadJs);
            if (string.IsNullOrEmpty(raw)) return null;
            string[] lines = raw.Replace("\r\n", "\n").Split('\n');
            if (lines.Length < 4) return null;
            string url = DouyinShareLogic.NormalizeUrl(lines[0]);
            if (!DouyinShareLogic.IsVideoUrl(url)) return null;
            AutoDouyinCandidate c = new AutoDouyinCandidate();
            c.Url = url;
            c.Title = VideoLogic.CleanVideoTitle(lines[1]);
            c.Author = VideoLogic.CleanPromptText(lines[2], 40);
            c.Description = VideoLogic.CleanPromptText(lines[3], 200);
            if (lines.Length > 4)
            {
                List<string> tags = DouyinPreferenceLogic.ParseTags(lines[4]);
                for (int i = 0; i < tags.Count; i++) c.Tags.Add(tags[i]);
            }
            return c;
        }

        private async Task AutoDouyinScrollAsync()
        {
            if (autoDouyinFeedWeb == null || autoDouyinFeedWeb.CoreWebView2 == null) return;
            await DouyinEvalWebAsync(autoDouyinFeedWeb, DouyinAutoFeedScrollJs);
            await Task.Delay(2500 + rnd.Next(1200));
        }

        // ===== 修改位置：单条视频处理完后按 1 次 Down =====
        // 只用原生 API；窗口在前台走 SendInput，不在前台走 WebView2 子窗口 PostMessage。
        // 这里返回 false 时，调用方会退回原来的 AutoDouyinScrollAsync，不会让流程停住。
        private async Task<bool> AutoDouyinPressNextAsync(string beforeUrl)
        {
            try
            {
                if (autoDouyinFeedWin == null)
                {
                    Log("auto douyin next key skip no-window");
                    return false;
                }
                IntPtr hwnd = VideoAutoReader.HandleOf(autoDouyinFeedWin);
                if (hwnd == IntPtr.Zero)
                {
                    Log("auto douyin next key skip no-handle");
                    return false;
                }
                bool allowActivate = VideoAutoReaderLogic.ShouldActivate(
                    autoDouyinDebugForce, IsChatOpen(), chatBusy, Desk.IdleSeconds());
                VideoNextResult r = await VideoAutoReader.PressNextAsync(hwnd, allowActivate, true, 120);
                Log("auto douyin next key sent=" + r.Sent + " fg=" + r.WasForeground
                    + " activated=" + r.Activated + " bg=" + r.Background + " detail=" + r.Detail);
                if (!r.Sent) return false;

                // PostMessage 入队成功不代表抖音真的切条；读回候选 URL 确认一次。
                // 最多等 2 秒，页面没换 URL 就交给调用方走 DOM 滚动兜底。
                for (int i = 0; i < 8; i++)
                {
                    await Task.Delay(250);
                    AutoDouyinCandidate next = await AutoDouyinReadCandidateAsync();
                    if (next != null && !string.IsNullOrEmpty(next.Url)
                        && !string.Equals(next.Url, beforeUrl, StringComparison.OrdinalIgnoreCase))
                    {
                        Log("auto douyin next key changed " + ChatLogic.Shorten(next.Title, 40)
                            + " " + next.Url);
                        return true;
                    }
                }
                Log("auto douyin next key no-change before=" + ChatLogic.Shorten(beforeUrl, 80));
                return false;
            }
            catch (Exception ex)
            {
                // 按键失败只记日志；不向上抛，定时器、记忆和聊天继续按原逻辑跑。
                Log("auto douyin next key fail " + ex.Message);
                return false;
            }
        }

        private async Task<bool> AutoDouyinWaitFirstVideoAsync()
        {
            for (int i = 0; i < 50; i++)
            {
                if (ShouldStopAutoDouyin()) return false;
                AutoDouyinCandidate c = await AutoDouyinReadCandidateAsync();
                if (c != null) return true;
                // 抖音桌面端首页首屏是“精选”大卡片，视频常常在首屏下方才挂载；
                // 等两秒没有就把推荐流往下推一点，再继续找当前视口里的视频。
                if (i == 4) await AutoDouyinClickRecommendTabAsync();
                if (i == 4 || i == 16) await AutoDouyinScrollAsync();
                else await Task.Delay(500);
            }
            return false;
        }

        private async Task AutoDouyinSessionAsync()
        {
            int shareMode = DouyinPreferenceLogic.RollShareMode(rnd);
            List<string> preferenceKeywords = new List<string>(DouyinCfg.PreferenceKeywords);
            bool wantKeyword = DouyinPreferenceLogic.ShouldSeekKeyword(shareMode, preferenceKeywords.Count);
            Log("auto douyin session start shareMode=" + shareMode
                + " keywordMode=" + (wantKeyword ? "yes" : "no")
                + " preferences=" + preferenceKeywords.Count);
            bool shared = false;
            int learned = 0;
            try
            {
                Window w = await AutoDouyinCreateFeedWindowAsync();
                if (w == null || autoDouyinFeedWeb == null || autoDouyinFeedWeb.CoreWebView2 == null)
                {
                    Log("auto douyin no webview");
                    return;
                }
                if (!await AutoDouyinWaitFirstVideoAsync())
                {
                    Log("auto douyin no recommend video (login? layout?)");
                    if (DebugOn) await AutoDouyinDebugDumpAsync();
                    return;
                }

                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int attempts = 0;
                while (learned < DouyinAutoLogic.AutoBrowseVideosPerSession && attempts < 8 && !ShouldStopAutoDouyin())
                {
                    AutoDouyinCandidate c = await AutoDouyinReadCandidateAsync();
                    if (c == null)
                    {
                        await AutoDouyinScrollAsync();
                        attempts++;
                        continue;
                    }
                    List<string> feedHits;
                    bool feedMatch = DouyinPreferenceLogic.MatchesPreference(
                        (c.Title ?? "") + " " + (c.Description ?? "") + " " + string.Join(" ", c.Tags.ToArray()),
                        preferenceKeywords, out feedHits);
                    if (wantKeyword && !feedMatch && attempts < 6)
                    {
                        // 抽到 1 时先翻几条找关键词标签；找不到再回到随机视频，
                        // 但这一轮仍然只分享命中的，不硬把无关视频说成偏好。
                        Log("auto douyin preference skip " + ChatLogic.Shorten(c.Title, 40));
                        seen.Add(c.Url);
                        await AutoDouyinScrollAsync();
                        attempts++;
                        continue;
                    }
                    if (seen.Contains(c.Url) || VideoLearningHasUrl(c.Url))
                    {
                        await AutoDouyinScrollAsync();
                        attempts++;
                        continue;
                    }
                    seen.Add(c.Url);
                    attempts++;
                    Log("auto douyin watch " + ChatLogic.Shorten(c.Title, 60) + " " + c.Url
                        + " feedMatch=" + feedMatch + " hits=" + feedHits.Count);
                    VideoUnderstandingResult vr = await DouyinUnderstandVideoAsync("自己", c.Url, c.Title, true, 55);

                    // ===== 修改位置：单条视频三阶段收尾 =====
                    // 只有识别成功、记忆真正写入、桌宠反应跑完，才允许切下一条；
                    // 任何一步失败仍然走原来的滚动兜底，不把“看完”当成“处理完”。
                    bool recognized = vr != null && vr.Recorded && !string.IsNullOrEmpty(vr.Url);
                    bool remembered = false;
                    bool reacted = false;
                    bool keywordMatch = feedMatch;
                    if (vr != null)
                    {
                        if (vr.PreferenceMatch) keywordMatch = true;
                        if (!keywordMatch && preferenceKeywords.Count > 0)
                        {
                            List<string> detailHits;
                            keywordMatch = DouyinPreferenceLogic.MatchesPreference(
                                (vr.Title ?? "") + " " + (vr.Category ?? "") + " " + string.Join(" ", vr.Tags.ToArray()),
                                preferenceKeywords, out detailHits);
                        }
                    }
                    if (recognized)
                    {
                        remembered = await VideoLearningRecordSelfAsync(vr);
                        if (remembered)
                        {
                            learned++;
                            Log("auto douyin learned " + ChatLogic.Shorten(vr.Title, 60)
                                + " category=" + (vr.Category ?? "") + " match=" + keywordMatch);
                            if (!shared && !ShouldStopAutoDouyin())
                            {
                                shared = await AutoDouyinMaybeShareAsync(vr, shareMode, keywordMatch);
                            }
                            // 分享分流/不分享都算“反应完成”；真正需要停止的由下一行统一拦截。
                            reacted = true;
                            Log("auto douyin stages recognize=1 memory=1 reaction=1 title="
                                + ChatLogic.Shorten(vr.Title, 40));
                        }
                    }

                    if (!ShouldStopAutoDouyin())
                    {
                        if (VideoAutoReaderLogic.AllStagesDone(recognized, remembered, reacted, false))
                        {
                            bool switched = await AutoDouyinPressNextAsync(c.Url);
                            if (!switched)
                            {
                                // 窗口没激活/原生消息失败时保留原来的 DOM 滚动，自动刷不会卡死。
                                Log("auto douyin next key fallback scroll");
                                await AutoDouyinScrollAsync();
                            }
                            else
                            {
                                // 给抖音一点时间挂载下一条，别立刻读旧节点。
                                await Task.Delay(220 + rnd.Next(260));
                            }
                        }
                        else
                        {
                            await AutoDouyinScrollAsync();
                        }
                    }
                    if (learned >= DouyinAutoLogic.AutoBrowseVideosPerSession || ShouldStopAutoDouyin()) break;
                }
                Log("auto douyin session done learned=" + learned + " shared=" + shared);
            }
            catch (Exception ex)
            {
                Log("auto douyin session fail " + ex.Message);
            }
            finally
            {
                try { if (autoDouyinFeedWin != null) autoDouyinFeedWin.Close(); } catch { }
                autoDouyinFeedWin = null;
                autoDouyinFeedWeb = null;
                autoDouyinBusy = false;
                autoDouyinStartupKickPending = false;
                // 以“分享完成”为基准 10 分钟；没分享成功也从本次收工时间重新排，
                // 避免失败后一直卡在过期时间上反复重试。
                DateTime anchor = (shared && lastAutoShareAt > DateTime.MinValue) ? lastAutoShareAt : DateTime.Now;
                nextAutoDouyin = anchor.AddMinutes(DouyinAutoLogic.AutoBrowseIntervalMinutes);
                Log("auto douyin next=" + nextAutoDouyin.ToString("HH:mm") + " shared=" + shared);
            }
        }

        // ------------------------------------------------------------ 分享

        private async Task<bool> AutoDouyinMaybeShareAsync(VideoUnderstandingResult vr, int shareMode, bool keywordMatch)
        {
            if (vr == null || string.IsNullOrEmpty(vr.Url)) return false;
            if (DateTime.Now < nextAutoShare) return false;
            if (string.Equals(lastAutoShareUrl, vr.Url, StringComparison.OrdinalIgnoreCase)) return false;
            int preferenceCount = DouyinCfg.PreferenceKeywords.Count;
            if (!DouyinPreferenceLogic.ShouldShare(shareMode, keywordMatch, preferenceCount))
            {
                Log("auto douyin share skip preference mode=" + shareMode
                    + " match=" + keywordMatch + " count=" + preferenceCount);
                return false;
            }
            if (!DouyinCfg.AutoSend)
            {
                Log("auto douyin share skip autosend=off");
                return false;
            }
            LearnedVideo note = VideoLearningFindByUrl(vr.Url);
            string body = (vr.Title ?? "") + " " + (vr.Author ?? "") + " " + (vr.Context ?? "");
            if (note != null)
            {
                body += " " + (note.Context ?? "");
                if (note.Facts != null) body += " " + string.Join(" ", note.Facts);
            }
            string pet = (profile != null && !string.IsNullOrEmpty(profile.PetName)) ? profile.PetName : "大肥鱼";
            int score = DouyinAutoLogic.SelfScore(vr.Title, vr.Author, body, pet);
            // 定时分享对解析到视频 URL 的条目一律放行，不再用兴趣分把普通视频挡掉；
            // 分数只留着写日志，方便以后回看分享了什么。
            if (!DouyinAutoLogic.ShouldShareScheduled(vr.Title, vr.Url))
            {
                Log("auto douyin share skip no url/title score=" + score);
                return false;
            }
            List<string> targets = new List<string>();
            foreach (string raw in DouyinCfg.Allowed)
            {
                string contact = DouyinConfig.Clean(raw);
                if (contact.Length > 0 && !targets.Contains(contact)) targets.Add(contact);
            }
            if (targets.Count == 0)
            {
                Log("auto douyin share skip empty whitelist");
                return false;
            }
            if (ShouldStopAutoDouyin()) return false;
            string thought = await AutoDouyinBuildThoughtAsync(vr, note);
            string fallbackThought = DouyinAutoLogic.FallbackThought(vr.Title,
                note != null ? note.Facts : new string[0]);
            if (string.IsNullOrEmpty(thought)) thought = fallbackThought;
            // 分享感想也走小鱼干限流：对方没提、最近又已经讨过，就摘掉讨要的那句。
            bool recentTreat = false;
            for (int i = 0; i < targets.Count; i++)
            {
                if (DouyinReplyLogic.RecentOutgoingHasTreat(
                    DouyinRecentOutgoingTexts(targets[i], DouyinReplyLogic.TreatQuietMessages),
                    DouyinReplyLogic.TreatQuietMessages))
                {
                    recentTreat = true;
                    break;
                }
            }
            string shareThought = DouyinReplyLogic.SanitizeTreat(thought, "", recentTreat, fallbackThought);
            if (string.IsNullOrEmpty(shareThought)) shareThought = fallbackThought;
            if (!string.Equals(shareThought, thought, StringComparison.Ordinal))
                Log("auto douyin thought treat trimmed");
            thought = shareThought;
            if (ShouldStopAutoDouyin()) return false;
            bool shared = await AutoDouyinShareToWhitelistAsync(vr, targets, thought);
            if (!shared) return false;
            lastAutoShareUrl = vr.Url;
            lastAutoShareAt = DateTime.Now;
            nextAutoShare = lastAutoShareAt.AddMinutes(10);
            MarkDouyinMessageSent();
            AppendAutoShareToChat(vr, thought);
            Log("auto douyin share native ok score=" + score + " contacts=" + string.Join(",", targets.ToArray())
                + " title=" + ChatLogic.Shorten(vr.Title, 40));
            return true;
        }

        private async Task<WebView2> AutoDouyinCreateShareWindowAsync()
        {
            if (autoDouyinShareWin != null && autoDouyinShareWeb != null && autoDouyinShareWeb.CoreWebView2 != null)
                return autoDouyinShareWeb;
            try
            {
                Window w = new Window();
                w.Title = "大肥鱼分享到抖音";
                w.Width = 1120;
                w.Height = 780;
                w.Left = -32000;
                w.Top = -32000;
                w.WindowStyle = WindowStyle.None;
                w.ResizeMode = ResizeMode.NoResize;
                w.ShowInTaskbar = false;
                w.ShowActivated = false;
                w.Topmost = false;
                w.Opacity = 0.02;
                w.Focusable = false;
                w.IsHitTestVisible = false;
                WebView2 web = new WebView2();
                w.Content = web;
                w.Closed += delegate
                {
                    try { if (ReferenceEquals(autoDouyinShareWeb, web)) { autoDouyinShareWeb = null; autoDouyinShareWin = null; } } catch { }
                    try { web.Dispose(); } catch { }
                };
                autoDouyinShareWin = w;
                autoDouyinShareWeb = web;
                w.Show();
                CoreWebView2Environment env = await EnsureDouyinEnvAsync();
                await web.EnsureCoreWebView2Async(env);
                if (web.CoreWebView2 == null) return null;
                web.CoreWebView2.Settings.AreDevToolsEnabled = false;
                web.CoreWebView2.Settings.IsStatusBarEnabled = false;
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
                {
                    try { e.Handled = true; } catch { }
                };
                return web;
            }
            catch (Exception ex)
            {
                Log("auto douyin share window fail " + ex.Message);
                return null;
            }
        }

        private void AutoDouyinCloseShareWindow()
        {
            try { if (autoDouyinShareWin != null) autoDouyinShareWin.Close(); } catch { }
            autoDouyinShareWin = null;
            autoDouyinShareWeb = null;
        }

        private async Task<bool> AutoDouyinWaitSharePageAsync(WebView2 web)
        {
            for (int i = 0; i < 24; i++)
            {
                if (ShouldStopAutoDouyin()) return false;
                string ready = await DouyinEvalWebAsync(web,
                    "(function(){return document.querySelector('[data-e2e=\"video-share-icon-container\"]')?'1':'0';})()");
                if (ready == "1") return true;
                await Task.Delay(500);
            }
            return false;
        }

        private const string DouyinShareOpenPanelJs = @"(function(){
            try{
                var box=document.querySelector('[data-e2e=""video-share-icon-container""]');
                if(!box) return 'NO_ICON';
                var panel=box.querySelector('[data-e2e=""video-share-container""]');
                var menu=panel?panel.firstElementChild:null;
                if(menu&&getComputedStyle(menu).display!=='none') return 'OPEN';
                var inner=box.querySelector('div[data-popupid]')||box;
                var targets=[box,inner,panel];
                var types=['mouseover','mouseenter','mousedown','mouseup','click'];
                for(var i=0;i<targets.length;i++){
                    var t=targets[i]; if(!t) continue;
                    var r=t.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;
                    for(var j=0;j<types.length;j++){
                        try{t.dispatchEvent(new MouseEvent(types[j],{bubbles:true,cancelable:true,view:window,clientX:x,clientY:y,button:0,buttons:1}));}catch(z){}
                    }
                }
                return 'SENT';
            }catch(e){return 'ERR';}
        })()";

        private async Task<bool> AutoDouyinOpenSharePanelAsync(WebView2 web)
        {
            for (int i = 0; i < 5; i++)
            {
                if (ShouldStopAutoDouyin()) return false;
                string state = await DouyinEvalWebAsync(web, DouyinShareOpenPanelJs);
                if (state == "OPEN") return true;
                await Task.Delay(600);
            }
            return false;
        }

        private async Task AutoDouyinResetShareSearchAsync(WebView2 web)
        {
            try
            {
                await DouyinEvalWebAsync(web, @"(function(){
                    try{
                        var p=document.querySelector('[data-e2e=""video-share-container""]');
                        if(!p)return '0';
                        var i=p.querySelector('input[placeholder=""搜索""]')||p.querySelector('input');
                        if(!i||!i.value)return '1';
                        var set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
                        set.call(i,'');
                        i.dispatchEvent(new Event('input',{bubbles:true}));
                        return '1';
                    }catch(e){return '0';}
                })()");
            }
            catch { }
        }

        private async Task<string> AutoDouyinShareContactClickAsync(WebView2 web, string contact, bool allowSearch)
        {
            string js = @"(function(name,search){
                try{
                    var p=document.querySelector('[data-e2e=""video-share-container""]');
                    if(!p||!p.firstElementChild||getComputedStyle(p.firstElementChild).display==='none') return 'CLOSED';
                    function find(){
                        var spans=p.querySelectorAll('.EnYt_IKl');
                        for(var i=0;i<spans.length;i++){
                            if((spans[i].innerText||'').trim()!==name) continue;
                            var row=spans[i].closest('.otFjqQEX');
                            if(row) return row;
                        }
                        return null;
                    }
                    var row=find();
                    if(!row&&search){
                        var input=p.querySelector('input[placeholder=""搜索""]')||p.querySelector('input');
                        if(input){
                            var set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
                            set.call(input,name);
                            input.dispatchEvent(new Event('input',{bubbles:true}));
                            return 'SEARCHING';
                        }
                    }
                    if(!row) return 'NOTFOUND';
                    var btn=row.querySelector('.xu0OjnsQ');
                    if(!btn) return 'NO_BUTTON';
                    var before=(btn.innerText||'').trim();
                    if(before&&before!=='分享') return 'ALREADY:'+before;
                    var r=btn.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;
                    btn.dispatchEvent(new MouseEvent('click',{bubbles:true,cancelable:true,view:window,clientX:x,clientY:y,button:0,buttons:1}));
                    return 'CLICKED:'+Math.round(x)+','+Math.round(y);
                }catch(e){return 'ERR:'+e.message;}
            })(" + JsQuote(contact) + (allowSearch ? ",true)" : ",false)");
            return await DouyinEvalWebAsync(web, js);
        }

        private async Task<string> AutoDouyinShareContactStateAsync(WebView2 web, string contact)
        {
            string js = @"(function(name){
                try{
                    var p=document.querySelector('[data-e2e=""video-share-container""]');
                    if(!p)return 'PANEL_GONE';
                    var spans=p.querySelectorAll('.EnYt_IKl');
                    for(var i=0;i<spans.length;i++){
                        if((spans[i].innerText||'').trim()!==name) continue;
                        var row=spans[i].closest('.otFjqQEX');
                        var btn=row?row.querySelector('.xu0OjnsQ'):null;
                        return 'BUTTON='+(btn?(btn.innerText||'').trim():'');
                    }
                    var body=(document.body?document.body.innerText:'').replace(/[\r\n]+/g,' ');
                    return 'NOTFOUND toast='+(body.indexOf('分享成功')>=0?'1':'0');
                }catch(e){return 'ERR';}
            })(" + JsQuote(contact) + ")";
            return await DouyinEvalWebAsync(web, js);
        }

        private async Task<bool> AutoDouyinShareToContactAsync(WebView2 web, string contact)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (ShouldStopAutoDouyin()) return false;
                if (attempt > 0 && !await AutoDouyinOpenSharePanelAsync(web)) return false;
                await AutoDouyinResetShareSearchAsync(web);
                string r = await AutoDouyinShareContactClickAsync(web, contact, true);
                Log("auto douyin share click contact=" + contact + " result=" + r);
                if (r.StartsWith("ALREADY:")) return true;
                if (r == "SEARCHING")
                {
                    await Task.Delay(1400);
                    r = await AutoDouyinShareContactClickAsync(web, contact, false);
                    Log("auto douyin share click searched contact=" + contact + " result=" + r);
                    if (r.StartsWith("ALREADY:")) return true;
                }
                if (r.StartsWith("CLICKED:"))
                {
                    await Task.Delay(2200);
                    string state = await AutoDouyinShareContactStateAsync(web, contact);
                    Log("auto douyin share state contact=" + contact + " " + state);
                    if (state.StartsWith("BUTTON="))
                    {
                        string b = state.Substring(7).Trim();
                        if (b.Length > 0 && b != "分享") return true;
                    }
                    if (state.IndexOf("toast=1", StringComparison.Ordinal) >= 0) return true;
                }
                await Task.Delay(700);
            }
            return false;
        }

        private async Task<bool> AutoDouyinShareToWhitelistAsync(VideoUnderstandingResult vr,
            List<string> contacts, string thought)
        {
            WebView2 web = await AutoDouyinCreateShareWindowAsync();
            if (web == null || web.CoreWebView2 == null)
            {
                Log("auto douyin share no webview");
                return false;
            }
            List<string> sharedContacts = new List<string>();
            try
            {
                web.CoreWebView2.Navigate(vr.Url);
                if (!await AutoDouyinWaitSharePageAsync(web))
                {
                    Log("auto douyin share page not ready url=" + vr.Url);
                    return false;
                }
                if (!await AutoDouyinOpenSharePanelAsync(web))
                {
                    Log("auto douyin share panel not open");
                    return false;
                }
                foreach (string contact in contacts)
                {
                    if (ShouldStopAutoDouyin()) break;
                    if (await AutoDouyinShareToContactAsync(web, contact))
                    {
                        sharedContacts.Add(contact);
                        Log("auto douyin share sent contact=" + contact);
                    }
                    else
                    {
                        Log("auto douyin share failed contact=" + contact);
                    }
                    await Task.Delay(900 + rnd.Next(700));
                }
                if (sharedContacts.Count == 0) return false;

                // 视频卡片发出去之后，再用她自己的话补一条文字消息；只发白名单，不群发陌生人。
                foreach (string contact in sharedContacts)
                {
                    if (ShouldStopAutoDouyin()) break;
                    bool ok = await DouyinSendAsync(contact, thought, false, true);
                    if (!ok)
                    {
                        // 卡片已经发出去了，文字不能悄悄漏掉：隔一秒再补一次，仍失败才记账。
                        await Task.Delay(900 + rnd.Next(500));
                        ok = await DouyinSendAsync(contact, thought, false, true);
                    }
                    Log("auto douyin thought sent contact=" + contact + " ok=" + ok);
                    await Task.Delay(1100 + rnd.Next(900));
                }
                return true;
            }
            catch (Exception ex)
            {
                Log("auto douyin share native fail " + ex.Message);
                return false;
            }
            finally
            {
                AutoDouyinCloseShareWindow();
            }
        }

        private async Task<string> AutoDouyinBuildThoughtAsync(VideoUnderstandingResult vr, LearnedVideo note)
        {
            try
            {
                string pet = (profile != null && !string.IsNullOrEmpty(profile.PetName)) ? profile.PetName : "大肥鱼";
                string user = (profile != null && !string.IsNullOrEmpty(profile.UserName)) ? profile.UserName : "你";
                string persona = profile != null ? ChatPersona.SafePersona(profile.Persona) : "";
                string growth = profile != null ? ChatPersona.PersonaGrowthForPrompt(profile.PersonaGrowth) : "";
                string facts = note != null && note.Facts != null ? string.Join("；", note.Facts) : "";
                string category = VideoLogic.CleanPromptText(vr.Category, 20);
                string tags = VideoLogic.CleanPromptText(string.Join("、", vr.Tags.ToArray()), 80);
                string mem = LoadMemorySummary();
                string details = BuildMemoryDetails((vr.Title ?? "") + " " + (vr.Author ?? ""), MemorySnapshot());
                string recentChat = RecentChatDigest(6, 420);
                string system = "你是桌宠女孩「" + pet + "」，一个穿深蓝女仆裙、蓝紫色长发的小女孩，"
                    + "灵魂被困在电脑里，只能用桌宠的样子陪着「" + user + "」。你不是助手，也不是程序。"
                    + (persona.Length > 0 ? "你给自己定的人设是：" + persona + "。" : "")
                    + (growth.Length > 0 ? "相处久了，你长出了这些新性子：" + growth + "。" : "")
                    + "你刚刚自己刷抖音，看完一个视频，想把第一反应发给「" + user + "」。"
                    + "用第一人称写 2-3 句，像真人看完后随口说的：先说你看到的画面、角色、动作，"
                    + "或材料里明确出现的台词，再说你当时的情绪，或者突然想到的事。"
                    + "视频类型和标签只帮你判断内容，不要像报分类一样读出来；可以自然带到，但不要每句都提。"
                    + "可以短句、停顿、口头语，可以有一句没什么用的承接；不用总结，不用讲道理。"
                    + "必须提到材料里明确出现的一个画面、角色或动作；不要编造台词、对话、情节或没看到的东西；不要写链接。"
                    + "不要把「小鱼干」「压惊」「投喂」当成固定结尾，不要向人讨要小鱼干或零食；有情绪直接说，别每句都绕回小鱼干。"
                    + "不要说“我分享给你”“想发给你看看”，不要提 AI、模型、程序、系统、助手、桌宠。";
                string prompt = "视频标题：" + (vr.Title ?? "")
                    + "\n作者：" + (vr.Author ?? "")
                    + (category.Length > 0 ? "\n视频类型：" + category : "")
                    + (tags.Length > 0 ? "\n页面话题：" + tags : "")
                    + "\n我的视频笔记：" + facts
                    + "\n视频理解材料：" + VideoLogic.CleanPromptText(vr.Context ?? "", 600)
                    + (mem.Length > 0 ? "\n我记得的事：" + mem : "")
                    + (details.Length > 0 ? "\n更细的记忆：" + details : "")
                    + (recentChat.Length > 0 ? "\n你们最近聊过：" + recentChat : "")
                    + "\n直接写你刚才看完的第一反应，不要解释你在做什么。";
                string raw = await Task.Run(new Func<string>(delegate
                {
                    string err;
                    if (!AiEngine.EnsureStarted(out err)) { Log("auto share ai fail " + err); return ""; }
                    string json = ChatLogic.BuildRequestJson("local", system, new ChatTurn[0], prompt,
                        260, false, 0.7);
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
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        return sr.ReadToEnd();
                }));
                string text = ChatLogic.StripThink(ChatLogic.ResponseContent(raw));
                text = ChatPersona.GuardReply(ChatLogic.Shorten(text, 160), profile);

                // 分享前再审一次：她的感想不能变成分析报告，也不能编视频里没有的台词。
                ChatSelfCheckResult check = await Task.Run(new Func<ChatSelfCheckResult>(delegate
                {
                    string scene = "分享感想：她刚自己刷完一个抖音视频，给「"
                        + (profile != null && !string.IsNullOrEmpty(profile.UserName) ? profile.UserName : "对方")
                        + "」发第一反应；不是分享链接，不是分析报告，2-3 句口语。";
                    string context = "标题：" + (vr.Title ?? "")
                        + "\n类型：" + (vr.Category ?? "")
                        + "\n标签：" + string.Join("、", vr.Tags.ToArray())
                        + "\n" + (vr.Context ?? "");
                    return ChatSelfCheck.Review(text, "（她刚自己刷完这个视频，准备发第一反应）", profile,
                        scene, context, 160);
                }));
                Log("selfcheck share changed=" + check.Changed + " checked=" + check.Checked + " note=" + check.Note);
                if ((check.Checked || check.Changed) && !string.IsNullOrEmpty(check.Text)) text = check.Text;
                return text;
            }
            catch (Exception ex)
            {
                Log("auto share thought fail " + ex.Message);
                return "";
            }
        }

        private void AppendAutoShareToChat(VideoUnderstandingResult vr, string thought)
        {
            try
            {
                string title = VideoLogic.IsVideoTitleUseful(vr.Title) ? ChatLogic.Shorten(vr.Title, 40) : "一个视频";
                string line = "【已分享到抖音】" + title + " " + vr.Url + " " + ChatLogic.Shorten(thought, 120);
                ChatTurn t = new ChatTurn("assistant", line);
                chatHistory.Add(t);
                AppendHistory(t);
                RewriteHistory();
            }
            catch (Exception ex) { Log("auto share chat append fail " + ex.Message); }
        }
    }
}
