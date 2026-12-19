// 小小桌宠 · 自我更新代码提案
// 本地模型根据 GitHub 源码写出一版候选程序后，先编译校验并放到 data\self_update\proposal；
// 在抖音问过主人、主人回复同意之前，不替换正在运行的程序。

using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class SelfUpdateProposal
    {
        public string Status = "";      // ready / asked / accepted / rejected / expired
        public DateTime CreatedAt = DateTime.MinValue;
        public DateTime AskedAt = DateTime.MinValue;
        public string Contact = "";
        public string Title = "";
        public string Summary = "";
        public string Question = "";
        public string SourceRepo = "";

        public static string ProposalDir(string dataDir)
        {
            return Path.Combine(SelfUpdateConfig.StateDir(dataDir), "proposal");
        }

        public static string PendingPath(string dataDir)
        {
            return Path.Combine(ProposalDir(dataDir), "pending.ini");
        }

        public static string CandidateExePath(string dataDir)
        {
            return Path.Combine(ProposalDir(dataDir), "candidate.exe");
        }

        public static string CodePath(string dataDir)
        {
            return Path.Combine(ProposalDir(dataDir), "SelfUpdateGenerated.cs");
        }

        public static string ApplyLogPath(string dataDir)
        {
            return Path.Combine(ProposalDir(dataDir), "apply.log");
        }

        public static SelfUpdateProposal Load(string dataDir)
        {
            try
            {
                string path = PendingPath(dataDir);
                if (!File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                SelfUpdateProposal p = new SelfUpdateProposal();
                bool any = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = (lines[i] ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    any = true;
                    if (k == "status") p.Status = v;
                    else if (k == "created") p.CreatedAt = ParseTime(v);
                    else if (k == "asked_at") p.AskedAt = ParseTime(v);
                    else if (k == "contact") p.Contact = v;
                    else if (k == "title") p.Title = v;
                    else if (k == "summary") p.Summary = v;
                    else if (k == "question") p.Question = v;
                    else if (k == "source_repo") p.SourceRepo = v;
                }
                return any && p.Status.Length > 0 ? p : null;
            }
            catch { return null; }
        }

        public void Save(string dataDir)
        {
            try
            {
                string dir = ProposalDir(dataDir);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string[] lines = new string[]
                {
                    "# 小小桌宠 · 待确认的自更新提案",
                    "status=" + (Status ?? ""),
                    "created=" + FormatTime(CreatedAt),
                    "asked_at=" + FormatTime(AskedAt),
                    "contact=" + (Contact ?? ""),
                    "title=" + (Title ?? ""),
                    "summary=" + (Summary ?? ""),
                    "question=" + (Question ?? ""),
                    "source_repo=" + (SourceRepo ?? ""),
                };
                string path = PendingPath(dataDir);
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                if (Settings.LogSink != null) Settings.LogSink("selfupdate proposal save fail " + ex.Message);
            }
        }

        /// <summary>清掉待确认的提案、候选 exe 和候选源码；不动已经装好的 src\SelfUpdateGenerated.cs。</summary>
        public static void Clear(string dataDir)
        {
            try
            {
                string[] files = new string[] { PendingPath(dataDir), CandidateExePath(dataDir), CodePath(dataDir) };
                for (int i = 0; i < files.Length; i++)
                    if (File.Exists(files[i])) File.Delete(files[i]);
            }
            catch { }
        }

        private static DateTime ParseTime(string value)
        {
            DateTime t;
            if (!string.IsNullOrEmpty(value)
                && DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                return t;
            return DateTime.MinValue;
        }

        private static string FormatTime(DateTime t)
        {
            if (t == DateTime.MinValue) return "";
            return t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
    }
}