// 小小桌宠 · 刷抖音：一键分享当前正在看的视频
// 只读取当前页面里的视频链接和标题，不下载视频、不碰账号密码。

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        // 从当前信息流/视频详情页里找“正在看的这一条”。
        // 抖音页面结构会改，所以按 地址栏 → og:url → 当前播放器 → 可见的视频卡片 逐级兜底。
        private const string DouyinCurrentVideoJs = @"(function(){
            try{
                function abs(u){
                    try{ return new URL(u, location.href).href; }catch(e){ return ''; }
                }
                function add(list, u){
                    u=abs(u);
                    if(u) list.push(u);
                }
                function visible(el){
                    if(!el || !el.getClientRects) return false;
                    var r=el.getBoundingClientRect();
                    return r.width>8 && r.height>8 && r.bottom>0 && r.top<innerHeight;
                }
                var urls=[];
                var ogTitle='';
                add(urls, location.href);

                var metas=document.getElementsByTagName('meta');
                for(var i=0;i<metas.length;i++){
                    var p=(metas[i].getAttribute('property')||'').toLowerCase();
                    if(p==='og:url') add(urls, metas[i].content);
                    if(p==='og:title' && !ogTitle) ogTitle=(metas[i].content||'');
                }

                var links=document.getElementsByTagName('link');
                for(var i=0;i<links.length;i++){
                    var rel=(links[i].getAttribute('rel')||'').toLowerCase();
                    if(rel==='canonical') add(urls, links[i].href);
                }

                var active=null;
                var es=document.querySelectorAll('[data-e2e]');
                for(var i=0;i<es.length;i++){
                    var k=(es[i].getAttribute('data-e2e')||'').toLowerCase();
                    if(k==='feed-active-video'||k==='video-detail'||k==='video-player'||k==='video-detail-container'){
                        active=es[i];
                        break;
                    }
                }
                if(active){
                    var aa=active.getElementsByTagName('a');
                    for(var i=0;i<aa.length;i++){
                        var h=aa[i].href||'';
                        if(h.indexOf('/video/')>=0||h.indexOf('/note/')>=0||h.indexOf('v.douyin.com')>=0) add(urls,h);
                    }
                }

                var best='';
                var bestScore=-1;
                var anchors=document.getElementsByTagName('a');
                for(var i=0;i<anchors.length;i++){
                    var h=anchors[i].href||'';
                    if(h.indexOf('/video/')<0&&h.indexOf('/note/')<0&&h.indexOf('v.douyin.com')<0) continue;
                    if(!visible(anchors[i])) continue;
                    var r=anchors[i].getBoundingClientRect();
                    var score=Math.min(r.width,1400)*Math.min(r.height,1000)
                        -Math.abs((r.left+r.width/2)-innerWidth/2)*4
                        -Math.abs((r.top+r.height/2)-innerHeight/2);
                    if(score>bestScore){ bestScore=score; best=h; }
                }
                if(best) add(urls,best);

                var inputs=document.querySelectorAll('input,textarea');
                for(var i=0;i<inputs.length;i++){
                    var v=inputs[i].value||'';
                    if(v.indexOf('douyin.com')>=0) add(urls,v);
                }

                var title=ogTitle||'';
                if(!title||title==='抖音'){
                    var sels=['[data-e2e=video-desc]','[data-e2e=feed-video-desc]','[data-e2e=video-title]','[data-e2e=feed-video-title]','h1'];
                    for(var i=0;i<sels.length;i++){
                        var el=document.querySelector(sels[i]);
                        if(!el) continue;
                        var t=(el.innerText||el.textContent||'').trim();
                        if(t){ title=t; break; }
                    }
                }
                if(!title) title=document.title||'';

                var finalUrl='';
                for(var i=0;i<urls.length;i++){
                    var u=urls[i]||'';
                    if(/\/video\/\d+/.test(u)||/\/note\/\d+/.test(u)||/v\.douyin\.com\/[A-Za-z0-9_-]+/.test(u)||/(modal_id|aweme_id)=\d+/.test(u)){
                        finalUrl=u;
                        break;
                    }
                }

                return btoa(unescape(encodeURIComponent(finalUrl+'\n'+title)));
            }catch(e){ return btoa(''); }
        })()";

        private async void DouyinShareCurrent()
        {
            if (DouyinCfg.Allowed.Count == 0)
            {
                Say("还没选允许聊天的人，先识别一下互关。", 5.0);
                DouyinManageContacts();
                return;
            }
            if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
            {
                OpenDouyin();
                SetDouyinStatus("先打开抖音、扫码登录，再分享当前视频。");
                return;
            }

            SetDouyinStatus("正在读取当前视频…");
            string raw = await DouyinEvalB64Async(DouyinCurrentVideoJs);
            DouyinShareInfo info = DouyinShareLogic.ParseCapture(raw);

            // 页面读不到时，允许用剪贴板里刚复制的抖音链接兜底。
            if (info.Url.Length == 0)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string clipUrl = DouyinShareLogic.ExtractDouyinUrl(Clipboard.GetText());
                        if (DouyinShareLogic.IsVideoUrl(clipUrl))
                        {
                            info.Url = DouyinShareLogic.NormalizeUrl(clipUrl);
                            info.Title = "";
                        }
                    }
                }
                catch { }
            }

            if (info.Url.Length == 0)
            {
                SetDouyinStatus("没读到当前视频；先点开一个视频，或点「分享链接」手动粘贴。");
                Say("这个页面里没找到正在播放的视频，你先点开一条，或者把链接粘给我。", 5.5);
                return;
            }

            douyinShareMessage = DouyinShareLogic.BuildShareMessage(info.Title, info.Url);
            SetDouyinStatus("已读到当前视频，选一个白名单好友，点「分享」。");
            ShowDouyinSharePanel();
        }

        private async Task DouyinShareTo(string target)
        {
            if (douyinSharing) return;
            target = DouyinConfig.Clean(target);
            if (target.Length == 0 || string.IsNullOrEmpty(douyinShareMessage)) return;
            if (!DouyinCfg.IsAllowed(target))
            {
                SetDouyinStatus("「" + target + "」不在白名单，不能直接分享。");
                return;
            }

            douyinSharing = true;
            try
            {
                if (douyinSharePopup != null) douyinSharePopup.IsOpen = false;
                SetDouyinStatus("正在分享给「" + target + "」…");
                bool ok = await DouyinSendAsync(target, douyinShareMessage);
                if (ok)
                {
                    SetDouyinStatus("已分享给「" + target + "」。");
                    douyinShareMessage = "";
                }
            }
            finally
            {
                douyinSharing = false;
            }
        }
    }
}
