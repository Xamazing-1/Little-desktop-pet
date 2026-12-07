// 小小桌宠 · 抖音视频分享的纯逻辑（不碰 WPF，单元测试可直接引用）
// 负责从分享文本里找抖音链接、把链接收敛成稳定的视频地址、清理抖音自带的分享废话。

using System;
using System.Text.RegularExpressions;

namespace XiaoxiaoZhuochong
{
    internal sealed class DouyinShareInfo
    {
        public string Url = "";
        public string Title = "";
    }

    internal static class DouyinShareLogic
    {
        private static readonly Regex UrlRegex =
            new Regex(@"https?://[^\s<>""']+", RegexOptions.IgnoreCase);

        private static readonly Regex SpacesRegex =
            new Regex(@"\s+", RegexOptions.Compiled);

        public static string Collapse(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return SpacesRegex.Replace(text, " ").Trim();
        }

        public static string ExtractDouyinUrl(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            MatchCollection ms = UrlRegex.Matches(text);
            for (int i = 0; i < ms.Count; i++)
            {
                string u = TrimUrlTail(ms[i].Value);
                if (IsDouyinUrl(u)) return u;
            }
            return "";
        }

        private static string TrimUrlTail(string url)
        {
            if (url == null) return "";
            url = url.Trim();
            const string tails = ".,;:!?)]}>，。；：！？）】》";
            while (url.Length > 0 && tails.IndexOf(url[url.Length - 1]) >= 0)
                url = url.Substring(0, url.Length - 1);
            return url;
        }

        public static bool IsDouyinUrl(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (u.Scheme != "http" && u.Scheme != "https") return false;
            string host = u.Host.ToLowerInvariant();
            return host == "douyin.com"
                || host.EndsWith(".douyin.com", StringComparison.Ordinal)
                || host == "iesdouyin.com"
                || host.EndsWith(".iesdouyin.com", StringComparison.Ordinal);
        }

        // 把 modal_id / 短链 / 视频页统一成能直接发出去的稳定链接。
        public static string NormalizeUrl(string url)
        {
            url = TrimUrlTail(url);
            if (!IsDouyinUrl(url)) return "";
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return "";

            string host = u.Host.ToLowerInvariant();
            string path = u.AbsolutePath ?? "";

            if (host == "v.douyin.com")
            {
                string shortPath = path.Trim();
                if (shortPath.Length > 1)
                    return "https://v.douyin.com" + (shortPath.EndsWith("/") ? shortPath : shortPath + "/");
            }

            string id = QueryValue(u.Query, "modal_id");
            if (id.Length == 0) id = QueryValue(u.Query, "aweme_id");
            if (IsDigits(id)) return "https://www.douyin.com/video/" + id;

            Match m = Regex.Match(path, @"^/video/(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) return "https://www.douyin.com/video/" + m.Groups[1].Value;

            m = Regex.Match(path, @"^/note/(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) return "https://www.douyin.com/note/" + m.Groups[1].Value;

            m = Regex.Match(path, @"^/share/video/(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) return "https://www.iesdouyin.com/share/video/" + m.Groups[1].Value;

            // 不是视频页就不当成可分享视频；让调用方明确拒绝，避免把主页当视频发出去。
            return "";
        }

        public static bool IsVideoUrl(string url)
        {
            string n = NormalizeUrl(url);
            if (n.Length == 0) return false;
            return n.IndexOf("/video/", StringComparison.Ordinal) >= 0
                || n.IndexOf("/note/", StringComparison.Ordinal) >= 0
                || n.IndexOf("v.douyin.com/", StringComparison.Ordinal) >= 0;
        }

        private static string QueryValue(string query, string key)
        {
            if (string.IsNullOrEmpty(query)) return "";
            string q = query[0] == '?' ? query.Substring(1) : query;
            string[] parts = q.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                if (!string.Equals(parts[i].Substring(0, eq), key, StringComparison.OrdinalIgnoreCase)) continue;
                return parts[i].Substring(eq + 1);
            }
            return "";
        }

        private static bool IsDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        public static string CleanTitle(string title)
        {
            string t = Collapse(title);
            if (t.Length == 0) return "";
            t = Regex.Replace(t, @"\s*[-_|]\s*抖音\s*$", "", RegexOptions.IgnoreCase).Trim();
            t = VideoLogic.CleanVideoTitle(t);
            if (string.Equals(t, "抖音", StringComparison.OrdinalIgnoreCase)) return "";
            if (t.IndexOf("记录美好生活", StringComparison.Ordinal) >= 0) return "";
            if (t.Length > 80) t = t.Substring(0, 80).Trim();
            return t;
        }

        public static string BuildShareMessage(string title, string url)
        {
            string u = NormalizeUrl(url);
            if (u.Length == 0) return "";
            string t = CleanTitle(title);
            if (t.Length == 0) return u;
            return "【抖音视频】" + t + "\n" + u;
        }

        // 手动粘贴时，把“复制打开抖音…”这类分享尾巴去掉，只留一句自己的话 + 干净链接。
        public static string NormalizeShareMessage(string text)
        {
            string raw = (text ?? "").Trim();
            string found = ExtractDouyinUrl(raw);
            if (found.Length == 0) return raw;
            string url = NormalizeUrl(found);
            if (url.Length == 0 || !IsVideoUrl(url)) return raw;

            int pos = raw.IndexOf(found, StringComparison.OrdinalIgnoreCase);
            string before = pos > 0 ? raw.Substring(0, pos) : "";
            string after = pos >= 0 ? raw.Substring(pos + found.Length) : "";
            string note = Collapse(before + " " + after);
            note = note.Trim(' ', '\t', '\r', '\n', '，', ',', '。', '.', '；', ';');
            if (note.IndexOf("复制此链接", StringComparison.Ordinal) >= 0
                || note.IndexOf("复制打开抖音", StringComparison.Ordinal) >= 0
                || note.IndexOf("打开抖音", StringComparison.Ordinal) >= 0)
                note = "";
            if (note.Length > 100) note = note.Substring(0, 100).Trim();
            return note.Length == 0 ? url : note + "\n" + url;
        }

        public static DouyinShareInfo ParseCapture(string payload)
        {
            DouyinShareInfo info = new DouyinShareInfo();
            if (string.IsNullOrEmpty(payload)) return info;
            string p = payload.Replace("\r\n", "\n");
            int nl = p.IndexOf('\n');
            string u = nl >= 0 ? p.Substring(0, nl) : p;
            string t = nl >= 0 ? p.Substring(nl + 1) : "";
            u = NormalizeUrl(u.Trim());
            if (u.Length > 0 && IsVideoUrl(u))
            {
                info.Url = u;
                info.Title = CleanTitle(t);
            }
            return info;
        }

        // 页面读回来的文字会把换行压成空格，链接还可能被渲染成卡片；用链接/标题前缀做一次宽松校验。
        public static bool MessageMatches(string actual, string expected)
        {
            string a = Collapse(actual);
            string e = Collapse(expected);
            if (a.Length == 0 || e.Length == 0) return false;
            if (string.Equals(a, e, StringComparison.Ordinal)) return true;

            string au = ExtractDouyinUrl(a);
            string eu = ExtractDouyinUrl(e);
            if (au.Length > 0 && eu.Length > 0)
            {
                string an = NormalizeUrl(au);
                string en = NormalizeUrl(eu);
                if (an.Length > 0 && string.Equals(an, en, StringComparison.OrdinalIgnoreCase))
                {
                    // 同一条视频链接就够了；抖音可能把标题/链接渲染成卡片，文字不完整。
                    return true;
                }
            }

            // 链接卡片只显示标题、不暴露 URL 的情况：标题前缀能对上也算发出去。
            if (eu.Length > 0)
            {
                string prefix = e.Substring(0, e.IndexOf(eu, StringComparison.OrdinalIgnoreCase)).Trim();
                if (prefix.Length >= 6 && a.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
