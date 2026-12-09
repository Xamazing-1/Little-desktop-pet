// 抖音联系人白名单 / 发消息对话框。只做本地选择，不碰账号密码。

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace XiaoxiaoZhuochong
{
    internal sealed class DouyinContactsWindow : Window
    {
        private readonly List<string> names = new List<string>();
        private readonly List<string> allowed = new List<string>();
        private readonly FontFamily font;
        private readonly StackPanel listPanel;
        private readonly TextBox addBox;

        public List<string> Selected = new List<string>();

        public DouyinContactsWindow(List<string> detected, List<string> allowedNames, FontFamily fontFamily)
        {
            font = fontFamily ?? new FontFamily("Microsoft YaHei UI");
            if (allowedNames != null) allowed.AddRange(allowedNames);
            if (detected != null)
            {
                for (int i = 0; i < detected.Count; i++) AddName(detected[i]);
            }
            for (int i = 0; i < allowed.Count; i++) AddName(allowed[i]);

            Title = "抖音 · 允许聊天的互关";
            Width = 430;
            Height = 560;
            MinWidth = 360;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(246, 243, 238));
            FontFamily = font;
            Topmost = true;
            ShowInTaskbar = false;

            Grid root = new Grid();
            root.Margin = new Thickness(16);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock head = new TextBlock();
            head.Text = "只勾选你允许对话的互关用户。保存后，聊天/分享只发给这些人。";
            head.FontSize = 13;
            head.TextWrapping = TextWrapping.Wrap;
            head.Foreground = new SolidColorBrush(Color.FromRgb(75, 78, 90));
            head.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(head);

            listPanel = new StackPanel();
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.Content = listPanel;
            scroll.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            Grid addRow = new Grid();
            addRow.ColumnDefinitions.Add(new ColumnDefinition());
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            addRow.Margin = new Thickness(0, 2, 0, 10);
            addBox = new TextBox();
            addBox.Height = 28;
            addBox.FontSize = 13;
            addBox.ToolTip = "识别不到时，手动输入抖音里的互关昵称";
            addRow.Children.Add(addBox);
            Button add = MakeButton("添加", 70);
            add.Margin = new Thickness(8, 0, 0, 0);
            add.Click += delegate
            {
                string n = DouyinConfig.Clean(addBox.Text);
                if (n.Length == 0) return;
                AddName(n);
                addBox.Text = "";
                Rebuild();
            };
            Grid.SetColumn(add, 1);
            addRow.Children.Add(add);
            Grid.SetRow(addRow, 2);
            root.Children.Add(addRow);

            Grid buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock tip = new TextBlock();
            tip.Text = "互关按关注/粉丝列表自动提取，可手动补。";
            tip.FontSize = 11;
            tip.Foreground = new SolidColorBrush(Color.FromRgb(135, 138, 148));
            tip.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(tip);
            Button cancel = MakeButton("取消", 72);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { DialogResult = false; };
            Grid.SetColumn(cancel, 1);
            buttons.Children.Add(cancel);
            Button save = MakeButton("保存", 72);
            save.Margin = new Thickness(8, 0, 0, 0);
            save.Click += delegate
            {
                Selected = new List<string>();
                for (int i = 0; i < listPanel.Children.Count; i++)
                {
                    CheckBox cb = listPanel.Children[i] as CheckBox;
                    if (cb != null && cb.IsChecked == true) Selected.Add((string)cb.Tag);
                }
                DialogResult = true;
            };
            Grid.SetColumn(save, 2);
            buttons.Children.Add(save);
            Grid.SetRow(buttons, 3);
            root.Children.Add(buttons);

            Content = root;
            Rebuild();
        }

        private void AddName(string n)
        {
            n = DouyinConfig.Clean(n);
            if (n.Length == 0) return;
            for (int i = 0; i < names.Count; i++)
                if (string.Equals(names[i], n, StringComparison.OrdinalIgnoreCase)) return;
            names.Add(n);
        }

        private void Rebuild()
        {
            listPanel.Children.Clear();
            if (names.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = "还没有识别到互关。先在抖音窗口点右上角头像进「关注」，再回来识别；也可以在下面手动添加。";
                empty.TextWrapping = TextWrapping.Wrap;
                empty.FontSize = 12;
                empty.Foreground = new SolidColorBrush(Color.FromRgb(130, 133, 143));
                empty.Margin = new Thickness(2, 8, 2, 8);
                listPanel.Children.Add(empty);
                return;
            }
            for (int i = 0; i < names.Count; i++)
            {
                CheckBox cb = new CheckBox();
                cb.Content = names[i];
                cb.Tag = names[i];
                cb.FontSize = 14;
                cb.Margin = new Thickness(2, 4, 2, 4);
                cb.IsChecked = Contains(allowed, names[i]);
                listPanel.Children.Add(cb);
            }
        }

        private static bool Contains(List<string> list, string s)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], s, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private Button MakeButton(string text, double width)
        {
            Button b = new Button();
            b.Content = text;
            b.Width = width;
            b.Height = 28;
            b.FontFamily = font;
            b.FontSize = 13;
            b.Background = new SolidColorBrush(Color.FromRgb(226, 220, 210));
            b.BorderThickness = new Thickness(0);
            return b;
        }
    }

    internal sealed class DouyinComposeWindow : Window
    {
        public string Contact = "";
        public string Message = "";

        public DouyinComposeWindow(string title, string hint, string prefill,
            List<string> contacts, FontFamily fontFamily)
        {
            FontFamily font = fontFamily ?? new FontFamily("Microsoft YaHei UI");
            Title = title;
            Width = 470;
            Height = 370;
            MinWidth = 400;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(246, 243, 238));
            FontFamily = font;
            Topmost = true;
            ShowInTaskbar = false;

            Grid root = new Grid();
            root.Margin = new Thickness(16);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock h = new TextBlock();
            h.Text = hint;
            h.FontSize = 13;
            h.TextWrapping = TextWrapping.Wrap;
            h.Foreground = new SolidColorBrush(Color.FromRgb(75, 78, 90));
            h.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(h);

            ComboBox who = new ComboBox();
            who.FontSize = 13;
            who.Height = 28;
            who.Margin = new Thickness(0, 0, 0, 10);
            for (int i = 0; i < contacts.Count; i++) who.Items.Add(contacts[i]);
            if (who.Items.Count > 0) who.SelectedIndex = 0;
            Grid.SetRow(who, 1);
            root.Children.Add(who);

            TextBox body = new TextBox();
            body.Text = prefill ?? "";
            body.FontSize = 14;
            body.AcceptsReturn = true;
            body.TextWrapping = TextWrapping.Wrap;
            body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            body.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(body, 2);
            root.Children.Add(body);

            Grid buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock tip = new TextBlock();
            tip.Text = "只发给白名单里的人；不保存密码。";
            tip.FontSize = 11;
            tip.Foreground = new SolidColorBrush(Color.FromRgb(135, 138, 148));
            tip.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(tip);
            Button cancel = new Button();
            cancel.Content = "取消";
            cancel.Width = 72;
            cancel.Height = 28;
            cancel.FontFamily = font;
            cancel.FontSize = 13;
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Background = new SolidColorBrush(Color.FromRgb(226, 220, 210));
            cancel.BorderThickness = new Thickness(0);
            cancel.Click += delegate { DialogResult = false; };
            Grid.SetColumn(cancel, 1);
            buttons.Children.Add(cancel);
            Button send = new Button();
            send.Content = "发送";
            send.Width = 72;
            send.Height = 28;
            send.FontFamily = font;
            send.FontSize = 13;
            send.Margin = new Thickness(8, 0, 0, 0);
            send.Background = new SolidColorBrush(Color.FromRgb(232, 112, 142));
            send.Foreground = Brushes.White;
            send.BorderThickness = new Thickness(0);
            send.Click += delegate
            {
                string c = who.SelectedItem as string;
                string m = (body.Text ?? "").Trim();
                if (string.IsNullOrEmpty(c) || m.Length == 0)
                {
                    MessageBox.Show(this, "先选联系人，再写点内容。", "还差一点");
                    return;
                }
                Contact = c;
                Message = m;
                DialogResult = true;
            };
            Grid.SetColumn(send, 2);
            buttons.Children.Add(send);
            Grid.SetRow(buttons, 3);
            root.Children.Add(buttons);

            Content = root;
        }
    }

    internal sealed class DouyinPreferenceWindow : Window
    {
        public readonly List<string> Selected = new List<string>();
        private readonly TextBox body;

        public DouyinPreferenceWindow(List<string> current, FontFamily fontFamily)
        {
            FontFamily font = fontFamily ?? new FontFamily("Microsoft YaHei UI");
            Title = "刷抖音偏好";
            Width = 460;
            Height = 390;
            MinWidth = 390;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(246, 243, 238));
            FontFamily = font;
            Topmost = true;
            ShowInTaskbar = false;

            Grid root = new Grid();
            root.Margin = new Thickness(16);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock head = new TextBlock();
            head.Text = "写下你希望她多留意的视频类型，一行一个，也可以用逗号分开。比如：猫咪、美食、旅行。\n"
                + "她每次分享前会抽一次：抽到 1 就优先找这些关键词相关的视频；抽到 2 或 3 就随机看。其他类型也不会被完全排除。";
            head.FontSize = 13;
            head.TextWrapping = TextWrapping.Wrap;
            head.Foreground = new SolidColorBrush(Color.FromRgb(75, 78, 90));
            head.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(head);

            body = new TextBox();
            body.FontSize = 14;
            body.AcceptsReturn = true;
            body.TextWrapping = TextWrapping.Wrap;
            body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            body.Margin = new Thickness(0, 0, 0, 10);
            if (current != null) body.Text = string.Join("\n", current.ToArray());
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            Grid buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock tip = new TextBlock();
            tip.Text = "只影响她自己刷推荐页，不影响手动分享。";
            tip.FontSize = 11;
            tip.Foreground = new SolidColorBrush(Color.FromRgb(135, 138, 148));
            tip.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(tip);
            Button cancel = MakeButton("取消", 72, font);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { DialogResult = false; };
            Grid.SetColumn(cancel, 1);
            buttons.Children.Add(cancel);
            Button save = MakeButton("保存", 72, font);
            save.Margin = new Thickness(8, 0, 0, 0);
            save.Click += delegate
            {
                Selected.Clear();
                string[] lines = (body.Text ?? "").Split(new char[] { '\n', '\r', ',', '，', '、', ';', '；' },
                    StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string v = DouyinPreferenceLogic.CleanKeyword(lines[i]);
                    if (v.Length == 0 || Selected.Contains(v)) continue;
                    Selected.Add(v);
                    if (Selected.Count >= 20) break;
                }
                DialogResult = true;
            };
            Grid.SetColumn(save, 2);
            buttons.Children.Add(save);
            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);

            Content = root;
        }

        private static Button MakeButton(string text, double width, FontFamily font)
        {
            Button b = new Button();
            b.Content = text;
            b.Width = width;
            b.Height = 28;
            b.FontFamily = font;
            b.FontSize = 13;
            b.Background = new SolidColorBrush(Color.FromRgb(226, 220, 210));
            b.BorderThickness = new Thickness(0);
            return b;
        }
    }
}

