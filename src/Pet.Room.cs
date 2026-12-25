// 小小桌宠 · 她的房间（v1.10.17）
// 用 WebView2 加载 assets\room\room.html，房间页面里叠着桌宠的待机 / 坐姿立绘，
// 支持时段天色、雨雪、灯光、热区抽屉和房间里的互动；配置保存到 data\room.ini。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private Window roomWin;
        private WebView2 roomWeb;
        private bool roomInit;
        private bool roomReady;
        private RoomPrefs roomPrefs;
        private string roomResponse = "";
        private DateTime roomLineUntil = DateTime.MinValue;

        private static string RoomPrefsPath
        {
            get { return Path.Combine(AppDir, "data", "room.ini"); }
        }

        private void RoomMenuClick()
        {
            if (roomWin != null)
            {
                try
                {
                    if (roomWin.WindowState == WindowState.Minimized) roomWin.WindowState = WindowState.Normal;
                    roomWin.Activate();
                    roomWin.Topmost = cfg.TopMost;
                }
                catch { }
                return;
            }
            OpenRoomWindow();
        }

        private void OpenRoomWindow()
        {
            if (roomWin != null) return;
            if (roomPrefs == null) roomPrefs = RoomPrefs.Load(RoomPrefsPath);

            Window w = new Window();
            w.Title = "小小桌宠 · 她的房间";
            w.Width = 1060;
            w.Height = 870;
            w.MinWidth = 900;
            w.MinHeight = 760;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.Topmost = cfg.TopMost;
            w.ShowInTaskbar = true;
            w.Background = new SolidColorBrush(Color.FromRgb(13, 22, 40));

            Grid host = new Grid();
            host.Background = new SolidColorBrush(Color.FromRgb(13, 22, 40));

            roomWeb = new WebView2();
            roomWeb.Margin = new Thickness(0);
            host.Children.Add(roomWeb);

            w.Content = host;
            w.Closed += delegate
            {
                Log("room window closed");
                roomReady = false;
                roomInit = false;
                try { if (roomWeb != null) roomWeb.Dispose(); } catch { }
                roomWeb = null;
                roomWin = null;
            };
            w.KeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e)
            {
                if (e.Key == System.Windows.Input.Key.Escape) CloseRoomWindow();
            };

            roomWin = w;
            w.Show();
            Log("room show size=" + w.ActualWidth + "x" + w.ActualHeight);
            InitRoomWeb(host);
        }

        private async void InitRoomWeb(Grid host)
        {
            if (roomInit || roomWeb == null) return;
            roomInit = true;
            try
            {
                CoreWebView2Environment env = await EnsureDouyinEnvAsync();
                if (roomWeb == null) return;
                await roomWeb.EnsureCoreWebView2Async(env);
                if (roomWeb == null || roomWeb.CoreWebView2 == null) return;
                CoreWebView2 core = roomWeb.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsWebMessageEnabled = true;
                core.WebMessageReceived += delegate(object sender, CoreWebView2WebMessageReceivedEventArgs e)
                {
                    string msg = "";
                    try { msg = e.TryGetWebMessageAsString(); } catch { }
                    HandleRoomMessage(msg);
                };
                core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs e)
                {
                    Log("room nav completed ok=" + e.IsSuccess + " err=" + e.WebErrorStatus);
                    if (e.IsSuccess)
                    {
                        roomReady = true;
                        PushRoomState(null);
                    }
                    else
                    {
                        ShowRoomFallback(host, "房间页面没能加载出来（" + e.WebErrorStatus + "）。");
                    }
                };
                string html = BuildRoomHtml();
                if (string.IsNullOrEmpty(html)) throw new Exception("找不到房间页面资源");
                core.NavigateToString(html);
                Log("room html chars=" + html.Length);
            }
            catch (Exception ex)
            {
                roomInit = false;
                Log("room init fail " + ex.Message);
                ShowRoomFallback(host, "房间没打开：" + ex.Message + "\n需要本机的 WebView2 Runtime（刷抖音用的那个组件）。");
            }
        }

        private void ShowRoomFallback(Grid host, string text)
        {
            try
            {
                if (host == null) return;
                if (roomWeb != null) roomWeb.Visibility = Visibility.Collapsed;
                TextBlock tb = new TextBlock();
                tb.Text = text;
                tb.Foreground = new SolidColorBrush(Color.FromRgb(225, 235, 250));
                tb.FontSize = 15;
                tb.TextWrapping = TextWrapping.Wrap;
                tb.TextAlignment = TextAlignment.Center;
                tb.HorizontalAlignment = HorizontalAlignment.Center;
                tb.VerticalAlignment = VerticalAlignment.Center;
                tb.Margin = new Thickness(32);
                host.Children.Add(tb);
            }
            catch { }
        }

        private void CloseRoomWindow()
        {
            try
            {
                if (roomWin != null) roomWin.Close();
            }
            catch { }
        }

        private static byte[] ReadRoomAssetBytes(string rel)
        {
            try
            {
                string key = "room/" + rel;
                byte[] data = ResourceBundle.ReadAllBytes(key);
                if (data != null && data.Length > 0) return data;
                string disk = Path.Combine(AppDir, "assets", "room", rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(disk)) return File.ReadAllBytes(disk);
            }
            catch { }
            return null;
        }

        private static string ReadRoomAssetText(string rel)
        {
            try
            {
                string key = "room/" + rel;
                string text = ResourceBundle.ReadAllText(key);
                if (!string.IsNullOrEmpty(text)) return text;
                string disk = Path.Combine(AppDir, "assets", "room", rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(disk)) return File.ReadAllText(disk, Encoding.UTF8);
            }
            catch { }
            return null;
        }

        private static string RoomDataUrl(string rel, string mime)
        {
            byte[] data = ReadRoomAssetBytes(rel);
            if (data == null || data.Length == 0) return "";
            return "data:" + mime + ";base64," + Convert.ToBase64String(data);
        }

        private string BuildRoomHtml()
        {
            string template = ReadRoomAssetText("room.html");
            if (string.IsNullOrEmpty(template)) return null;
            string bg = RoomDataUrl("room.jpg", "image/jpeg");
            string idle = RoomDataUrl("pet_idle.png", "image/png");
            string sit = RoomDataUrl("pet_sit.png", "image/png");
            string stateJson = BuildRoomJson(null);
            return RoomLogic.FillTemplate(template, bg, idle, sit, stateJson);
        }

        private RoomState SnapshotRoomState(string lineOverride)
        {
            double hunger = HungerNow();
            string st = state.ToString();
            string petName = ChatPersona.SafePetName(profile == null ? null : profile.PetName);
            string userName = ChatPersona.SafeUserName(profile == null ? null : profile.UserName);
            string stateLine = RoomLogic.StateLine(st, hunger, studyLeft);
            string greeting;
            if (!string.IsNullOrEmpty(lineOverride) || (roomResponse.Length > 0 && DateTime.Now < roomLineUntil))
                greeting = roomResponse;
            else
                greeting = RoomLogic.GreetingFor(st, hunger, DateTime.Now.Hour);

            List<string> mems = new List<string>();
            try
            {
                ChatMemory[] snap = MemorySnapshot();
                if (snap != null)
                {
                    for (int i = 0; i < snap.Length && mems.Count < 6; i++)
                    {
                        ChatMemory m = snap[i];
                        if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                        if (m.Tier == ChatPersona.TierForgotten) continue;
                        mems.Add(m.Text);
                    }
                }
            }
            catch { }

            RoomPrefs p = roomPrefs ?? (roomPrefs = RoomPrefs.Load(RoomPrefsPath));
            RoomState s = new RoomState();
            s.PetName = petName;
            s.UserName = userName;
            s.Affection = cfg.Affection;
            s.Hunger = hunger;
            s.StateLine = stateLine;
            s.Pose = RoomLogic.PoseForState(st);
            s.Greeting = greeting;
            s.TimeText = DateTime.Now.ToString("HH:mm");
            s.PeriodMode = p.PeriodMode;
            s.Weather = p.Weather;
            s.Lamp = p.Lamp;
            s.Memories = mems.ToArray();
            return s;
        }

        private string BuildRoomJson(string lineOverride)
        {
            if (!string.IsNullOrEmpty(lineOverride))
            {
                roomResponse = lineOverride;
                roomLineUntil = DateTime.Now.AddSeconds(14);
            }
            return RoomLogic.BuildStateJson(SnapshotRoomState(null));
        }

        private void PushRoomState(string lineOverride)
        {
            if (roomWeb == null || roomWeb.CoreWebView2 == null || !roomReady) return;
            try
            {
                string json = BuildRoomJson(lineOverride);
                roomWeb.CoreWebView2.ExecuteScriptAsync("window.roomPush && window.roomPush(" + json + ")");
            }
            catch (Exception ex) { Log("room push fail " + ex.Message); }
        }

        private void HandleRoomMessage(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            Dictionary<string, object> o = MiniJson.AsObject(MiniJson.Parse(raw));
            if (o == null) return;
            string type = MiniJson.GetString(o, "type");
            if (type == "pref")
            {
                if (roomPrefs == null) roomPrefs = new RoomPrefs();
                if (o.ContainsKey("weather")) roomPrefs.Weather = RoomLogic.CleanWeather(MiniJson.GetString(o, "weather"));
                if (o.ContainsKey("period")) roomPrefs.PeriodMode = RoomLogic.CleanPeriod(MiniJson.GetString(o, "period"));
                if (o.ContainsKey("lamp")) roomPrefs.Lamp = MiniJson.GetInt(o, "lamp", roomPrefs.Lamp ? 1 : 0) != 0;
                roomPrefs.Save(RoomPrefsPath);
                return;
            }
            if (type == "refresh")
            {
                PushRoomState(null);
                return;
            }
            if (type == "action")
            {
                HandleRoomAction(MiniJson.GetString(o, "action"));
            }
        }

        private void HandleRoomAction(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            if (action.StartsWith("weather:", StringComparison.OrdinalIgnoreCase))
            {
                if (roomPrefs == null) roomPrefs = new RoomPrefs();
                roomPrefs.Weather = RoomLogic.CleanWeather(action.Substring(8));
                roomPrefs.Save(RoomPrefsPath);
                PushRoomState(null);
                return;
            }
            string line = "";
            switch (action)
            {
                case "close":
                    CloseRoomWindow();
                    return;
                case "hug":
                    if (IsSitState())
                    {
                        line = "我先坐着歇会儿，等会儿再抱嘛。";
                    }
                    else
                    {
                        DoHug();
                        line = "抱抱——";
                    }
                    break;
                case "feed":
                    if (IsSitState())
                    {
                        line = "我先坐着歇会儿，等会儿再吃。";
                    }
                    else
                    {
                        Feed();
                        line = "好呀，大白饭最香了。";
                    }
                    break;
                case "pet":
                    PetFromMenu();
                    line = "嘿嘿，摸头很舒服。";
                    break;
                case "study":
                    if (IsSitState())
                    {
                        line = "我先坐着歇会儿，等会儿再看书。";
                    }
                    else
                    {
                        // 房间里固定陪看 10 分钟，但不改用户原来设置好的默认看书时长
                        int oldStudy = cfg.StudyMinutes;
                        StartStudy(10);
                        if (cfg.StudyMinutes != oldStudy)
                        {
                            cfg.StudyMinutes = oldStudy;
                            SaveCfg();
                        }
                        line = "好，那陪我看十分钟书吧。";
                    }
                    break;
                case "rest":
                    if (state == St.Study)
                    {
                        StopStudy();
                        line = "好，那先歇一会儿。";
                    }
                    else
                    {
                        line = "我现在不困，不用歇啦。";
                    }
                    break;
                case "request":
                    SayMemoryRequestNow();
                    line = "等我想想，有什么要跟你说的…";
                    break;
                case "sticker":
                    {
                        string pick = StickerLogic.PickForRequest("发个表情包", lastStickerName, rnd);
                        SayWithSticker("", pick, 9.0);
                        line = "喏，给你一张「" + StickerLogic.LabelOf(pick) + "」的表情包。";
                    }
                    break;
                case "chat":
                    ShowChat();
                    line = "我在听，你直接说吧。";
                    break;
            }
            PushRoomState(string.IsNullOrEmpty(line) ? null : line);
        }
    }
}