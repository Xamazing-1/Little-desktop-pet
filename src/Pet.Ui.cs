// 小小桌宠 · 界面与菜单：BuildUi、托盘、右键菜单、缩放、Clamp
// 小小桌宠 · 桌面宠物主程序
// 素材与动作来自 Wallpaper Engine 工程 3820189840 的图鲸鲸立绘。
// 编译：见 src\build.bat（.NET Framework 4.8 + csc，无需安装任何运行时之外的依赖）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private void BuildUi()
        {
            CuteFont = LoadCuteFont();
            root = new Grid();
            root.Background = null;
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions[0].Height = new GridLength(BUBBLE_SPACE);
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);

            // ---- 气泡
            bubbleHost = new Grid();
            bubbleHost.VerticalAlignment = VerticalAlignment.Bottom;
            bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
            bubbleHost.Margin = new Thickness(8, 0, 8, 2);
            Grid.SetRow(bubbleHost, 0);

            StackPanel bubbleStack = new StackPanel();
            bubbleStack.HorizontalAlignment = HorizontalAlignment.Center;

            bubble = new Border();
            bubble.CornerRadius = new CornerRadius(16);
            bubble.Background = new SolidColorBrush(Color.FromArgb(246, 253, 250, 243));
            bubble.BorderBrush = new SolidColorBrush(Color.FromArgb(200, 213, 196, 168));
            bubble.BorderThickness = new Thickness(1);
            bubble.Padding = new Thickness(14, 9, 14, 11);
            bubble.MaxWidth = 320;
            bubble.Opacity = 0;

            StackPanel bubbleOuter = new StackPanel();
            StackPanel bubbleRow = new StackPanel();
            bubbleRow.Orientation = Orientation.Horizontal;
            bubbleRow.HorizontalAlignment = HorizontalAlignment.Center;

            bubbleSticker = new Image();
            bubbleSticker.Width = 76;
            bubbleSticker.Height = 76;
            bubbleSticker.Stretch = Stretch.Uniform;
            bubbleSticker.VerticalAlignment = VerticalAlignment.Center;
            bubbleSticker.Margin = new Thickness(0, 0, 8, 0);
            bubbleSticker.Visibility = Visibility.Collapsed;
            RenderOptions.SetBitmapScalingMode(bubbleSticker, BitmapScalingMode.HighQuality);
            bubbleRow.Children.Add(bubbleSticker);

            bubbleText = new TextBlock();
            bubbleText.TextWrapping = TextWrapping.Wrap;
            bubbleText.FontFamily = CuteFont;
            bubbleText.FontSize = 15;
            bubbleText.LineHeight = 23;
            bubbleText.Foreground = new SolidColorBrush(Color.FromRgb(74, 64, 50));
            bubbleText.TextAlignment = TextAlignment.Left;
            bubbleText.VerticalAlignment = VerticalAlignment.Center;
            bubbleRow.Children.Add(bubbleText);
            bubbleOuter.Children.Add(bubbleRow);

            hugButton = new Border();
            hugButton.CornerRadius = new CornerRadius(11);
            hugButton.Background = new SolidColorBrush(Color.FromArgb(255, 250, 226, 232));
            hugButton.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 235, 176, 192));
            hugButton.BorderThickness = new Thickness(1);
            hugButton.Padding = new Thickness(12, 4, 12, 5);
            hugButton.Margin = new Thickness(0, 7, 0, 0);
            hugButton.HorizontalAlignment = HorizontalAlignment.Left;
            hugButton.Cursor = Cursors.Hand;
            hugButton.Visibility = Visibility.Collapsed;
            TextBlock hugText = new TextBlock();
            hugText.Text = "♡ 抱抱她";
            hugText.FontFamily = CuteFont;
            hugText.FontSize = 13;
            hugText.Foreground = new SolidColorBrush(Color.FromRgb(176, 78, 100));
            hugButton.Child = hugText;
            hugButton.MouseLeftButtonUp += delegate { DoHug(); };
            bubbleOuter.Children.Add(hugButton);

            bubble.Child = bubbleOuter;
            bubbleStack.Children.Add(bubble);

            // 气泡小尖角
            System.Windows.Shapes.Polygon tail = new System.Windows.Shapes.Polygon();
            bubbleTail = tail;
            PointCollection pts = new PointCollection();
            pts.Add(new Point(0, 0));
            pts.Add(new Point(15, 0));
            pts.Add(new Point(7.5, 8));
            tail.Points = pts;
            tail.Fill = new SolidColorBrush(Color.FromArgb(246, 253, 250, 243));
            tail.Width = 15;
            tail.Height = 8;
            tail.HorizontalAlignment = HorizontalAlignment.Center;
            tail.Margin = new Thickness(0, -1, 0, 0);
            bubbleStack.Children.Add(tail);

            bubbleHost.Children.Add(bubbleStack);
            root.Children.Add(bubbleHost);

            // ---- 角色
            charHost = new Grid();
            charHost.Background = null;
            Grid.SetRow(charHost, 1);

            charWrap = new Grid();
            charWrap.Background = null;

            charImage = new Image();
            charImage.Stretch = Stretch.Fill;
            charImage.HorizontalAlignment = HorizontalAlignment.Center;
            charImage.VerticalAlignment = VerticalAlignment.Bottom;
            charImage.SnapsToDevicePixels = false;
            RenderOptions.SetBitmapScalingMode(charImage, BitmapScalingMode.HighQuality);
            charImage.Cursor = Cursors.Hand;
            charWrap.Children.Add(charImage);

            scaleT = new ScaleTransform(1, 1);
            rotateT = new RotateTransform(0);
            translateT = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(scaleT);
            tg.Children.Add(rotateT);
            tg.Children.Add(translateT);
            charWrap.RenderTransform = tg;
            charWrap.RenderTransformOrigin = new Point(0.5, 0.94);

            charImage.MouseLeftButtonDown += OnCharDown;
            charImage.MouseMove += OnCharMove;
            charImage.MouseLeftButtonUp += OnCharUp;

            // 脚底影子：一律垫在角色下面，柔边椭圆，随缩放一起变
            shadowOval = new System.Windows.Shapes.Ellipse();
            shadowOval.HorizontalAlignment = HorizontalAlignment.Center;
            shadowOval.VerticalAlignment = VerticalAlignment.Bottom;
            shadowOval.IsHitTestVisible = false;
            RadialGradientBrush shg = new RadialGradientBrush();
            shg.Center = new Point(0.5, 0.62);
            shg.GradientOrigin = new Point(0.5, 0.62);
            shg.RadiusX = 0.5;
            shg.RadiusY = 0.5;
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(130, 116, 112, 110), 0.0));
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(78, 116, 112, 110), 0.45));
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(28, 116, 112, 110), 0.78));
            shg.GradientStops.Add(new GradientStop(Color.FromArgb(0, 116, 112, 110), 1.0));
            shadowOval.Fill = shg;
            RenderOptions.SetBitmapScalingMode(shadowOval, BitmapScalingMode.HighQuality);
            charHost.Children.Add(shadowOval);

            charHost.Children.Add(charWrap);

            fx = new Canvas();
            fx.IsHitTestVisible = false;
            charHost.Children.Add(fx);

            root.Children.Add(charHost);
            Content = root;

            // ---- 好感度条（浮在她头顶上方；说话时让位给气泡）
            affBar = new Canvas();
            affBar.Width = AFF_BAR_W;
            affBar.Height = 30;
            affBar.HorizontalAlignment = HorizontalAlignment.Center;
            affBar.VerticalAlignment = VerticalAlignment.Bottom;
            affBar.Margin = new Thickness(0, 0, 0, 4);
            affBar.IsHitTestVisible = false;
            affBar.Opacity = 0.0;
            Grid.SetRow(affBar, 0);

            affTrack = new Border();
            affTrack.Width = AFF_BAR_W - 10;
            affTrack.Height = 11;
            affTrack.CornerRadius = new CornerRadius(5.5);
            affTrack.Background = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
            affTrack.BorderBrush = new SolidColorBrush(Color.FromArgb(130, 255, 226, 234));
            affTrack.BorderThickness = new Thickness(1);
            Canvas.SetLeft(affTrack, 5);
            Canvas.SetTop(affTrack, 4);
            affBar.Children.Add(affTrack);

            affFill = new Border();
            affFill.Height = 9;
            affFill.CornerRadius = new CornerRadius(4.5);
            affFill.Background = new LinearGradientBrush(
                Color.FromRgb(245, 167, 184), Color.FromRgb(238, 123, 150), 0);
            Canvas.SetLeft(affFill, 6);
            Canvas.SetTop(affFill, 5);
            affBar.Children.Add(affFill);

            affKnob = new Grid();
            affKnob.Width = 15;
            affKnob.Height = 15;
            System.Windows.Shapes.Ellipse knobBg = new System.Windows.Shapes.Ellipse();
            knobBg.Fill = new SolidColorBrush(Color.FromArgb(250, 255, 255, 255));
            knobBg.Stroke = new SolidColorBrush(Color.FromRgb(238, 108, 138));
            knobBg.StrokeThickness = 1.2;
            affKnob.Children.Add(knobBg);

            affHeart = new TextBlock();
            affHeart.Text = "♥";
            affHeart.FontFamily = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI");
            affHeart.FontSize = 9.5;
            affHeart.Foreground = new SolidColorBrush(Color.FromRgb(238, 108, 138));
            affHeart.HorizontalAlignment = HorizontalAlignment.Center;
            affHeart.VerticalAlignment = VerticalAlignment.Center;
            affHeart.Margin = new Thickness(0, -1, 0, 0);
            affKnob.Children.Add(affHeart);
            affKnob.IsHitTestVisible = false;
            affBar.Children.Add(affKnob);

            affLabel = new TextBlock();
            affLabel.Width = AFF_BAR_W;
            affLabel.TextAlignment = TextAlignment.Center;
            affLabel.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
            affLabel.FontSize = 9.5;
            affLabel.Foreground = new SolidColorBrush(Color.FromRgb(158, 106, 120));
            Canvas.SetLeft(affLabel, 0);
            Canvas.SetTop(affLabel, 16);
            affBar.Children.Add(affLabel);

            root.Children.Add(affBar);

            // ---- 看书时间条（同一套圆角样式，叠在好感度条上方）
            studyBar = new Canvas();
            studyBar.Width = AFF_BAR_W;
            studyBar.Height = 30;
            studyBar.HorizontalAlignment = HorizontalAlignment.Center;
            studyBar.VerticalAlignment = VerticalAlignment.Bottom;
            studyBar.Margin = new Thickness(0, 0, 0, 34);
            studyBar.IsHitTestVisible = false;
            studyBar.Opacity = 0.0;
            Grid.SetRow(studyBar, 0);

            studyTrack = new Border();
            studyTrack.Width = AFF_BAR_W - 10;
            studyTrack.Height = 11;
            studyTrack.CornerRadius = new CornerRadius(5.5);
            studyTrack.Background = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
            studyTrack.BorderBrush = new SolidColorBrush(Color.FromArgb(130, 246, 214, 170));
            studyTrack.BorderThickness = new Thickness(1);
            Canvas.SetLeft(studyTrack, 5);
            Canvas.SetTop(studyTrack, 4);
            studyBar.Children.Add(studyTrack);

            studyFill = new Border();
            studyFill.Height = 9;
            studyFill.CornerRadius = new CornerRadius(4.5);
            studyFill.Background = StudyFillRun;
            Canvas.SetLeft(studyFill, 6);
            Canvas.SetTop(studyFill, 5);
            studyBar.Children.Add(studyFill);

            studyIcon = new TextBlock();
            studyIcon.Text = "✎";
            studyIcon.FontFamily = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI");
            studyIcon.FontSize = 11;
            studyIcon.Foreground = new SolidColorBrush(Color.FromRgb(198, 138, 62));
            studyBar.Children.Add(studyIcon);

            studyLabel = new TextBlock();
            studyLabel.Width = AFF_BAR_W;
            studyLabel.TextAlignment = TextAlignment.Center;
            studyLabel.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
            studyLabel.FontSize = 9.5;
            studyLabel.Foreground = new SolidColorBrush(Color.FromRgb(150, 112, 66));
            Canvas.SetLeft(studyLabel, 0);
            Canvas.SetTop(studyLabel, 16);
            studyBar.Children.Add(studyLabel);

            root.Children.Add(studyBar);

            SetImage("idle");
        }

        // -------------------------------------------------------- 尺寸与位置

        private void ApplyScale(double scale, bool keepAnchor)
        {
            double s = PetLogic.ClampScale(scale);
            double prevW = Width;
            double prevH = Height;
            cfg.Scale = s;
            charSize = BASE_HEIGHT * s;
            charW = charSize * frameAspect;
            appliedBoxW = -1;            // 缩放变了，图片框尺寸要重算一次
            appliedBoxH = -1;
            // 坐姿的腿摊得比肩宽，窗口按当前姿态的宽度给，别把鞋尖裁掉
            double w = Math.Max(PoseAspect() * charSize + 24.0, 300.0);
            double h = charSize + BUBBLE_SPACE;

            if (keepAnchor && !double.IsNaN(Left) && prevW > 0)
            {
                Left += (prevW - w) * 0.5;
                Top += (prevH - h);
            }

            Width = w;
            Height = h;
            ApplyImageBox();
            UpdateShadowForPose();
            bubble.MaxWidth = w - 26;
            bubbleHost.Width = w;
            ClampToScreen();
        }

        // 坐姿帧是更宽的画布，窗口/影子都要跟着换一档宽度，人物本身仍按同一像素密度显示
        private bool IsSitState()
        {
            return state == St.SitDown || state == St.SitIdle || state == St.SitUp;
        }

        private double PoseAspect()
        {
            return IsSitState() ? SIT_ASPECT : frameAspect;
        }

        private void UpdateShadowForPose()
        {
            if (shadowOval == null) return;
            // 影子大小固定按站立比例算，坐/起过程中不放大也不缩小
            shadowOval.Width = Math.Max(50.0, charSize * frameAspect * 0.72);
            shadowOval.Height = Math.Max(9.0, charSize * 0.048);
            AnimateShadow();
        }

        // 坐下的过程影子跟着往上收，站起来再跟着落回，逐帧插值而不是一下子跳过去
        private void AnimateShadow()
        {
            if (shadowOval == null) return;
            TranslateTransform sh = shadowOval.RenderTransform as TranslateTransform;
            if (sh == null)
            {
                sh = new TranslateTransform();
                shadowOval.RenderTransform = sh;
            }
            double y = -charSize * 0.078 * ShadowSitFactor();
            if (Math.Abs(sh.Y - y) > 0.01) sh.Y = y;
        }

        // 0 = 站立位置，1 = 坐定位置；坐下/站起按动作时长平滑过渡
        private double ShadowSitFactor()
        {
            if (state == St.SitIdle) return 1.0;
            double ms = (now - stateStart).TotalMilliseconds;
            double f = 0.0;
            if (state == St.SitDown)
            {
                double total = SitDownFrames.Length * SIT_FRAME_MS;
                f = total > 0 ? Math.Min(1.0, Math.Max(0.0, ms / total)) : 1.0;
            }
            else if (state == St.SitUp)
            {
                double total = SitUpFrames.Length * SIT_FRAME_MS;
                f = total > 0 ? 1.0 - Math.Min(1.0, Math.Max(0.0, ms / total)) : 0.0;
            }
            return f * f * (3.0 - 2.0 * f);      // 两头缓、中间快，跟身体起伏同一节奏
        }

        // 进出坐姿时窗口宽度换档：以底边中点为准，人物不会横跳
        private void FitWindowForPose()
        {
            if (double.IsNaN(Width) || Width <= 0) return;
            double want = Math.Max(PoseAspect() * charSize + 24.0, 300.0);
            // 窗口宽度多半已经卡在 300 的下限、这次不会变，但坐/站的影子样式仍要跟着换
            UpdateShadowForPose();
            if (Math.Abs(want - Width) < 0.5) return;
            double prevW = Width;
            Left += (prevW - want) * 0.5;
            Width = want;
            bubble.MaxWidth = want - 26;
            bubbleHost.Width = want;
            UpdateShadowForPose();
            ClampToScreen();
        }

        private void ClampToScreen()
        {
            Rect wa = SystemParameters.WorkArea;
            if (double.IsNaN(Left) || double.IsNaN(Top)) return;
            double maxLeft = wa.Right - charW * 0.55;
            double minLeft = wa.Left - charW * 0.45;
            double maxTop = wa.Bottom - charSize * 0.85 - 4;
            double minTop = wa.Top - BUBBLE_SPACE * 0.6;
            if (Left > maxLeft) Left = maxLeft;
            if (Left < minLeft) Left = minLeft;
            if (Top > maxTop) Top = maxTop;
            if (Top < minTop) Top = minTop;
        }

        // 托盘提示：只等 idle 第一帧；其余帧按需加载，不再用“全部素材”做分母，
        // 否则懒加载后进度会永远停在 20/59。
        private void UpdateTrayTip()
        {
            if (notify == null) return;
            notify.Text = frames.ContainsKey("idle")
                ? "小小桌宠 · " + ChatPersona.SafePetName(profile.PetName)
                : "小小桌宠 · 正在准备第一帧";
        }

        private void BuildTray()
        {
            // 托盘/菜单属于"锦上添花"：建不出来就降级成没有托盘，但桌宠本身照常运行
            try
            {
                notify = new WF.NotifyIcon();
                try
                {
                    SD.Icon embeddedIcon = ResourceBundle.CreateIcon("tray.ico");
                    notify.Icon = embeddedIcon != null ? embeddedIcon : new SD.Icon(IconPath);
                }
                catch
                {
                    notify.Icon = SD.SystemIcons.Application;   // 图标文件坏了就用系统图标
                }
                UpdateTrayTip();            // 素材还没加载完时显示进度，加载完自动换成名字
                notify.Visible = true;
                notify.DoubleClick += delegate { ShowFromTray(); };

                menu = BuildMenu();
                notify.ContextMenuStrip = menu;
            }
            catch (Exception ex)
            {
                LogThrottled("tray", "warn 托盘/菜单创建失败，已降级为无托盘：" + ex.Message, 5.0);
                try { if (notify != null) { notify.Visible = false; notify.Dispose(); } } catch { }
                notify = null;
                menu = null;
            }
        }

        // 菜单项构造的两行样板收成两个小工具方法，BuildMenu 里就能一眼看出菜单结构
        private static WF.ToolStripItem Mi(string text, EventHandler onClick)
        {
            return new WF.ToolStripMenuItem(text, null, onClick);
        }

        private static WF.ToolStripItem Sep()
        {
            return new WF.ToolStripSeparator();
        }

        private void ShowAffBarTemporarily()
        {
            affBarShowUntil = DateTime.Now.AddSeconds(6);
        }

        private WF.ContextMenuStrip BuildMenu()
        {
            WF.ContextMenuStrip m = new WF.ContextMenuStrip();
            m.ShowImageMargin = false;

            // 对话与人设收进同一个子菜单：说话、名字、称呼、人设、记忆和清理都在这里
            WF.ToolStripMenuItem talk = new WF.ToolStripMenuItem("对话与人设");
            chatMenuItem = (WF.ToolStripMenuItem)Mi("和她说说话…", delegate { ChatMenuClick(); });
            talk.DropDownItems.Add(chatMenuItem);
            talk.DropDownItems.Add(Sep());
            talk.DropDownItems.Add(Mi("名字设定…", delegate { BeginProfileEdit("name"); }));
            talk.DropDownItems.Add(Mi("称呼设定…", delegate { BeginProfileEdit("user"); }));
            talk.DropDownItems.Add(Mi("人设设定…", delegate { BeginProfileEdit("persona"); }));
            talk.DropDownItems.Add(Mi("看看性格长成什么样了…", delegate { ShowPersonaGrowth(); }));
            talk.DropDownItems.Add(Mi("让她提个要求…", delegate { SayMemoryRequestNow(); }));
            talk.DropDownItems.Add(Sep());
            talk.DropDownItems.Add(Mi("查看记住了什么", delegate { ShowMemoryCount(); }));
            talk.DropDownItems.Add(Mi("编辑核心记忆…", delegate { OpenCoreCard(); }));
            talk.DropDownItems.Add(Mi("清除聊天记录（含记忆）", delegate { ClearChatData(); }));
            talk.DropDownItems.Add(Mi("清理缓存", delegate { ClearCache(); }));
            talk.DropDownItems.Add(Sep());
            talk.DropDownItems.Add(Mi("重新进行初次设定…", delegate { ResetProfile(); }));
            m.Items.Add(talk);

            // 自我更新：每 30 分钟去 GitHub 找 AI 记忆 / 情绪 / 架构的资料，提炼后小幅调整提示词与本地模型参数
            WF.ToolStripMenuItem selfUpdateMenu = new WF.ToolStripMenuItem("自我更新");
            selfUpdateMenuItem = new WF.ToolStripMenuItem("每 30 分钟去 GitHub 学习");
            selfUpdateMenuItem.CheckOnClick = true;
            selfUpdateMenuItem.Checked = selfUpdate == null || selfUpdate.Enabled;
            selfUpdateMenuItem.Click += delegate
            {
                if (selfUpdate == null) return;
                selfUpdate.Enabled = selfUpdateMenuItem.Checked;
                selfUpdate.Save(SelfUpdateDataRoot);
                if (selfUpdate.Enabled)
                {
                    nextSelfUpdateAt = DateTime.Now.AddSeconds(3);
                    Say("好，我每半小时去 GitHub 上学点新东西。", 5.0);
                }
                else
                {
                    Say("好，我先不自己更新了。", 4.0);
                }
            };
            selfUpdateMenu.DropDownItems.Add(selfUpdateMenuItem);
            selfUpdateCodeMenuItem = new WF.ToolStripMenuItem("读 GitHub 源码改程序（先编译再问我）");
            selfUpdateCodeMenuItem.CheckOnClick = true;
            selfUpdateCodeMenuItem.Checked = selfUpdate == null || selfUpdate.CodeUpdatesEnabled;
            selfUpdateCodeMenuItem.Click += delegate
            {
                if (selfUpdate == null) return;
                selfUpdate.CodeUpdatesEnabled = selfUpdateCodeMenuItem.Checked;
                selfUpdate.Save(SelfUpdateDataRoot);
                Say(selfUpdate.CodeUpdatesEnabled ? "好，以后读到合适的源码我会先写一版试试。" : "行，先不改程序本身。", 4.0);
            };
            selfUpdateMenu.DropDownItems.Add(selfUpdateCodeMenuItem);
            selfUpdateAskMenuItem = new WF.ToolStripMenuItem("改代码前在抖音问我");
            selfUpdateAskMenuItem.CheckOnClick = true;
            selfUpdateAskMenuItem.Checked = selfUpdate == null || selfUpdate.AskOnDouyin;
            selfUpdateAskMenuItem.Click += delegate
            {
                if (selfUpdate == null) return;
                selfUpdate.AskOnDouyin = selfUpdateAskMenuItem.Checked;
                selfUpdate.Save(SelfUpdateDataRoot);
                Say(selfUpdate.AskOnDouyin ? "好，改程序前我会先在抖音问你。" : "行，那我先不问了。", 4.0);
            };
            selfUpdateMenu.DropDownItems.Add(selfUpdateAskMenuItem);
            selfUpdateMenu.DropDownItems.Add(new WF.ToolStripSeparator());
            selfUpdateMenu.DropDownItems.Add(Mi("现在去学一次", delegate { TriggerSelfUpdateNow(); }));
            selfUpdateMenu.DropDownItems.Add(Mi("读源码给我加个新功能…", delegate { TriggerSelfUpdateProposalNow(); }));
            selfUpdateMenu.DropDownItems.Add(Mi("看看学到了什么…", delegate { ShowSelfUpdateReport(); }));
            m.Items.Add(selfUpdateMenu);

            // 刷抖音单独一项：扫码登录、识别互关、白名单、分享和聊天
            WF.ToolStripMenuItem douyin = new WF.ToolStripMenuItem("刷抖音");
            douyin.DropDownItems.Add(Mi("打开抖音（扫码登录）…", delegate { OpenDouyin(); }));
            douyin.DropDownItems.Add(Mi("打开消息页", delegate { DouyinOpenMessages(); }));
            douyin.DropDownItems.Add(Mi("识别互关 / 允许聊天的人…", delegate { DouyinManageContacts(); }));
            douyin.DropDownItems.Add(Mi("用抖音聊天…", delegate { DouyinChat(); }));
            douyin.DropDownItems.Add(Sep());
            WF.ToolStripMenuItem douyinAuto = new WF.ToolStripMenuItem("白名单内自动发送");
            douyinAuto.CheckOnClick = true;
            douyinAuto.Checked = DouyinConfig.Load().AutoSend;
            douyinAuto.Click += delegate
            {
                DouyinConfig c = DouyinConfig.Load();
                c.AutoSend = douyinAuto.Checked;
                c.Save();
                douyinCfg = c;
            };
            douyin.DropDownItems.Add(douyinAuto);
            WF.ToolStripMenuItem douyinReply = new WF.ToolStripMenuItem("白名单消息自动回复");
            douyinReply.CheckOnClick = true;
            douyinReply.Checked = DouyinConfig.Load().AutoReply;
            douyinReply.Click += delegate
            {
                DouyinConfig c = DouyinConfig.Load();
                c.AutoReply = douyinReply.Checked;
                c.Save();
                douyinCfg = c;
                if (c.AutoReply)
                {
                    if (!c.AutoSend) Say("先把「白名单内自动发送」也打开，我才敢回消息。", 5.0);
                    else if (c.Allowed.Count == 0) Say("先识别互关、选好白名单，我才有能回的人。", 5.0);
                    else Say("好，我只回白名单里的人，每 90 秒最多一句。", 5.0);
                    StartDouyinMonitor(true);
                }
                else
                {
                    if (c.VideoLearn)
                    {
                        StartDouyinMonitor(true);
                        Say("好，消息先不自动回了，视频还会继续学。", 5.0);
                    }
                    else StopDouyinMonitor();
                }
            };
            douyin.DropDownItems.Add(douyinReply);
            WF.ToolStripMenuItem douyinLearn = new WF.ToolStripMenuItem("学习我分享的抖音视频");
            douyinLearn.CheckOnClick = true;
            douyinLearn.Checked = DouyinConfig.Load().VideoLearn;
            douyinLearn.Click += delegate
            {
                DouyinConfig c = DouyinConfig.Load();
                c.VideoLearn = douyinLearn.Checked;
                c.Save();
                douyinCfg = c;
                if (c.VideoLearn)
                {
                    StartDouyinMonitor(true);
                    Say("好，你分享的视频我会看，也会记下来。", 6.0);
                }
                else
                {
                    if (!c.AutoReply) StopDouyinMonitor();
                    else Say("嗯，视频先不学了，消息还是会照常回。", 5.0);
                }
            };
            douyin.DropDownItems.Add(douyinLearn);
            WF.ToolStripMenuItem douyinBrowse = new WF.ToolStripMenuItem("空闲时自己刷推荐页");
            douyinBrowse.CheckOnClick = true;
            douyinBrowse.Checked = DouyinConfig.Load().AutoBrowse;
            douyinBrowse.Click += delegate
            {
                DouyinConfig c = DouyinConfig.Load();
                c.AutoBrowse = douyinBrowse.Checked;
                c.Save();
                douyinCfg = c;
                if (c.AutoBrowse)
                {
                    StartAutoDouyinTimer();
                    Say("好，你忙的时候我自己刷会儿抖音，看到有意思的就发给你。", 7.0);
                }
                else
                {
                    StopAutoDouyin();
                    Say("好，我不自己刷了，等你叫我。", 5.0);
                }
            };
            douyin.DropDownItems.Add(douyinBrowse);
            WF.ToolStripMenuItem douyinHoliday = new WF.ToolStripMenuItem("节日主动发祝福");
            douyinHoliday.CheckOnClick = true;
            douyinHoliday.Checked = DouyinConfig.Load().HolidayGreeting;
            douyinHoliday.Click += delegate
            {
                DouyinConfig c = DouyinConfig.Load();
                c.HolidayGreeting = douyinHoliday.Checked;
                c.Save();
                douyinCfg = c;
                Say(c.HolidayGreeting
                    ? "好，到了节日我会主动给白名单里的朋友发句祝福。"
                    : "好，节日祝福先不主动发了。", 5.0);
            };
            douyin.DropDownItems.Add(douyinHoliday);
            douyin.DropDownItems.Add(Mi("设置刷抖音偏好…", delegate { DouyinEditPreferences(); }));
            douyin.DropDownItems.Add(Mi("查看抖音聊天记忆…", delegate { OpenDouyinChatMemory(); }));
            m.Items.Add(douyin);

            // 微信版农场：内嵌独立小工具，由桌宠打开微信并完成日常操作
            WF.ToolStripMenuItem farm = new WF.ToolStripMenuItem("QQ农场一键长草（微信版）");
            farm.DropDownItems.Add(Mi("去农场打理一下（自动）", delegate { StartFarmRun(); }));
            farm.DropDownItems.Add(Mi("只点一下「进入微信」", delegate { StartFarmEnterOnly(); }));
            farm.DropDownItems.Add(Sep());
            farm.DropDownItems.Add(Mi("看看运行日志…", delegate { OpenFarmLog(); }));
            farm.DropDownItems.Add(Mi("这个功能怎么用", delegate { ShowFarmHelp(); }));
            m.Items.Add(farm);

            // 坐下 / 站起：同一时刻只留一个——站着只给「坐下」，坐着只给「站起来」
            sitMenuItem = (WF.ToolStripMenuItem)Mi("让她坐下", delegate { ToggleSit(); });
            m.Items.Add(sitMenuItem);
            m.Items.Add(Sep());

            // 所有"让她做点什么"的项都收进「动作」，主菜单只留开关和工具类
            WF.ToolStripMenuItem study = new WF.ToolStripMenuItem("陪她看书");
            int[] minutes = new int[] { 5, 10, 20, 30, 60 };
            foreach (int mm in minutes)
            {
                int value = mm;
                study.DropDownItems.Add(Mi(value + " 分钟", delegate { StartStudy(value); }));
            }
            studyByCfgItem = new WF.ToolStripMenuItem("按设置时长（" + cfg.StudyMinutes + " 分钟）", null,
                delegate { StartStudy(cfg.StudyMinutes); });
            study.DropDownItems.Add(Sep());
            study.DropDownItems.Add(studyByCfgItem);

            WF.ToolStripMenuItem act = new WF.ToolStripMenuItem("动作");
            act.DropDownItems.AddRange(new WF.ToolStripItem[]
            {
                Mi("摸摸头", delegate { PetFromMenu(); }),
                Mi("喂她大白饭", delegate { Feed(); }),
                Mi("抱抱她", delegate { DoHug(); }),
                study,
                Mi("让她休息", delegate { StopStudy(); }),
                Mi("抱抱小狐狸", delegate { StartToy2(); }),
                Mi("让她走走", delegate { StartWalkFromMenu(); }),
                Sep(),
                Mi("说句话", delegate { SayIdleLine(true); }),
            });
            m.Items.Add(act);

            WF.ToolStripMenuItem aff = new WF.ToolStripMenuItem("好感度");
            aff.DropDownItems.AddRange(new WF.ToolStripItem[]
            {
                Mi("查看当前好感度", delegate { ShowAffBarTemporarily(); }),
                Mi("+20", delegate { AddAffection(20.0); SaveCfg(); }),
                Mi("-20", delegate { AddAffection(-20.0); SaveCfg(); }),
                Mi("重置为 60", delegate
                {
                    AddAffection(60.0 - cfg.Affection);
                    SaveCfg();
                    Say("好感度回到 60 啦。", 3.0);
                }),
            });
            m.Items.Add(aff);

            WF.ToolStripMenuItem size = new WF.ToolStripMenuItem("大小");
            size.DropDownItems.AddRange(new WF.ToolStripItem[]
            {
                Mi("小", delegate { SetScaleFromMenu(0.75); }),
                Mi("标准", delegate { SetScaleFromMenu(1.0); }),
                Mi("大", delegate { SetScaleFromMenu(1.28); }),
                Mi("特大", delegate { SetScaleFromMenu(1.55); }),
            });
            m.Items.Add(size);

            m.Items.Add(Sep());

            topMostItem = new WF.ToolStripMenuItem("窗口置顶");
            topMostItem.CheckOnClick = true;
            topMostItem.Checked = cfg.TopMost;
            topMostItem.Click += delegate { Topmost = topMostItem.Checked; cfg.TopMost = topMostItem.Checked; SaveCfg(); };
            m.Items.Add(topMostItem);

            autoStartItem = new WF.ToolStripMenuItem("开机自启");
            autoStartItem.CheckOnClick = true;
            autoStartItem.Checked = IsAutoStartEnabled();
            autoStartItem.Click += delegate { SetAutoStart(autoStartItem.Checked); };
            m.Items.Add(autoStartItem);

            m.Items.Add(Mi("藏到托盘", delegate { HideToTray(); }));
            m.Items.Add(Mi("使用说明", delegate { OpenReadme(); }));
            m.Items.Add(Mi("运行状态", delegate { Say(StatusText(), 7.0); }));
            m.Items.Add(Mi("重新运行", delegate { RecoverFromDegrade(); }));
            m.Items.Add(Mi("退出", delegate { ExitApp(); }));

            m.Opening += delegate
            {
                // 打开菜单时只刷新"会变"的两处，菜单本身只建一次（原来每次右键都重建 20 多个项）
                if (topMostItem != null) topMostItem.Checked = Topmost;
                if (autoStartItem != null) autoStartItem.Checked = IsAutoStartEnabled();
                if (chatMenuItem != null)
                {
                    string want = (chatWin != null && chatWin.IsVisible) ? "收起对话框" : "和她说说话…";
                    if (chatMenuItem.Text != want) chatMenuItem.Text = want;
                }
                if (sitMenuItem != null)
                {
                    bool sitting = state == St.SitIdle;
                    string want = sitting ? "让她站起来" : "让她坐下";
                    if (sitMenuItem.Text != want) sitMenuItem.Text = want;
                    // 坐/起动作正在播的时候不给点，避免半路切姿态跳帧
                    bool busy = state == St.SitDown || state == St.SitUp;
                    if (sitMenuItem.Enabled != !busy) sitMenuItem.Enabled = !busy;
                }
                if (studyByCfgItem != null)
                {
                    string want = "按设置时长（" + cfg.StudyMinutes + " 分钟）";
                    if (studyByCfgItem.Text != want) studyByCfgItem.Text = want;
                }
            };
            return m;
        }

        private void SetScaleFromMenu(double s)
        {
            ApplyScale(s, true);
            SaveCfg();
        }

        private void PetFromMenu()
        {
            if (state == St.Crying)
            {
                SetState(St.AskHug, 0);
                hugButton.Visibility = Visibility.Visible;
                Say(Lines.Pick(rnd, Lines.AskHug), 8.0);
                return;
            }
            PetOnce(true);   // 和鼠标摸头共用同一套业务规则
        }

        private void ShowMenuAtCursor()
        {
            if (menu == null) return;
            POINT p;
            Desk.GetCursorPos(out p);
            menu.Show(new SD.Point(p.X, p.Y));
        }

        private void HideToTray()
        {
            Hide();
            SyncTimerInterval();   // 收起来就降到 500ms 心跳，别继续 25fps 空转
        }

        private void ShowFromTray()
        {
            if (!IsVisible) Show();
            SyncTimerInterval();
            Activate();
        }

        private void DouyinEditPreferences()
        {
            try
            {
                DouyinPreferenceWindow dlg = new DouyinPreferenceWindow(DouyinCfg.PreferenceKeywords, CuteFont);
                if (dlg.ShowDialog() != true) return;
                DouyinConfig c = DouyinCfg;
                c.SetPreferences(dlg.Selected);
                c.Save();
                douyinCfg = c;
                if (c.PreferenceKeywords.Count == 0)
                    Say("好，不挑类型了，刷到什么看什么。", 5.0);
                else
                    Say("记住啦，会多留意你说的这些类型；别的也会看。", 6.0);
            }
            catch (Exception ex)
            {
                Log("douyin preference dialog fail " + ex.Message);
            }
        }

        private void OpenReadme()
        {
            string path = Path.Combine(AppDir, "使用说明.txt");
            try
            {
                if (!File.Exists(path)) path = ResourceBundle.ExtractToCache("使用说明.txt");
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    System.Diagnostics.Process.Start("notepad.exe", "\"" + path + "\"");
                else Say("说明文件不见啦。", 3.0);
            }
            catch { }
        }

    }
}
