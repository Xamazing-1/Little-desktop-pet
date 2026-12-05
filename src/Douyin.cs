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
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private Window douyinWin;
        private WebView2 douyinWeb;
        private CoreWebView2Environment douyinEnv;
        private Task<CoreWebView2Environment> douyinEnvTask;
        private TextBlock douyinStatus;
        private TextBlock douyinShareButtonText;
        private Button douyinShareQuickButton;
        private Popup douyinSharePopup;
        private TextBox douyinShareSearch;
        private StackPanel douyinShareList;
        private string douyinShareMessage = "";
        private bool douyinSharing;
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
            tools.Children.Add(DouyinButton("识别互关", delegate { DouyinManageContacts(); }));
            tools.Children.Add(DouyinButton("白名单", delegate { DouyinManageContacts(); }));
            tools.Children.Add(DouyinButton("分享链接", delegate { DouyinShare(); }));
            tools.Children.Add(DouyinButton("聊天", delegate { DouyinChat(); }));
            Grid.SetColumn(tools, 1);
            barGrid.Children.Add(tools);
            bar.Child = barGrid;
            dock.Children.Add(bar);

            // 右下角：点「分享」先弹白名单好友列表，再选一个好友发送。
            Border quickBar = new Border();
            quickBar.Height = 48;
            quickBar.Background = new SolidColorBrush(Color.FromRgb(28, 32, 42));
            quickBar.Padding = new Thickness(10, 6, 10, 6);
            DockPanel.SetDock(quickBar, Dock.Bottom);

            Grid quickGrid = new Grid();
            quickGrid.ColumnDefinitions.Add(new ColumnDefinition());
            quickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock quickTip = new TextBlock();
            quickTip.Text = "分享当前视频到白名单：";
            quickTip.FontFamily = CuteFont;
            quickTip.FontSize = 12;
            quickTip.Foreground = new SolidColorBrush(Color.FromRgb(190, 196, 212));
            quickTip.VerticalAlignment = VerticalAlignment.Center;
            quickGrid.Children.Add(quickTip);

            douyinShareQuickButton = new Button();
            douyinShareQuickButton.Height = 32;
            douyinShareQuickButton.Padding = new Thickness(0);
            douyinShareQuickButton.Background = Brushes.Transparent;
            douyinShareQuickButton.BorderThickness = new Thickness(0);
            douyinShareQuickButton.HorizontalAlignment = HorizontalAlignment.Right;
            douyinShareQuickButton.ToolTip = "选一个白名单好友，分享当前抖音视频";
            douyinShareQuickButton.Click += delegate { DouyinShareCurrent(); };

            Border sharePill = new Border();
            sharePill.Background = new SolidColorBrush(Color.FromRgb(254, 44, 85));
            sharePill.CornerRadius = new CornerRadius(16);
            sharePill.Padding = new Thickness(15, 0, 17, 0);
            StackPanel sharePillContent = new StackPanel();
            sharePillContent.Orientation = Orientation.Horizontal;
            sharePillContent.VerticalAlignment = VerticalAlignment.Center;
            TextBlock shareArrow = new TextBlock();
            shareArrow.Text = "➦";
            shareArrow.FontFamily = new FontFamily("Segoe UI Symbol");
            shareArrow.FontSize = 17;
            shareArrow.Foreground = Brushes.White;
            shareArrow.Margin = new Thickness(0, 0, 6, 1);
            shareArrow.VerticalAlignment = VerticalAlignment.Center;
            sharePillContent.Children.Add(shareArrow);
            douyinShareButtonText = new TextBlock();
            douyinShareButtonText.Text = "分享";
            douyinShareButtonText.FontFamily = CuteFont;
            douyinShareButtonText.FontSize = 12;
            douyinShareButtonText.Foreground = Brushes.White;
            douyinShareButtonText.VerticalAlignment = VerticalAlignment.Center;
            sharePillContent.Children.Add(douyinShareButtonText);
            sharePill.Child = sharePillContent;
            douyinShareQuickButton.Content = sharePill;
            Grid.SetColumn(douyinShareQuickButton, 1);
            quickGrid.Children.Add(douyinShareQuickButton);

            quickBar.Child = quickGrid;
            dock.Children.Add(quickBar);
            CreateDouyinSharePopup();
            RefreshDouyinShareTargets();

            douyinWeb = new WebView2();
            douyinWeb.Margin = new Thickness(0);
            dock.Children.Add(douyinWeb);

            w.Content = dock;
            w.Closed += delegate
            {
                Log("douyin window closed");
                try { if (douyinWeb != null) douyinWeb.Dispose(); } catch { }
                try { if (douyinSharePopup != null) douyinSharePopup.IsOpen = false; } catch { }
                douyinWeb = null;
                douyinStatus = null;
                douyinShareButtonText = null;
                douyinShareQuickButton = null;
                douyinSharePopup = null;
                douyinShareSearch = null;
                douyinShareList = null;
                douyinShareMessage = "";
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

        private void CreateDouyinSharePopup()
        {
            douyinSharePopup = new Popup();
            douyinSharePopup.PlacementTarget = douyinShareQuickButton;
            douyinSharePopup.Placement = PlacementMode.Top;
            douyinSharePopup.HorizontalOffset = -250;
            douyinSharePopup.VerticalOffset = -8;
            douyinSharePopup.AllowsTransparency = true;
            douyinSharePopup.PopupAnimation = PopupAnimation.Fade;
            douyinSharePopup.StaysOpen = false;

            Border panel = new Border();
            panel.Width = 340;
            panel.MaxHeight = 470;
            panel.Background = new SolidColorBrush(Color.FromRgb(27, 30, 38));
            panel.BorderBrush = new SolidColorBrush(Color.FromRgb(62, 67, 82));
            panel.BorderThickness = new Thickness(1);
            panel.CornerRadius = new CornerRadius(14);
            panel.Padding = new Thickness(14);

            StackPanel root = new StackPanel();

            Grid searchGrid = new Grid();
            searchGrid.Height = 36;
            Border searchBox = new Border();
            searchBox.Background = new SolidColorBrush(Color.FromRgb(43, 47, 59));
            searchBox.CornerRadius = new CornerRadius(18);
            douyinShareSearch = new TextBox();
            douyinShareSearch.Background = Brushes.Transparent;
            douyinShareSearch.BorderThickness = new Thickness(0);
            douyinShareSearch.Foreground = new SolidColorBrush(Color.FromRgb(235, 237, 244));
            douyinShareSearch.FontFamily = CuteFont;
            douyinShareSearch.FontSize = 13;
            douyinShareSearch.Padding = new Thickness(14, 0, 10, 0);
            douyinShareSearch.VerticalContentAlignment = VerticalAlignment.Center;
            searchBox.Child = douyinShareSearch;

            TextBlock placeholder = new TextBlock();
            placeholder.Text = "搜索";
            placeholder.Foreground = new SolidColorBrush(Color.FromRgb(140, 147, 164));
            placeholder.FontFamily = CuteFont;
            placeholder.FontSize = 13;
            placeholder.Margin = new Thickness(14, 0, 0, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.IsHitTestVisible = false;

            douyinShareSearch.TextChanged += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(douyinShareSearch.Text)
                    ? Visibility.Visible : Visibility.Collapsed;
                BuildDouyinShareList(douyinShareSearch.Text);
            };
            douyinShareSearch.GotFocus += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(douyinShareSearch.Text)
                    ? Visibility.Visible : Visibility.Collapsed;
            };
            douyinShareSearch.LostFocus += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(douyinShareSearch.Text)
                    ? Visibility.Visible : Visibility.Collapsed;
            };

            searchGrid.Children.Add(searchBox);
            searchGrid.Children.Add(placeholder);
            root.Children.Add(searchGrid);

            TextBlock header = new TextBlock();
            header.Text = "分享给朋友";
            header.Foreground = new SolidColorBrush(Color.FromRgb(168, 175, 193));
            header.FontFamily = CuteFont;
            header.FontSize = 12;
            header.Margin = new Thickness(2, 14, 0, 8);
            root.Children.Add(header);

            douyinShareList = new StackPanel();
            ScrollViewer scroll = new ScrollViewer();
            scroll.MaxHeight = 330;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Content = douyinShareList;
            root.Children.Add(scroll);

            TextBlock footer = new TextBlock();
            footer.Text = "只显示白名单好友 · 点「分享」直接发到聊天";
            footer.Foreground = new SolidColorBrush(Color.FromRgb(126, 133, 150));
            footer.FontFamily = CuteFont;
            footer.FontSize = 10;
            footer.Margin = new Thickness(2, 10, 0, 0);
            root.Children.Add(footer);

            panel.Child = root;
            douyinSharePopup.Child = panel;
        }

        private void ShowDouyinSharePanel()
        {
            if (douyinSharePopup == null) return;
            if (douyinShareSearch != null) douyinShareSearch.Text = "";
            BuildDouyinShareList("");
            douyinSharePopup.IsOpen = true;
            try { if (douyinShareSearch != null) douyinShareSearch.Focus(); } catch { }
        }

        private void BuildDouyinShareList(string filter)
        {
            if (douyinShareList == null) return;
            douyinShareList.Children.Clear();
            string q = (filter ?? "").Trim();
            List<string> names = DouyinCfg.Allowed;
            int shown = 0;
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                if (q.Length > 0 && name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                douyinShareList.Children.Add(CreateDouyinShareRow(name));
                shown++;
            }
            if (shown == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = q.Length == 0 ? "白名单里还没有好友，先点「识别互关」加人。" : "没找到这个好友。";
                empty.Foreground = new SolidColorBrush(Color.FromRgb(150, 157, 174));
                empty.FontFamily = CuteFont;
                empty.FontSize = 12;
                empty.Margin = new Thickness(4, 18, 0, 18);
                empty.TextWrapping = TextWrapping.Wrap;
                douyinShareList.Children.Add(empty);
            }
        }

        private FrameworkElement CreateDouyinShareRow(string name)
        {
            Grid row = new Grid();
            row.Height = 58;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border avatar = new Border();
            avatar.Width = 38;
            avatar.Height = 38;
            avatar.CornerRadius = new CornerRadius(19);
            avatar.Background = new SolidColorBrush(DouyinAvatarColor(name));
            avatar.VerticalAlignment = VerticalAlignment.Center;
            TextBlock initial = new TextBlock();
            initial.Text = name.Length > 0 ? name.Substring(0, 1) : "?";
            initial.Foreground = Brushes.White;
            initial.FontFamily = CuteFont;
            initial.FontSize = 15;
            initial.HorizontalAlignment = HorizontalAlignment.Center;
            initial.VerticalAlignment = VerticalAlignment.Center;
            avatar.Child = initial;
            Grid.SetColumn(avatar, 0);
            row.Children.Add(avatar);

            StackPanel info = new StackPanel();
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(10, 0, 8, 0);
            TextBlock nameText = new TextBlock();
            nameText.Text = name;
            nameText.Foreground = new SolidColorBrush(Color.FromRgb(238, 240, 247));
            nameText.FontFamily = CuteFont;
            nameText.FontSize = 13;
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(nameText);
            TextBlock sub = new TextBlock();
            sub.Text = "白名单好友";
            sub.Foreground = new SolidColorBrush(Color.FromRgb(132, 139, 156));
            sub.FontFamily = CuteFont;
            sub.FontSize = 10;
            sub.Margin = new Thickness(0, 2, 0, 0);
            info.Children.Add(sub);
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            Button share = DouyinSharePillButton("分享", 58);
            share.VerticalAlignment = VerticalAlignment.Center;
            share.Click += async delegate { await DouyinShareTo(name); };
            Grid.SetColumn(share, 2);
            row.Children.Add(share);

            return row;
        }

        private static Color DouyinAvatarColor(string name)
        {
            Color[] colors = new Color[]
            {
                Color.FromRgb(232, 112, 142),
                Color.FromRgb(100, 149, 237),
                Color.FromRgb(112, 173, 71),
                Color.FromRgb(230, 145, 56),
                Color.FromRgb(147, 112, 219),
                Color.FromRgb(64, 169, 178)
            };
            int sum = 0;
            for (int i = 0; i < (name == null ? 0 : name.Length); i++) sum += name[i];
            return colors[Math.Abs(sum) % colors.Length];
        }

        private Button DouyinSharePillButton(string text, double width)
        {
            Button button = new Button();
            button.Width = width;
            button.Height = 28;
            button.Padding = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.BorderThickness = new Thickness(0);
            button.Focusable = false;

            Border pill = new Border();
            pill.Background = new SolidColorBrush(Color.FromRgb(254, 44, 85));
            pill.CornerRadius = new CornerRadius(14);
            pill.Padding = new Thickness(8, 0, 8, 0);
            TextBlock label = new TextBlock();
            label.Text = text;
            label.Foreground = Brushes.White;
            label.FontFamily = CuteFont;
            label.FontSize = 12;
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            pill.Child = label;
            button.Content = pill;
            return button;
        }

        private void RefreshDouyinShareTargets()
        {
            DouyinUpdateShareButton();
            if (douyinSharePopup != null && douyinSharePopup.IsOpen)
            {
                BuildDouyinShareList(douyinShareSearch == null ? "" : douyinShareSearch.Text);
            }
        }

        private void DouyinUpdateShareButton()
        {
            if (douyinShareButtonText == null) return;
            douyinShareButtonText.Text = DouyinCfg.Allowed.Count == 0 ? "先加白名单" : "分享";
        }

        private async Task<CoreWebView2Environment> EnsureDouyinEnvAsync()
        {
            if (douyinEnv != null) return douyinEnv;
            if (douyinEnvTask == null)
            {
                string udf = Path.Combine(AppDir, "data", "douyin_web");
                if (!Directory.Exists(udf)) Directory.CreateDirectory(udf);
                douyinEnvTask = CoreWebView2Environment.CreateAsync(null, udf, null);
            }
            try
            {
                douyinEnv = await douyinEnvTask;
                return douyinEnv;
            }
            catch
            {
                douyinEnvTask = null;
                throw;
            }
        }

        private async void InitDouyinWeb()
        {
            if (douyinInit || douyinWeb == null) return;
            douyinInit = true;
            try
            {
                CoreWebView2Environment env = await EnsureDouyinEnvAsync();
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
                    SetDouyinStatus("已打开抖音网页；请点右上角登录/扫码。登录后点「识别互关」。");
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

        private async void DouyinOpenMessages(bool announce = true)
        {
            await OpenDouyinMessagesAsync(announce);
        }

        private async Task OpenDouyinMessagesAsync(bool announce = true)
        {
            if (douyinWeb == null || douyinWeb.CoreWebView2 == null)
            {
                SetDouyinStatus("先在窗口里完成扫码登录。");
                return;
            }
            SetDouyinStatus("正在打开消息页…");
            try
            {
                // 网页版消息页只能用 /chat?isPopup=1；/message 会 404。
                douyinWeb.CoreWebView2.Navigate("https://www.douyin.com/chat?isPopup=1");
                await Task.Delay(2500);
                if (announce) SetDouyinStatus("消息页已打开。");
            }
            catch (Exception ex)
            {
                SetDouyinStatus("消息页打开失败：" + ex.Message);
            }
        }

        private sealed class DouyinUser
        {
            public string Name;
            public string Id;
            public bool Mutual;
        }

        // 右上角头像：只找页面顶部右侧、尺寸像头像的元素，避免误点视频作者头像。
        private const string DouyinAvatarJs = @"(function(){
            try{
                var all=document.querySelectorAll('img,[data-e2e*=avatar],[class*=avatar]');
                var best=null, br=-1;
                for(var i=0;i<all.length;i++){
                    var e=all[i];
                    if(!e.getClientRects().length) continue;
                    var r=e.getBoundingClientRect();
                    if(r.width<14||r.height<14) continue;
                    if(r.width>140||r.height>140) continue;
                    if(r.top>190||r.right<window.innerWidth*0.62) continue;
                    if(r.right>br){br=r.right;best=e;}
                }
                if(!best) return 'NO_AVATAR';
                var el=best;
                for(var k=0;k<6&&el;k++){
                    var tag=(el.tagName||'').toUpperCase();
                    if(tag==='A'||tag==='BUTTON'||el.getAttribute('role')==='button') break;
                    el=el.parentElement;
                }
                (el||best).click();
                return '1';
            }catch(e){return 'ERR';}
        })()";

        private const string DouyinProfileMenuJs = @"(function(){
            try{
                var all=document.querySelectorAll('a,button,div,span,li');
                for(var i=0;i<all.length;i++){
                    var e=all[i];
                    if(!e.getClientRects().length) continue;
                    var t=(e.innerText||'').trim();
                    if(t!=='个人主页'&&t!=='我的主页'&&t!=='个人中心') continue;
                    var el=e;
                    for(var k=0;k<5&&el;k++){
                        var tag=(el.tagName||'').toUpperCase();
                        if(tag==='A'||tag==='BUTTON'||el.getAttribute('role')==='button') break;
                        el=el.parentElement;
                    }
                    (el||e).click();
                    return '1';
                }
                return '0';
            }catch(e){return 'ERR';}
        })()";

        private static string DouyinClickStatJs(bool followers)
        {
            string label = followers ? "粉丝" : "关注";
            return @"(function(){
                var label=" + JsQuote(label) + @";
                var all=document.querySelectorAll('a,button,div,span,p,strong');
                var fallback=null;
                for(var i=0;i<all.length;i++){
                    var e=all[i];
                    if(!e.getClientRects().length) continue;
                    var t=(e.innerText||'').trim();
                    if(!new RegExp('^'+label+'\\s*\\d*$').test(t)) continue;
                    var p=e, nearStats=false;
                    for(var j=0;j<5&&p;j++){
                        var pt=(p.innerText||'');
                        if(pt.indexOf('粉丝')>=0&&pt.indexOf('获赞')>=0){ nearStats=true; break; }
                        p=p.parentElement;
                    }
                    if(nearStats){ e.click(); return '1'; }
                    if(!fallback) fallback=e;
                }
                if(fallback){ fallback.click(); return '1'; }
                return '0';
            })()";
        }

        private const string DouyinEscapeJs = @"(function(){
            try{
                var all=document.querySelectorAll('[aria-label*=关闭],[aria-label*=Close],[class*=close],[class*=Close]');
                for(var i=0;i<all.length;i++){
                    var e=all[i];
                    if(!e.getClientRects().length) continue;
                    var r=e.getBoundingClientRect();
                    if(r.width<8||r.height<8) continue;
                    e.click();
                    break;
                }
                document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',code:'Escape',keyCode:27,which:27,bubbles:true}));
                return '1';
            }catch(e){return '0';}
        })()";

        private const string DouyinExtractUsersJs = @"(function(){
            try{
                var out=[], seen={};
                var as=document.querySelectorAll('a[href*=""/user/""]');
                for(var i=0;i<as.length;i++){
                    var a=as[i];
                    if(!a.getClientRects().length) continue;
                    var href=a.getAttribute('href')||'';
                    if(!href||href.indexOf('/user/self')>=0) continue;
                    var text=(a.innerText||'').trim();
                    var name=text.split(/\n/)[0].trim();
                    if(!name){
                        var im=a.querySelector('img');
                        if(im) name=(im.alt||'').replace(/头像$/,'').trim();
                    }
                    name=name.replace(/^@/,'').replace(/头像$/,'').trim();
                    if(name.length<1||name.length>30) continue;
                    if(/^(关注|粉丝|作品|喜欢|收藏|编辑资料|私信|分享|更多|已关注|互相关注|互关)$/.test(name)) continue;
                    var key=href.split('?')[0];
                    if(seen[key]) continue;
                    seen[key]=1;
                    var card=null, p=a.parentElement;
                    for(var k=0;k<8&&p;k++){
                        var links=p.querySelectorAll('a[href*=""/user/""]');
                        var keys={}, cnt=0;
                        for(var q=0;q<links.length;q++){
                            var kh=(links[q].getAttribute('href')||'').split('?')[0];
                            if(!kh||keys[kh]) continue;
                            keys[kh]=1; cnt++;
                        }
                        if(cnt>1) break;
                        if(cnt===1) card=p;
                        p=p.parentElement;
                    }
                    var full=card?(card.innerText||''):text;
                    var mutual=/互相关注|互关|相互关注/.test(full)?'1':'0';
                    out.push(name.replace(/\t/g,' ')+'\t'+href+'\t'+mutual);
                    if(out.length>=400) break;
                }
                return btoa(unescape(encodeURIComponent(out.join('\n'))));
            }catch(e){return btoa('');}
        })()";

        private const string DouyinScrollListJs = @"(function(){
            try{
                var best=null, area=0;
                var all=document.querySelectorAll('div');
                for(var i=0;i<all.length;i++){
                    var e=all[i];
                    if(!e.getClientRects().length) continue;
                    if(e.scrollHeight<=e.clientHeight+40) continue;
                    if(e.clientHeight<180) continue;
                    if(e.querySelectorAll('a[href*=""/user/""]').length<2) continue;
                    var a=e.clientWidth*e.clientHeight;
                    if(a>area){ area=a; best=e; }
                }
                if(best){ best.scrollTop=best.scrollHeight; return '1'; }
                window.scrollTo(0,document.body.scrollHeight);
                return '0';
            }catch(e){return '0';}
        })()";

        private static bool DouyinAcceptName(string n)
        {
            if (n == null) return false;
            if (n.Length < 1 || n.Length > 24) return false;
            switch (n)
            {
                case "关注":
                case "粉丝":
                case "作品":
                case "喜欢":
                case "收藏":
                case "编辑资料":
                case "私信":
                case "分享":
                case "更多":
                case "已关注":
                case "互相关注":
                case "互关":
                case "消息":
                case "搜索":
                    return false;
            }
            return true;
        }

        private static string DouyinUserKey(DouyinUser u)
        {
            if (u == null) return "";
            if (!string.IsNullOrEmpty(u.Id))
            {
                int q = u.Id.IndexOf('?');
                return q >= 0 ? u.Id.Substring(0, q) : u.Id;
            }
            return "n:" + (u.Name ?? "").ToLowerInvariant();
        }

        private static void DouyinMergeUser(List<DouyinUser> list, DouyinUser u)
        {
            string key = DouyinUserKey(u);
            for (int i = 0; i < list.Count; i++)
            {
                if (DouyinUserKey(list[i]) != key) continue;
                if (u.Mutual) list[i].Mutual = true;
                return;
            }
            list.Add(u);
        }

        private async Task<List<DouyinUser>> DouyinExtractUsersAsync()
        {
            List<DouyinUser> list = new List<DouyinUser>();
            string txt = await DouyinEvalB64Async(DouyinExtractUsersJs);
            if (string.IsNullOrEmpty(txt)) return list;
            string[] lines = txt.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string[] f = lines[i].Split('\t');
                if (f.Length < 3) continue;
                string name = DouyinConfig.Clean(f[0]);
                if (!DouyinAcceptName(name)) continue;
                DouyinUser u = new DouyinUser();
                u.Name = name;
                u.Id = f[1].Trim();
                u.Mutual = f[2].Trim() == "1";
                DouyinMergeUser(list, u);
            }
            return list;
        }

        // 先点头像进个人主页；头像菜单没出现时直接打开 /user/self 兜底。
        private async Task<bool> DouyinOpenProfileAsync()
        {
            SetDouyinStatus("正在点右上角头像…");
            string avatar = await DouyinEvalAsync(DouyinAvatarJs);
            if (avatar == "1")
            {
                await Task.Delay(800);
                string url = await DouyinEvalAsync("location.href");
                if (url.IndexOf("/user/", StringComparison.Ordinal) < 0)
                {
                    string menu = await DouyinEvalAsync(DouyinProfileMenuJs);
                    if (menu == "1") await Task.Delay(1600);
                }
            }
            else
            {
                SetDouyinStatus("没找到头像，可能还没扫码登录。");
            }

            string here = await DouyinEvalAsync("location.href");
            if (here.IndexOf("/user/", StringComparison.Ordinal) < 0)
            {
                SetDouyinStatus("头像入口没打开，直接打开个人主页…");
                try { douyinWeb.CoreWebView2.Navigate("https://www.douyin.com/user/self"); } catch { }
                await Task.Delay(3500);
                here = await DouyinEvalAsync("location.href");
            }
            return here.IndexOf("/user/", StringComparison.Ordinal) >= 0;
        }

        // 打开「关注」或「粉丝」列表，边滚动边收集；抖音列表是懒加载，必须多滚几次。
        private async Task<List<DouyinUser>> DouyinReadProfileListAsync(bool followers)
        {
            string label = followers ? "粉丝" : "关注";
            SetDouyinStatus("正在打开「" + label + "」列表…");
            string clicked = "0";
            if (followers)
            {
                // 关注弹窗里没有粉丝列表，只有「粉丝指数」；先关掉弹窗，点个人主页的粉丝数。
                await DouyinEvalAsync(DouyinEscapeJs);
                await Task.Delay(600);
            }
            clicked = await DouyinEvalAsync(DouyinClickStatJs(followers));
            if (clicked != "1")
            {
                SetDouyinStatus("没点到「" + label + "」，回个人主页再试…");
                try { douyinWeb.CoreWebView2.Navigate("https://www.douyin.com/user/self"); } catch { }
                await Task.Delay(3000);
                clicked = await DouyinEvalAsync(DouyinClickStatJs(followers));
            }
            if (clicked != "1")
            {
                SetDouyinStatus("没找到「" + label + "」列表入口，可先手动打开个人主页。");
                return new List<DouyinUser>();
            }

            SetDouyinStatus("「" + label + "」列表已打开，正在读取…");
            await Task.Delay(1800);
            List<DouyinUser> all = new List<DouyinUser>();
            for (int pass = 0; pass < 10; pass++)
            {
                List<DouyinUser> batch = await DouyinExtractUsersAsync();
                for (int i = 0; i < batch.Count; i++) DouyinMergeUser(all, batch[i]);
                SetDouyinStatus("正在读取「" + label + "」：已找到 " + all.Count + " 个…");
                Log("douyin " + label + " pass=" + pass + " batch=" + batch.Count + " total=" + all.Count);
                string scrolled = await DouyinEvalAsync(DouyinScrollListJs);
                await Task.Delay(900);
                if (scrolled == "0" && pass >= 2) break;
                if (batch.Count == 0 && pass >= 3) break;
            }
            return all;
        }

        // 关注列表里若有「互相关注」标签就直接用；没有标签就打开粉丝列表做交集。
        private async Task<List<string>> DouyinScanMutualAsync()
        {
            List<string> names = new List<string>();
            if (!await DouyinOpenProfileAsync())
            {
                SetDouyinStatus("没进到个人主页，可能还没扫码登录；先扫码再识别。");
                return names;
            }

            List<DouyinUser> following = await DouyinReadProfileListAsync(false);
            if (following.Count == 0)
            {
                SetDouyinStatus("关注列表没读到，可能页面还没加载完。");
                return names;
            }

            List<DouyinUser> labelled = new List<DouyinUser>();
            for (int i = 0; i < following.Count; i++)
                if (following[i].Mutual) labelled.Add(following[i]);

            if (labelled.Count > 0)
            {
                for (int i = 0; i < labelled.Count; i++)
                {
                    string n = DouyinConfig.Clean(labelled[i].Name);
                    if (DouyinAcceptName(n) && !names.Contains(n)) names.Add(n);
                }
                Log("douyin mutual from labels=" + names.Count + " following=" + following.Count);
                SetDouyinStatus("识别到 " + names.Count + " 个互关，正在打开白名单…");
                return names;
            }

            SetDouyinStatus("关注列表 " + following.Count + " 个，正在打开粉丝列表对比互关…");
            List<DouyinUser> followers = await DouyinReadProfileListAsync(true);
            if (followers.Count == 0)
            {
                SetDouyinStatus("粉丝列表没读到，无法判断互关；可手动添加。");
                return names;
            }

            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> fnames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < followers.Count; i++)
            {
                ids.Add(DouyinUserKey(followers[i]));
                if (!string.IsNullOrEmpty(followers[i].Name)) fnames.Add(followers[i].Name);
            }
            for (int i = 0; i < following.Count; i++)
            {
                DouyinUser u = following[i];
                if (!ids.Contains(DouyinUserKey(u)) && !fnames.Contains(u.Name)) continue;
                string n = DouyinConfig.Clean(u.Name);
                if (DouyinAcceptName(n) && !names.Contains(n)) names.Add(n);
            }
            Log("douyin mutual from intersect=" + names.Count + " following=" + following.Count + " followers=" + followers.Count);
            SetDouyinStatus("识别到 " + names.Count + " 个互关，正在打开白名单…");
            return names;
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
                SetDouyinStatus("正在从右上角头像进入关注列表…");
                List<string> found = await DouyinScanMutualAsync();
                Log("douyin mutual contacts found=" + found.Count);
                if (found.Count == 0) SetDouyinStatus("没识别到互关用户；可在白名单里手动添加。");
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
                    douyinMonitorPrimed = false;
                    RefreshDouyinShareTargets();
                    if (DouyinCfg.Allowed.Count == 0) StopDouyinMonitor();
                    else if (DouyinCfg.AutoReply)
                    {
                        // 白名单可能是刚扫码登录后才选的；重启隐藏页，确保带上新的登录态。
                        StopDouyinMonitor();
                        StartDouyinMonitor();
                    }
                    SetDouyinStatus("已保存白名单：允许 " + DouyinCfg.Allowed.Count + " 个互关用户聊天。");
                    Say("抖音白名单记好了，只和这些互关的人说话。", 4.5);
                }
                else
                {
                    SetDouyinStatus("互关名单没有改动。");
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

            SetDouyinStatus("先把消息页打开…");
            await OpenDouyinMessagesAsync(false);

            string selectJs = @"(function(name){
                try{
                    var items=document.querySelectorAll('[data-e2e=""conversation-item""]');
                    for(var i=0;i<items.length;i++){
                        var el=items[i];
                        var t=el.querySelector('.conversationConversationItemtitle');
                        if(!t) continue;
                        if((t.textContent||'').trim()!==name) continue;
                        function fire(node,type){
                            var ev;
                            try{ ev=new PointerEvent(type,{bubbles:true,cancelable:true,view:window,pointerId:1}); }
                            catch(e){ ev=new MouseEvent(type,{bubbles:true,cancelable:true,view:window}); }
                            node.dispatchEvent(ev);
                        }
                        fire(t,'pointerdown'); fire(t,'mousedown');
                        fire(t,'pointerup'); fire(t,'mouseup');
                        t.click();
                        return '1';
                    }
                    return '0';
                }catch(e){return 'ERR';}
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
                try{
                    var box=document.querySelector('[data-e2e=""msg-input""]');
                    var edit=box;
                    if(box && !(box.isContentEditable||box.tagName==='TEXTAREA')){
                        edit=box.querySelector('[contenteditable=""true""],textarea');
                    }
                    if(!edit){
                        var es=document.querySelectorAll('[contenteditable=""true""],textarea');
                        for(var i=0;i<es.length;i++){
                            if(!es[i].getClientRects().length) continue;
                            var ph=(es[i].getAttribute('placeholder')||es[i].getAttribute('aria-label')||'');
                            if(ph.indexOf('消息')>=0||ph.indexOf('发送')>=0){ edit=es[i]; break; }
                        }
                    }
                    if(!edit) return 'NO_EDIT';
                    edit.focus();
                    if(edit.tagName==='TEXTAREA'){
                        var setter=Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set;
                        setter.call(edit,msg);
                        edit.dispatchEvent(new Event('input',{bubbles:true}));
                    }else{
                        var range=document.createRange();
                        range.selectNodeContents(edit);
                        var sel=window.getSelection();
                        sel.removeAllRanges();
                        sel.addRange(range);
                        document.execCommand('insertText',false,msg);
                        edit.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:msg}));
                    }
                    var send=document.querySelector('button[data-e2e=""msg-send""],button[aria-label=""发送""],[role=button][aria-label=""发送""]');
                    if(send && send.getClientRects().length){ send.click(); return 'SENT'; }
                    var bs=document.querySelectorAll('button,[role=button]');
                    for(var j=0;j<bs.length;j++){
                        var t=(bs[j].innerText||'').trim();
                        if(t==='发送'||t==='Send'){ bs[j].click(); return 'SENT'; }
                    }
                    edit.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',code:'Enter',keyCode:13,which:13,bubbles:true,cancelable:true}));
                    edit.dispatchEvent(new KeyboardEvent('keyup',{key:'Enter',code:'Enter',keyCode:13,which:13,bubbles:true,cancelable:true}));
                    return 'ENTER';
                }catch(e){return 'ERR:'+e.message;}
            })(" + JsQuote(text) + ")";
            string r = await DouyinEvalAsync(sendJs);
            if (r == "SENT" || r == "ENTER")
            {
                await Task.Delay(1300);
                List<DouyinTextMessage> after = ParseDouyinMessages(await DouyinEvalB64Async(DouyinMonitorMessagesJs));
                bool ok = after.Count > 0 && after[0].FromMe
                          && DouyinShareLogic.MessageMatches(after[0].Text, text);
                if (ok)
                {
                    DouyinHistoryAppend(contact, true, text, DateTime.Now);
                    SetDouyinStatus("已发送给「" + contact + "」。");
                    return true;
                }
            }
            try { Clipboard.SetText(text); } catch { }
            SetDouyinStatus("没找到输入框/发送按钮，已复制内容，请在抖音里粘贴发送。");
            return false;
        }

        private void DouyinShare()
        {
            string prefill = "https://";
            try
            {
                if (Clipboard.ContainsText())
                {
                    string clipUrl = DouyinShareLogic.ExtractDouyinUrl(Clipboard.GetText());
                    if (clipUrl.Length > 0) prefill = DouyinShareLogic.BuildShareMessage("", clipUrl);
                }
            }
            catch { }
            DouyinCompose("分享抖音视频", "粘贴抖音视频链接，可以加一句推荐语；只发给白名单里的人：", prefill, true);
        }

        private void DouyinChat()
        {
            DouyinCompose("用抖音聊天", "想对白名单里的人说什么：", "");
        }

        private async void DouyinCompose(string title, string hint, string prefill, bool shareMode = false)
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
                SetDouyinStatus("先扫码登录，再发消息。");
                return;
            }
            DouyinComposeWindow dlg = new DouyinComposeWindow(title, hint, prefill, DouyinCfg.Allowed, CuteFont, shareMode);
            if (dlg.ShowDialog() == true)
            {
                await DouyinSendAsync(dlg.Contact, dlg.Message);
            }
        }
    }
}
