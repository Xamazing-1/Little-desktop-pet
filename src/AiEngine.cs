// 小小桌宠 · 本地对话组件（llama.cpp 的 llama-server）
// 只在需要说话时把 llama-server.exe 拉起来，问完就留着复用；退出桌宠时一起收掉。
// 这里不碰 WPF，只做：找文件、起进程、等 /health、杀进程。

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

namespace XiaoxiaoZhuochong
{
    internal static class AiEngine
    {
        public const int Port = 18099;
        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;

        private static Process proc;
        private static int starting;      // 1 = 有线程正在启动，避免并发起两个
        private static string lastError = "";

        public static string ModelDir { get { return Path.Combine(AppDir, "models"); } }
        public static string RuntimeDir { get { return Path.Combine(AppDir, "runtime", "llama"); } }

        public static string BaseUrl { get { return "http://127.0.0.1:" + Port; } }

        /// <summary>settings.ini 里 [ai] ai_model= 指定的文件名；空 = 优先默认文件，再取第一个。</summary>
        public static string PreferredModel = "";

        /// <summary>对话上下文窗口，由自我更新小幅调整；下次拉起 llama-server 时生效。</summary>
        public static int ContextSize = 8192;

        public static bool Running
        {
            get { return proc != null && !proc.HasExited; }
        }

        public static string LastError { get { return lastError; } }

        /// <summary>优先默认文件，其次 models 目录下第一个 gguf；没有就返回空串。</summary>
        public static string FindModel()
        {
            try
            {
                if (!Directory.Exists(ModelDir)) return "";
                if (PreferredModel.Length > 0)
                {
                    string pick = Path.Combine(ModelDir, PreferredModel);
                    if (File.Exists(pick)) return pick;
                }
                string qwen = Path.Combine(ModelDir, "Qwen3.5-9B-Q4_K_M.gguf");
                if (File.Exists(qwen)) return qwen;
                string[] files = Directory.GetFiles(ModelDir, "*.gguf");
                if (files.Length == 0) return "";
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                return files[0];
            }
            catch { return ""; }
        }

        /// <summary>llama-server.exe 的位置（zip 解压后就在 runtime\llama 根目录）。</summary>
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

        /// <summary>已经在跑就直接返回 true；否则起一个并等到 /health 通。</summary>
        public static bool EnsureStarted(out string err)
        {
            err = "";
            if (Running) return true;

            if (Interlocked.CompareExchange(ref starting, 1, 0) != 0)
            {
                // 另一个线程正在启动：等它（最多 120 秒）
                for (int i = 0; i < 240; i++)
                {
                    Thread.Sleep(500);
                    if (Running) return true;
                    if (starting == 0) break;
                }
                err = lastError.Length > 0 ? lastError : "我还没准备好，稍等一下再发。";
                return false;
            }

            try
            {
                string exe = FindServer();
                string model = FindModel();
                if (exe.Length == 0) { err = "找不到 runtime\\llama\\llama-server.exe，对话组件还没装好。"; return false; }
                if (model.Length == 0) { err = "models 目录里没有可用的对话文件。"; return false; }

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = "-m \"" + model + "\""
                    + " --host 127.0.0.1 --port " + Port
                    + " -c " + Math.Max(4096, Math.Min(16384, ContextSize)) + " -ngl 99 -t 8 --jinja";
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                proc = Process.Start(psi);
                if (proc == null) { err = "对话组件没能启动。"; return false; }

                // 9B 首次加载要读 5.7GB，冷启动 30~90 秒都正常；最多等 150 秒
                DateTime until = DateTime.Now.AddSeconds(150);
                while (DateTime.Now < until)
                {
                    if (proc.HasExited)
                    {
                        err = "对话组件退出了（退出码 " + proc.ExitCode + "），多半是显存/内存不够。";
                        Log("ai server exit code=" + proc.ExitCode);
                        proc = null;
                        return false;
                    }
                    if (Healthy()) { Log("ai server up pid=" + proc.Id); return true; }
                    Thread.Sleep(1000);
                }
                err = "对话组件启动超时（150 秒）。可以先用任务管理器看看 llama-server 是否卡在加载。";
                return false;
            }
            catch (Exception ex)
            {
                err = "启动本地对话组件失败：" + ex.Message;
                Log("ai start fail " + ex.Message);
                return false;
            }
            finally
            {
                lastError = err;
                Interlocked.Exchange(ref starting, 0);
            }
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

        private static void Log(string msg)
        {
            if (Settings.LogSink != null) Settings.LogSink("ai " + msg);
        }
    }
}
