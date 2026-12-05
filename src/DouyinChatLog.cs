// 抖音私信记忆的纯格式逻辑（不碰 WPF，单元测试可直接引用）

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class DouyinChatLine
    {
        public DateTime Time;
        public string Contact;
        public bool FromMe;
        public string Text;
    }

    internal static class DouyinChatLog
    {
        public const string Header = "# 小小桌宠 · 抖音私信记忆（只在本机；按时间顺序）";
        public const string FormatHeader = "# 时间 \t 联系人 \t 方向(in/out) \t 内容";

        public static string FormatLine(DateTime time, string contact, bool fromMe, string text)
        {
            string c = Sanitize(contact, 40);
            string t = Sanitize(text, 300);
            if (c.Length == 0 || t.Length == 0) return "";
            return time.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + c + "\t"
                + (fromMe ? "out" : "in") + "\t" + t;
        }

        public static DouyinChatLine ParseLine(string line)
        {
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) return null;
            string[] parts = line.Split(new char[] { '\t' }, 4);
            if (parts.Length < 4) return null;
            DateTime time;
            if (!DateTime.TryParse(parts[0], out time)) time = DateTime.MinValue;
            string contact = Sanitize(parts[1], 40);
            string dir = (parts[2] ?? "").Trim().ToLowerInvariant();
            string text = Sanitize(parts[3], 300);
            if (contact.Length == 0 || text.Length == 0) return null;
            DouyinChatLine l = new DouyinChatLine();
            l.Time = time;
            l.Contact = contact;
            l.FromMe = dir == "out";
            l.Text = text;
            return l;
        }

        public static string Sanitize(string s, int max)
        {
            if (s == null) return "";
            StringBuilder b = new StringBuilder();
            bool space = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\r' || c == '\n' || c == '\t' || c == '|')
                {
                    if (b.Length > 0) space = true;
                    continue;
                }
                if (space) { b.Append(' '); space = false; }
                b.Append(c);
            }
            string v = b.ToString().Trim();
            if (max > 0 && v.Length > max) v = v.Substring(0, max).Trim();
            return v;
        }

        /// <summary>页面最新 20 条和本地尾部有多长重叠；只比较页面开头和本地结尾，避免重复落盘。</summary>
        public static int OverlapPrefix(IList<DouyinChatLine> page, IList<DouyinChatLine> old)
        {
            if (page == null || old == null) return 0;
            int max = Math.Min(page.Count, old.Count);
            for (int len = max; len >= 1; len--)
            {
                bool same = true;
                for (int k = 0; k < len; k++)
                {
                    DouyinChatLine a = page[k];
                    DouyinChatLine b = old[old.Count - len + k];
                    if (a == null || b == null || a.FromMe != b.FromMe
                        || !string.Equals(a.Text, b.Text, StringComparison.Ordinal))
                    { same = false; break; }
                }
                if (same) return len;
            }
            return 0;
        }

        /// <summary>联系人文件名：保留可读部分，加稳定短哈希，避免重名和非法字符。</summary>
        public static string SafeContactFile(string dir, string contact)
        {
            contact = contact ?? "";
            string name = Sanitize(contact, 40);
            StringBuilder b = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool ok = true;
                for (int j = 0; j < bad.Length; j++) if (bad[j] == c) { ok = false; break; }
                b.Append(ok ? c : '_');
            }
            string clean = b.ToString().Trim().TrimEnd('.');
            if (clean.Length == 0) clean = "contact";
            uint h = 2166136261;
            for (int i = 0; i < contact.Length; i++)
            {
                h ^= contact[i];
                h *= 16777619;
            }
            return Path.Combine(dir, clean + "_" + h.ToString("x8") + ".md");
        }
    }
}
