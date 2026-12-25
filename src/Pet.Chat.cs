// 小小桌宠 · 对话面板（本地对话组件）
// 面板用的是一张画好的蕾丝对话框（assets\ui\dialog_panel.png），贴在角色下端。
// v1.1.1：面板收成一条"输入条"——回答改到头顶的语音气泡里，面板里只留一个居中的大号输入框。
// 对话由 AiEngine 拉起的 llama-server 提供，OpenAI 兼容接口，流式收字、整段上气泡。

using System;
using System.Collections.Generic;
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
        private const double ChatW = 260.0;
        private const double ChatH = 119.0;
        // 输入框：宽度约为原来的一半；字号是 v1.1.1 的 2/3；文字在框里上下左右都居中；字体跟头顶气泡一致
        private const double InputW = 112.0;
        private const double InputH = 42.0;
        private const double InputFont = 14.0;

        private Window chatWin;
        private TextBox chatInput;
        private TextBlock chatHint;
        private bool chatBusy;
        private bool closingApp;     // 真退出时置位，否则对话框的 Closing 会被拦下
        private readonly List<ChatTurn> chatHistory = new List<ChatTurn>();

        // ------------------------------------------------------------ 面板

        private BitmapImage LoadChatArt()
        {
            try
            {
                string p = Path.Combine(AppDir, "assets", "ui", "dialog_panel.png");
                byte[] embedded = ResourceBundle.ReadAllBytes("ui/dialog_panel.png");
                if (embedded == null && !File.Exists(p)) return null;
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                if (embedded == null) b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                MemoryStream ms = null;
                try
                {
                    if (embedded != null)
                    {
                        ms = new MemoryStream(embedded);
                        b.StreamSource = ms;
                    }
                    else
                    {
                        b.UriSource = new Uri(p, UriKind.Absolute);
                    }
                    b.EndInit();
                }
                finally
                {
                    if (ms != null) ms.Dispose();
                }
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

            // 内层只占奶油色纸面；输入框整块居中，上下留白对称
            Grid inner = new Grid();
            inner.Margin = new Thickness(32, 19, 32, 15);

            chatHint = new TextBlock();
            chatHint.Text = "说点什么…";
            chatHint.FontFamily = CuteFont;
            chatHint.FontSize = InputFont;
            chatHint.Foreground = new SolidColorBrush(Color.FromRgb(150, 160, 180));
            chatHint.Width = InputW;
            chatHint.TextAlignment = TextAlignment.Center;
            chatHint.VerticalAlignment = VerticalAlignment.Center;
            chatHint.HorizontalAlignment = HorizontalAlignment.Center;
            chatHint.IsHitTestVisible = false;
            inner.Children.Add(chatHint);

            chatInput = new TextBox();
            chatInput.FontFamily = CuteFont;
            chatInput.FontSize = InputFont;
            chatInput.Foreground = new SolidColorBrush(Color.FromRgb(62, 74, 98));
            chatInput.CaretBrush = new SolidColorBrush(Color.FromRgb(90, 110, 150));
            chatInput.Background = Brushes.Transparent;
            chatInput.BorderThickness = new Thickness(0);
            chatInput.Padding = new Thickness(0);
            chatInput.Width = InputW;
            chatInput.Height = InputH;
            chatInput.HorizontalAlignment = HorizontalAlignment.Center;
            chatInput.VerticalAlignment = VerticalAlignment.Center;
            chatInput.TextAlignment = TextAlignment.Center;          // 水平居中
            chatInput.VerticalContentAlignment = VerticalAlignment.Center;  // 垂直居中
            chatInput.MaxLength = ChatLogic.MaxUserChars;
            chatInput.TextChanged += delegate
            {
                chatHint.Visibility = chatInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            chatInput.KeyDown += OnChatKeyDown;
            inner.Children.Add(chatInput);

            host.Children.Add(inner);

            // 右上角关闭按钮：收面板，并记住下次启动不再自动摆出来
            Border chatClose = new Border();
            chatClose.Width = 22;
            chatClose.Height = 22;
            chatClose.Background = Brushes.Transparent;
            chatClose.HorizontalAlignment = HorizontalAlignment.Right;
            chatClose.VerticalAlignment = VerticalAlignment.Top;
            chatClose.Margin = new Thickness(0, 21, 36, 0);
            chatClose.Cursor = Cursors.Hand;
            chatClose.ToolTip = "收起对话框";
            TextBlock closeGlyph = new TextBlock();
            closeGlyph.Text = "×";
            closeGlyph.FontFamily = new FontFamily("Microsoft YaHei UI");
            closeGlyph.FontSize = 18;
            closeGlyph.Foreground = new SolidColorBrush(Color.FromRgb(118, 130, 154));
            closeGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            closeGlyph.VerticalAlignment = VerticalAlignment.Center;
            chatClose.Child = closeGlyph;
            chatClose.MouseEnter += delegate { closeGlyph.Foreground = new SolidColorBrush(Color.FromRgb(74, 88, 120)); };
            chatClose.MouseLeave += delegate { closeGlyph.Foreground = new SolidColorBrush(Color.FromRgb(118, 130, 154)); };
            chatClose.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            chatClose.MouseLeftButtonUp += delegate { CloseChatPanel(); };
            host.Children.Add(chatClose);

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
            PauseIdleActsForChat();
            // 第一次用对话：先用聊天把她叫醒，问名字、称呼和人设
            if (!profile.Onboarded && !onboarding) StartOnboarding();
        }

        private void HideChat()
        {
            if (chatWin != null && chatWin.IsVisible) chatWin.Hide();
            // 改设定时直接收起面板，视为放弃这次修改，别让下一句闲聊被当成名字
            if (editField != null)
            {
                editField = null;
                Say("好吧，这次先不改。", 4.0);
            }
            ResumeIdleActsAfterChat();
        }

        private bool IsChatOpen()
        {
            return chatWin != null && chatWin.IsVisible;
        }

        /// <summary>对话面板打开时，先停掉自动走路/抱狐狸，并把下一次自动动作推后。</summary>
        private void PauseIdleActsForChat()
        {
            if (state == St.Walk || state == St.Toy) SetState(St.Idle, 0);
            nextWalk = now.AddSeconds(45 + rnd.NextDouble() * 50);
            nextToy = now.AddSeconds(120 + rnd.NextDouble() * 120);
            nextChatter = now.AddSeconds(60 + rnd.NextDouble() * 60);
        }

        /// <summary>收起对话后再重新排自动动作，避免刚关面板就立刻走开或开口。</summary>
        private void ResumeIdleActsAfterChat()
        {
            nextWalk = now.AddSeconds(45 + rnd.NextDouble() * 50);
            nextToy = now.AddSeconds(120 + rnd.NextDouble() * 120);
            nextChatter = now.AddSeconds(45 + rnd.NextDouble() * 60);
        }

        private void ToggleChat()
        {
            EnsureChatWindow();
            if (chatWin.IsVisible) HideChat();
            else { ShowChat(); Say("我在听，说吧～", 3.0); }
        }

        // 面板贴在角色下端：底边贴着她的脚，横向以她为中心，碰到屏幕边按工作区夹住
        private void UpdateChatFollow(bool force)
        {
            if (chatWin == null || !chatWin.IsVisible) return;
            Rect wa = SystemParameters.WorkArea;
            double charTop = Top + Height - charSize;
            double l = Left + Width * 0.5 - ChatW * 0.5;
            double t = charTop + charSize - ChatH;
            l = Math.Max(wa.Left + 4, Math.Min(l, wa.Right - ChatW - 4));
            t = Math.Max(wa.Top + 4, Math.Min(t, SystemParameters.PrimaryScreenHeight - ChatH - 2));
            if (force || Math.Abs(chatWin.Left - l) > 0.5 || Math.Abs(chatWin.Top - t) > 0.5)
            {
                chatWin.Left = l;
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
            MarkUserChatActivity();

            chatInput.Clear();
            // 初次设定 / 改名字 / 改称呼 / 改人设：这一句只填档案，不送对话
            if (HandleProfileInput(text))
            {
                chatHint.Visibility = Visibility.Visible;
                try { chatInput.Focus(); Keyboard.Focus(chatInput); } catch { }
                return;
            }

            // 本地聊天里要表情包：直接从内置表情里挑一张发出来，不用等模型。
            if (StickerLogic.IsStickerRequest(text))
            {
                string pick = StickerLogic.PickForRequest(text, lastStickerName, rnd);
                string caption = "（发了张" + StickerLogic.LabelOf(pick) + "的表情包）";
                chatHistory.Add(new ChatTurn("user", text));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                chatHistory.Add(new ChatTurn("assistant", caption));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                RewriteHistory();
                profile.TurnsSinceMemory++;
                profile.TurnsSincePersona++;
                SaveProfile();
                SayWithSticker("", pick, 9.0);
                chatHint.Visibility = Visibility.Visible;
                try { chatInput.Focus(); Keyboard.Focus(chatInput); } catch { }
                return;
            }

            // 自我更新编译进来的小功能：命中特殊句子就直接回，不占用本地模型。
            string featureReply = SelfUpdateGeneratedRuntime.HandleCommand(text);
            if (featureReply.Length > 0)
            {
                chatHistory.Add(new ChatTurn("user", text));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                chatHistory.Add(new ChatTurn("assistant", featureReply));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                RewriteHistory();
                profile.TurnsSinceMemory++;
                profile.TurnsSincePersona++;
                SaveProfile();
                Say(featureReply, 12.0);
                chatHint.Visibility = Visibility.Visible;
                try { chatInput.Focus(); Keyboard.Focus(chatInput); } catch { }
                return;
            }

            // 她上一句在提问的话，这一句优先当作回答来学；学完再正常闲聊。
            string learnedContext = "";
            bool answeredPending = false;
            if (profile != null && !string.IsNullOrEmpty(profile.PendingQuestion))
            {
                if (AskLogic.IsUsableAnswer(text)
                    && AskLogic.LooksLikeAnswer(profile.PendingQuestion, profile.PendingQuestionTopic, text))
                {
                    learnedContext = AskLearningConsumeAnswer(text);
                    answeredPending = true;
                }
                else
                {
                    string q = profile.PendingQuestion;
                    ClearPendingQuestion();
                    learnedContext = "你刚才问过「" + ChatPersona.Clean(q, 60)
                        + "」，但对方这次没有接这个话茬；别再追问，顺着对方的新话题聊。";
                }
            }

            // 明显的外部知识 / 代码 / 文案请求：先问她不懂的地方，不装懂；
            // 用户下一句回答会走上面的 AskLearningConsumeAnswer。
            if (!answeredPending && ChatPersona.IsOffTopicRequest(text))
            {
                string ask = ChatPersona.AskUnknownReply(profile);
                chatHistory.Add(new ChatTurn("user", text));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                chatHistory.Add(new ChatTurn("assistant", ask));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                RewriteHistory();
                SetPendingQuestion(ask, text);
                profile.TurnsSinceMemory++;
                profile.TurnsSincePersona++;
                SaveProfile();
                Say(ask, 12.0);
                chatHint.Visibility = Visibility.Visible;
                try { chatInput.Focus(); Keyboard.Focus(chatInput); } catch { }
                return;
            }

            chatInput.IsEnabled = false;
            chatBusy = true;
            chatHint.Visibility = Visibility.Collapsed;

            // 面板里不再显示回复，状态和回答都走头顶气泡；先给她一点“想”的时间
            Say("（我想一下…）", 20.0);

            chatHistory.Add(new ChatTurn("user", text));
            AppendHistory(chatHistory[chatHistory.Count - 1]);
            profile.TurnsSinceMemory++;
            profile.TurnsSincePersona++;
            SaveProfile();
            lastMove = now;
            Thread t = new Thread(delegate () { ChatWorker(learnedContext); });
            t.IsBackground = true;
            t.Name = "pet-ai";
            t.Start();
        }

        private void ChatWorker(string learnedContext)
        {
            string err;
            if (!AiEngine.EnsureStarted(out err))
            {
                FinishChat(err, false);
                return;
            }

            // 后台线程不能碰控件，气泡更新交回 UI 线程
            PostChat(delegate { Say("（我再想想…）", 20.0); });

            ChatTurn[] history = PromptFilter.TrimHistory(chatHistory.ToArray(),
                ChatLogic.MaxHistoryTurns, 1600);
            // 最后一条是刚才那句 user，已经在 JSON 末尾单独拼，历史里去掉它
            if (history.Length > 0 && history[history.Length - 1].Role == "user")
            {
                ChatTurn[] cut = new ChatTurn[history.Length - 1];
                Array.Copy(history, cut, cut.Length);
                history = cut;
            }
            string user = chatHistory[chatHistory.Count - 1].Content;
            ChatMemory[] memSnap = MemorySnapshot();
            // 只把和当前这句话最相关的记忆塞进系统提示；完整 L2 仍按话题单独取。
            ChatMemory[] promptMem = PromptFilter.SelectMemories(memSnap, user, 16, 900);
            string l2Details = BuildMemoryDetails(user, memSnap);
            string system = ChatLogic.SystemPrompt(profile, AffTier(), cfg.Affection, promptMem,
                LoadCoreCard(), LoadMemorySummary(), l2Details);
            Log("prompt history=" + history.Length + " mem=" + promptMem.Length + "/" + memSnap.Length
                + " system=" + system.Length + " chars");
            if (!string.IsNullOrEmpty(learnedContext))
            {
                Log("ask learned context chars=" + learnedContext.Length);
                system += "\n" + learnedContext;
            }
            // 本地聊天提到抖音/朋友时，把最近的私信记忆接进来；不相关就不占上下文。
            string douyinContext = DouyinBuildLocalContext(user);
            if (douyinContext.Length > 0)
            {
                Log("douyin local context chars=" + douyinContext.Length);
                system += "\n" + douyinContext;
            }
            // 抖音视频学习笔记：只有这句话提到视频/相关话题时才带，平时不占上下文。
            string videoContext = VideoLearningBuildContext(user);
            if (videoContext.Length > 0)
            {
                Log("video learn local context chars=" + videoContext.Length);
                system += "\n" + videoContext;
            }
            else
            {
                // 没有明确视频追问时，也带一份很短的最近见识：让刷到/分享过的视频
                // 在合适的话题里能自然被想起，而不是只在关键词命中时才出现。
                string digest = VideoLearningRecentDigest(2);
                if (digest.Length > 0)
                {
                    Log("video learn digest chars=" + digest.Length);
                    system += "\n" + digest;
                }
            }
            string json = ChatLogic.BuildRequestJson("local", system, history, user,
                ChatLogic.ReplyTokenBudget(user));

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
                        if (ChatLogic.IsDone(line)) break;
                        string piece = ChatLogic.SseContent(line);
                        if (piece.Length > 0) full.Append(piece);
                    }
                }

                string done = ChatLogic.CutAtStop(ChatLogic.StripThink(full.ToString()));
                // 气泡最多约 5 行（320 宽 / 15 号字），72 字以内最稳（4 行）
                string shown = ChatLogic.Shorten(done, 72);
                shown = ChatPersona.GuardReply(shown, profile);
                // 先把表情标记摘出来，别让后面的自检把它当格式问题改掉。
                string preClean;
                string preSticker = StickerLogic.ExtractStickerTag(shown, out preClean);
                if (preSticker.Length > 0) shown = preClean;
                if (shown.Length == 0 && preSticker.Length == 0) { FinishChat("（这次没想出什么…）", false); return; }

                // 第二道工序：让模型按“她本人 + 真人说话”再审一遍。
                // 合格保留，不合格只取改写后的最终消息；自检失败也不会吞掉回复。
                if (shown.Length > 0)
                {
                    try
                    {
                        PostChat(delegate { Say("（我再顺一下话…）", 20.0); });
                        string scene = "主对话：她正在和「"
                            + ChatPersona.SafeUserName(profile == null ? "" : profile.UserName)
                            + "」面对面说话；这是她自己的桌宠气泡，不是客服窗口。";
                        ChatSelfCheckResult selfCheck = ChatSelfCheck.Review(shown, user, profile, scene,
                            learnedContext, 72);
                        if ((selfCheck.Checked || selfCheck.Changed) && !string.IsNullOrEmpty(selfCheck.Text)) shown = selfCheck.Text;
                        Log("selfcheck main changed=" + selfCheck.Changed + " note=" + selfCheck.Note);
                    }
                    catch (Exception sex)
                    {
                        Log("selfcheck main fail " + sex.Message);
                    }
                }

                // 自我更新生成的小优化：只做最后一步微调，出错就保留原回复。
                string tunedShown = SelfUpdateGeneratedRuntime.TransformReply(user, shown);
                if (!string.IsNullOrEmpty(tunedShown)) shown = ChatLogic.Shorten(tunedShown, 72);

                // 她如果是在问“这个我不懂/没听明白”，把标记去掉再显示，并记住这个问题。
                bool marked = AskLogic.HasMarker(shown);
                string askQuestion = AskLogic.ExtractQuestion(shown);
                if (marked) shown = AskLogic.QuestionDisplay(shown);
                if (askQuestion.Length > 0)
                {
                    if (shown.Length == 0) shown = askQuestion;
                    SetPendingQuestion(askQuestion, user);
                    Log("ask question=" + askQuestion);
                }

                // 表情包：优先用回复里的 [表情:开心] 标记，其次问自更新生成的扩展，最后看回复里有没有很明显的情绪。
                string cleanShown;
                string sticker = StickerLogic.ExtractStickerTag(shown, out cleanShown);
                if (sticker.Length > 0) shown = cleanShown;
                else sticker = preSticker;
                if (sticker.Length == 0 && askQuestion.Length == 0 && !marked)
                {
                    sticker = SelfUpdateGeneratedRuntime.PickSticker(user, shown);
                    if (sticker.Length == 0) sticker = StickerLogic.GuessForReply(shown);
                }
                string historyShown = shown.Length > 0
                    ? shown
                    : (sticker.Length > 0 ? "（发了张" + StickerLogic.LabelOf(sticker) + "的表情包）" : "");
                if (historyShown.Length == 0) historyShown = "（这次没想出什么…）";

                chatHistory.Add(new ChatTurn("assistant", historyShown));
                AppendHistory(chatHistory[chatHistory.Count - 1]);
                RewriteHistory();
                FinishChat(shown, sticker, true);
                MaybeStartMemory();
                MaybeStartPersonaGrowth();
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
                            msg = "我这边出了点问题（" + (int)er.StatusCode + "）：" + (m.Length > 0 ? m : "服务端没有说明");
                        }
                    }
                    else if (wex.Status == WebExceptionStatus.ConnectFailure) msg = "我这边没接上，可能刚被关掉了，再试一次。";
                    else if (wex.Status == WebExceptionStatus.Timeout) msg = "我想太久了（超时），换个短一点的问题试试。";
                }
                catch { }
                Log("ai err " + wex.Status + " " + wex.Message);
                FinishChat(msg, false);
            }
            catch (Exception ex)
            {
                Log("ai fail " + ex.Message);
                FinishChat("出了点问题：" + ex.Message, false);
            }
        }

        /// <summary>把回答顶到头顶气泡，并把输入框还给她。</summary>
        private void FinishChat(string text, bool remember)
        {
            FinishChat(text, "", remember);
        }

        private void FinishChat(string text, string sticker, bool remember)
        {
            PostChat(delegate
            {
                if (!string.IsNullOrEmpty(sticker)) SayWithSticker(ChatLogic.Shorten(text, 72), sticker, 13.0);
                else Say(ChatLogic.Shorten(text, 72), 12.0);
                chatBusy = false;
                chatInput.IsEnabled = true;
                chatHint.Visibility = chatInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                chatInput.Focus();
                if (remember) SaveProfile();
            });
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

        private void CloseChatPanel()
        {
            HideChat();
            cfg.ChatPanel = false;
            SaveCfg();
        }
    }
}

