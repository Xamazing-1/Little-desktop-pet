// 抖音白名单配置：只存“允许聊天的人”、是否直接发送和是否自动回复，不存账号、密码、Cookie 或验证码。
// 登录态由 WebView2 自己的用户目录 data\douyin_web 保存，桌宠不读取、不导出。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class DouyinConfig
    {
        public bool AutoSend = true;
        public bool AutoReply = true;
        // 视频学习独立于自动回复：可以只学视频，不回好友消息。
        public bool VideoLearn = true;
        // 空闲时自己刷推荐页、看视频并学习；不影响聊天和手动操作。
        public bool AutoBrowse = true;
        // 到了节日（公历、农历、清明、母亲节/父亲节）主动给白名单发一句祝福，每个节日每人只发一次。
        public bool HolidayGreeting = true;
        // 分享前抽到 1 时优先找这些关键词相关的视频；为空不启用偏好。
        public readonly List<string> PreferenceKeywords = new List<string>();
        // 上次启动发的问候，用来避免每次开机同一句。
        public string LastGreeting = "";
        public readonly List<string> Allowed = new List<string>();

        public static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "douyin.ini"); }
        }

        public static DouyinConfig Load()
        {
            DouyinConfig c = new DouyinConfig();
            try
            {
                if (!File.Exists(ConfigPath)) return c;
                string[] lines = File.ReadAllLines(ConfigPath, Encoding.UTF8);
                c.ReadLines(lines);
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(ConfigPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllLines(ConfigPath, ToLines(), new UTF8Encoding(false));
            }
            catch { }
        }

        public bool IsAllowed(string name)
        {
            name = Clean(name);
            if (name.Length == 0) return false;
            for (int i = 0; i < Allowed.Count; i++)
                if (string.Equals(Allowed[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public void SetAllowed(IEnumerable<string> names)
        {
            Allowed.Clear();
            if (names == null) return;
            foreach (string n in names)
            {
                string v = Clean(n);
                if (v.Length == 0 || IsAllowed(v)) continue;
                Allowed.Add(v);
            }
        }

        public bool HasPreference(string keyword)
        {
            string v = DouyinPreferenceLogic.CleanKeyword(keyword);
            if (v.Length == 0) return false;
            for (int i = 0; i < PreferenceKeywords.Count; i++)
                if (string.Equals(PreferenceKeywords[i], v, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public void SetPreferences(IEnumerable<string> keywords)
        {
            PreferenceKeywords.Clear();
            if (keywords == null) return;
            foreach (string raw in keywords)
            {
                string v = DouyinPreferenceLogic.CleanKeyword(raw);
                if (v.Length == 0 || HasPreference(v)) continue;
                PreferenceKeywords.Add(v);
            }
        }

        internal void ReadLines(string[] lines)
        {
            if (lines == null) return;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = (lines[i] ?? "").Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                if (key == "auto_send")
                {
                    AutoSend = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
                else if (key == "auto_reply")
                {
                    AutoReply = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
                else if (key == "video_learn")
                {
                    VideoLearn = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
                else if (key == "auto_browse")
                {
                    AutoBrowse = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
                else if (key == "holiday_greeting")
                {
                    HolidayGreeting = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
                else if (key == "last_greeting")
                {
                    LastGreeting = val;
                }
                else if (key == "prefer" || key == "preference" || key == "keyword")
                {
                    string[] parts = val.Split('|');
                    for (int k = 0; k < parts.Length; k++)
                    {
                        string v = DouyinPreferenceLogic.CleanKeyword(parts[k]);
                        if (v.Length > 0 && !HasPreference(v)) PreferenceKeywords.Add(v);
                    }
                }
                else if (key == "allow" || key == "allowed")
                {
                    // 兼容早期用 | 分隔的一行写法
                    string[] parts = val.Split('|');
                    for (int k = 0; k < parts.Length; k++)
                    {
                        string v = Clean(parts[k]);
                        if (v.Length > 0 && !IsAllowed(v)) Allowed.Add(v);
                    }
                }
            }
        }

        internal string[] ToLines()
        {
            List<string> lines = new List<string>();
            lines.Add("# 小小桌宠 · 抖音白名单；这里不保存账号密码，登录态在 data\\douyin_web");
            lines.Add("auto_send=" + (AutoSend ? "1" : "0"));
            lines.Add("auto_reply=" + (AutoReply ? "1" : "0"));
            lines.Add("video_learn=" + (VideoLearn ? "1" : "0"));
            lines.Add("auto_browse=" + (AutoBrowse ? "1" : "0"));
            lines.Add("holiday_greeting=" + (HolidayGreeting ? "1" : "0"));
            if (!string.IsNullOrEmpty(LastGreeting)) lines.Add("last_greeting=" + LastGreeting);
            for (int i = 0; i < PreferenceKeywords.Count; i++) lines.Add("prefer=" + PreferenceKeywords[i]);
            for (int i = 0; i < Allowed.Count; i++) lines.Add("allow=" + Allowed[i]);
            return lines.ToArray();
        }

        internal static string Clean(string s)
        {
            if (s == null) return "";
            StringBuilder b = new StringBuilder();
            bool pendingSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '|' || char.IsWhiteSpace(c))
                {
                    if (b.Length > 0) pendingSpace = true;
                    continue;
                }
                if (pendingSpace) { b.Append(' '); pendingSpace = false; }
                b.Append(c);
            }
            string v = b.ToString().Trim();
            if (v.Length > 40) v = v.Substring(0, 40).Trim();
            return v;
        }
    }
}
