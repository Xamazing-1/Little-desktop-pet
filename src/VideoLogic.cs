// 小小桌宠 · 视频理解的纯逻辑（不碰 WPF、不碰 WinRT，单元测试可直接引用）
// 负责：判断视频预览、从辅助进程输出里读结果、把结果压成一段能塞进本地模型的视频小传。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace XiaoxiaoZhuochong
{
    internal sealed class VideoFrameNote
    {
        public double Time;
        public string Ocr = "";
        public string Look = "";
        public string Path = "";       // 关键帧本地路径，视觉模型直接读它
        public string Vision = "";     // 视觉模型对这一帧的中文描述
    }

    internal sealed class VideoProbeData
    {
        public double Duration;
        public string Asr = "";
        public string Title = "";
        public string Author = "";
        public string Description = "";
        public string Vision = "";     // 整条视频的画面摘要（由关键帧视觉描述拼成）
        public string Error = "";
        public readonly List<VideoFrameNote> Frames = new List<VideoFrameNote>();

        public bool HasContent
        {
            get
            {
                return Duration > 0 || Asr.Length > 0 || Frames.Count > 0
                    || Title.Length > 0 || Description.Length > 0 || Vision.Length > 0;
            }
        }
    }

    internal static class VideoLogic
    {
        // 只把真正的视频预览送进视频链路；图片/语音/表情仍然跳过。
        public static bool LooksLikeVideoPreview(string preview)
        {
            string s = preview ?? "";
            // 图片、图集、图文卡片走图片识别，不能被 [分享] 误送进视频链路。
            if (s.IndexOf("[图片]", StringComparison.Ordinal) >= 0
                || s.IndexOf("[图文]", StringComparison.Ordinal) >= 0
                || s.IndexOf("[图集]", StringComparison.Ordinal) >= 0
                || s.IndexOf("[照片]", StringComparison.Ordinal) >= 0) return false;
            if (s.IndexOf("[视频]", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("[分享]", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("分享了一个视频", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("分享了视频", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("分享视频", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("分享作品", StringComparison.Ordinal) >= 0) return true;
            return ContainsVideoLink(s);
        }

        public static bool ContainsVideoLink(string text)
        {
            string s = text ?? "";
            return s.IndexOf("/video/", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("modal_id=", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("v.douyin.com/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string SafeVideoId(string url)
        {
            string u = url ?? "";
            string id = "";
            int p = u.IndexOf("/video/", StringComparison.OrdinalIgnoreCase);
            if (p >= 0) id = DigitsAfter(u, p + 7);
            if (id.Length == 0)
            {
                p = u.IndexOf("modal_id=", StringComparison.OrdinalIgnoreCase);
                if (p >= 0) id = DigitsAfter(u, p + 9);
            }
            if (id.Length == 0)
            {
                p = u.IndexOf("v.douyin.com/", StringComparison.OrdinalIgnoreCase);
                if (p >= 0)
                {
                    string tail = u.Substring(p + 14);
                    int end = tail.IndexOfAny(new char[] { '?', '#', '/', '&' });
                    if (end >= 0) tail = tail.Substring(0, end);
                    id = KeepAscii(tail, 32);
                }
            }
            if (id.Length > 0) return id;
            using (MD5 md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(u));
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < 8; i++) b.Append(h[i].ToString("x2"));
                return b.Length == 0 ? "video" : b.ToString();
            }
        }

        private static string DigitsAfter(string s, int start)
        {
            StringBuilder b = new StringBuilder();
            for (int i = start; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9') break;
                b.Append(s[i]);
                if (b.Length >= 30) break;
            }
            return b.ToString();
        }

        private static string KeepAscii(string s, int max)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < s.Length && b.Length < max; i++)
            {
                char c = s[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                    b.Append(c);
            }
            return b.ToString();
        }

        public static VideoProbeData ParseProbeFile(string path)
        {
            VideoProbeData d = new VideoProbeData();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return d;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                Dictionary<double, VideoFrameNote> map = new Dictionary<double, VideoFrameNote>();
                List<double> order = new List<double>();
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i] ?? "";
                    if (line.Length == 0) continue;
                    string[] f = line.Split('\t');
                    if (f.Length < 2) continue;
                    string key = f[0];
                    if (key == "OK") continue;
                    if (key == "ERR") { d.Error = Unb64(f.Length > 1 ? f[1] : ""); continue; }
                    if (key == "DURATION")
                    {
                        double v;
                        if (double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) d.Duration = v;
                        continue;
                    }
                    if (key == "ASR") { d.Asr = CleanPromptText(Unb64(f.Length > 1 ? f[1] : ""), 700); continue; }
                    if (key == "VISION") { d.Vision = CleanPromptText(Unb64(f.Length > 1 ? f[1] : ""), 260); continue; }
                    if (key == "FRAME" || key == "OCR" || key == "LOOK")
                    {
                        double t;
                        if (f.Length < 3) continue;
                        if (!double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out t)) continue;
                        VideoFrameNote n;
                        if (!map.TryGetValue(t, out n))
                        {
                            n = new VideoFrameNote();
                            n.Time = t;
                            map[t] = n;
                            order.Add(t);
                        }
                        if (key == "FRAME")
                        {
                            n.Path = f[2] ?? "";
                        }
                        else
                        {
                            string val = CleanPromptText(Unb64(f[2]), key == "OCR" ? 240 : 24);
                            if (key == "OCR") n.Ocr = val;
                            else n.Look = val;
                        }
                    }
                }
                order.Sort();
                for (int i = 0; i < order.Count; i++) d.Frames.Add(map[order[i]]);
            }
            catch { }
            return d;
        }

        /// <summary>去掉分享卡片前缀和尾部标点，只留下能读的标题。</summary>
        public static string CleanVideoTitle(string title)
        {
            string t = CleanPromptText(title, 80);
            if (t.Length == 0) return "";
            t = Regex.Replace(t, @"^\s*[\[【（(]\s*(?:分享视频|分享|视频|图文|图集)\s*[\]】）)]\s*", "", RegexOptions.IgnoreCase);
            t = t.Trim(' ', '\t', '\r', '\n', '，', ',', '。', '.', '！', '!', '？', '?', '：', ':', '；', ';');
            return CleanPromptText(t, 80);
        }

        /// <summary>太短、只有“woc/盒/分享”这类口头的标题，不能当成视频内容。</summary>
        public static bool IsVideoTitleUseful(string title)
        {
            string t = CleanVideoTitle(title);
            string compact = Regex.Replace(t.ToLowerInvariant(), @"[^\u4e00-\u9fa5a-z0-9]", "");
            if (compact.Length < 2) return false;
            string[] weak = new string[] { "分享", "视频", "抖音", "woc", "卧槽", "啊这", "哈哈", "笑死", "无语" };
            for (int i = 0; i < weak.Length; i++)
                if (compact == weak[i]) return false;
            // “woc，盒！”这种只剩语气词 + 单字的标题，信息量不够，交给画面兜底。
            if (Regex.IsMatch(compact, @"^(?:woc|卧槽|啊这|哈哈|笑死|无语)盒?$", RegexOptions.IgnoreCase)) return false;
            return true;
        }

        /// <summary>语音只有背景音乐、掌声、时间码这类非说话内容时，不要当台词引用。</summary>
        public static bool IsAsrNoise(string asr)
        {
            string s = CleanPromptText(asr ?? "", 500).Trim();
            if (s.Length == 0) return true;
            string lower = s.ToLowerInvariant();
            // 语音转写偶尔只回时间码。
            if (Regex.IsMatch(s, @"^\d{1,2}\s*[:：]\s*\d{2}(?:[./]\d+)?$")) return true;
            if (Regex.IsMatch(lower,
                @"^(?:[\(（\[\{]\s*)?(?:upbeat\s*)?(?:music|bgm|background\s*music|applause|laughter|silence|blank_audio|no\s*speech)(?:\s*[\)）\]\}])?[\s\.…,，。！？!?~～\-]*$",
                RegexOptions.IgnoreCase))
                return true;
            if (lower.IndexOf("upbeat music", StringComparison.Ordinal) >= 0
                && Regex.Replace(s, @"[^\u4e00-\u9fa5]", "").Length < 2)
                return true;
            string compact = Regex.Replace(lower, @"[^a-z0-9\u4e00-\u9fa5]", "");
            if (compact.Length < 4) return true;
            string[] weak = new string[] { "backgroundmusic", "music", "bgm", "applause", "laughter", "silence", "nospeech", "blankaudio" };
            for (int i = 0; i < weak.Length; i++)
                if (compact == weak[i]) return true;
            return false;
        }

        /// <summary>视频学习笔记里只记“背景音乐/时间戳”的条目，不该当成聊天素材。</summary>
        public static bool IsVideoNoiseFact(string fact)
        {
            string s = CleanPromptText(fact ?? "", 200);
            if (s.Length == 0) return true;
            if (IsAsrNoise(s)) return true;
            return Regex.IsMatch(s, @"\b(?:upbeat|bgm|background\s*music)\b|背景音乐|时间戳",
                RegexOptions.IgnoreCase);
        }

        /// <summary>这句话是不是在问视频/抖音/刚才的分享；普通短句不要被旧视频上下文劫持。</summary>
        public static bool VideoRecallIntent(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string[] words = new string[] {
                "视频", "抖音", "分享的视频", "分享那个", "分享的", "看过", "刷到",
                "刚才那个视频", "上个视频", "上一条视频", "这个视频",
                "视频里", "视频内容", "什么梗", "这个梗",
                "作者是谁", "作者叫啥", "作者叫什么", "博主是谁", "博主叫啥"
            };
            for (int i = 0; i < words.Length; i++)
                if (text.IndexOf(words[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>只有明确的视频追问，或者标题/正文命中足够强时，才把视频笔记带进回答。</summary>
        public static bool VideoRecallShouldAttach(string text, int bestScore)
        {
            return VideoRecallIntent(text) || bestScore >= 8;
        }

        public static string BuildContext(VideoProbeData d, string title, string author, string url, int maxChars, string description = "", string category = "", string tags = "")
        {
            if (d == null) d = new VideoProbeData();
            StringBuilder b = new StringBuilder();
            b.Append("对方刚分享了一个抖音视频。");
            string t = CleanVideoTitle(title);
            string a = CleanPromptText(author, 40);
            string desc = CleanPromptText(description, 120);
            string cat = CleanPromptText(category, 20);
            string tag = CleanPromptText(tags, 100);
            if (t.Length > 0 && IsVideoTitleUseful(t)) b.Append("标题：").Append(t).Append("。");
            if (cat.Length > 0 && cat != "其他") b.Append("类型：").Append(cat).Append("。");
            if (tag.Length > 0) b.Append("标签：").Append(tag).Append("。");
            if (a.Length > 0) b.Append("作者：").Append(a).Append("。");
            if (desc.Length > 0 && desc != t) b.Append("页面文案：").Append(desc).Append("。");
            if (d.Duration > 0) b.Append("时长约 ").Append(Math.Round(d.Duration).ToString(CultureInfo.InvariantCulture)).Append(" 秒。");

            // 先放可读文字，再放画面描述；maxChars 截断时不能把字幕和语音挤掉。
            if (d.Asr.Length > 0 && !IsAsrNoise(d.Asr))
                b.Append("语音里说：").Append(d.Asr).Append("。");

            List<string> ocr = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < d.Frames.Count && ocr.Count < 6; i++)
            {
                string s = CleanPromptText(d.Frames[i].Ocr, 120);
                if (s.Length < 2 || seen.Contains(s)) continue;
                if (Regex.IsMatch(s, @"^\d{1,2}\s*[:：]\s*\d{2}(?:[./]\d+)?$")) continue;
                seen.Add(s);
                ocr.Add("第" + Math.Round(d.Frames[i].Time).ToString(CultureInfo.InvariantCulture) + "秒：\"" + s + "\"");
            }
            if (ocr.Count > 0) b.Append("画面文字：").Append(string.Join("；", ocr.ToArray())).Append("。");

            string vision = CleanPromptText(d.Vision, 220);
            if (vision.Length == 0 && d.Frames.Count > 0)
            {
                List<string> caps = new List<string>();
                HashSet<string> seenVision = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < d.Frames.Count && caps.Count < 3; i++)
                {
                    string s = CleanPromptText(d.Frames[i].Vision, 80);
                    if (s.Length < 4 || seenVision.Contains(s)) continue;
                    seenVision.Add(s);
                    caps.Add(s);
                }
                vision = CleanPromptText(string.Join("；", caps.ToArray()), 220);
            }
            if (vision.Length > 0) b.Append("画面内容：").Append(vision).Append("。");

            if (d.Frames.Count > 0)
            {
                b.Append("共切出 ").Append(d.Frames.Count).Append(" 个关键画面");
                string look = "";
                for (int i = 0; i < d.Frames.Count; i++)
                    if (d.Frames[i].Look.Length > 0) { look = d.Frames[i].Look; break; }
                if (look.Length > 0) b.Append("，").Append(look);
                b.Append("。");
            }

            if (d.Error.Length > 0 && d.Asr.Length == 0 && ocr.Count == 0)
                b.Append("视频内容没完全解析出来，只能依据标题。");

            string s2 = CleanPromptText(b.ToString(), maxChars > 0 ? maxChars : 700);
            if (s2.Length == 0) s2 = "对方发来一个抖音视频，但这边没读到具体内容。";
            return s2;
        }

        public static string BuildMemoryLine(VideoProbeData d, string title, string url)
        {
            string t = CleanPromptText(title, 40);
            string body = BuildContext(d, t, "", url, 180);
            string s = "看过对方分享的视频：" + body;
            return CleanPromptText(s, 160);
        }

        // 回复发出后清理本地视频，只保留 .md 小记；所有失败都吞掉，不影响聊天。
        public static void DeleteVideoCache(string dir, string id)
        {
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(id)) return;
            try { File.Delete(Path.Combine(dir, id + ".mp4")); } catch { }
            try { File.Delete(Path.Combine(dir, id + ".mp4.part")); } catch { }
            try { File.Delete(Path.Combine(dir, id + ".probe.txt")); } catch { }
            try { File.Delete(Path.Combine(dir, id + ".audio.wav")); } catch { }
            string frames = Path.Combine(dir, id + ".frames");
            try { if (Directory.Exists(frames)) Directory.Delete(frames, true); } catch { }
            string rec = Path.Combine(dir, id + ".rec");
            try { if (Directory.Exists(rec)) Directory.Delete(rec, true); } catch { }
            try
            {
                string note = Path.Combine(dir, id + ".md");
                if (!File.Exists(note)) return;
                string text = File.ReadAllText(note, Encoding.UTF8);
                text = Regex.Replace(text, @"(?m)^- 本地：.*$", "- 本地：已删除（看完即清理）");
                File.WriteAllText(note, text, new UTF8Encoding(false));
            }
            catch { }
        }

        public static string CleanPromptText(string s, int max)        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder b = new StringBuilder();
            bool space = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\r' || c == '\n' || c == '\t' || c == ' ') { space = b.Length > 0; continue; }
                if (char.IsControl(c)) continue;
                if (space) { b.Append(' '); space = false; }
                b.Append(c);
                if (max > 0 && b.Length >= max) break;
            }
            string r = b.ToString().Trim();
            // OCR 常把中文识别成“一 个 字 一 个 空 格”，把汉字之间的空白压掉。
            r = Regex.Replace(r, @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])", "");
            // 去掉抖音分享文案里常见的尾巴，避免模型把“复制打开抖音”当视频内容。
            string[] junk = new string[] { "复制此链接，打开Dou音搜索", "复制此链接，打开抖音搜索", "直接观看视频", "该作品在抖音" };
            for (int i = 0; i < junk.Length; i++)
            {
                int p = r.IndexOf(junk[i], StringComparison.Ordinal);
                if (p >= 0) r = r.Substring(0, p).Trim();
            }
            return r;
        }

        private static string Unb64(string s)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s ?? "")); }
            catch { return ""; }
        }
    }
}
