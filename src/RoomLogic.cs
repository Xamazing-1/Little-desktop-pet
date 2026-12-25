// 小小桌宠 · 她的房间：时段、天气、状态文案、配置读写和房间数据 JSON
// 纯逻辑，不引用 WPF / WebView2，方便单元测试。

using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class RoomPrefs
    {
        public string Weather = "clear";
        public string PeriodMode = "auto";
        public bool Lamp = true;

        public static RoomPrefs Load(string path)
        {
            RoomPrefs p = new RoomPrefs();
            try
            {
                if (File.Exists(path))
                {
                    string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = (lines[i] ?? "").Trim();
                        if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                        int sep = line.IndexOf('=');
                        if (sep <= 0) continue;
                        string k = line.Substring(0, sep).Trim().ToLowerInvariant();
                        string v = line.Substring(sep + 1).Trim();
                        if (k == "weather") p.Weather = v;
                        else if (k == "period") p.PeriodMode = v;
                        else if (k == "lamp") p.Lamp = v == "1" || v.ToLowerInvariant() == "true" || v == "on";
                    }
                }
            }
            catch { }
            p.Weather = RoomLogic.CleanWeather(p.Weather);
            p.PeriodMode = RoomLogic.CleanPeriod(p.PeriodMode);
            return p;
        }

        public void Save(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string[] lines = new string[]
                {
                    "weather=" + RoomLogic.CleanWeather(Weather),
                    "period=" + RoomLogic.CleanPeriod(PeriodMode),
                    "lamp=" + (Lamp ? "1" : "0")
                };
                File.WriteAllLines(path, lines, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal sealed class RoomState
    {
        public string PetName = "小小";
        public string UserName = "你";
        public double Affection = 60.0;
        public double Hunger = 0.0;
        public string StateLine = "在房间里";
        public string Pose = "idle";
        public string Greeting = "你回来啦～";
        public string TimeText = "";
        public string PeriodMode = "auto";
        public string Weather = "clear";
        public bool Lamp = true;
        public string[] Memories = new string[0];
    }

    internal static class RoomLogic
    {
        public static string CleanWeather(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "rain" || s == "snow" || s == "clear") return s;
            return "clear";
        }

        public static string CleanPeriod(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "auto" || s == "dawn" || s == "noon" || s == "afternoon" || s == "night") return s;
            return "auto";
        }

        public static string WeatherLabel(string weather)
        {
            switch (CleanWeather(weather))
            {
                case "rain": return "雨天";
                case "snow": return "雪天";
                default: return "晴天";
            }
        }

        public static string PeriodLabel(string period)
        {
            switch (CleanPeriod(period))
            {
                case "dawn": return "清晨";
                case "noon": return "中午";
                case "afternoon": return "下午";
                case "night": return "晚间";
                default: return "跟随时间";
            }
        }

        public static string PoseForState(string state)
        {
            if (state == "SitDown" || state == "SitIdle" || state == "SitUp" || state == "Study") return "sit";
            return "idle";
        }

        public static string StateLine(string state, double hunger, double studyLeft)
        {
            if (state == "Study")
            {
                if (studyLeft > 0)
                {
                    int mins = Math.Max(1, (int)Math.Ceiling(studyLeft / 60.0));
                    return "正在看书，还剩 " + mins.ToString(CultureInfo.InvariantCulture) + " 分钟";
                }
                return "刚看完书，在伸懒腰";
            }
            if (state == "FeedBase" || state == "FeedReady" || state == "Chew") return "正在乖乖吃饭";
            if (state == "Hug" || state == "AskHug") return "正等着你抱抱";
            if (state == "Crying") return "有点委屈，眼睛红红的";
            if (state == "Toy") return "在抱小狐狸玩偶";
            if (state == "Walk") return "在房间里慢慢散步";
            if (state == "SitDown" || state == "SitIdle" || state == "SitUp") return "坐着歇一会儿";
            if (state == "Pet") return "刚被摸了摸头，心情很好";
            if (state == "PinchL" || state == "PinchR" || state == "Annoyed1" || state == "Annoyed2" || state == "Annoyed3")
                return "被捏脸了，有点鼓鼓的";
            if (hunger > 72.0) return "有点饿了，在等你回来";
            return "在房间里发呆，等你来说话";
        }

        public static string GreetingFor(string state, double hunger, int hour)
        {
            if (state == "Crying") return "呜…你回来啦。";
            if (state == "Study") return "我在看书呢，你来得正好。";
            if (hunger > 72.0) return "你回来啦…我有点饿了。";
            if (state == "Hug" || state == "AskHug") return "来得正好，抱一下嘛。";
            if (hour >= 5 && hour < 11) return "早上好呀，我在房间等你呢。";
            if (hour >= 11 && hour < 14) return "中午好～今天吃过饭了吗？";
            if (hour >= 14 && hour < 18) return "下午好呀，今天过得怎么样？";
            if (hour >= 18 && hour < 23) return "晚上好～今天累不累？";
            return "这么晚还没睡呀？我陪你待会儿。";
        }

        public static string ShortenMemory(string text, int max)
        {
            string s = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length == 0 || max <= 0) return "";
            if (s.Length <= max) return s;
            return s.Substring(0, max) + "…";
        }

        /// <summary>JSON 字符串转义，额外转义 &lt; &gt; &amp; 和单引号，避免内容嵌进 HTML 的 script 时提前闭合标签。</summary>
        public static string JsonString(string raw)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            string s = raw ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '<': sb.Append("\\u003c"); break;
                    case '>': sb.Append("\\u003e"); break;
                    case '&': sb.Append("\\u0026"); break;
                    case '\'': sb.Append("\\u0027"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string BuildStateJson(RoomState s)
        {
            if (s == null) s = new RoomState();
            StringBuilder sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"petName\":").Append(JsonString(s.PetName));
            sb.Append(",\"userName\":").Append(JsonString(s.UserName));
            sb.Append(",\"affection\":").Append(((int)Math.Round(s.Affection)).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"hunger\":").Append(((int)Math.Round(s.Hunger)).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"stateLine\":").Append(JsonString(s.StateLine));
            sb.Append(",\"pose\":").Append(JsonString(PoseForStateText(s.Pose)));
            sb.Append(",\"greeting\":").Append(JsonString(s.Greeting));
            sb.Append(",\"timeText\":").Append(JsonString(s.TimeText));
            sb.Append(",\"periodMode\":").Append(JsonString(CleanPeriod(s.PeriodMode)));
            sb.Append(",\"weather\":").Append(JsonString(CleanWeather(s.Weather)));
            sb.Append(",\"lamp\":").Append(s.Lamp ? "true" : "false");
            sb.Append(",\"memories\":[");
            if (s.Memories != null)
            {
                int n = 0;
                for (int i = 0; i < s.Memories.Length && n < 6; i++)
                {
                    string m = ShortenMemory(s.Memories[i], 28);
                    if (m.Length == 0) continue;
                    if (n > 0) sb.Append(',');
                    sb.Append(JsonString(m));
                    n++;
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string PoseForStateText(string pose)
        {
            return string.Equals(pose, "sit", StringComparison.OrdinalIgnoreCase) ? "sit" : "idle";
        }

        public static bool IsValidHotspot(string id)
        {
            return id == "bed" || id == "desk" || id == "shelf" || id == "rug" || id == "window";
        }

        /// <summary>把底图、立绘和初始状态数据填进房间页面模板。</summary>
        public static string FillTemplate(string html, string roomBg, string petIdle, string petSit, string stateJson)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = html;
            s = s.Replace("__ROOM_BG__", roomBg ?? "");
            s = s.Replace("__PET_IDLE__", petIdle ?? "");
            s = s.Replace("__PET_SIT__", petSit ?? "");
            // 注意：占位符不能叫 __ROOM_DATA__，否则会把 window.__ROOM_DATA__ 里的同名片段一起替换掉
            s = s.Replace("__ROOM_STATE_JSON__", string.IsNullOrEmpty(stateJson) ? "{}" : stateJson);
            return s;
        }
    }
}