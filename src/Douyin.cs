// 小小桌宠 · 刷抖音（网页扫码登录）
// 只在独立窗口里装一个 WebView2，登录态留在 data\douyin_web；桌宠不保存账号密码。
// 联系人白名单存 data\douyin.ini；聊天只允许发给白名单，避免误发。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private Window douyinWin;
        private WebView2 douyinWeb;
        private TextBlock douyinStatus;
        private bool douyinInit;
        private bool douyinContactsOpening;
        private DouyinConfig douyinCfg;

        private DouyinConfig DouyinCfg
        {
            get
            {
                if (douyinCfg == null) douyinCfg = DouyinConfig.Load();
                return douyinCfg;
            }
        }

        // ------------------------------------------------------------ 窗口

        private void OpenDouyin()
        {
            if (douyinWin != null)
            {
                try
                {
                    if (douyinWin.WindowState == WindowState.Minimized) douyinWin.WindowState = WindowState.Normal;
                    douyinWin.Activate();
                }
                catch { }
                return;
            }

            Window w = new Window();
            w.Title = "刷抖音 · 扫码登录";
            w.Width = 1120;
            w.Height = 780;
            w.MinWidth = 760;
            w.MinHeight = 520;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.Topmost = cfg.TopMost;
            w.Background = new SolidColorBrush(Color.FromRgb(20, 23, 30));
            w.ShowInTaskbar = false;
            w.Owner = this;

            DockPanel dock = new DockPanel();

            Border bar = new Border();
            bar.Height = 46;
            bar.Background = new SolidColorBrush(Color.FromRgb(32, 36, 47));
            bar.Padding = new Thickness(10, 5, 10, 5);
            DockPanel.SetDock(bar, Dock.Top);

            Grid barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition());
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            douyinStatus = new TextBlock();
            douyinStatus.Text = "正在准备抖音网页…";
            douyinStatus.FontFamily = CuteFont;
            douyinStatus.FontSize = 13;
            douyinStatus.Foreground = new SolidColorBrush(Color.FromRgb(225, 228, 238));
            douyinStatus.VerticalAlignment = VerticalAlignment.Center;
            douyinStatus.TextTrimming = TextTrimming.CharacterEllipsis;
            barGrid.Children.Add(douyinStatus);

            StackPanel tools = new StackPanel();
            tools.Orientation = Orientation.Horizontal;
            tools.HorizontalAlignment = HorizontalAlignment.Right;
            tools.Children.Add(DouyinButton("消息", delegate { DouyinOpenMessages(); }));
            tools.Children.Add(DouyinButton("识别联系人", delegate { DouyinManageContacts(); }));
            tools.Children.Add(DouyinButton("白名单", delegate { DouyinManageContacts(); }));
            tools.Children.Add(DouyinButton("分享视频", delegate { DouyinShare(); }));
            tools.Children.Add(DouyinButton("聊天", delegate { DouyinChat(); }));
            Grid.SetColumn(tools, 1);
            barGrid.Children.Add(tools);
            bar.Child = barGrid;
            dock.Children.Add(bar);

            douyinWeb = new WebView2();
            douyinWeb.Margin = new Thickness(0);
            dock.Children.Add(douyinWeb);

            w.Content = dock;
            w.Closed += delegate
            {
                Log("douyin window closed");
                try { if (douyinWeb != null) douyinWeb.Dispose(); } catch { }
                douyinWeb = null;
                douyinStatus = null;
                douyinWin = null;
                douyinInit = false;
            };
            w.Loaded += delegate
            {
                Log("douyin loaded state=" + w.WindowState + " size=" + w.ActualWidth + "x" + w.ActualHeight);
            };
            w.StateChanged += delegate
            {
                Log("douyin state=" + w.WindowState);
            };
            douyinWin = w;
            w.Show();
            Log("douyin show state=" + w.WindowState + " visible=" + w.IsVisible + " size=" + w.ActualWidth + "x" + w.ActualHeight);
            InitDouyinWeb();
        }

        private Button DouyinButton(string text, RoutedEventHandler click)
        {
            Button b = new Button();
            b.Content = text;
            b.FontFamily = CuteFont;
            b.FontSize = 12;
            b.Padding = new Thickness(9, 3, 9, 3);
            b.Margin = new Thickness(4, 0, 0, 0);
            b.Background = new SolidColorBrush(Color.FromRgb(60, 68, 88));
            b.Foreground = new SolidColorBrush(Color.FromRgb(240, 242, 248));
            b.BorderThickness = new Thickness(0);
            b.Click += click;
            return b;
        }

        private void SetDouyinStatus(string text)
        {
            try
            {
                if (douyinStatus != null) douyinStatus.Text = text;
            }
            catch { }
        }

        private async void InitDouyinWeb()
        {
            if (douyinInit || douyinWeb == null) return;
            douyinInit = true;
            try
            {
                string udf = Path.Combine(AppDir, "data", "douyin_web");
                if (!Directory.Exists(udf)) Directory.CreateDirectory(udf);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, udf, null);
                await douyinWeb.EnsureCoreWebView2Async(env);
                if (douyinWeb == null || douyinWeb.CoreWebView2 == null) return;
                douyinWeb.CoreWebView2.Settings.AreDevToolsEnabled = false;
                douyinWeb.CoreWebView2.Settings.IsStatusBarEnabled = false;
                douyinWeb.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                douyinWeb.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
                {
                    // 抖音里点开新窗口时，留在同一个窗口里，别弹出一堆窗口
                    try { e.Handled = true; douyinWeb.CoreWebView2.Navigate(e.Uri); } catch { }
                };
                douyinWeb.NavigationCompleted += delegate
                {
                    SetDouyinStatus("已打开抖音网页；请点右上角登录/扫码。登录后点「识别联系人」。");
                };
                douyinWeb.Source = new Uri("https://www.douyin.com/");
                SetDouyinStatus("网页加载中…；登录态只保存在本机 data\\douyin_web");
            }
            catch (Exception ex)
            {
                douyinInit = false;
                SetDouyinStatus("抖音网页初始化失败：" + ex.Message);
                Log("douyin web init fail " + ex.Message);
            }
        }

        // ------------------------------------------------------------ JS 桥

        private static string JsQuote(string s)
        {
            StringBuilder b = new StringBuilder("'");
            if (s != null)
            {
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (c == '\\') b.Append("\\\\");
                    else if (c == '\'') b.Append("\\'");
                    else if (c == '\r') b.Append("\\r");
                    else if (c == '\n') b.Append("\\n");
                    else b.Append(c);
                }
            }
            b.Append("'");
            return b.ToString();
        }

        private static string Unquote(string raw)
        {
            if (raw == null) return "";
            raw = raw.Trim();
            if (raw.Length < 2 || raw[0] != '"') return raw;
            StringBuilder b = new StringBuilder();
            for (int i = 1; i < raw.Length - 1; i++)
            {
                char c = raw[i];
                if (c != '\\') { b.Append(c); continue; }
                if (i + 1 >= raw.Length - 1) break;
                char n = raw[++i];
                if (n == 'n') b.Append('\n');
                else if (n == 'r') b.Append('\r');
                else if (n == 't') b.Append('\t');
                else if (n == 'b') b.Append('\b');
                else if (n == 'f') b.Append('\f');
                else if (n == '/') b.Append('/');
                else if (n == '\\') b.Append('\\');
                else if (n == '"') b.Append('"');
                else if (n == 'u' && i + 4 < raw.Length)
                {
                    try { b.Append((char)Convert.ToInt32(raw.Substring(i + 1, 4), 16)); i += 4; }
                    catch { }
                }
                else b.Append(n);
            }
            return b.ToString();
        }

        private async Task<string> DouyinEvalAsync(string js)
        {
            try
            {
                if (douyinWeb == null || douyinWeb.CoreWebView2 == null) return "";
                string raw = await douyinWeb.CoreWebView2.ExecuteScriptAsync(js);
                return Unquote(raw);
            }
            catch (Exception ex)
            {
                Log("douyin js fail " + ex.Message);
                return "";
            }
        }

        private async Task<string> DouyinEvalB64Async(string js)
        {
            string s = await DouyinEvalAsync(js);
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch { return ""; }
        }

        // ------------------------------------------------------------ 操作

        private async void DouyinOpenMessages()
        {
            if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
            {
                SetDouyinStatus("先在窗口里完成扫码登录。");
                return;
            }
            string js = @"(function(){
                var all=document.querySelectorAll('a,button,div,span');
                for(var i=0;i<all.length;i++){
                    var e=all[i];
                    if(!e.offsetParent) continue;
                    var t=(e.innerText||'').trim();
                    if(t==='消息'){ e.click(); return '1'; }
                }
                return '0';
            })()";
            SetDouyinStatus("正在打开消息页…");
            string r = await DouyinEvalAsync(js);
            if (r == "1") SetDouyinStatus("消息页已打开；点「识别联系人」扫描当前列表。");
            else SetDouyinStatus("没找到「消息」入口，请手动点顶部消息，再点「识别联系人」。");
        }

        private async Task<List<string>> DouyinScanContactsAsync()
        {
            string js = @"(function(){
                try{
                    var out=[], seen={};
                    var nodes=document.querySelectorAll('[data-e2e*=conversation],[data-e2e*=message],[data-e2e*=chat],[class*=conversation],[class*=Conversation],[class*=session],[class*=Session],[class*=contact],[class*=Contact]');
                    for(var i=0;i<nodes.length;i++){
                        var el=nodes[i];
                        if(!el.offsetParent) continue;
                        var text=(el.innerText||'').trim();
                        if(!text) continue;
                        var first=text.split(/\n/)[0].trim();
                        if(first.length<1||first.length>24) continue;
                        if(/^(消息|通知|抖音|搜索|发送|新建|更多|全部|朋友|关注|推荐)$/.test(first)) continue;
                        if(seen[first]) continue;
                        seen[first]=1; out.push(first);
                        if(out.length>=200) break;
                    }
                    return btoa(unescape(encodeURIComponent(out.join('\n'))));
                }catch(e){ return btoa(''); }
            })()";
            string txt = await DouyinEvalB64Async(js);
            List<string> list = new List<string>();
            if (txt != null)
            {
                string[] parts = txt.Split('\n');
                for (int i = 0; i < parts.Length; i++)
                {
                    string s = DouyinConfig.Clean(parts[i]);
                    if (s.Length > 0 && !list.Contains(s)) list.Add(s);
                }
            }
            return list;
        }

        private async void DouyinManageContacts()
        {
            if (douyinContactsOpening) return;
            douyinContactsOpening = true;
            try
            {
                if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
                {
                    SetDouyinStatus("先打开抖音并扫码登录。");
                    OpenDouyin();
                    return;
                }
                SetDouyinStatus("正在打开消息页并识别联系人…");
                DouyinOpenMessages();
                await Task.Delay(1000);
                List<string> found = await DouyinScanContactsAsync();
                Log("douyin contacts found=" + found.Count);
                DouyinContactsWindow dlg = new DouyinContactsWindow(found, DouyinCfg.Allowed, CuteFont);
                dlg.Loaded += delegate { Log("douyin contacts dialog loaded"); };
                dlg.Closed += delegate { Log("douyin contacts dialog closed"); };
                Log("douyin contacts dialog open");
                bool ok = false;
                try { ok = dlg.ShowDialog() == true; }
                catch (Exception ex) { Log("douyin contacts dialog fail " + ex); return; }
                Log("douyin contacts dialog result=" + ok);
                if (ok)
                {
                    DouyinCfg.SetAllowed(dlg.Selected);
                    DouyinCfg.Save();
                    SetDouyinStatus("已保存白名单：允许 " + DouyinCfg.Allowed.Count + " 个联系人聊天。");
                    Say("抖音白名单记好了，只和这几个人说话。", 4.5);
                }
                else
                {
                    SetDouyinStatus("联系人没有改动。");
                }
            }
            finally
            {
                douyinContactsOpening = false;
            }
        }

        private async Task<bool> DouyinSendAsync(string contact, string text)
        {
            contact = DouyinConfig.Clean(contact);
            if (contact.Length == 0 || string.IsNullOrEmpty(text))
            {
                SetDouyinStatus("联系人或内容为空。");
                return false;
            }
            if (!DouyinCfg.IsAllowed(contact))
            {
                try { Clipboard.SetText(text); } catch { }
                SetDouyinStatus("「" + contact + "」不在白名单，已把内容复制到剪贴板。");
                return false;
            }
            if (!DouyinCfg.AutoSend)
            {
                try { Clipboard.SetText(text); } catch { }
                SetDouyinStatus("白名单自动发送已关闭，内容已复制到剪贴板。");
                return false;
            }
            if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
            {
                SetDouyinStatus("先打开抖音并扫码登录。");
                return false;
            }

            string selectJs = @"(function(name){
                var sel='[data-e2e*=conversation],[data-e2e*=message],[data-e2e*=chat],[class*=conversation],[class*=Conversation],[class*=session],[class*=Session],[class*=contact],[class*=Contact]';
                var nodes=document.querySelectorAll(sel);
                for(var i=0;i<nodes.length;i++){
                    var el=nodes[i];
                    if(!el.offsetParent) continue;
                    var t=(el.innerText||'').trim().split(/\n/)[0].trim();
                    if(t===name){ el.click(); return '1'; }
                }
                return '0';
            })(" + JsQuote(contact) + ")";
            SetDouyinStatus("正在打开和「" + contact + "」的聊天…");
            string picked = await DouyinEvalAsync(selectJs);
            if (picked != "1")
            {
                try { Clipboard.SetText(text); } catch { }
                SetDouyinStatus("没在当前联系人列表找到「" + contact + "」，已复制内容。");
                return false;
            }

            await Task.Delay(1200);
            string sendJs = @"(function(msg){
                var edit=null, fallback=null;
                var es=document.querySelectorAll('[contenteditable=true],textarea');
                for(var i=0;i<es.length;i++){
                    if(!es[i].offsetParent) continue;
                    fallback=es[i];
                    var ph=(es[i].getAttribute('placeholder')||es[i].getAttribute('aria-label')||'');
                    if(ph.indexOf('消息')>=0||ph.indexOf('发送')>=0){ edit=es[i]; break; }
                }
                if(!edit) edit=fallback;
                if(!edit) return 'NO_EDIT';
                edit.focus();
                if(edit.tagName==='TEXTAREA'){
                    var setter=Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set;
                    setter.call(edit,msg);
                    edit.dispatchEvent(new Event('input',{bubbles:true}));
                }else{
                    document.execCommand('selectAll',false,null);
                    document.execCommand('insertText',false,msg);
                }
                var bs=document.querySelectorAll('button,[role=button]');
                for(var j=0;j<bs.length;j++){
                    var t=(bs[j].innerText||'').trim();
                    if(t==='发送'||t==='Send'){ bs[j].click(); return 'SENT'; }
                }
                edit.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',code:'Enter',keyCode:13,which:13,bubbles:true}));
                return 'ENTER';
            })(" + JsQuote(text) + ")";
            string r = await DouyinEvalAsync(sendJs);
            if (r == "SENT" || r == "ENTER")
            {
                SetDouyinStatus("已发送给「" + contact + "」。");
                return true;
            }
            try { Clipboard.SetText(text); } catch { }
            SetDouyinStatus("没找到输入框/发送按钮，已复制内容，请在抖音里粘贴发送。");
            return false;
        }

        private void DouyinShare()
        {
            DouyinCompose("分享抖音视频", "把抖音分享链接粘贴到这里，发给白名单里的人：", "https://");
        }

        private void DouyinChat()
        {
            DouyinCompose("用抖音聊天", "想对白名单里的人说什么：", "");
        }

        private async void DouyinCompose(string title, string hint, string prefill)
        {
            if (DouyinCfg.Allowed.Count == 0)
            {
                Say("还没选允许聊天的人，先识别一下联系人。", 5.0);
                DouyinManageContacts();
                return;
            }
            if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
            {
                OpenDouyin();
                SetDouyinStatus("先扫码登录，再发消息。");
                return;
            }
            DouyinComposeWindow dlg = new DouyinComposeWindow(title, hint, prefill, DouyinCfg.Allowed, CuteFont);
            if (dlg.ShowDialog() == true)
            {
                await DouyinSendAsync(dlg.Contact, dlg.Message);
            }
        }
    }
}
