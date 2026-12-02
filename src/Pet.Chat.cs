// 小小桌宠 · 对话面板（本地 DeepSeek-R1-Distill-Qwen-7B）
// 面板用的是一张画好的蕾丝对话框（assets\ui\dialog_panel.png），贴在角色下端三分之一处，
// 里面只有两样东西：上面是她刚说的话，下面是一行输入框。回车发送，Esc 收起。
// 模型由 AiEngine 拉起的 llama-server 提供，OpenAI 兼容接口，流式返回。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private const double ChatW = 300.0;
        private const double ChatH = 137.0;

        private Window chatWin;
        private TextBox chatInput;
        private TextBlock chatReply;
        private TextBlock chatHint;
        private bool chatBusy;
        private bool closingApp;     // 真退出时置位，否则对话框的 Closing 会被拦下
        private readonly List<ChatTurn> chatHistory = new List<ChatTurn>();
        private StringBuilder chatBuffer = new StringBuilder();
        private DateTime chatPushAt = DateTime.MinValue;

        // ------------------------------------------------------------ 面板

        private BitmapImage LoadChatArt()
        {
            try
            {
                string p = Path.Combine(AppDir, "assets", "ui", "dialog_panel.png");
                if (!File.Exists(p)) return null;
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                b.UriSource = new Uri(p, UriKind.Absolute);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (Exception ex) { Log("chat art fail " + ex.Message); return null; }
        }

        private void EnsureChatWindow()
        {
            if (chatWin != null) return;

            chatWin = new Window();
            chatWin.Title = "和她说说话";
            chatWin.WindowStyle = WindowStyle.None;
            chatWin.AllowsTransparency = true;
            chatWin.Background = null;
            chatWin.ShowInTaskbar = false;
            chatWin.ResizeMode = ResizeMode.NoResize;
            chatWin.Topmost = cfg.TopMost;
            chatWin.Width = ChatW;
            chatWin.Height = ChatH;
            chatWin.WindowStartupLocation = WindowStartupLocation.Manual;
            chatWin.SnapsToDevicePixels = true;

            Grid host = new Grid();
            host.ClipToBounds = true;

            Image art = new Image();
            art.Source = LoadChatArt();
            art.Stretch = Stretch.Fill;
            host.Children.Add(art);

            // 内层：只占奶油色纸面，四周留出蕾丝边
            Grid inner = new Grid();
            inner.Margin = new Thickness(37, 22, 37, 17);
            inner.RowDefinitions.Add(new RowDefinition());
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });

            Border replyBox = new Border();
            replyBox.ClipToBounds = true;
            replyBox.Padding = new Thickness(2, 0, 2, 2);
            chatReply = new TextBlock();
            chatReply.FontFamily = new FontFamily("Microsoft YaHei UI");
            chatReply.FontSize = 9.5;
            chatReply.LineHeight = 13.2;
            chatReply.Foreground = new SolidColorBrush(Color.FromRgb(84, 96, 122));
            chatReply.TextWrapping = TextWrapping.Wrap;
            chatReply.VerticalAlignment = VerticalAlignment.Bottom;   // 字多了就顶出去，看到的永远是最新几行
            replyBox.Child = chatReply;
            Grid.SetRow(replyBox, 0);
            inner.Children.Add(replyBox);

            Grid inputRow = new Grid();
            chatHint = new TextBlock();
            chatHint.Text = "和我说点什么…";
            chatHint.FontFamily = new FontFamily("Microsoft YaHei UI");
            chatHint.FontSize = 10.5;
            chatHint.Foreground = new SolidColorBrush(Color.FromRgb(150, 160, 180));
            chatHint.VerticalAlignment = VerticalAlignment.Center;
            chatHint.Margin = new Thickness(3, 0, 0, 1);
            chatHint.IsHitTestVisible = false;
            inputRow.Children.Add(chatHint);

            chatInput = new TextBox();
            chatInput.FontFamily = new FontFamily("Microsoft YaHei UI");
            chatInput.FontSize = 10.5;
            chatInput.Foreground = new SolidColorBrush(Color.FromRgb(62, 74, 98));
            chatInput.CaretBrush = new SolidColorBrush(Color.FromRgb(90, 110, 150));
            chatInput.Background = Brushes.Transparent;
            chatInput.BorderThickness = new Thickness(0);
            chatInput.Padding = new Thickness(2, 4, 2, 0);
            chatInput.MaxLength = ChatLogic.MaxUserChars;
            chatInput.VerticalContentAlignment = VerticalAlignment.Center;
            chatInput.TextChanged += delegate
            {
                chatHint.Visibility = chatInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            chatInput.KeyDown += OnChatKeyDown;
            inputRow.Children.Add(chatInput);
            Grid.SetRow(inputRow, 1);
            inner.Children.Add(inputRow);

            host.Children.Add(inner);
            chatWin.Content = host;

            chatWin.MouseLeftButtonDown += delegate { chatWin.DragMove(); };
            chatWin.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { HideChat(); e.Handled = true; }
            };
            chatWin.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                // 只允许我们自己关：用户点不到关闭按钮，但 Alt+F4 之类要拦一下
                if (!closingApp) { e.Cancel = true; HideChat(); }
            };
        }

        private void OnChatKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; SendChat(); }
        }

        private void ShowChat()
        {
            EnsureChatWindow();
            UpdateChatFollow(true);
            if (!chatWin.IsVisible) chatWin.Show();
            chatWin.Topmost = cfg.TopMost;
            try { chatWin.Activate(); chatInput.Focus(); } catch { }
        }

        private void HideChat()
        {
            if (chatWin != null && chatWin.IsVisible) chatWin.Hide();
        }

        private void ToggleChat()
        {
            EnsureChatWindow();
            if (chatWin.IsVisible) HideChat();
            else { ShowChat(); Say("我在听，说吧～", 3.0); }
        }

        // 面板贴在角色下端三分之一：横向以她为中心，纵向从 60% 身高处开始
        private void UpdateChatFollow(bool force)
        {
            if (chatWin == null || !chatWin.IsVisible) return;
            Rect wa = SystemParameters.WorkArea;
            // 面板底边贴着她的脚：整块正好落在"角色下端"那一截，往上盖住腿和裙摆，
            // 头还露在外面。横向以她为中心，按工作区夹住，避免贴边时被屏幕切掉。
            double charTop = Top + Height - charSize;
            double l = Left + Width * 0.5 - ChatW * 0.5;
            double t = charTop + charSize - ChatH;
            l = Math.Max(wa.Left + 4, Math.Min(l, wa.Right - ChatW - 4));
            t = Math.Max(wa.Top + 4, Math.Min(t, SystemParameters.PrimaryScreenHeight - ChatH - 2));
            if (force || Math.Abs(chatWin.Left - l) > 0.5 || Math.Abs(chatWin.Top - t) > 0.5)
            {                chatWin.Left = l;
                chatWin.Top = t;
            }
        }

        // ------------------------------------------------------------ 发送

        private void SendChat()
        {
            if (chatBusy) return;
            string text = (chatInput.Text ?? "").Trim();
            if (text.Length == 0) return;
            if (text.Length > ChatLogic.MaxUserChars) text = text.Substring(0, ChatLogic.MaxUserChars);

            chatInput.Clear();
            chatInput.IsEnabled = false;
            chatBusy = true;
            chatBuffer.Length = 0;
            chatReply.Text = "";
            chatHint.Visibility = Visibility.Collapsed;
            chatReply.Text = "（正在叫醒本地模型…第一次大约 30~60 秒）";

            chatHistory.Add(new ChatTurn("user", text));
            lastMove = now;
            Thread t = new Thread(new ThreadStart(ChatWorker));
            t.IsBackground = true;
            t.Name = "pet-ai";
            t.Start();
        }

        private void ChatWorker()
        {
            string err;
            if (!AiEngine.EnsureStarted(out err))
            {
                PostChat(delegate
                {
                    chatReply.Text = err;
                    chatBusy = false;
                    chatInput.IsEnabled = true;
                    chatInput.Focus();
                });
                return;
            }

            PostChat(delegate { chatReply.Text = "（她托着腮想了一下…）"; });

            ChatTurn[] history = ChatLogic.TrimHistory(chatHistory.ToArray(), ChatLogic.MaxHistoryTurns);
            // 最后一条是刚才那句 user，已经在 JSON 末尾单独拼，历史里去掉它
            if (history.Length > 0 && history[history.Length - 1].Role == "user")
            {
                ChatTurn[] cut = new ChatTurn[history.Length - 1];
                Array.Copy(history, cut, cut.Length);
                history = cut;
            }
            string user = chatHistory[chatHistory.Count - 1].Content;
            string json = ChatLogic.BuildRequestJson("local",
                ChatLogic.SystemPrompt(AffTier(), cfg.Affection), history, user, 512);

            StringBuilder full = new StringBuilder();
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AiEngine.BaseUrl + "/v1/chat/completions");
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Accept = "text/event-stream";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 120000;
                req.Proxy = null;
                req.KeepAlive = false;
                byte[] body = Encoding.UTF8.GetBytes(json);
                req.ContentLength = body.Length;
                using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (ChatLogic.IsDone(line))
                        {
                            string done = ChatLogic.StripThink(full.ToString());
                            string shown = ChatLogic.Shorten(done, 140);
                            PostChat(delegate
                            {
                                chatReply.Text = shown.Length == 0 ? "（这次没想出什么…）" : shown;
                                chatBusy = false;
                                chatInput.IsEnabled = true;
                                chatInput.Focus();
                                if (shown.Length > 0)
                                {
                                    chatHistory.Add(new ChatTurn("assistant", shown));
                                    Say(ChatLogic.Shorten(shown, 26), 6.0);
                                }
                            });
                            return;
                        }
                        string piece = ChatLogic.SseContent(line);
                        if (piece.Length == 0) continue;
                        full.Append(piece);
                        // 节流：40ms 内只推一次，避免每个字都触发一次布局
                        if ((DateTime.Now - chatPushAt).TotalMilliseconds >= 60)
                        {
                            chatPushAt = DateTime.Now;
                            string show = ChatLogic.StripThink(full.ToString());
                            if (show.Length == 0) continue;      // 还在思考段里：保留"托着腮想"那行字
                            PostChat(delegate { chatReply.Text = show; });
                        }
                    }
                }
            }
            catch (WebException wex)
            {
                string msg = "网络好像不太通。";
                try
                {
                    HttpWebResponse er = wex.Response as HttpWebResponse;
                    if (er != null)
                    {
                        using (StreamReader sr = new StreamReader(er.GetResponseStream(), Encoding.UTF8))
                        {
                            string body2 = sr.ReadToEnd();
                            string m = ChatLogic.ErrorMessage(body2);
                            msg = "模型报错了（" + (int)er.StatusCode + "）：" + (m.Length > 0 ? m : "服务端没有说明");
                        }
                    }
                    else if (wex.Status == WebExceptionStatus.ConnectFailure) msg = "连不上本地模型服务，可能刚被关掉了，再试一次。";
                    else if (wex.Status == WebExceptionStatus.Timeout) msg = "模型想太久了（超时），换个短一点的问题试试。";
                }
                catch { }
                Log("ai err " + wex.Status + " " + wex.Message);
                PostChat(delegate
                {
                    chatReply.Text = msg;
                    chatBusy = false;
                    chatInput.IsEnabled = true;
                    chatInput.Focus();
                });
            }
            catch (Exception ex)
            {
                Log("ai fail " + ex.Message);
                PostChat(delegate
                {
                    chatReply.Text = "出了点问题：" + ex.Message;
                    chatBusy = false;
                    chatInput.IsEnabled = true;
                    chatInput.Focus();
                });
            }
        }

        private void PostChat(Action a)
        {
            if (chatWin == null) return;
            try { chatWin.Dispatcher.BeginInvoke(DispatcherPriority.Normal, a); } catch { }
        }

        // ------------------------------------------------------------ 菜单

        private void ChatMenuClick()
        {
            EnsureChatWindow();
            if (chatWin.IsVisible) { HideChat(); cfg.ChatPanel = false; }
            else { ShowChat(); cfg.ChatPanel = true; }
            SaveCfg();
        }
    }
}

