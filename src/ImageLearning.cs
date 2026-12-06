// 小小桌宠 · 抖音图片 / 图文学习
// 好友发来的单张图片、图集、图文卡片：先取图，交给本地视觉模型看，
// 再让聊天模型给一句评价，并把“理解 + 评价”沉淀成 data\image_learning\*.md。
// 图片本身只作本次识别用，识别完就删，长期只留文字笔记。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace XiaoxiaoZhuochong
{
    internal sealed class DouyinImageMessage
    {
        public string Kind = "图片";
        public string Text = "";
        public readonly List<string> Urls = new List<string>();
    }

    internal sealed class ImageUnderstandingResult
    {
        public string Id = "";
        public string Url = "";
        public string Title = "";
        public string Author = "";
        public string Contact = "";
        public string Kind = "图片";
        public string Context = "";
        public string Evaluation = "";
        public string LearnedAt = "";
        public int Count;
        public string[] Captions = new string[0];
        public string[] LocalPaths = new string[0];
    }

    internal static class ImageLogic
    {
        public static bool LooksLikeImagePreview(string preview)
        {
            string s = preview ?? "";
            if (s.IndexOf("[图片]", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("[图文]", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("[图集]", StringComparison.Ordinal) >= 0) return true;
            if (s.IndexOf("[照片]", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public static bool LooksLikeImageMessage(string text)
        {
            string s = text ?? "";
            if (LooksLikeImagePreview(s)) return true;
            // 旧消息可能只有“[分享] 标题”，没有“图文”二字；这里不硬认，
            // 真正判断以页面 DOM 里的 photosTag / 大图为准。
            return false;
        }

        public static bool IsImageIntent(string text)
        {
            string s = text ?? "";
            string[] words = new string[] {
                "图片", "图集", "图文", "照片", "那张图", "这张图", "发你的图",
                "刚才的图", "刚发的图", "看看图", "好看吗", "拍的"
            };
            for (int i = 0; i < words.Length; i++)
                if (s.IndexOf(words[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public static string AuthorFromText(string text)
        {
            string s = (text ?? "").Trim();
            int p = s.IndexOf("[图文]", StringComparison.Ordinal);
            if (p >= 0) s = s.Substring(p + 4).Trim();
            p = s.IndexOf("[图集]", StringComparison.Ordinal);
            if (p >= 0) s = s.Substring(p + 4).Trim();
            p = s.IndexOf("[图片]", StringComparison.Ordinal);
            if (p >= 0) s = s.Replace("[图片]", "").Trim();
            s = s.Trim(' ', '\t', '\r', '\n', '：', ':', '|');
            return VideoLogic.CleanPromptText(s, 40);
        }

        public static string HistoryLabel(string kind, string title, string author)
        {
            string who = !string.IsNullOrEmpty(title) ? title : author;
            if (!string.IsNullOrEmpty(who)) return "[" + kind + "] " + who;
            return "[" + kind + "]";
        }

        public static string BuildContext(ImageUnderstandingResult r)
        {
            if (r == null) return "";
            StringBuilder b = new StringBuilder();
            b.Append("【").Append(string.IsNullOrEmpty(r.Kind) ? "图片" : r.Kind).Append("】");
            if (!string.IsNullOrEmpty(r.Title)) b.Append("标题：").Append(VideoLogic.CleanPromptText(r.Title, 60)).Append("。");
            if (!string.IsNullOrEmpty(r.Author)) b.Append("作者：").Append(VideoLogic.CleanPromptText(r.Author, 40)).Append("。");
            if (r.Count > 0) b.Append("共").Append(r.Count).Append("张。");
            string body = "";
            if (r.Captions != null && r.Captions.Length > 0)
            {
                List<string> keep = new List<string>();
                for (int i = 0; i < r.Captions.Length && keep.Count < 4; i++)
                {
                    string s = VideoLogic.CleanPromptText(r.Captions[i], 90);
                    if (s.Length >= 3) keep.Add(s);
                }
                body = string.Join("；", keep.ToArray());
            }
            if (body.Length == 0) body = "只看到分享卡片/封面，没读出更多细节。";
            b.Append("画面内容：").Append(body).Append("。");
            return b.ToString();
        }

        public static string BestPiece(string[] captions)
        {
            if (captions == null || captions.Length == 0) return "";
            string[] clues = new string[] {
                "吃", "喝", "跳", "跑", "走", "坐", "拿", "穿", "笑", "哭", "抱", "打", "唱",
                "电脑", "手机", "雪", "狗", "猫", "桌", "门", "车", "球", "蛋糕", "花", "海"
            };
            string best = "";
            int bestScore = -1;
            for (int i = 0; i < captions.Length; i++)
            {
                string s = VideoLogic.CleanPromptText(captions[i], 90);
                if (s.Length < 3) continue;
                int score = 0;
                for (int k = 0; k < clues.Length; k++)
                    if (s.IndexOf(clues[k], StringComparison.Ordinal) >= 0) score++;
                if (score > bestScore) { bestScore = score; best = s; }
            }
            if (best.Length == 0) best = VideoLogic.CleanPromptText(captions[0], 50);
            string[] segs = best.Split(new char[] { '，', ',', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder compact = new StringBuilder();
            for (int i = 0; i < segs.Length; i++)
            {
                string seg = segs[i].Trim();
                if (seg.Length == 0) continue;
                bool keep = compact.Length == 0;
                for (int k = 0; k < clues.Length && !keep; k++)
                    if (seg.IndexOf(clues[k], StringComparison.Ordinal) >= 0) keep = true;
                if (!keep) continue;
                if (compact.Length > 0 && compact.Length + seg.Length + 1 > 28) break;
                if (compact.Length > 0) compact.Append('，');
                compact.Append(seg);
            }
            if (compact.Length > 0) best = compact.ToString();
            return VideoLogic.CleanPromptText(best, 32);
        }

        public static string Fallback(ImageUnderstandingResult r, string incoming)
        {
            string piece = BestPiece(r == null ? null : r.Captions);
            if (piece.Length > 0)
            {
                if (piece.IndexOf("聊天界面", StringComparison.Ordinal) >= 0
                    || piece.IndexOf("对话内容", StringComparison.Ordinal) >= 0
                    || piece.IndexOf("聊天记录", StringComparison.Ordinal) >= 0)
                    return "这张图是聊天截图吧，我这边只看到界面，没看清内容～";
                return ChatLogic.Shorten("图里" + piece + "，我觉得挺有意思～", 38);
            }
            if (IsImageIntent(incoming))
                return "图我看了，不过有点糊，你想让我看哪一处？";
            return "图我收到啦，等我慢慢看～";
        }

        public static bool ReplySpecific(string reply, ImageUnderstandingResult r)
        {
            if (string.IsNullOrEmpty(reply)) return false;
            string s = reply.Trim();
            if (s.Length < 5) return false;
            if (s.StartsWith("我看到", StringComparison.Ordinal)) return false;
            if (s.StartsWith("这张图", StringComparison.Ordinal) && s.IndexOf("看完啦", StringComparison.Ordinal) >= 0) return false;
            string[] captions = r == null ? null : r.Captions;
            if (captions == null || captions.Length == 0) return true;
            string low = s.ToLowerInvariant();
            for (int i = 0; i < captions.Length; i++)
            {
                string c = VideoLogic.CleanPromptText(captions[i], 90).ToLowerInvariant();
                for (int k = 0; k + 1 < c.Length; k++)
                {
                    if (!char.IsLetterOrDigit(c[k]) || !char.IsLetterOrDigit(c[k + 1])) continue;
                    if (low.IndexOf(c.Substring(k, 2), StringComparison.Ordinal) >= 0) return true;
                }
            }
            return false;
        }
    }

    internal sealed partial class PetWindow
    {
        private sealed class LearnedImage
        {
            public string Id = "";
            public string Title = "";
            public string Author = "";
            public string Url = "";
            public string Contact = "";
            public string LearnedAt = "";
            public string Kind = "图片";
            public string Context = "";
            public string Evaluation = "";
            public int Count;
        }

        private readonly object imageLearnGate = new object();
        private List<LearnedImage> learnedImages;
        private bool imageLearnLoaded;

        private string ImageLearnDirPath()
        {
            string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
            string dir = Path.Combine(root, "image_learning");
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private string ImageNotePath(string id)
        {
            string safe = ImageSafeId(id);
            return Path.Combine(ImageLearnDirPath(), safe + ".md");
        }

        private static string ImageSafeId(string id)
        {
            string s = id ?? "";
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < s.Length && b.Length < 40; i++)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
                    b.Append(c);
            }
            return b.Length == 0 ? "image" : b.ToString();
        }

        private void ImageLearningClear()
        {
            lock (imageLearnGate)
            {
                learnedImages.Clear();
                imageLearnLoaded = false;
            }
            try
            {
                string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
                string dir = Path.Combine(root, "image_learning");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        private bool ImageLearningHasId(string id)
        {
            try { return File.Exists(ImageNotePath(id)); } catch { return false; }
        }

        private void EnsureImageLearning()
        {
            lock (imageLearnGate)
            {
                if (imageLearnLoaded) return;
                imageLearnLoaded = true;
                learnedImages = new List<LearnedImage>();
                try
                {
                    string[] files = Directory.GetFiles(ImageLearnDirPath(), "*.md");
                    for (int i = 0; i < files.Length; i++)
                    {
                        try
                        {
                            LearnedImage n = ParseImageNote(files[i]);
                            if (n != null && n.Context.Length + n.Evaluation.Length > 0) learnedImages.Add(n);
                        }
                        catch { }
                    }
                }
                catch { }
                learnedImages.Sort(delegate(LearnedImage a, LearnedImage b)
                {
                    return string.Compare(b.LearnedAt, a.LearnedAt, StringComparison.Ordinal);
                });
            }
        }

        private static string ImageNoteValue(string line, string key)
        {
            string prefix = "- " + key + "：";
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) return "";
            return line.Substring(prefix.Length).Trim();
        }

        private LearnedImage ParseImageNote(string path)
        {
            LearnedImage n = new LearnedImage();
            n.Id = Path.GetFileNameWithoutExtension(path);
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                string v = ImageNoteValue(line, "标题"); if (v.Length > 0) { n.Title = v; continue; }
                v = ImageNoteValue(line, "作者"); if (v.Length > 0) { n.Author = v; continue; }
                v = ImageNoteValue(line, "链接"); if (v.Length > 0) { n.Url = v; continue; }
                v = ImageNoteValue(line, "会话"); if (v.Length > 0) { n.Contact = v; continue; }
                v = ImageNoteValue(line, "学习时间"); if (v.Length > 0) { n.LearnedAt = v; continue; }
                v = ImageNoteValue(line, "类型"); if (v.Length > 0) { n.Kind = v; continue; }
                v = ImageNoteValue(line, "图片数"); int count; if (v.Length > 0 && int.TryParse(v, out count)) { n.Count = count; continue; }
                v = ImageNoteValue(line, "理解"); if (v.Length > 0) { n.Context = v; continue; }
                v = ImageNoteValue(line, "评价"); if (v.Length > 0) { n.Evaluation = v; continue; }
            }
            return n;
        }

        private void SaveImageNote(ImageUnderstandingResult r, string contact, string incoming)
        {
            if (r == null) return;
            try
            {
                string path = ImageNotePath(r.Id);
                StringBuilder b = new StringBuilder();
                b.AppendLine("# 抖音图片 / 图文学习");
                b.AppendLine();
                b.AppendLine("- 学习时间：" + (string.IsNullOrEmpty(r.LearnedAt) ? DateTime.Now.ToString("yyyy-MM-dd HH:mm") : r.LearnedAt));
                b.AppendLine("- 来源：抖音私信");
                b.AppendLine("- 会话：" + (contact ?? ""));
                b.AppendLine("- 类型：" + (string.IsNullOrEmpty(r.Kind) ? "图片" : r.Kind));
                if (!string.IsNullOrEmpty(r.Title)) b.AppendLine("- 标题：" + r.Title);
                if (!string.IsNullOrEmpty(r.Author)) b.AppendLine("- 作者：" + r.Author);
                if (!string.IsNullOrEmpty(r.Url)) b.AppendLine("- 链接：" + r.Url);
                b.AppendLine("- 图片数：" + Math.Max(0, r.Count));
                b.AppendLine("- 理解：" + (r.Context ?? ""));
                b.AppendLine("- 评价：" + (r.Evaluation ?? ""));
                b.AppendLine("- 原始消息：" + (incoming ?? ""));
                File.WriteAllText(path, b.ToString(), Encoding.UTF8);
            }
            catch (Exception ex) { Log("image learn note fail " + ex.Message); }
        }

        private string ImageLearningBuildContext(string userText)
        {
            if (!ImageLogic.IsImageIntent(userText)) return "";
            EnsureImageLearning();
            List<LearnedImage> snapshot;
            lock (imageLearnGate) snapshot = new List<LearnedImage>(learnedImages);
            if (snapshot.Count == 0) return "";

            List<KeyValuePair<int, LearnedImage>> scored = new List<KeyValuePair<int, LearnedImage>>();
            for (int i = 0; i < snapshot.Count; i++)
            {
                int score = ImageLearningScore(userText, snapshot[i]);
                if (score > 0) scored.Add(new KeyValuePair<int, LearnedImage>(score, snapshot[i]));
            }
            scored.Sort(delegate(KeyValuePair<int, LearnedImage> a, KeyValuePair<int, LearnedImage> b)
            {
                return b.Key.CompareTo(a.Key);
            });

            List<LearnedImage> picked = new List<LearnedImage>();
            for (int i = 0; i < scored.Count && picked.Count < 2; i++) picked.Add(scored[i].Value);
            if (picked.Count == 0)
            {
                for (int i = 0; i < snapshot.Count && picked.Count < 2; i++) picked.Add(snapshot[i]);
            }
            if (picked.Count == 0) return "";

            StringBuilder sb = new StringBuilder();
            sb.Append("【我看过的抖音图片 / 图文】\n");
            for (int i = 0; i < picked.Count; i++)
            {
                LearnedImage n = picked[i];
                sb.Append("- 《").Append(string.IsNullOrEmpty(n.Title) ? n.Kind : n.Title).Append("》");
                if (!string.IsNullOrEmpty(n.Author)) sb.Append("（").Append(n.Author).Append("）");
                if (n.Count > 0) sb.Append(" ").Append(n.Count).Append("张");
                if (!string.IsNullOrEmpty(n.LearnedAt)) sb.Append(" 学习于 ").Append(n.LearnedAt);
                if (!string.IsNullOrEmpty(n.Context)) sb.Append("：理解：").Append(n.Context);
                if (!string.IsNullOrEmpty(n.Evaluation)) sb.Append("；评价：").Append(n.Evaluation);
                sb.Append('\n');
            }
            sb.Append("这些是我自己看过并记下的图；聊到图片/图文时可以自然提起，不要编造笔记里没有的细节。");
            string result = sb.ToString();
            if (result.Length > 1400) result = result.Substring(0, 1400) + "…";
            return result;
        }

        private static int ImageLearningScore(string userText, LearnedImage n)
        {
            if (string.IsNullOrEmpty(userText) || n == null) return 0;
            string text = userText.ToLowerInvariant();
            string title = (n.Title ?? "").ToLowerInvariant();
            string author = (n.Author ?? "").ToLowerInvariant();
            string body = (n.Title + " " + n.Author + " " + n.Context + " " + n.Evaluation).ToLowerInvariant();
            int score = 0;
            if (title.Length >= 2 && text.IndexOf(title, StringComparison.Ordinal) >= 0) score += 40;
            if (author.Length >= 2 && text.IndexOf(author, StringComparison.Ordinal) >= 0) score += 15;
            HashSet<string> grams = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < text.Length && grams.Count < 80; i++)
            {
                char a = text[i];
                char b = text[i + 1];
                if (!char.IsLetterOrDigit(a) || !char.IsLetterOrDigit(b)) continue;
                grams.Add(text.Substring(i, 2));
            }
            foreach (string g in grams)
            {
                if (title.IndexOf(g, StringComparison.Ordinal) >= 0) score += 3;
                else if (body.IndexOf(g, StringComparison.Ordinal) >= 0) score += 1;
            }
            return score;
        }

        private static byte[] ImageReadBytes(string source)
        {
            try
            {
                string s = (source ?? "").Trim();
                if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    int comma = s.IndexOf(',');
                    if (comma <= 0) return null;
                    string meta = s.Substring(5, comma - 5);
                    if (meta.IndexOf("base64", StringComparison.OrdinalIgnoreCase) < 0) return null;
                    return Convert.FromBase64String(s.Substring(comma + 1));
                }
                if (!s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(s);
                req.Method = "GET";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 30000;
                req.Proxy = null;
                req.KeepAlive = false;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36";
                req.Referer = "https://www.douyin.com/";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[8192];
                    int n;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > 12 * 1024 * 1024) return null;
                    }
                    return ms.ToArray();
                }
            }
            catch (Exception ex)
            {
                Log("image download fail " + ex.Message);
                return null;
            }
        }

        private static bool ImageSavePng(byte[] bytes, string path)
        {
            if (bytes == null || bytes.Length == 0) return false;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapDecoder dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (dec.Frames.Count == 0) return false;
                    BitmapFrame frame = dec.Frames[0];
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(frame);
                    using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                        enc.Save(fs);
                }
                return File.Exists(path) && new FileInfo(path).Length > 0;
            }
            catch (Exception ex)
            {
                Log("image decode fail " + ex.Message);
                return false;
            }
        }
    }
}
