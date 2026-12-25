// 小小桌宠 · 自我更新纯逻辑（不碰 WPF、不直接联网，方便单元测试）
// 每 30 分钟按「AI 记忆 / AI 情绪 / AI 架构」三个方向在 GitHub 找资料，
// 交给本地模型提炼成几句能落地的小改进，再决定聊天提示词和本地模型参数要不要微调。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace XiaoxiaoZhuochong
{
    internal sealed class GitHubRepoInfo
    {
        public string FullName = "";
        public string Description = "";
        public string HtmlUrl = "";
        public string DefaultBranch = "main";
        public string Language = "";
        public string Topics = "";
        public int Stars;
        public string Topic = "";
    }

    internal sealed class SelfUpdateLearning
    {
        public readonly List<string> MemoryNotes = new List<string>();
        public readonly List<string> EmotionNotes = new List<string>();
        public readonly List<string> ArchitectureNotes = new List<string>();
        public readonly List<string> PromptNotes = new List<string>();

        public bool TuningSpecified;
        public double Temperature = -1;
        public double TopP = -1;
        public int TopK = -1;
        public double FrequencyPenalty = -1;
        public int ContextSize = -1;
    }

    internal sealed class GitHubCodeFile
    {
        public string Path = "";
        public int Size;
    }

    internal sealed class SelfUpdateCodeProposal
    {
        public string Title = "";
        public string Summary = "";
        public string Code = "";
    }

    internal static class SelfUpdateLogic
    {
        public const int IntervalMinutes = 30;
        public const int MaxSourcesPerRun = 4;
        public const int MaxCodeFilesPerRepo = 2;
        public const int MaxCodeChars = 1300;
        public const int MaxCodeProposalChars = 6500;
        public const int ProposalCooldownHours = 6;
        public const int MaxNotesPerCategory = 8;
        public const int MaxPromptNotes = 8;
        public const int MaxReadmeChars = 1200;
        public const int MaxContextChars = 520;
        public const int DefaultContextSize = 8192;
        public const double DefaultTemperature = 0.9;
        public const double DefaultTopP = 0.9;
        public const int DefaultTopK = 50;
        public const double DefaultFrequencyPenalty = 0.3;

        private static readonly string[] MemoryQueries = new string[]
        {
            "ai agent memory", "llm long term memory", "ai memory architecture", "memory llm agent"
        };
        private static readonly string[] EmotionQueries = new string[]
        {
            "ai emotion", "llm emotion", "affective computing ai", "emotion ai companion"
        };
        private static readonly string[] ArchitectureQueries = new string[]
        {
            "ai agent architecture", "llm agent architecture", "ai architecture", "context engineering llm"
        };
        private static readonly string[] FeatureQueries = new string[]
        {
            "ai desktop pet", "ai companion open source", "llm agent tool use", "self improving ai agent",
            "ai chat sticker", "chatbot emoji reply"
        };

        public static string BuildSearchUrl(string query, int page)
        {
            if (page < 1) page = 1;
            if (page > 10) page = 10;
            return "https://api.github.com/search/repositories?q=" + Uri.EscapeDataString(query ?? "")
                + "&sort=stars&order=desc&per_page=6&page=" + page.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>每次轮换关键词，记忆 / 情绪 / 架构 / 新功能各搜一条，避免 30 分钟后搜到完全相同的结果。</summary>
        public static string[] BuildSearchQueries(int cycle)
        {
            int i = cycle < 0 ? -cycle : cycle;
            string[] result = new string[4];
            result[0] = MemoryQueries[i % MemoryQueries.Length];
            result[1] = EmotionQueries[(i + 1) % EmotionQueries.Length];
            result[2] = ArchitectureQueries[(i + 2) % ArchitectureQueries.Length];
            result[3] = FeatureQueries[(i + 3) % FeatureQueries.Length];
            return result;
        }

        public static string[] TopicLabels = new string[] { "AI 记忆", "AI 情绪", "AI 架构", "AI 新功能" };

        public static List<GitHubRepoInfo> ParseGithubSearch(string json, int max)
        {
            List<GitHubRepoInfo> result = new List<GitHubRepoInfo>();
            try
            {
                Dictionary<string, object> root = MiniJson.AsObject(MiniJson.Parse(json));
                if (root == null) return result;
                List<object> items = MiniJson.AsArray(root.ContainsKey("items") ? root["items"] : null);
                if (items == null) return result;
                for (int i = 0; i < items.Count && result.Count < max; i++)
                {
                    Dictionary<string, object> item = MiniJson.AsObject(items[i]);
                    if (item == null) continue;
                    string full = MiniJson.GetString(item, "full_name").Trim();
                    if (full.Length == 0) continue;
                    GitHubRepoInfo repo = new GitHubRepoInfo();
                    repo.FullName = full;
                    repo.Description = CleanOneLine(MiniJson.GetString(item, "description"), 180);
                    repo.HtmlUrl = MiniJson.GetString(item, "html_url");
                    repo.DefaultBranch = MiniJson.GetString(item, "default_branch");
                    if (repo.DefaultBranch.Length == 0) repo.DefaultBranch = "main";
                    repo.Language = MiniJson.GetString(item, "language");
                    repo.Stars = MiniJson.GetInt(item, "stargazers_count", 0);
                    List<object> topics = MiniJson.AsArray(item.ContainsKey("topics") ? item["topics"] : null);
                    if (topics != null)
                    {
                        StringBuilder ts = new StringBuilder();
                        for (int k = 0; k < topics.Count && k < 6; k++)
                        {
                            string t = topics[k] as string;
                            if (string.IsNullOrEmpty(t)) continue;
                            if (ts.Length > 0) ts.Append(", ");
                            ts.Append(t);
                        }
                        repo.Topics = ts.ToString();
                    }
                    result.Add(repo);
                }
            }
            catch { }
            return result;
        }

        public static string ReadmeUrl(GitHubRepoInfo repo)
        {
            if (repo == null || string.IsNullOrEmpty(repo.FullName)) return "";
            string branch = string.IsNullOrEmpty(repo.DefaultBranch) ? "main" : repo.DefaultBranch;
            return "https://raw.githubusercontent.com/" + repo.FullName + "/" + branch + "/README.md";
        }

        /// <summary>raw.githubusercontent 不通时，改走 GitHub API 取 README 原文。</summary>
        public static string ApiReadmeUrl(GitHubRepoInfo repo)
        {
            if (repo == null || string.IsNullOrEmpty(repo.FullName)) return "";
            return "https://api.github.com/repos/" + repo.FullName + "/readme";
        }

        public static string TreeUrl(GitHubRepoInfo repo)
        {
            if (repo == null || string.IsNullOrEmpty(repo.FullName)) return "";
            string branch = string.IsNullOrEmpty(repo.DefaultBranch) ? "main" : repo.DefaultBranch;
            return "https://api.github.com/repos/" + repo.FullName + "/git/trees/" + Uri.EscapeDataString(branch) + "?recursive=1";
        }

        public static string ApiContentUrl(GitHubRepoInfo repo, string path)
        {
            if (repo == null || string.IsNullOrEmpty(repo.FullName) || string.IsNullOrEmpty(path)) return "";
            string branch = string.IsNullOrEmpty(repo.DefaultBranch) ? "main" : repo.DefaultBranch;
            string[] parts = path.Replace('\\', '/').Split('/');
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                if (sb.Length > 0) sb.Append('/');
                sb.Append(Uri.EscapeDataString(parts[i]));
            }
            return "https://api.github.com/repos/" + repo.FullName + "/contents/" + sb.ToString()
                + "?ref=" + Uri.EscapeDataString(branch);
        }

        /// <summary>从 GitHub git/trees 响应里挑几份适合阅读的源码文件（优先和记忆、情绪、架构相关的路径）。</summary>
        public static List<GitHubCodeFile> PickCodeFiles(string treeJson, int maxFiles)
        {
            List<GitHubCodeFile> all = new List<GitHubCodeFile>();
            if (maxFiles < 1) maxFiles = 1;
            try
            {
                Dictionary<string, object> root = MiniJson.AsObject(MiniJson.Parse(treeJson));
                if (root == null) return all;
                List<object> tree = MiniJson.AsArray(root.ContainsKey("tree") ? root["tree"] : null);
                if (tree == null) return all;
                for (int i = 0; i < tree.Count; i++)
                {
                    Dictionary<string, object> item = MiniJson.AsObject(tree[i]);
                    if (item == null) continue;
                    string type = MiniJson.GetString(item, "type");
                    if (type != "blob") continue;
                    string path = MiniJson.GetString(item, "path").Replace('\\', '/').Trim();
                    int size = MiniJson.GetInt(item, "size", 0);
                    if (!LooksLikeReadableCode(path, size)) continue;
                    GitHubCodeFile f = new GitHubCodeFile();
                    f.Path = path;
                    f.Size = size;
                    all.Add(f);
                }
            }
            catch { return all; }
            all.Sort(delegate (GitHubCodeFile a, GitHubCodeFile b)
            {
                int sa = CodePathScore(a);
                int sb = CodePathScore(b);
                if (sa != sb) return sb.CompareTo(sa);
                if (a.Size != b.Size) return a.Size.CompareTo(b.Size);
                return string.Compare(a.Path, b.Path, StringComparison.Ordinal);
            });
            List<GitHubCodeFile> result = new List<GitHubCodeFile>();
            for (int i = 0; i < all.Count && result.Count < maxFiles; i++) result.Add(all[i]);
            return result;
        }

        private static bool LooksLikeReadableCode(string path, int size)
        {
            if (string.IsNullOrEmpty(path) || path.Length > 160) return false;
            if (size < 120 || size > 60000) return false;
            string lower = path.ToLowerInvariant();
            if (lower.StartsWith(".") || lower.IndexOf("/.") >= 0) return false;
            if (lower.IndexOf("node_modules/") >= 0 || lower.IndexOf("vendor/") >= 0
                || lower.IndexOf("third_party/") >= 0 || lower.IndexOf("dist/") >= 0
                || lower.IndexOf("build/") >= 0 || lower.IndexOf("docker/") >= 0
                || lower.IndexOf("benchmark") >= 0 || lower.IndexOf("fixture") >= 0
                || lower.IndexOf("/docs/") >= 0 || lower.IndexOf("/doc/") >= 0
                || lower.IndexOf("/examples/") >= 0) return false;
            if (lower.IndexOf("/test") >= 0 || lower.IndexOf("test/") >= 0 || lower.IndexOf("tests/") >= 0
                || lower.IndexOf("_test.") >= 0 || lower.IndexOf(".test.") >= 0 || lower.IndexOf(".spec.") >= 0) return false;
            string[] exts = new string[] { ".cs", ".py", ".js", ".ts", ".tsx", ".go", ".rs", ".java", ".kt", ".c", ".cc", ".cpp", ".h", ".hpp", ".rb", ".php", ".swift" };
            for (int i = 0; i < exts.Length; i++)
                if (lower.EndsWith(exts[i], StringComparison.Ordinal)) return true;
            return false;
        }

        private static int CodePathScore(GitHubCodeFile f)
        {
            string p = (f.Path ?? "").ToLowerInvariant();
            int score = 0;
            string[] keys = new string[] { "memory", "mem0", "emotion", "affect", "mood", "persona", "prompt", "agent", "context", "architecture", "router", "companion", "pet" };
            for (int i = 0; i < keys.Length; i++)
                if (p.IndexOf(keys[i], StringComparison.Ordinal) >= 0) score += 10;
            if (p.EndsWith(".cs")) score += 4;
            if (p.EndsWith(".py")) score += 3;
            if (p.IndexOf("/src/") == 0 || p.StartsWith("src/")) score += 3;
            if (p.IndexOf("example", StringComparison.Ordinal) >= 0 || p.IndexOf("demo", StringComparison.Ordinal) >= 0) score -= 4;
            return score;
        }

        public static string ExtractCodeExcerpt(string code, int maxChars)
        {
            string s = (code ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            if (maxChars < 200) maxChars = 200;
            if (s.Length == 0) return "";
            try { s = Regex.Replace(s, @"\n{4,}", "\n\n\n"); } catch { }
            s = s.Trim();
            if (s.Length > maxChars) s = s.Substring(0, maxChars).TrimEnd() + "\n……";
            return s;
        }

        /// <summary>去掉徽章、图片、代码块和 HTML，留下可读正文；太长就截断。</summary>
        public static string ExtractReadmeExcerpt(string markdown, int maxChars)
        {
            string s = markdown ?? "";
            if (maxChars < 80) maxChars = 80;
            if (s.Length == 0) return "";
            try
            {
                s = Regex.Replace(s, "```[\\s\\S]*?```", " ");
                s = Regex.Replace(s, "~~~[\\s\\S]*?~~~", " ");
                s = Regex.Replace(s, "<!--[\\s\\S]*?-->", " ");
                // 徽章：[![alt](img)](link)
                s = Regex.Replace(s, @"\[\!\[[^\]]*\]\([^)]*\)\]\([^)]*\)", " ");
                s = Regex.Replace(s, @"!\[[^\]]*\]\([^)]*\)", " ");
                // 普通链接只留文字
                s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
                s = Regex.Replace(s, @"<[^>]+>", " ");
                s = Regex.Replace(s, @"^\s{0,3}#{1,6}\s*", "", RegexOptions.Multiline);
                s = Regex.Replace(s, @"^\s*[-*+>]\s+", "", RegexOptions.Multiline);
                s = Regex.Replace(s, @"^\s*\|?\s*:?-{2,}.*$", "", RegexOptions.Multiline);
                s = Regex.Replace(s, @"[ \t]+", " ");
                s = Regex.Replace(s, @"\n{3,}", "\n\n");
            }
            catch { }
            // 一行行清理空行和纯符号行
            string[] lines = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length < 2) continue;
                if (OnlySymbols(line)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
                if (sb.Length >= maxChars + 80) break;
            }
            string text = sb.ToString().Trim();
            if (text.Length > maxChars)
            {
                int cut = Math.Min(maxChars, text.Length);
                int nl = text.LastIndexOf('\n', cut - 1);
                if (nl > maxChars / 2) cut = nl;
                text = text.Substring(0, cut).TrimEnd() + "……";
            }
            return text;
        }

        private static bool OnlySymbols(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (char.IsLetterOrDigit(s[i]) || s[i] > 0x4E00 && s[i] < 0x9FFF) return false;
            return true;
        }

        public static string BuildLearningPrompt(IList<GitHubRepoInfo> repos, IList<string> excerpts)
        {
            return BuildLearningPrompt(repos, excerpts, null);
        }

        public static string BuildLearningPrompt(IList<GitHubRepoInfo> repos, IList<string> excerpts, IList<string> codeBlocks)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("你是小小桌宠的自我更新整理器。下面是从 GitHub 上找来的资料，分别关于 AI 记忆、AI 情绪、AI 架构和 AI 新功能，部分还附了仓库里的源码摘录。");
            sb.Append("请先读懂这些资料和代码在做什么，再只提炼能用到这只桌宠上的小改进：不要空泛，不要编造接口或功能，不要照抄概念。");
            sb.Append("桌宠现状：");
            sb.Append("记忆：本地 data 目录里有核心卡、长期记忆摘要和主题档案，按梯度遗忘，每 10 轮从对话里提炼一次记忆。");
            sb.Append("情绪：好感度 0~200 分档，每 6 轮从相处里提炼 1~2 条性格成长，回复有自检。");
            sb.Append("架构：Windows 桌面程序（.NET Framework 4.8），本地 llama.cpp 跑 Qwen3.5-9B 对话、Qwen2.5-VL-3B 看图，不依赖云端。");
            sb.Append("资料：\n");
            if (repos != null && excerpts != null)
            {
                int n = Math.Min(repos.Count, excerpts.Count);
                for (int i = 0; i < n; i++)
                {
                    GitHubRepoInfo r = repos[i];
                    if (r == null) continue;
                    sb.Append("【").Append(string.IsNullOrEmpty(r.Topic) ? "资料" : r.Topic).Append("】")
                        .Append(r.FullName).Append("（★").Append(r.Stars.ToString(CultureInfo.InvariantCulture)).Append("）");
                    if (r.Description.Length > 0) sb.Append("：").Append(r.Description);
                    sb.Append('\n').Append(excerpts[i] ?? "").Append("\n\n");
                }
            }
            if (codeBlocks != null && codeBlocks.Count > 0)
            {
                sb.Append("源码摘录：\n");
                for (int i = 0; i < codeBlocks.Count; i++)
                    if (!string.IsNullOrEmpty(codeBlocks[i])) sb.Append(codeBlocks[i]).Append("\n\n");
            }
            sb.Append("只输出下面几类，每类最多两条，每条不超过 36 个字，不要编号：\n");
            sb.Append("记忆：...\n情绪：...\n架构：...\n");
            sb.Append("提示：...（一条能直接加进桌宠聊天提示词的通用说话/记忆原则，不超过 50 字；没有写 无）\n");
            sb.Append("调参：context=8192; temperature=0.9; top_p=0.9; top_k=50; frequency_penalty=0.3\n");
            sb.Append("只有资料明确支持调整本地模型参数时才写调参，否则写「调参：无」；参数必须在原值附近小幅修改。不要解释。");
            return sb.ToString();
        }

        // ------------------------------------------------------------ 代码提案

        /// <summary>让本地模型根据读到的源码写一个能编译进桌宠的小功能 / 小优化。</summary>
        public static string BuildCodeProposalPrompt(IList<GitHubRepoInfo> repos, IList<string> codeBlocks,
            string previousCode, string compileError)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("你是小小桌宠的程序员。下面是你刚从 GitHub 仓库里读到的资料和源码摘录。");
            sb.Append("请先理解这些代码的思路，再为桌宠写一个很小的 C# 新功能或小优化，优先做 AI 聊天功能扩展（比如发表情包、接话方式、回复微调）。它会被编译进桌宠本体，只允许做纯文本处理，不能读写文件、联网、启动进程、改注册表或碰界面。");
            sb.Append("桌宠是 Windows .NET Framework 4.8 的单文件程序，命名空间 XiaoxiaoZhuochong，用 csc 编译。\n");
            sb.Append("资料与源码：\n");
            if (repos != null)
            {
                for (int i = 0; i < repos.Count && i < 4; i++)
                {
                    GitHubRepoInfo r = repos[i];
                    if (r == null) continue;
                    sb.Append("【").Append(string.IsNullOrEmpty(r.Topic) ? "资料" : r.Topic).Append("】").Append(r.FullName);
                    if (!string.IsNullOrEmpty(r.Description)) sb.Append("：").Append(r.Description);
                    sb.Append('\n');
                }
            }
            if (codeBlocks != null)
            {
                for (int i = 0; i < codeBlocks.Count && i < 8; i++)
                    if (!string.IsNullOrEmpty(codeBlocks[i])) sb.Append(codeBlocks[i]).Append("\n\n");
            }
            sb.Append("必须原样提供这个类，类名、命名空间和五个方法签名都不能改：\n");
            sb.Append("```csharp\nusing System;\nusing System.Text;\nusing System.Collections.Generic;\nusing System.Text.RegularExpressions;\n\nnamespace XiaoxiaoZhuochong\n{\n    internal static class SelfUpdateGenerated\n    {\n");
            sb.Append("        // 额外附在聊天提示词后面的规则，最多 180 字；不需要就返回空字符串\n");
            sb.Append("        public static string ExtraPrompt() { return \"\"; }\n");
            sb.Append("        // 用户在本地聊天输入特殊句子（例如 /口令）时直接给一句回复；其它输入必须返回空字符串，不能对所有话都回复\n");
            sb.Append("        public static string HandleCommand(string userText) { return \"\"; }\n");
            sb.Append("        // 对模型生成的回复做最后微调；不需要改就原样返回 reply。只有满足明确条件时才在末尾加 [表情:开心]\n");
            sb.Append("        public static string TransformReply(string userText, string reply) { return reply; }\n");
            sb.Append("        // 想给这句回复配一张表情包就返回名字：happy、love、shy、sad、angry、cheer、sleepy、curious、hug；不配就返回空字符串\n");
            sb.Append("        public static string PickSticker(string userText, string reply) { return \"\"; }\n");
            sb.Append("        // 抖音私信里想主动发一张表情包就返回名字（写法同上）；不发就返回空字符串\n");
            sb.Append("        public static string PickDouyinSticker(string contact, string userText, string reply) { return \"\"; }\n");
            sb.Append("    }\n}\n```\n");
            sb.Append("聊天回复可以配内置表情包：本地聊天用 PickSticker，抖音私信用 PickDouyinSticker，或者 TransformReply 在回复末尾加 [表情:开心]；不要自己编名字。抖音私信里的表情包会作为单独一张图发出去，别每句都配。\n");
            sb.Append("HandleCommand 必须先用 if 判断具体的特殊句子（比如 userText == \"…\" 或 Contains(\"…\")），其它输入返回空字符串；不要无条件回复任何输入。TransformReply 不要每句都加表情，只有明确条件满足时才加，否则原样返回 reply。表情标记里只能用 happy、love、shy、sad、angry、cheer、sleepy、curious、hug 或对应中文名（开心、喜欢、害羞、委屈、生气、加油、困困、疑问、抱抱），不要写感谢、比耶、鼓掌这类其他名字。\n");
            sb.Append("限制：只能用 System、System.Text、System.Collections.Generic、System.Text.RegularExpressions；不能用 System.IO、System.Net、System.Diagnostics、System.Reflection、System.Runtime.InteropServices、Process、Registry、Thread、Task、Environment.Exit、unsafe、DllImport；不要输出 using 以外的顶层语句。编译环境是 C# 5（旧 csc 4.0），不能用 $ 字符串插值、?.、nameof、元组、=> 表达式体和默认参数。回复保持 1~3 句、最多 80 字。\n");
            sb.Append("输出格式只要三行加一段代码，不要解释：\n标题：不超过 18 个字\n说明：不超过 70 个字，说清楚加了什么、对桌宠有什么用\n```csharp\n完整代码\n```\n");
            if (!string.IsNullOrEmpty(previousCode))
            {
                sb.Append("上一版代码（编译没通过，请在此基础上修好；标题和说明仍然写最初想加的那个功能，不要写成修复编译错误）：\n```csharp\n").Append(previousCode).Append("\n```\n");
                if (!string.IsNullOrEmpty(compileError)) sb.Append("编译错误：\n").Append(CleanOneLine(compileError, 500)).Append("\n");
            }
            sb.Append("如果这些资料暂时不适合做成代码，就只输出：标题：无");
            return sb.ToString();
        }

        public static string CodeProposalSystemPrompt
        {
            get { return "你是一个谨慎的 C# 程序员，只按给定模板写纯文本小功能，不聊天，不解释。"; }
        }

        public static SelfUpdateCodeProposal ParseCodeProposal(string text)
        {
            SelfUpdateCodeProposal p = new SelfUpdateCodeProposal();
            string s = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                int sep = line.IndexOf('：');
                if (sep < 0) sep = line.IndexOf(':');
                if (sep <= 0) continue;
                string key = line.Substring(0, sep).Trim().ToLowerInvariant();
                string val = line.Substring(sep + 1).Trim();
                if (key == "标题" || key == "title")
                {
                    p.Title = CleanProposalText(val, 36);
                }
                else if (key == "说明" || key == "summary" || key == "描述")
                {
                    p.Summary = CleanProposalText(val, 100);
                }
            }
            if (p.Title == "无" || p.Title == "暂无" || p.Title == "没有") { p.Title = ""; return p; }
            // 优先取 ```csharp 代码块，其次任意 ``` 代码块
            int start = s.IndexOf("```csharp", StringComparison.OrdinalIgnoreCase);
            if (start < 0) start = s.IndexOf("```", StringComparison.Ordinal);
            if (start >= 0)
            {
                int bodyStart = s.IndexOf('\n', start);
                if (bodyStart > 0)
                {
                    int end = s.IndexOf("```", bodyStart, StringComparison.Ordinal);
                    if (end > bodyStart)
                        p.Code = s.Substring(bodyStart + 1, end - bodyStart - 1).Trim();
                }
            }
            return p;
        }

        private static string CleanProposalText(string raw, int max)
        {
            string v = CleanOneLine(raw, max);
            v = v.Trim('「', '」', '"', '\'', '”', '“');
            return v;
        }

        public static string CleanProposalTitle(string raw)
        {
            return CleanProposalText(raw, 36);
        }

        public static string CleanProposalSummary(string raw)
        {
            return CleanProposalText(raw, 100);
        }

        public static string ProposalStatusText(string status)
        {
            if (status == "ready") return "已编译好，等待在抖音里问主人";
            if (status == "asked") return "已经在抖音问过主人，等回复";
            if (status == "accepted") return "主人已同意，准备安装";
            if (status == "rejected") return "主人没同意，已放弃";
            if (status == "expired") return "超过 24 小时没回复，已过期";
            return string.IsNullOrEmpty(status) ? "没有待确认的更新" : status;
        }

        private static string StripCodeComments(string code)
        {
            string s = Regex.Replace(code ?? "", @"/\*[\s\S]*?\*/", " ");
            return Regex.Replace(s, @"//[^\n]*", " ");
        }

        private static string ExtractMethodBody(string code, string methodName)
        {
            if (string.IsNullOrEmpty(code)) return "";
            Match sig = Regex.Match(code, @"\b" + Regex.Escape(methodName) + @"\s*\([^)]*\)\s*\{");
            if (!sig.Success) return "";
            int start = sig.Index + sig.Length;
            int depth = 1;
            for (int i = start; i < code.Length; i++)
            {
                char c = code[i];
                if (c == '"' || c == '\'')
                {
                    char quote = c;
                    i++;
                    while (i < code.Length)
                    {
                        if (code[i] == '\\') { i += 2; continue; }
                        if (code[i] == quote) break;
                        i++;
                    }
                    continue;
                }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return code.Substring(start, i - start);
                }
            }
            return "";
        }

        private static bool BodyHasCondition(string body)
        {
            if (string.IsNullOrEmpty(body)) return false;
            string b = Regex.Replace(body, @"@?""(\\.|[^""\\])*""", "\"\"");
            b = Regex.Replace(b, @"\s+", " ");
            return Regex.IsMatch(b, @"\bif\s*\(|\bswitch\s*\(|\?|==|!=|\bIndexOf\b|\bContains\b|\bStartsWith\b|\bEndsWith\b|\bEquals\b|\bRegex\b");
        }

        /// <summary>代码进入编译前的硬性检查：只允许纯文本逻辑，挡掉文件、网络、进程、注册表和反射。</summary>
        public static bool ValidateGeneratedCode(string code, out string reason)
        {
            reason = "";
            string s = (code ?? "").Trim();
            if (s.Length < 160) { reason = "代码太短"; return false; }
            if (s.Length > MaxCodeProposalChars) { reason = "代码太长"; return false; }
            if (s.IndexOf("namespace XiaoxiaoZhuochong", StringComparison.Ordinal) < 0) { reason = "缺少命名空间"; return false; }
            if (!Regex.IsMatch(s, @"class\s+SelfUpdateGenerated")) { reason = "缺少 SelfUpdateGenerated 类"; return false; }
            if (s.IndexOf("ExtraPrompt", StringComparison.Ordinal) < 0
                || s.IndexOf("HandleCommand", StringComparison.Ordinal) < 0
                || s.IndexOf("TransformReply", StringComparison.Ordinal) < 0
                || s.IndexOf("PickSticker", StringComparison.Ordinal) < 0
                || s.IndexOf("PickDouyinSticker", StringComparison.Ordinal) < 0)
            { reason = "缺少必需的方法"; return false; }
            string noComments = StripCodeComments(s);
            // 去掉注释和字符串再查危险调用，避免注释里写个名字就被误杀
            string scan = Regex.Replace(noComments, @"@?""(\\.|[^""\\])*""", "\"\"");
            string[] forbidden = new string[]
            {
                "System.IO", "System.Net", "System.Diagnostics", "System.Reflection",
                "System.Runtime", "Microsoft.Win32", "System.Windows", "System.Threading",
                "System.Security", "System.Management", "DllImport", "unsafe", "Process",
                "Registry", "Environment.Exit", "Environment.FailFast", "AppDomain",
                "Assembly.Load", "File.", "Directory.", "FileInfo", "DirectoryInfo",
                "WebClient", "HttpClient", "WebRequest", "Socket", "Marshal", "GC.",
                "Type.GetType", "Activator.CreateInstance", "Delegate", "StackTrace",
                "DynamicMethod", "Emit", "Console."
            };
            for (int i = 0; i < forbidden.Length; i++)
            {
                if (scan.IndexOf(forbidden[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    reason = "包含不允许的调用：" + forbidden[i];
                    return false;
                }
            }
            // HandleCommand 不能吞掉所有本地聊天：要么只返回空字符串，要么先按具体句子判断。
            string handleBody = ExtractMethodBody(s, "HandleCommand");
            if (handleBody.Length == 0) { reason = "缺少 HandleCommand 方法体"; return false; }
            string handleNorm = Regex.Replace(StripCodeComments(handleBody), @"\s+", "");
            bool handleEmptyOnly = handleNorm.Length == 0 || handleNorm == "return\"\";" || handleNorm == "returnstring.Empty;";
            if (!handleEmptyOnly && !BodyHasCondition(handleBody))
            { reason = "HandleCommand 不能对所有输入都直接回复"; return false; }
            // TransformReply 可以微调回复，但不能不分条件地给每句话都塞表情标记。
            string transformBody = ExtractMethodBody(s, "TransformReply");
            if (transformBody.Length == 0) { reason = "缺少 TransformReply 方法体"; return false; }
            string transformNoComments = StripCodeComments(transformBody);
            bool mentionsTag = Regex.IsMatch(transformNoComments, @"[\[【（(]\s*(?:表情包?|贴纸|sticker|emoji)\s*[:：]", RegexOptions.IgnoreCase);
            if (mentionsTag && !BodyHasCondition(transformNoComments))
            { reason = "TransformReply 不能每句都加表情，需要先判断条件"; return false; }
            // 表情标记里写的名字必须是内置表情或它的别名。
            MatchCollection tags = Regex.Matches(noComments,
                @"[\[【（(]\s*(?:表情包?|贴纸|sticker|emoji)\s*[:：]\s*([^\]】）)""\r\n]{1,12}?)\s*[\]】）)]",
                RegexOptions.IgnoreCase);
            for (int i = 0; i < tags.Count; i++)
            {
                string tagName = tags[i].Groups[1].Value.Trim();
                if (tagName.Length == 0 || StickerLogic.NormalizeName(tagName).Length == 0)
                { reason = "表情名字不认识：" + tagName; return false; }
            }
            return true;
        }

        public static bool NeedsProposal(DateTime lastProposalAt, DateTime now, int cooldownHours)
        {
            if (cooldownHours < 1) cooldownHours = 1;
            if (lastProposalAt == DateTime.MinValue) return true;
            return (now - lastProposalAt).TotalHours >= cooldownHours;
        }

        public static string BuildDouyinProposalQuestion(string title, string summary)
        {
            string t = CleanProposalText(title, 24).TrimEnd('。', '.', '！', '!', '?', '？');
            string sm = CleanProposalText(summary, 70).TrimEnd('。', '.', '！', '!');
            if (t.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("我在 GitHub 上翻到一个能给桌宠加的小功能：").Append(t).Append("。");
            if (sm.Length > 0) sb.Append(sm).Append("。");
            sb.Append("要我装上试试吗？回我「同意」就装，回「不用」就先不改。");
            string q = sb.ToString();
            if (q.Length > 145) q = q.Substring(0, 145) + "…";
            return q;
        }

        /// <summary>识别抖音私信里对更新提案的答复：accept / reject / ""。</summary>
        public static string ClassifyProposalReply(string text)
        {
            string s = (text ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0 || s.Length > 40) return "";
            string[] reject = new string[] { "不同意", "不可以", "不要", "不用", "不行", "算了", "拒绝", "别改", "别装", "先不改", "不必", "不好", "不更新", "不装", "否", "no" };
            for (int i = 0; i < reject.Length; i++)
                if (s.IndexOf(reject[i], StringComparison.Ordinal) >= 0) return "reject";
            string[] accept = new string[] { "同意", "可以", "好呀", "好啊", "好的", "行吧", "装上", "装吧", "装一下", "更新吧", "改吧", "准了", "试试", "要的", "要", "嗯", "ok", "yes" };
            for (int i = 0; i < accept.Length; i++)
                if (s.IndexOf(accept[i], StringComparison.Ordinal) >= 0) return "accept";
            if (s == "好" || s == "行" || s == "中") return "accept";
            return "";
        }

        public static string LearningSystemPrompt
        {
            get { return "你是一个安静的整理器，只按用户要求输出短句，不聊天，不解释。"; }
        }

        public static SelfUpdateLearning ParseLearningOutput(string text)
        {
            SelfUpdateLearning result = new SelfUpdateLearning();
            string s = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                // 去掉列表符号
                line = Regex.Replace(line, @"^\s*(?:[-*•]|\d+[.、)])\s*", "");
                int sep = line.IndexOf(':');
                int sepZh = line.IndexOf('：');
                if (sepZh >= 0 && (sep < 0 || sepZh < sep)) sep = sepZh;
                if (sep <= 0) continue;
                string key = line.Substring(0, sep).Trim().ToLowerInvariant();
                string val = line.Substring(sep + 1).Trim();
                if (val.Length == 0) continue;
                if (key == "记忆" || key == "memory")
                {
                    AddNote(result.MemoryNotes, val, 2, 48);
                }
                else if (key == "情绪" || key == "emotion")
                {
                    AddNote(result.EmotionNotes, val, 2, 48);
                }
                else if (key == "架构" || key == "architecture")
                {
                    AddNote(result.ArchitectureNotes, val, 2, 48);
                }
                else if (key == "提示" || key == "prompt")
                {
                    AddNote(result.PromptNotes, val, 1, 80);
                }
                else if (key == "调参" || key == "tuning" || key == "params" || key == "模型参数")
                {
                    ParseTuningLine(val, result);
                }
            }
            return result;
        }

        private static void AddNote(List<string> list, string raw, int maxCount, int maxChars)
        {
            string v = CleanNote(raw);
            if (v.Length == 0) return;
            if (v.Length > maxChars) v = v.Substring(0, maxChars).Trim();
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], v, StringComparison.OrdinalIgnoreCase)) return;
            if (list.Count >= maxCount) return;
            list.Add(v);
        }

        public static string CleanNote(string raw)
        {
            string v = CleanOneLine(raw, 120);
            if (v.Length == 0) return "";
            string lower = v.ToLowerInvariant();
            if (v == "无" || v == "暂无" || v == "没有" || v == "-" || v == "—" || v == "none" || v == "n/a" || v == "null" || lower.StartsWith("无，")) return "";
            v = v.TrimEnd('。', '.', '；', ';', '，', ',');
            return v;
        }

        public static string CleanOneLine(string raw, int maxChars)
        {
            string v = (raw ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Replace("|", "／");
            v = Regex.Replace(v, @"\s+", " ").Trim();
            if (maxChars > 0 && v.Length > maxChars) v = v.Substring(0, maxChars).Trim();
            return v;
        }

        private static void ParseTuningLine(string val, SelfUpdateLearning result)
        {
            if (string.IsNullOrEmpty(val)) return;
            if (CleanNote(val).Length == 0) return;
            string[] parts = val.Split(new char[] { ';', '；', ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq).Trim().ToLowerInvariant();
                string vs = part.Substring(eq + 1).Trim();
                double d;
                if (!double.TryParse(vs, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) continue;
                if (key == "context" || key == "context_size" || key == "ctx" || key == "上下文")
                {
                    result.ContextSize = ClampContextSize((int)Math.Round(d));
                    result.TuningSpecified = true;
                }
                else if (key == "temperature" || key == "temp" || key == "温度")
                {
                    result.Temperature = ClampTemperature(d);
                    result.TuningSpecified = true;
                }
                else if (key == "top_p")
                {
                    result.TopP = ClampTopP(d);
                    result.TuningSpecified = true;
                }
                else if (key == "top_k")
                {
                    result.TopK = ClampTopK((int)Math.Round(d));
                    result.TuningSpecified = true;
                }
                else if (key == "frequency_penalty" || key == "freq" || key == "频率惩罚")
                {
                    result.FrequencyPenalty = ClampFrequencyPenalty(d);
                    result.TuningSpecified = true;
                }
            }
        }

        public static int ClampContextSize(int v)
        {
            if (v < 4096) v = 4096;
            if (v > 16384) v = 16384;
            // 取整到 1024，避免出现 8123 这种奇怪的值
            v = (int)Math.Round(v / 1024.0) * 1024;
            if (v < 4096) v = 4096;
            if (v > 16384) v = 16384;
            return v;
        }

        public static double ClampTemperature(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return DefaultTemperature;
            if (v < 0.5) return 0.5;
            if (v > 1.0) return 1.0;
            return Math.Round(v, 2);
        }

        public static double ClampTopP(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return DefaultTopP;
            if (v < 0.7) return 0.7;
            if (v > 0.96) return 0.96;
            return Math.Round(v, 2);
        }

        public static int ClampTopK(int v)
        {
            if (v < 20) return 20;
            if (v > 80) return 80;
            return v;
        }

        public static double ClampFrequencyPenalty(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return DefaultFrequencyPenalty;
            if (v < 0.1) return 0.1;
            if (v > 0.6) return 0.6;
            return Math.Round(v, 2);
        }

        public static List<string> MergeNotes(IList<string> existing, IList<string> fresh, int max)
        {
            List<string> result = new List<string>();
            if (existing != null)
            {
                for (int i = 0; i < existing.Count; i++)
                {
                    string v = CleanNote(existing[i]);
                    if (v.Length == 0) continue;
                    if (!ContainsText(result, v)) result.Add(v);
                }
            }
            if (fresh != null)
            {
                for (int i = 0; i < fresh.Count; i++)
                {
                    string v = CleanNote(fresh[i]);
                    if (v.Length == 0) continue;
                    if (!ContainsText(result, v)) result.Add(v);
                }
            }
            if (max < 1) max = 1;
            while (result.Count > max) result.RemoveAt(0);
            return result;
        }

        private static bool ContainsText(List<string> list, string text)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], text, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>拼出注入聊天系统提示词的一小段；只给方向和原则，不写“我学自 GitHub”之类的话。</summary>
        public static string BuildPromptInjection(SelfUpdateConfig cfg)
        {
            if (cfg == null) return "";
            List<string> lines = new List<string>();
            // 直接提炼的「提示」优先；没有就退而用记忆/情绪/架构里最新的几条
            for (int i = Math.Max(0, cfg.PromptNotes.Count - 2); i < cfg.PromptNotes.Count; i++)
                AddInjectionLine(lines, cfg.PromptNotes[i]);
            AddInjectionLine(lines, LastOf(cfg.MemoryNotes));
            AddInjectionLine(lines, LastOf(cfg.EmotionNotes));
            AddInjectionLine(lines, LastOf(cfg.ArchitectureNotes));
            if (lines.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("【最近攒下的小经验（只放在心里参考，不要主动提起，也不要复述这些话）】");
            int budget = 380;
            int used = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = "- " + lines[i] + "。";
                if (used + line.Length > budget) break;
                sb.Append(line);
                used += line.Length;
            }
            return sb.ToString();
        }

        private static string LastOf(IList<string> list)
        {
            if (list == null || list.Count == 0) return "";
            return list[list.Count - 1];
        }

        private static void AddInjectionLine(List<string> lines, string note)
        {
            string v = CleanNote(note);
            if (v.Length == 0) return;
            for (int i = 0; i < lines.Count; i++)
                if (string.Equals(lines[i], v, StringComparison.OrdinalIgnoreCase)) return;
            lines.Add(v);
        }

        public static string BuildMemoryHint(SelfUpdateConfig cfg)
        {
            if (cfg == null) return "";
            return CleanNote(LastOf(cfg.MemoryNotes));
        }

        public static string BuildEmotionHint(SelfUpdateConfig cfg)
        {
            if (cfg == null) return "";
            return CleanNote(LastOf(cfg.EmotionNotes));
        }

        public static string FormatTuning(SelfUpdateConfig cfg)
        {
            if (cfg == null) return "";
            return "context=" + cfg.ContextSize
                + "; temperature=" + cfg.Temperature.ToString("0.0#", CultureInfo.InvariantCulture)
                + "; top_p=" + cfg.TopP.ToString("0.0#", CultureInfo.InvariantCulture)
                + "; top_k=" + cfg.TopK
                + "; frequency_penalty=" + cfg.FrequencyPenalty.ToString("0.0#", CultureInfo.InvariantCulture);
        }

        public static string FormatReport(SelfUpdateConfig cfg, IList<GitHubRepoInfo> repos, string rawModelText)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 小小桌宠 · 自我更新记录");
            sb.AppendLine();
            sb.AppendLine("- 时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("- 累计学习：" + (cfg == null ? 0 : cfg.Runs) + " 次");
            sb.AppendLine("- 本地模型参数：" + FormatTuning(cfg));
            if (repos != null && repos.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## 这次看了什么");
                for (int i = 0; i < repos.Count; i++)
                {
                    GitHubRepoInfo r = repos[i];
                    if (r == null) continue;
                    sb.AppendLine("- [" + (string.IsNullOrEmpty(r.Topic) ? "资料" : r.Topic) + "] "
                        + r.FullName + "（★" + r.Stars + "）" + (string.IsNullOrEmpty(r.HtmlUrl) ? "" : " " + r.HtmlUrl));
                }
            }
            if (cfg != null)
            {
                sb.AppendLine();
                sb.AppendLine("## 学到的改进");
                AppendNotes(sb, "记忆", cfg.MemoryNotes);
                AppendNotes(sb, "情绪", cfg.EmotionNotes);
                AppendNotes(sb, "架构", cfg.ArchitectureNotes);
                AppendNotes(sb, "提示", cfg.PromptNotes);
            }
            if (!string.IsNullOrEmpty(rawModelText))
            {
                sb.AppendLine();
                sb.AppendLine("## 模型原始整理");
                sb.AppendLine(CleanOneLine(rawModelText, 800));
            }
            return sb.ToString();
        }

        private static void AppendNotes(StringBuilder sb, string label, IList<string> notes)
        {
            if (notes == null || notes.Count == 0) return;
            sb.AppendLine("- " + label + "：");
            for (int i = 0; i < notes.Count; i++)
                sb.AppendLine("  - " + notes[i]);
        }

        public static string FormatUiSummary(SelfUpdateConfig cfg)
        {
            if (cfg == null) return "还没有开始自我更新。";
            StringBuilder sb = new StringBuilder();
            sb.Append("状态：").AppendLine(cfg.Enabled ? "每 30 分钟会去 GitHub 学一次" : "已关闭");
            sb.Append("上次学习：").AppendLine(cfg.LastRunAt == DateTime.MinValue ? "还没有" : cfg.LastRunAt.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.Append("累计学习：").AppendLine(cfg.Runs.ToString(CultureInfo.InvariantCulture) + " 次");
            sb.Append("本地模型调参：").AppendLine(FormatTuning(cfg));
            sb.AppendLine();
            AppendSummaryNotes(sb, "记忆", cfg.MemoryNotes);
            AppendSummaryNotes(sb, "情绪", cfg.EmotionNotes);
            AppendSummaryNotes(sb, "架构", cfg.ArchitectureNotes);
            AppendSummaryNotes(sb, "提示", cfg.PromptNotes);
            if (cfg.LastSources.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("最近来源：");
                for (int i = 0; i < cfg.LastSources.Count && i < 3; i++)
                    sb.AppendLine("  · " + cfg.LastSources[i]);
            }
            return sb.ToString().Trim();
        }

        private static void AppendSummaryNotes(StringBuilder sb, string label, IList<string> notes)
        {
            if (notes == null || notes.Count == 0) return;
            sb.AppendLine(label + "：");
            for (int i = 0; i < notes.Count && i < 4; i++)
                sb.AppendLine("  · " + notes[i]);
        }

        public static bool NeedsRun(DateTime lastAttempt, DateTime now, int intervalMinutes)
        {
            if (intervalMinutes < 1) intervalMinutes = 1;
            if (lastAttempt == DateTime.MinValue) return true;
            return (now - lastAttempt).TotalMinutes >= intervalMinutes;
        }
    }
}