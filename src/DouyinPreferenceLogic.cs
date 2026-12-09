// 抖音偏好、启动问候和详情页分类的纯逻辑。
// 这里不碰 WebView2，方便单元测试；真正的截图、DOM 读取和分享仍在窗口代码里。

using System;
using System.Collections.Generic;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class DouyinDetailInfo
    {
        public string Category = "其他";
        public string Summary = "";
        public List<string> Tags = new List<string>();
        public List<string> MatchedKeywords = new List<string>();
        public bool PreferenceMatch;
    }

    internal static class DouyinPreferenceLogic
    {
        public const int PreferenceShareMode = 1;

        // 同一句意思，换着说；启动时只挑一句，避免每次开机都一模一样。
        public static readonly string[] Greetings = new string[]
        {
            "我来刷会儿抖音啦",
            "我来逛会儿抖音啦",
            "我去刷一会儿抖音",
            "我来看看抖音啦",
            "我先去刷会儿抖音",
            "我来抖音转转",
            "我去抖音看会儿视频",
            "我来刷会儿视频啦",
            "我去抖音逛逛",
            "我来看看推荐页",
            "我来刷刷抖音，顺便看看有什么好玩的",
            "我去抖音转一圈，等会儿回来"
        };

        private static readonly string[][] CategoryWords = new string[][]
        {
            new string[] { "美食", "美食", "吃", "做饭", "厨房", "菜", "火锅", "烧烤", "甜品", "蛋糕", "面条", "米饭", "零食", "探店", "餐厅", "好吃", "味道" },
            new string[] { "萌宠", "萌宠", "猫", "猫咪", "狗", "狗狗", "宠物", "仓鼠", "兔子", "动物", "幼崽", "毛孩子" },
            new string[] { "搞笑", "搞笑", "沙雕", "笑死", "段子", "整活", "喜剧", "吐槽", "梗", "幽默" },
            new string[] { "舞蹈", "舞蹈", "跳舞", "街舞", "民族舞", "手势舞", "编舞", "舞" },
            new string[] { "音乐", "音乐", "唱歌", "翻唱", "吉他", "钢琴", "演奏", "歌曲", "旋律", "合唱" },
            new string[] { "游戏", "游戏", "王者", "吃鸡", "原神", "英雄联盟", "主机", "手游", "电竞", "通关", "副本" },
            new string[] { "影视", "影视", "电影", "电视剧", "解说", "剪辑", "片段", "动漫", "动画", "剧情" },
            new string[] { "知识", "知识", "科普", "学习", "教程", "技巧", "英语", "数学", "历史", "物理", "化学", "考研", "干货" },
            new string[] { "旅行", "旅行", "旅游", "风景", "自驾", "露营", "海边", "雪山", "城市", "vlog", "打卡" },
            new string[] { "运动", "运动", "健身", "跑步", "篮球", "足球", "羽毛球", "瑜伽", "减肥", "拉伸", "训练" },
            new string[] { "美妆穿搭", "美妆", "化妆", "护肤", "穿搭", "口红", "发型", "衣服", "时尚", "变装" },
            new string[] { "情感", "情感", "恋爱", "情侣", "婚姻", "分手", "心理", "治愈", "陪伴" },
            new string[] { "科技数码", "科技", "数码", "手机", "电脑", "相机", "汽车", "评测", "开箱", "硬件" },
            new string[] { "生活", "生活", "日常", "家居", "手工", "收纳", "清洁", "亲子", "母婴", "记录" }
        };

        public static string PickGreeting(string last, Random rnd)
        {
            if (Greetings.Length == 0) return "";
            if (Greetings.Length == 1) return Greetings[0];
            string previous = (last ?? "").Trim();
            int start = rnd == null ? 0 : rnd.Next(Greetings.Length);
            for (int i = 0; i < Greetings.Length; i++)
            {
                string s = Greetings[(start + i) % Greetings.Length];
                if (!string.Equals(s, previous, StringComparison.Ordinal)) return s;
            }
            return Greetings[start];
        }

        /// <summary>1=按关键词找；2/3=随机。每次分享前只抽一次。</summary>
        public static int RollShareMode(Random rnd)
        {
            return rnd == null ? 2 : rnd.Next(3) + 1;
        }

        public static bool ShouldSeekKeyword(int mode, int keywordCount)
        {
            return mode == PreferenceShareMode && keywordCount > 0;
        }

        /// <summary>抽到 1 时只分享命中的视频；2/3 或没设关键词时都分享。</summary>
        public static bool ShouldShare(int mode, bool keywordMatch, int keywordCount)
        {
            if (keywordCount <= 0) return true;
            if (mode != PreferenceShareMode) return true;
            return keywordMatch;
        }

        public static bool MatchesPreference(string text, IList<string> keywords, out List<string> hits)
        {
            hits = new List<string>();
            if (keywords == null || keywords.Count == 0) return false;
            string body = (text ?? "").ToLowerInvariant();
            for (int i = 0; i < keywords.Count; i++)
            {
                string k = CleanKeyword(keywords[i]);
                if (k.Length == 0) continue;
                if (body.IndexOf(k.ToLowerInvariant(), StringComparison.Ordinal) < 0) continue;
                if (!Contains(hits, k)) hits.Add(k);
            }
            return hits.Count > 0;
        }

        public static DouyinDetailInfo AnalyzeDetail(string title, string author, string description,
            IList<string> tags, string visionText, IList<string> keywords)
        {
            DouyinDetailInfo d = new DouyinDetailInfo();
            if (tags != null)
            {
                for (int i = 0; i < tags.Count; i++)
                {
                    string t = CleanTag(tags[i]);
                    if (t.Length > 0 && !Contains(d.Tags, t)) d.Tags.Add(t);
                }
            }
            string tagText = string.Join(" ", d.Tags.ToArray());
            string all = (title ?? "") + " " + (author ?? "") + " " + (description ?? "") + " " + tagText + " " + (visionText ?? "");
            d.Category = Classify(all, visionText);
            d.Summary = VideoLogic.CleanPromptText(visionText, 120);
            if (d.Summary.Length == 0) d.Summary = VideoLogic.CleanPromptText(description, 80);
            d.PreferenceMatch = MatchesPreference(all, keywords, out d.MatchedKeywords);
            return d;
        }

        public static string Classify(string text, string visionText)
        {
            string body = ((text ?? "") + " " + (visionText ?? "")).ToLowerInvariant();
            if (body.Trim().Length == 0) return "其他";
            string best = "其他";
            int bestScore = 0;
            for (int c = 0; c < CategoryWords.Length; c++)
            {
                string name = CategoryWords[c][0];
                int score = 0;
                for (int i = 1; i < CategoryWords[c].Length; i++)
                {
                    string w = CategoryWords[c][i];
                    if (w.Length == 0) continue;
                    if (body.IndexOf(w.ToLowerInvariant(), StringComparison.Ordinal) >= 0)
                        score += w.Length >= 2 ? 2 : 1;
                }
                // 画面模型直接说出类别名时权重更高，避免标题里的一个“吃”字把类型带偏。
                string v = (visionText ?? "").Trim();
                if (v.Length > 0 && v.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) score += 3;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = name;
                }
            }
            return bestScore > 0 ? best : "其他";
        }

        public static List<string> ParseTags(string raw)
        {
            List<string> tags = new List<string>();
            if (string.IsNullOrEmpty(raw)) return tags;
            string[] parts = raw.Split(new char[] { '|', '#', ',', '，', '、', ';', '；', '\n', '\r', '\t' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string t = CleanTag(parts[i]);
                if (t.Length == 0 || Contains(tags, t)) continue;
                tags.Add(t);
                if (tags.Count >= 12) break;
            }
            return tags;
        }

        public static string CleanTag(string raw)
        {
            string s = DouyinConfig.Clean(raw);
            s = s.Trim().TrimStart('#').Trim();
            if (s.Length > 20) s = s.Substring(0, 20).Trim();
            return s;
        }

        public static string CleanKeyword(string raw)
        {
            string s = DouyinConfig.Clean(raw);
            s = s.Trim().TrimStart('#').Trim();
            if (s.Length > 20) s = s.Substring(0, 20).Trim();
            return s;
        }

        private static bool Contains(IList<string> list, string s)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], s, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
