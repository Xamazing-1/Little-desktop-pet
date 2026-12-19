// 小小桌宠 · 自我更新状态（data\self_update\state.ini）
// 记住开关、上次学习时间、看过的仓库、学到的短句，以及本地模型的小幅调参值。
// 所有值都限制在安全范围里，坏了只回退默认值，不影响启动。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class SelfUpdateConfig
    {
        public bool Enabled = true;
        public bool CodeUpdatesEnabled = true;
        public bool AskOnDouyin = true;
        public DateTime LastRunAt = DateTime.MinValue;
        public DateTime LastAttemptAt = DateTime.MinValue;
        public DateTime LastProposalAt = DateTime.MinValue;
        public int Runs = 0;
        public int Cycle = 0;
        public int ProposalsMade = 0;

        public int ContextSize = SelfUpdateLogic.DefaultContextSize;
        public double Temperature = SelfUpdateLogic.DefaultTemperature;
        public double TopP = SelfUpdateLogic.DefaultTopP;
        public int TopK = SelfUpdateLogic.DefaultTopK;
        public double FrequencyPenalty = SelfUpdateLogic.DefaultFrequencyPenalty;

        public readonly List<string> SeenRepos = new List<string>();
        public readonly List<string> MemoryNotes = new List<string>();
        public readonly List<string> EmotionNotes = new List<string>();
        public readonly List<string> ArchitectureNotes = new List<string>();
        public readonly List<string> PromptNotes = new List<string>();
        public readonly List<string> LastSources = new List<string>();

        public static string StateDir(string dataDir)
        {
            string root = string.IsNullOrEmpty(dataDir)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data")
                : dataDir;
            return Path.Combine(root, "self_update");
        }

        public static string StatePath(string dataDir)
        {
            return Path.Combine(StateDir(dataDir), "state.ini");
        }

        public static string ReportPath(string dataDir)
        {
            return Path.Combine(StateDir(dataDir), "report.md");
        }

        public static string HistoryPath(string dataDir)
        {
            return Path.Combine(StateDir(dataDir), "history.log");
        }

        public static SelfUpdateConfig Load(string dataDir)
        {
            SelfUpdateConfig c = new SelfUpdateConfig();
            try
            {
                string path = StatePath(dataDir);
                if (!File.Exists(path)) return c;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = (lines[i] ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "enabled") c.Enabled = v != "0";
                    else if (k == "code_updates") c.CodeUpdatesEnabled = v != "0";
                    else if (k == "ask_douyin") c.AskOnDouyin = v != "0";
                    else if (k == "last_run") c.LastRunAt = ParseTime(v);
                    else if (k == "last_attempt") c.LastAttemptAt = ParseTime(v);
                    else if (k == "last_proposal") c.LastProposalAt = ParseTime(v);
                    else if (k == "proposals_made") { int n; if (int.TryParse(v, out n)) c.ProposalsMade = Math.Max(0, n); }
                    else if (k == "runs") { int n; if (int.TryParse(v, out n)) c.Runs = Math.Max(0, n); }
                    else if (k == "cycle") { int n; if (int.TryParse(v, out n)) c.Cycle = Math.Max(0, n); }
                    else if (k == "context") { int n; if (int.TryParse(v, out n)) c.ContextSize = SelfUpdateLogic.ClampContextSize(n); }
                    else if (k == "temperature") { double d; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) c.Temperature = SelfUpdateLogic.ClampTemperature(d); }
                    else if (k == "top_p") { double d; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) c.TopP = SelfUpdateLogic.ClampTopP(d); }
                    else if (k == "top_k") { int n; if (int.TryParse(v, out n)) c.TopK = SelfUpdateLogic.ClampTopK(n); }
                    else if (k == "frequency_penalty") { double d; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) c.FrequencyPenalty = SelfUpdateLogic.ClampFrequencyPenalty(d); }
                    else if (k == "seen_repos") FillList(c.SeenRepos, v);
                    else if (k == "memory_notes") FillNotes(c.MemoryNotes, v);
                    else if (k == "emotion_notes") FillNotes(c.EmotionNotes, v);
                    else if (k == "architecture_notes") FillNotes(c.ArchitectureNotes, v);
                    else if (k == "prompt_notes") FillNotes(c.PromptNotes, v);
                    else if (k == "last_sources") FillList(c.LastSources, v);
                }
            }
            catch { }
            return c;
        }

        public void Save(string dataDir)
        {
            try
            {
                string dir = StateDir(dataDir);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string[] lines = new string[]
                {
                    "# 小小桌宠 · 自我更新状态",
                    "enabled=" + (Enabled ? "1" : "0"),
                    "code_updates=" + (CodeUpdatesEnabled ? "1" : "0"),
                    "ask_douyin=" + (AskOnDouyin ? "1" : "0"),
                    "last_run=" + FormatTime(LastRunAt),
                    "last_attempt=" + FormatTime(LastAttemptAt),
                    "last_proposal=" + FormatTime(LastProposalAt),
                    "proposals_made=" + ProposalsMade.ToString(CultureInfo.InvariantCulture),
                    "runs=" + Runs.ToString(CultureInfo.InvariantCulture),
                    "cycle=" + Cycle.ToString(CultureInfo.InvariantCulture),
                    "context=" + ContextSize.ToString(CultureInfo.InvariantCulture),
                    "temperature=" + Temperature.ToString("0.###", CultureInfo.InvariantCulture),
                    "top_p=" + TopP.ToString("0.###", CultureInfo.InvariantCulture),
                    "top_k=" + TopK.ToString(CultureInfo.InvariantCulture),
                    "frequency_penalty=" + FrequencyPenalty.ToString("0.###", CultureInfo.InvariantCulture),
                    "seen_repos=" + JoinList(SeenRepos, 240),
                    "memory_notes=" + JoinList(MemoryNotes, SelfUpdateLogic.MaxNotesPerCategory),
                    "emotion_notes=" + JoinList(EmotionNotes, SelfUpdateLogic.MaxNotesPerCategory),
                    "architecture_notes=" + JoinList(ArchitectureNotes, SelfUpdateLogic.MaxNotesPerCategory),
                    "prompt_notes=" + JoinList(PromptNotes, SelfUpdateLogic.MaxPromptNotes),
                    "last_sources=" + JoinList(LastSources, 3),
                };
                string path = StatePath(dataDir);
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                if (Settings.LogSink != null) Settings.LogSink("selfupdate save fail " + ex.Message);
            }
        }

        private static void FillList(List<string> list, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            string[] parts = value.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                string v = (parts[i] ?? "").Trim();
                if (v.Length > 0) list.Add(v);
            }
        }

        private static void FillNotes(List<string> list, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            string[] parts = value.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                string v = SelfUpdateLogic.CleanNote(parts[i]);
                if (v.Length > 0) list.Add(v);
            }
        }

        private static string JoinList(IList<string> list, int max)
        {
            if (list == null || list.Count == 0) return "";
            int start = Math.Max(0, list.Count - max);
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < list.Count; i++)
            {
                string v = SelfUpdateLogic.CleanOneLine(list[i], 200);
                if (v.Length == 0) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(v);
            }
            return sb.ToString();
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