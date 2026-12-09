// 小小桌宠 · 本地视觉引擎（llama.cpp + Qwen2.5-VL）
// 文本模型和视觉模型分开跑：文本模型继续用 18099，视觉模型按需在 18100 起一个。
// 视觉模型只在“需要看画面”时启动，默认放 CPU，避免和 9B 文本模型抢 8GB 显存。
// 模型文件放 models\vision\：一个主模型 gguf + 一个 mmproj gguf；缺任何一个就安静地跳过。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace XiaoxiaoZhuochong
{
    internal static class VisionEngine
    {
        public const int DefaultPort = 18100;
        public const int MaxCaptionChars = 90;

        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        private static Process proc;
        private static int starting;      // 1 = 有线程正在启动，避免并发起两个
        private static string lastError = "";

        public static bool Enabled = true;
        public static string PreferredModel = "";
        public static string PreferredMmproj = "";
        public static int GpuLayers = 0;
        public static int MaxFrames = 2;
        public static int Port = DefaultPort;

        public static string ModelDir { get { return Path.Combine(AppDir, "models", "vision"); } }
        public static string RuntimeDir { get { return Path.Combine(AppDir, "runtime", "llama"); } }
        public static string BaseUrl { get { return "http://127.0.0.1:" + Port; } }
        public static string LastError { get { return lastError; } }

        public static bool Running
        {
            get { return proc != null && !proc.HasExited; }
        }

        public static bool Available
        {
            get { return FindModel().Length > 0 && FindMmproj().Length > 0 && FindServer().Length > 0; }
        }

        /// <summary>主模型：优先 settings 指定，其次 models\vision 下第一个非 mmproj 的 gguf。</summary>
        public static string FindModel()
        {
            try
            {
                if (!Directory.Exists(ModelDir)) return "";
                if (!string.IsNullOrEmpty(PreferredModel))
                {
                    string pick = Path.Combine(ModelDir, PreferredModel);
                    if (File.Exists(pick)) return pick;
                }
                string[] files = Directory.GetFiles(ModelDir, "*.gguf");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    if (name.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase)) continue;
                    return files[i];
                }
            }
            catch { }
            return "";
        }

        /// <summary>视觉投影文件：优先 settings 指定，否则找 mmproj*.gguf。</summary>
        public static string FindMmproj()
        {
            try
            {
                if (!Directory.Exists(ModelDir)) return "";
                if (!string.IsNullOrEmpty(PreferredMmproj))
                {
                    string pick = Path.Combine(ModelDir, PreferredMmproj);
                    if (File.Exists(pick)) return pick;
                }
                string[] files = Directory.GetFiles(ModelDir, "mmproj*.gguf");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                if (files.Length > 0) return files[0];
            }
            catch { }
            return "";
        }

        public static string FindServer()
        {
            try
            {
                string p = Path.Combine(RuntimeDir, "llama-server.exe");
                if (File.Exists(p)) return p;
                if (Directory.Exists(RuntimeDir))
                {
                    string[] found = Directory.GetFiles(RuntimeDir, "llama-server.exe", SearchOption.AllDirectories);
                    if (found.Length > 0) return found[0];
                }
            }
            catch { }
            return "";
        }

        /// <summary>只在需要看画面时调用；模型文件不齐会返回 false，不影响原来的文字/OCR/ASR 回复。</summary>
        public static bool EnsureStarted(out string err)
        {
            err = "";
            if (!Enabled)
            {
                err = "视觉功能已在 settings.ini 关闭。";
                lastError = err;
                return false;
            }

            if (Running)
            {
                if (Healthy())
                {
                    err = "";
                    return true;
                }
                // 进程还在，但可能仍在加载；给它一点时间，不要重复起第二个。
                if (WaitHealthy(25)) { err = ""; return true; }
                Stop();
            }

            if (Interlocked.CompareExchange(ref starting, 1, 0) != 0)
            {
                for (int i = 0; i < 240; i++)
                {
                    Thread.Sleep(500);
                    if (Running && Healthy()) { err = ""; return true; }
                    if (starting == 0) break;
                }
                err = lastError.Length > 0 ? lastError : "视觉模型还在启动，稍等一下。";
                return false;
            }

            try
            {
                string exe = FindServer();
                string model = FindModel();
                string mmproj = FindMmproj();
                if (exe.Length == 0)
                {
                    err = "找不到 runtime\\llama\\llama-server.exe，视觉模型运行库没装好。";
                    lastError = err;
                    return false;
                }
                if (model.Length == 0 || mmproj.Length == 0)
                {
                    err = "视觉模型未安装：把主模型和 mmproj 放到 models\\vision\\ 下。";
                    lastError = err;
                    return false;
                }

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = "-m " + Q(model)
                    + " --mmproj " + Q(mmproj)
                    + " --host 127.0.0.1 --port " + Port
                    + " -c 4096 -ngl " + Math.Max(0, GpuLayers) + " -t 8 --jinja"
                    + " --image-min-tokens 1024";
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                proc = Process.Start(psi);
                if (proc == null)
                {
                    err = "视觉模型进程没能启动。";
                    lastError = err;
                    return false;
                }

                // 3B 模型在 CPU 上首次加载一般 10~40 秒；留足时间，别在冷启动时判死刑。
                DateTime until = DateTime.Now.AddSeconds(180);
                while (DateTime.Now < until)
                {
                    if (proc.HasExited)
                    {
                        err = "视觉模型进程退出了（退出码 " + proc.ExitCode + "），多半是模型文件不匹配或内存不够。";
                        Log("vision server exit code=" + proc.ExitCode);
                        proc = null;
                        lastError = err;
                        return false;
                    }
                    if (Healthy())
                    {
                        Log("vision server up pid=" + proc.Id + " port=" + Port);
                        lastError = "";
                        return true;
                    }
                    Thread.Sleep(1000);
                }
                err = "视觉模型启动超时（180 秒）。";
                lastError = err;
                return false;
            }
            catch (Exception ex)
            {
                err = "启动视觉模型失败：" + ex.Message;
                lastError = err;
                Log("vision start fail " + ex.Message);
                return false;
            }
            finally
            {
                Interlocked.Exchange(ref starting, 0);
            }
        }

        public static bool EnsureStarted()
        {
            string err;
            return EnsureStarted(out err);
        }

        /// <summary>看一张图，返回一句中文画面描述；失败返回空串，不抛异常到聊天链路。</summary>
        public static string DescribeImage(string imagePath)
        {
            string prompt = "请只描述这张图里能直接看到的内容，用一句中文，不超过45个字。"
                + "说清楚：画面里有没有人、动物或角色，他们在做什么，主要物品和环境是什么。"
                + "不要猜测画面外的剧情，不要读字幕，不要评论，不要用“这张图”开头。";
            return DescribeImageCore(imagePath, prompt, 140, 45, "画面描述");
        }

        /// <summary>看抖音详情页截图，只判断视频类型；失败时返回空串，交给关键词规则兜底。</summary>
        public static string DescribeVideoCategory(string imagePath)
        {
            string prompt = "这是一张抖音视频详情页截图。只看画面和页面上能直接看到的标题、话题、文案，"
                + "判断它主要属于哪一类视频。只回答一个类别，从这些里选："
                + "美食、萌宠、搞笑、舞蹈、音乐、游戏、影视、知识、旅行、运动、美妆穿搭、情感、科技数码、生活、其他。"
                + "不要解释，不要加标点，不要回答“这张图”。";
            string s = DescribeImageCore(imagePath, prompt, 32, 20, "详情分类");
            if (s.Length == 0) return "";
            s = s.Replace("。", "").Replace("，", "").Replace("、", "").Trim();
            string[] known = new string[] { "美食", "萌宠", "搞笑", "舞蹈", "音乐", "游戏", "影视", "知识", "旅行", "运动", "美妆穿搭", "情感", "科技数码", "生活", "其他" };
            for (int i = 0; i < known.Length; i++)
                if (s.IndexOf(known[i], StringComparison.Ordinal) >= 0) return known[i];
            return VideoLogic.CleanPromptText(s, 8);
        }

        private static string DescribeImageCore(string imagePath, string prompt, int maxTokens, int maxChars, string tag)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return "";
            string err;
            if (!EnsureStarted(out err))
            {
                Log("vision unavailable " + err);
                return "";
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(imagePath);
                if (bytes.Length == 0 || bytes.Length > 12 * 1024 * 1024) return "";
                string b64 = Convert.ToBase64String(bytes);
                string mime = imagePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";

                StringBuilder json = new StringBuilder(b64.Length + 1024);
                json.Append("{\"model\":\"qwen2.5-vl\",\"stream\":false,\"temperature\":0.1,\"max_tokens\":").Append(maxTokens).Append(",");
                json.Append("\"messages\":[{\"role\":\"user\",\"content\":[");
                json.Append("{\"type\":\"text\",\"text\":\"").Append(ChatLogic.Escape(prompt)).Append("\"},");
                json.Append("{\"type\":\"image_url\",\"image_url\":{\"url\":\"data:").Append(mime).Append(";base64,").Append(b64).Append("\"}}");
                json.Append("]}]}");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(BaseUrl + "/v1/chat/completions");
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Accept = "application/json";
                req.Timeout = 120000;
                req.ReadWriteTimeout = 180000;
                req.Proxy = null;
                req.KeepAlive = false;
                byte[] body = Encoding.UTF8.GetBytes(json.ToString());
                req.ContentLength = body.Length;
                using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string raw = sr.ReadToEnd();
                    string content = ChatLogic.StripThink(ChatLogic.ResponseContent(raw));
                    content = CleanCaption(content);
                    if (content.Length > maxChars) content = content.Substring(0, maxChars).Trim();
                    if (content.Length > 0) return content;
                }
            }
            catch (Exception ex)
            {
                Log("vision " + tag + " fail " + ex.Message);
            }
            return "";
        }

        /// <summary>依次看几张关键帧，去重并拼成一段画面摘要。最多 MaxFrames 张，避免一段视频等太久。</summary>
        public static string DescribeFrames(IList<string> paths)
        {
            if (paths == null || paths.Count == 0) return "";
            int limit = MaxFrames <= 0 ? 1 : MaxFrames;
            List<string> caps = new List<string>();
            for (int i = 0; i < paths.Count && caps.Count < limit; i++)
            {
                string cap = DescribeImage(paths[i]);
                if (cap.Length < 4) continue;
                bool dup = false;
                for (int k = 0; k < caps.Count; k++)
                {
                    if (SameCaption(caps[k], cap)) { dup = true; break; }
                }
                if (!dup) caps.Add(cap);
            }
            if (caps.Count == 0) return "";
            return VideoLogic.CleanPromptText(string.Join("；", caps.ToArray()), 240);
        }

        private static bool SameCaption(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (a == b) return true;
            int n = Math.Min(a.Length, b.Length);
            int same = 0;
            for (int i = 0; i < n; i++) if (a[i] == b[i]) same++;
            return n >= 10 && same * 100 / n >= 75;
        }

        private static string CleanCaption(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            s = s.Trim('"', '“', '”', '「', '」', ' ');
            // 有些模型会把整句包在“画面描述：”里，去掉这个前缀，别让聊天模型学成固定开头。
            string[] prefixes = new string[] {
                "画面描述：", "画面内容：", "描述：",
                "画面中，", "画面中：", "画面中",
                "画面里，", "画面里：", "画面里",
                "视频中，", "视频中：", "视频中",
                "视频里，", "视频里：", "视频里",
                "图中，", "图中：", "图中",
                "图片中，", "图片中：", "图片中",
                "这张图显示", "这张图片显示"
            };
            for (int i = 0; i < prefixes.Length; i++)
                if (s.StartsWith(prefixes[i], StringComparison.Ordinal))
                    s = s.Substring(prefixes[i].Length).Trim();
            s = s.TrimEnd('。', '，', '；', ';', ',', ' ');
            return VideoLogic.CleanPromptText(s, MaxCaptionChars);
        }

        private static bool Healthy()
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(BaseUrl + "/health");
                req.Timeout = 1500;
                req.ReadWriteTimeout = 1500;
                req.Proxy = null;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    return resp.StatusCode == HttpStatusCode.OK;
            }
            catch { return false; }
        }

        private static bool WaitHealthy(int seconds)
        {
            DateTime until = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < until)
            {
                if (proc == null || proc.HasExited) return false;
                if (Healthy()) return true;
                Thread.Sleep(1000);
            }
            return false;
        }

        public static void Stop()
        {
            try
            {
                if (proc != null && !proc.HasExited)
                {
                    proc.Kill();
                    proc.WaitForExit(3000);
                }
            }
            catch { }
            proc = null;
        }

        private static string Q(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
        }

        private static void Log(string msg)
        {
            if (Settings.LogSink != null) Settings.LogSink("vision " + msg);
        }
    }
}
