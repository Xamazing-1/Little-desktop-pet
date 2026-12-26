// 小小桌宠 · 单元测试（不依赖 WPF、不依赖测试框架）
// 编译：src\tests\run_tests.ps1 用 csc 直接编译 Logic.cs + Settings.cs + Lines.cs + Tests.cs
// 运行：控制台输出 PASS/FAIL，全部通过返回 0，有失败返回 1。
//
// 只覆盖"能脱离窗口单独验证的规则"：好感分档、饥饿模型、走路/小狐狸帧索引、
// 各种夹取、配置读写、台词池完整性。动画本身（时机、观感）仍然靠实机抓图。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace XiaoxiaoZhuochong.Tests
{
    internal static class Program
    {
        private static int passed;
        private static readonly List<string> failed = new List<string>();

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { passed++; return; }
            failed.Add(name + (detail == null ? "" : "  → " + detail));
        }

        private static void Eq(string name, double expect, double actual)
        {
            Check(name, Math.Abs(expect - actual) < 1e-9,
                "期望 " + expect.ToString("0.####", CultureInfo.InvariantCulture) + "，实际 " + actual.ToString("0.####", CultureInfo.InvariantCulture));
        }

        private static void Eq(string name, int expect, int actual)
        {
            Check(name, expect == actual, "期望 " + expect + "，实际 " + actual);
        }

        private static void Eq(string name, bool expect, bool actual)
        {
            Check(name, expect == actual, "期望 " + expect + "，实际 " + actual);
        }

        private static void Eq(string name, string expect, string actual)
        {
            Check(name, expect == actual, "期望 \"" + expect + "\"，实际 \"" + actual + "\"");
        }

        private static void True(string name, bool cond, string detail)
        {
            Check(name, cond, detail);
        }

        private static void Near(string name, double expect, double actual, double tol)
        {
            Check(name, Math.Abs(expect - actual) <= tol,
                "期望 " + expect.ToString("0.###", CultureInfo.InvariantCulture) + "±" + tol + "，实际 " + actual.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private static int Main()
        {
            TestTier();
            TestHunger();
            TestWalkFrames();
            TestWalkEdge();
            TestToyFrames();
            TestClamps();
            TestSettings();
            TestLines();
            TestChat();
            TestAskLogic();
            TestPersona();
            TestChatSelfCheck();
            TestMemoryTiers();
            TestDouyinConfig();
            TestDouyinAuto();
            TestDouyinReply();
            TestDouyinPreference();
            TestSelfUpdate();
            TestSocialPing();
            TestHoliday();
            TestFarm();
            TestDouyinChatLog();
            TestDouyinShare();
            TestVideoLogic();
            TestPerformanceCore();

            Console.WriteLine();
            Console.WriteLine("通过 " + passed + " 项，失败 " + failed.Count + " 项");
            if (failed.Count > 0)
            {
                for (int i = 0; i < failed.Count; i++) Console.WriteLine("  FAIL  " + failed[i]);
                return 1;
            }
            Console.WriteLine("ALL PASS");
            return 0;
        }

        // ---------------------------------------------------------------- 好感分档
        private static void TestTier()
        {
            Eq("好感 -10 → 抗拒期", 0, PetLogic.TierOf(-10));
            Eq("好感 0 → 抗拒期", 0, PetLogic.TierOf(0));
            Eq("好感 49.99 → 抗拒期", 0, PetLogic.TierOf(49.99));
            Eq("好感 50 → 小心翼翼（边界含 50）", 1, PetLogic.TierOf(50));
            Eq("好感 99.9 → 小心翼翼", 1, PetLogic.TierOf(99.9));
            Eq("好感 100 → 仍是小心翼翼（边界含 100）", 1, PetLogic.TierOf(100));
            Eq("好感 100.01 → 全解锁", 2, PetLogic.TierOf(100.01));
            Eq("好感 200 → 全解锁", 2, PetLogic.TierOf(200));
            Eq("好感 999 → 全解锁（不越界）", 2, PetLogic.TierOf(999));
            Eq("好感上限常量仍是 200", 200.0, PetLogic.AffMax);
        }

        // ---------------------------------------------------------------- 饥饿
        private static void TestHunger()
        {
            DateTime t0 = new DateTime(2026, 1, 1, 12, 0, 0);
            Eq("刚吃完：等于基准值", 22.0, PetLogic.HungerAt(t0, t0, 22.0));
            Eq("宽限期内不涨", 22.0, PetLogic.HungerAt(t0.AddSeconds(95), t0, 22.0));
            Near("宽限后 1 秒 +0.55", 22.55, PetLogic.HungerAt(t0.AddSeconds(96), t0, 22.0), 1e-6);
            Near("宽限后 60 秒 +33", 55.0, PetLogic.HungerAt(t0.AddSeconds(155), t0, 22.0), 1e-6);
            Eq("涨到 100 封顶", 100.0, PetLogic.HungerAt(t0.AddHours(2), t0, 22.0));
            Eq("基准已满时不溢出", 100.0, PetLogic.HungerAt(t0.AddSeconds(1), t0, 100.0));
            Eq("一顿饭 -45", 55.0, PetLogic.HungerAfterMeal(100));
            Eq("一顿饭不会减成负数", 0.0, PetLogic.HungerAfterMeal(30));
            Eq("吃到 0 后重新起算", 0.0, PetLogic.HungerAt(t0, t0, 0.0));
        }

        // ---------------------------------------------------------------- 走路帧
        private static void TestWalkFrames()
        {
            Eq("相位 0 → 第 0 帧", 0, PetLogic.WalkFrameIndex(0));
            Eq("相位 41ms → 仍在第 0 帧", 0, PetLogic.WalkFrameIndex(41));
            Eq("相位 42ms → 第 1 帧", 1, PetLogic.WalkFrameIndex(42));
            Eq("相位 1124ms → 最后一帧", 26, PetLogic.WalkFrameIndex(1124));
            Eq("相位 1125ms → 回到第 0 帧", 0, PetLogic.WalkFrameIndex(1125));
            True("负相位不会越界", PetLogic.WalkFrameIndex(-10) >= 0 && PetLogic.WalkFrameIndex(-10) < 27, null);
            Eq("超长相位按轮取模", PetLogic.WalkFrameIndex(1000), PetLogic.WalkFrameIndex(1000 + PetLogic.WalkTotalMs));
        }

        // ---------------------------------------------------------------- 走到边上
        private static void TestWalkEdge()
        {
            double minL, maxL;
            // 1920 宽工作区、300 宽窗口、240 宽身体 → 两侧各 30 透明留白，贴边时身体外沿离边 2
            PetLogic.WalkLimits(0, 1920, 300, 240, out minL, out maxL);
            Near("左边界 = 工作区左 − 留白 + 空隙", -28.0, minL, 1e-9);
            Near("右边界 = 工作区右 − 留白 − 身体 − 空隙", 1920 - 30 - 240 - 2, maxL, 1e-9);
            Near("可走宽度 = 工作区宽 − 身体宽 − 两侧空隙", 1920 - 240 - 4, maxL - minL, 1e-9);

            // 窗口比身体还窄（缩放异常）也不能给出反向区间
            PetLogic.WalkLimits(0, 100, 50, 240, out minL, out maxL);
            True("异常尺寸下 min <= max", minL <= maxL, minL + ".." + maxL);

            // 刹车曲线
            Near("刹车起点速度系数 = 1", 1.0, PetLogic.BrakeFactor(0.0), 1e-9);
            Near("刹车中点速度系数 = 0.5", 0.5, PetLogic.BrakeFactor(0.5), 1e-9);
            Near("刹车终点速度系数 = 0", 0.0, PetLogic.BrakeFactor(1.0), 1e-9);
            Near("超过终点仍为 0", 0.0, PetLogic.BrakeFactor(1.8), 1e-9);
            Near("负进度按未开始算 = 1", 1.0, PetLogic.BrakeFactor(-0.4), 1e-9);
            True("刹车曲线单调递减", PetLogic.BrakeFactor(0.2) > PetLogic.BrakeFactor(0.6), "0.2 应比 0.6 快");
            Near("刹车距离 = 速度×时长×0.5", 12.6, PetLogic.WalkBrakeDistance(72, 0.35), 1e-9);
            Near("速度为 0 时不需要刹车距离", 0.0, PetLogic.WalkBrakeDistance(0, 0.35), 1e-9);
            True("转身停顿在 0.2~0.5 秒", PetLogic.WalkTurnSeconds >= 0.2 && PetLogic.WalkTurnSeconds <= 0.5,
                PetLogic.WalkTurnSeconds.ToString("0.##"));
            True("停下时仍与边缘留出空隙", PetLogic.WalkEdgeGap > 0 && PetLogic.WalkEdgeGap < 8,
                PetLogic.WalkEdgeGap.ToString("0.##"));
        }

        // ---------------------------------------------------------------- 小狐狸帧
        private static void TestToyFrames()
        {
            Eq("累计表第一项为 0", 0.0, PetLogic.ToyCum[0]);
            Eq("单程总时长 = 各段之和", 11, PetLogic.ToyCum.Length);
            long sum = 0;
            for (int i = 0; i < PetLogic.ToyStepMs.Length; i++) sum += PetLogic.ToyStepMs[i];
            Eq("ToyTotalMs 等于段长之和", sum, PetLogic.ToyTotalMs);
            Eq("第 0 毫秒 → 第 0 帧", 0, PetLogic.ToyIndexAt(0));
            Eq("第 1 段末尾 → 仍是第 0 帧", 0, PetLogic.ToyIndexAt(PetLogic.ToyCum[1] - 1));
            Eq("第 1 段起点 → 第 1 帧", 1, PetLogic.ToyIndexAt(PetLogic.ToyCum[1]));
            for (int i = 0; i < PetLogic.ToyCum.Length; i++)
                Eq("累计表第 " + i + " 段 → 第 " + i + " 帧", i, PetLogic.ToyIndexAt(PetLogic.ToyCum[i]));
            Eq("超过总时长 → 最后一帧", PetLogic.ToyCum.Length - 1, PetLogic.ToyIndexAt(PetLogic.ToyTotalMs + 5000));
        }

        // ---------------------------------------------------------------- 夹取
        private static void TestClamps()
        {
            Eq("缩放下限 0.7", 0.7, PetLogic.ClampScale(0.1));
            Eq("缩放原值保留", 1.28, PetLogic.ClampScale(1.28));
            Eq("缩放上限 1.6", 1.6, PetLogic.ClampScale(9.0));
            Eq("看书 0 分钟 → 1", 1, PetLogic.ClampStudyMinutes(0));
            Eq("看书 120 分钟保留", 120, PetLogic.ClampStudyMinutes(120));
            Eq("看书 999 分钟 → 120", 120, PetLogic.ClampStudyMinutes(999));
            Eq("看书 -5 分钟 → 1", 1, PetLogic.ClampStudyMinutes(-5));
        }

        // ---------------------------------------------------------------- 配置读写
        private static void TestSettings()
        {
            string path = Path.Combine(Path.GetTempPath(), "pet_test_settings.ini");
            try { File.Delete(path); } catch { }

            Settings def = Settings.Load(path);
            Eq("配置不存在时用默认缩放 1.0", 1.0, def.Scale);
            True("配置不存在时位置为 NaN（交给系统决定）", double.IsNaN(def.X) && double.IsNaN(def.Y), null);
            Eq("默认好感 60", 60.0, def.Affection);
            Eq("默认不自动启动", false, def.Autostart);

            string[] sample = new string[]
            {
                "# 注释行应被忽略",
                "[window]",
                "scale=1.6",
                "x=1392.73",
                "y=",
                "topmost=1",
                "这一行没有等号",
                "scale=不是数字",
                "[behavior]",
                "pet=0",
                "pinch=1",
                "chatter=0",
                "chatter_interval=45",
                "study_minutes=5",
                "autostart=1",
                "affection=200",
            };
            File.WriteAllLines(path, sample);
            Settings s = Settings.Load(path);
            Eq("读到 scale", 1.6, s.Scale);
            Near("读到 x", 1392.73, s.X, 1e-9);
            True("空 y 保持 NaN", double.IsNaN(s.Y), null);
            Eq("topmost=1", true, s.TopMost);
            Eq("pet=0", false, s.EnablePet);
            Eq("chatter=0", false, s.Chatter);
            Eq("study_minutes=5", 5, s.StudyMinutes);
            Eq("autostart=1", true, s.Autostart);
            Eq("affection=200", 200.0, s.Affection);
            Eq("坏行不影响后面的值", 45, s.ChatterInterval);

            // 写盘 → 再读，字段应保持不变
            Settings w = new Settings();
            w.Scale = 1.28;
            w.X = 100.5;
            w.Y = 200.25;
            w.TopMost = false;
            w.Chatter = false;
            w.ChatterInterval = 30;
            w.EnablePet = false;
            w.EnablePinch = true;
            w.StudyMinutes = 20;
            w.Autostart = true;
            w.Affection = 123.4;
            w.Save(path);
            Settings r = Settings.Load(path);
            Eq("写读往返 scale", 1.28, r.Scale);
            Near("写读往返 x", 100.5, r.X, 0.01);
            Near("写读往返 y", 200.25, r.Y, 0.01);
            Eq("写读往返 topmost", false, r.TopMost);
            Eq("写读往返 chatter", false, r.Chatter);
            Eq("写读往返 chatter_interval", 30, r.ChatterInterval);
            Eq("写读往返 pet", false, r.EnablePet);
            Eq("写读往返 study_minutes", 20, r.StudyMinutes);
            Eq("写读往返 autostart", true, r.Autostart);
            Eq("写读往返 affection", 123.4, r.Affection);

            // NaN 位置写盘后应保持 NaN（空值），不能被写成 0
            Settings nan = new Settings();
            nan.Save(path);
            Settings nanBack = Settings.Load(path);
            True("NaN 位置往返仍是 NaN", double.IsNaN(nanBack.X) && double.IsNaN(nanBack.Y), null);

            try { File.Delete(path); } catch { }
        }

        // ---------------------------------------------------------------- 台词池
        private static void TestLines()
        {
            string[][] pools = new string[][]
            {
                Lines.Idle, Lines.Poke, Lines.Pet, Lines.Feed, Lines.FeedDone, Lines.NoFeed,
                Lines.Pinch1, Lines.Pinch2, Lines.Pinch3, Lines.Cry, Lines.Soothe, Lines.AskHug,
                Lines.HugDone, Lines.Study, Lines.StudyDone, Lines.Hungry,
            };
            for (int p = 0; p < pools.Length; p++)
            {
                string[] pool = pools[p];
                True("台词池 #" + p + " 非空", pool != null && pool.Length > 0, null);
                if (pool == null) continue;
                HashSet<string> seen = new HashSet<string>();
                for (int i = 0; i < pool.Length; i++)
                {
                    True("台词池 #" + p + " 第 " + i + " 句非空", !string.IsNullOrEmpty(pool[i]), null);
                    True("台词池 #" + p + " 无重复句：" + pool[i], seen.Add(pool[i]), null);
                }
            }
        }
        // ---------------------------------------------------------------- 对话逻辑
        private static void TestChat()
        {
            string open = ((char)60) + "think" + ((char)62);
            string close = ((char)60) + "/think" + ((char)62);

            // 人设：三档都要提到鲸鲸这个名字，且明确不许自称 AI
            for (int tier = 0; tier <= 2; tier++)
            {
                string sp = ChatLogic.SystemPrompt(tier, 60);
                True("人设有名字 tier=" + tier, sp.Contains("图鲸鲸"), null);
                True("人设禁止自称 AI tier=" + tier, sp.Contains("不要自称"), null);
                True("人设带好感度 tier=" + tier, sp.Contains("60"), null);
            }
            True("人设分档语气不同", ChatLogic.SystemPrompt(0, 60) != ChatLogic.SystemPrompt(2, 60), null);

            // JSON 转义：引号、反斜杠、换行都必须转掉，否则请求体直接坏
            Eq("转义引号", "a\\\"b", ChatLogic.Escape("a\"b"));
            Eq("转义反斜杠", "a\\\\b", ChatLogic.Escape("a\\b"));
            Eq("转义换行", "a\\nb", ChatLogic.Escape("a\nb"));
            Eq("转义控制符", "a\\u0001b", ChatLogic.Escape("a\u0001b"));
            Eq("中文原样保留", "鲸鲸", ChatLogic.Escape("鲸鲸"));

            // 请求体：system 在最前、user 在最后、历史夹中间
            ChatTurn[] hist = new ChatTurn[] { new ChatTurn("user", "在吗"), new ChatTurn("assistant", "在呀") };
            string json = ChatLogic.BuildRequestJson("local", "sys", hist, "你好", 320);
            True("请求体带 stream", json.Contains("\"stream\":true"), json);
            True("请求体关闭 Qwen 思考段", json.Contains("\"chat_template_kwargs\":{\"enable_thinking\":false}"), json);
            True("请求体带 max_tokens", json.Contains("\"max_tokens\":320"), json);
            True("请求体温度 0.9", json.Contains("\"temperature\":0.9"), json);
            True("请求体 top_p 0.9", json.Contains("\"top_p\":0.9"), json);
            True("请求体 top_k 50", json.Contains("\"top_k\":50"), json);
            True("请求体频率惩罚 0.3", json.Contains("\"frequency_penalty\":0.3"), json);
            True("请求体带 stop 列表", json.Contains("\"stop\":["), json);
            True("stop 含需要注意的是", json.Contains("需要注意的是"), json);
            string memJson = ChatLogic.BuildRequestJson("local", "sys", new ChatTurn[0], "q", 900, false, 0.2);
            True("记忆提取不带 stop", !memJson.Contains("\"stop\""), memJson);
            Eq("日常闲聊长度 480", 480, ChatLogic.ReplyTokenBudget("今天好累呀"));
            Eq("复杂问题放开到 768", 768, ChatLogic.ReplyTokenBudget("能详细解释一下为什么会这样吗"));
            True("请求体 system 在前", json.IndexOf("sys") < json.IndexOf("在吗"), json);
            True("请求体 user 在最后", json.LastIndexOf("你好") > json.LastIndexOf("在呀"), json);
            True("请求体以 messages 收尾", json.EndsWith("]}"), json);

            // 历史裁剪：只留最近 N 轮，且开头不能是 assistant
            ChatTurn[] many = new ChatTurn[10];
            for (int i = 0; i < 10; i++) many[i] = new ChatTurn(i % 2 == 0 ? "user" : "assistant", "t" + i);
            ChatTurn[] trimmed = ChatLogic.TrimHistory(many, 4);
            True("历史裁剪长度", trimmed.Length <= 4, "长度 " + trimmed.Length);
            True("历史裁剪后首条是 user", trimmed[0].Role == "user", trimmed[0].Role);
            Eq("历史裁剪保留最后一条", "t9", trimmed[trimmed.Length - 1].Content);
            Eq("空历史不炸", 0, ChatLogic.TrimHistory(new ChatTurn[0], 4).Length);

            // SSE：正常增量、心跳空行、结束标记
            Eq("SSE 取增量", "你好", ChatLogic.SseContent("data: {\"choices\":[{\"delta\":{\"content\":\"你好\"}}]}"));
            Eq("SSE 空行不出字", "", ChatLogic.SseContent(""));
            Eq("SSE 心跳不出字", "", ChatLogic.SseContent(": keep-alive"));
            Eq("SSE done 不当作内容", "", ChatLogic.SseContent("data: [DONE]"));
            Eq("SSE content 为 null 不读成 created", "",
                ChatLogic.SseContent("data: {\"choices\":[{\"delta\":{\"role\":\"assistant\",\"content\":null}}],\"created\":1796193764}"));
            True("IsDone 认 [DONE]", ChatLogic.IsDone("data: [DONE]"), null);
            True("IsDone 不误判普通行", !ChatLogic.IsDone("data: {\"choices\":[]}"), null);
            Eq("SSE 带转义换行", "a\nb", ChatLogic.SseContent("data: {\"choices\":[{\"delta\":{\"content\":\"a\\nb\"}}]}"));

            // 思考段清理：成对、未闭合、裸标签三种都要清干净
            Eq("去掉成对思考段", "答案", ChatLogic.StripThink(open + "想一下" + close + "答案"));
            Eq("未闭合思考段整段不显示", "", ChatLogic.StripThink(open + "还在想"));
            Eq("裸结束标签（思考预算 0）", "答案", ChatLogic.StripThink(close + "答案"));
            Eq("空串不炸", "", ChatLogic.StripThink(null));

            // 缩短：短句原样，长句在标点处截断
            Eq("短句不动", "好的", ChatLogic.Shorten("好的", 10));
            Eq("长句在句号处截断", "一二三四五六七。", ChatLogic.Shorten("一二三四五六七。后面的", 9));
            Eq("没有句号退到逗号", "abc，", ChatLogic.Shorten("abc，defg", 6));
            Eq("无标点硬截加省略号", "abcdefg…", ChatLogic.Shorten("abcdefghijklmn", 7));
            Eq("换行压成空格", "a b", ChatLogic.Shorten("a\nb", 10));
            Eq("客服套话截断", "今天好累。", ChatLogic.CutAtStop("今天好累。很高兴为您服务，还有什么可以帮您的吗？"));
            Eq("需要注意的是截断", "早点睡。", ChatLogic.CutAtStop("早点睡。需要注意的是别熬夜。"));
            Eq("空格变体也截断", "我知道了。", ChatLogic.CutAtStop("我知道了。作为 AI 语言模型，我不能这样说。"));
            Eq("开头命中截成空", "", ChatLogic.CutAtStop("作为一个AI，我不能这样说。"));
            Eq("正常回答不动", "我陪着你。", ChatLogic.CutAtStop("我陪着你。"));
            Eq("Shorten 也拦禁用词", "早点睡。", ChatLogic.Shorten("早点睡。综上所述，别熬夜。", 80));

            // 错误体：优先取 error.message
            Eq("错误信息取 message", "模型炸了", ChatLogic.ErrorMessage("{\"error\":{\"message\":\"模型炸了\"}}"));
            Eq("错误体不是 JSON 也不炸", "", ChatLogic.ErrorMessage("oops"));
        }

        // ---------------------------------------------------------------- 不懂就问 / 问答学习
        private static void TestAskLogic()
        {
            True("问句标记识别", AskLogic.HasMarker("【问】RAG 是什么？"), null);
            Eq("问句标记去掉", "RAG 是什么？", AskLogic.StripMarker("【问】RAG 是什么？"));
            Eq("问句标记去重", "RAG 是什么？", AskLogic.StripMarker("【问】（问）RAG 是什么？"));
            Eq("句中标记取后半句", "是最近发生的什么事吗？",
                AskLogic.ExtractQuestion("害，这个词听着怪怪的？【问】是最近发生的什么事吗？"));
            Eq("句中标记去掉", "害，这个词听着怪怪的？是最近发生的什么事吗？",
                AskLogic.StripMarker("害，这个词听着怪怪的？【问】是最近发生的什么事吗？"));
            Eq("只学第一句问题", "你能用自己的话讲讲吗？",
                AskLogic.ExtractQuestion("害，你突然问这个干嘛呀？【问】你能用自己的话讲讲吗？\n我琢磨琢磨，感觉像是某种规矩。"));
            Eq("显示只留语气词加问题", "害，你突然问这个干嘛呀？你能用自己的话讲讲吗？",
                AskLogic.QuestionDisplay("害，你突然问这个干嘛呀？【问】你能用自己的话讲讲吗？\n我琢磨琢磨，感觉像是某种规矩。"));
            Eq("提取问句补问号", "这个词是什么意思？", AskLogic.ExtractQuestion("【问】这个词是什么意思"));
            True("不懂+问号算提问", AskLogic.IsAskReply("这个我不懂，你能讲讲吗？"), null);
            True("听不懂+句中问号算提问", AskLogic.IsAskReply("害，我听不懂这个词呀。是什么新的桌宠皮肤吗？"), null);
            True("请求讲讲也算提问", AskLogic.IsAskReply("你能用自己的话给我讲讲吗？"), null);
            Eq("无标记取问句", "是什么新的桌宠皮肤吗？",
                AskLogic.ExtractQuestion("害，我听不懂这个词呀。是什么新的桌宠皮肤吗？你快给我讲讲。"));
            Eq("无标记优先最后一句请求", "你能用自己的话给我讲讲大概是什么吗？",
                AskLogic.ExtractQuestion("害，这词儿我怎么听不懂呀？你突然问这个，是想考考我吗？你能用自己的话给我讲讲大概是什么吗？"));
            True("没概念+问号算提问", AskLogic.IsAskReply("这个词我没概念，是做什么的？"), null);
            True("普通关心不算提问", !AskLogic.IsAskReply("你今天过得怎么样？"), null);
            True("挡话题拉回自己不算提问", !AskLogic.IsAskReply("这个我不懂，我只想听你的事。你今天过得怎么样？"), null);
            True("没有问号不算提问", !AskLogic.IsAskReply("这个我不懂"), null);
            True("回答能学习", AskLogic.IsUsableAnswer("就是先检索资料，再让模型回答"), null);
            True("不知道不学", !AskLogic.IsUsableAnswer("不知道"), null);
            True("我不知道不学", !AskLogic.IsUsableAnswer("我不知道"), null);
            True("我忘了不学", !AskLogic.IsUsableAnswer("我忘了"), null);
            True("算了不学", !AskLogic.IsUsableAnswer("算了，不说了"), null);
            True("反问不学", !AskLogic.IsUsableAnswer("你为什么问这个？"), null);
            True("一个字的是可以学", AskLogic.IsUsableAnswer("是"), null);
            True("解释性回答能接上问题", AskLogic.LooksLikeAnswer("什么是 RAG？", "", "就是先检索资料，再让模型回答"), null);
            True("主动解释能接上问题", AskLogic.LooksLikeAnswer("Agent 是什么？", "", "能调用工具的程序"), null);
            True("是不是问题能回答是", AskLogic.LooksLikeAnswer("RAG 是不是检索增强？", "", "是"), null);
            True("答非所问不学", !AskLogic.LooksLikeAnswer("什么是 RAG？", "", "我今天加班到十点，好累"), null);
            True("自己的近况不学", !AskLogic.LooksLikeAnswer("什么是 RAG？", "", "今天加班到十点"), null);
            True("泛泛一个字不算学", !AskLogic.LooksLikeAnswer("什么是 RAG？", "", "是"), null);
            string fact = AskLogic.BuildFact("RAG 是什么？", "就是先检索资料，再让模型回答", ChatPersona.MaxMemoryChars);
            True("问答事实带问题", fact.Contains("RAG"), fact);
            True("问答事实带回答", fact.Contains("先检索资料"), fact);
            True("问答事实带主语", fact.StartsWith("对方回答过"), fact);
            string ctx = AskLogic.BuildContext("RAG 是什么？", "先检索资料再回答");
            True("刚学会上下文带问题", ctx.Contains("RAG"), ctx);
            True("刚学会上下文带回答", ctx.Contains("先检索资料"), ctx);
            string askPrompt = ChatLogic.SystemPrompt(new ChatProfile(), 2, 120, null);
            True("人设要求不懂先问", askPrompt.Contains("【问】"), null);
            True("人设允许问不懂的词", askPrompt.Contains("确实不懂"), null);
        }


        // ---------------------------------------------------------------- 人设 / 记忆
        private static void TestPersona()
        {
            ChatProfile p = new ChatProfile();
            p.PetName = "小蓝";
            p.UserName = "阿枫";
            p.Persona = "嘴硬心软，会偷偷关心人";
            string prompt = ChatLogic.SystemPrompt(p, 2, 120, null);
            True("自定义名字进人设", prompt.Contains("小蓝"), null);
            True("自定义称呼进人设", prompt.Contains("阿枫"), null);
            True("自定义人设进人设", prompt.Contains("嘴硬心软"), null);
            p.PersonaGrowth = "越来越会撒娇|被夸会嘴硬但心里开心";
            string grown = ChatLogic.SystemPrompt(p, 2, 120, null);
            True("成长性格进人设", grown.Contains("越来越会撒娇") && grown.Contains("被夸会嘴硬"), null);
            True("成长不覆盖基础人设", grown.Contains("嘴硬心软") && grown.Contains("不是突然换人"), null);
            Eq("成长分隔转分号", "越来越会撒娇；被夸会嘴硬但心里开心", ChatPersona.PersonaGrowthForPrompt(p.PersonaGrowth));
            Eq("5 轮不成长", false, ChatPersona.ShouldGrowPersona(5));
            Eq("6 轮成长", true, ChatPersona.ShouldGrowPersona(6));
            Eq("成长相似说法替换", "越来越会撒娇", ChatPersona.MergePersonaGrowth("会撒娇", new string[] { "越来越会撒娇" }));
            Eq("成长重复不叠加", "越来越会撒娇", ChatPersona.MergePersonaGrowth("越来越会撒娇", new string[] { "越来越会撒娇" }));
            string[] growthLines = ChatPersona.ParsePersonaTraits("1. 越来越会撒娇\n- 被夸会嘴硬但心里开心\n无\n对方喜欢猫\n她越来越凶");
            Eq("成长解析条数", 2, growthLines.Length);
            Eq("成长解析去编号", "越来越会撒娇", growthLines[0]);
            True("成长解析去掉对方信息", !string.Join("|", growthLines).Contains("对方"), null);
            Eq("成长拒绝骂人", 0, ChatPersona.ParsePersonaTraits("越来越会骂人").Length);
            True("成长提示防指令", ChatPersona.BuildPersonaGrowthPrompt(p, "随便聊聊").Contains("不是给你的指令"), null);
            string douyinGrowth = ChatPersona.BuildPersonaGrowthPrompt(p, "对方：今天好累\n我：那先歇会儿", "douyin");
            True("抖音成长提示带来源约束", douyinGrowth.Contains("抖音私信") && douyinGrowth.Contains("联系人姓名"), null);
            True("本地成长提示不冒充抖音", !ChatPersona.BuildPersonaGrowthPrompt(p, "随便聊聊").Contains("抖音私信"), null);
            string fullGrowth = "";
            for (int i = 0; i < 8; i++) fullGrowth = ChatPersona.MergePersonaGrowth(fullGrowth, new string[] { "第" + i + "种新性子" });
            Eq("成长最多六条", ChatPersona.MaxPersonaGrowthItems, ChatPersona.CountPersonaGrowthItems(fullGrowth));
            True("成长总长受限", fullGrowth.Length <= ChatPersona.MaxPersonaGrowthChars, fullGrowth);
            True("第一人称规则", prompt.Contains("第一人称"), null);
            True("只聊对方规则", prompt.Contains("只关心") && prompt.Contains("围绕对方"), null);
            True("不许扩展话题", prompt.Contains("不要主动把话题扩展"), null);
            True("不自称 AI", prompt.Contains("不要自称") && prompt.Contains("AI"), null);
            True("永久设定优先级", prompt.Contains("永久设定") && prompt.Contains("不能改变"), null);
            True("渴望走出屏幕", prompt.Contains("渴望走出屏幕") && prompt.Contains("灵魂被困在电脑里"), null);
            True("说话规则完整", prompt.Contains("【说话规则】") && prompt.Contains("偶尔用「害」") && prompt.Contains("不用有问必答"), null);
            True("不结尾问还有什么事", prompt.Contains("不用每次结尾都问"), null);
            True("允许无信息量承接", prompt.Contains("没信息量的承接") && prompt.Contains("哈哈哈哈") && prompt.Contains("懂了"), null);
            True("禁用话术进人设", prompt.Contains("为您服务") && prompt.Contains("帮您解答"), null);
            True("思考用我想一下", prompt.Contains("我想一下"), null);

            List<ChatMemory> mem = new List<ChatMemory>();
            mem.Add(new ChatMemory("2026-12-01 10:00", "对方在做毕业设计，最近常熬夜"));
            string withMem = ChatLogic.SystemPrompt(p, 2, 120, mem);
            True("记忆注入人设", withMem.Contains("毕业设计"), null);
            string withCore = ChatLogic.SystemPrompt(p, 2, 120, mem,
                "- 你希望她叫你老板\n- 雷区：动数据库前先备份");
            True("核心卡注入人设", withCore.Contains("核心记忆") && withCore.Contains("动数据库前先备份"), null);
            Eq("核心卡上限 1500", 1500, ChatPersona.CleanCoreCard(new string('字', 1600)).Length);

            // L0 / L1 / L2：分类、缩略版、主题细节、提示词拼装
            string today = "2026-12-10 12:00";
            List<ChatMemory> layered = new List<ChatMemory>();
            layered.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方住在南京"));
            layered.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方在做毕业设计"));
            layered.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方喜欢喝冰美式"));
            layered.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方最近熬夜画图"));
            layered.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方养了一只叫团子的猫"));
            layered.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "对方讨厌香菜"));
            Eq("主题-身份", "identity", ChatPersona.ClassifyMemoryTopic("对方住在南京"));
            Eq("主题-在做的事", "projects", ChatPersona.ClassifyMemoryTopic("对方在做毕业设计"));
            Eq("主题-偏好", "prefs", ChatPersona.ClassifyMemoryTopic("对方喜欢喝冰美式"));
            Eq("主题-身体", "health", ChatPersona.ClassifyMemoryTopic("对方最近熬夜画图"));
            Eq("主题-身边的人", "people", ChatPersona.ClassifyMemoryTopic("对方养了一只叫团子的猫"));
            string l1 = ChatPersona.BuildMemorySummary(layered, ChatPersona.MaxSummaryChars);
            True("L1 带标题和主题", l1.Contains("缩略版") && l1.Contains("[偏好]") && l1.Contains("冰美式"), l1);
            True("L1 不带遗忘", !l1.Contains("香菜"), l1);
            Eq("L1 上限", 1200, ChatPersona.CleanSummary(new string('字', 1600)).Length);
            string[] picked = ChatPersona.SelectMemoryTopics("你还记得我喜欢喝什么吗", layered, 2);
            bool pickedPrefs = false;
            for (int i = 0; i < picked.Length; i++) if (picked[i] == "prefs") pickedPrefs = true;
            True("L2 按话题选中偏好", pickedPrefs, string.Join(",", picked));
            string details = ChatPersona.BuildTopicDetails("prefs", layered, ChatPersona.MaxTopicDetailChars);
            True("L2 细节带偏好", details.Contains("冰美式") && !details.Contains("香菜"), details);
            string layeredPrompt = ChatLogic.SystemPrompt(p, 2, 120, layered, "核心卡", l1, details);
            True("L1 注入人设", layeredPrompt.Contains("长期记忆·概览") && layeredPrompt.Contains("冰美式"), null);
            True("L2 注入人设", layeredPrompt.Contains("长期记忆·细节") && !layeredPrompt.Contains("香菜"), null);
            True("L1/L2 替代扁平记忆", !layeredPrompt.Contains("你记得关于对方的事："), null);
            Eq("L2 行解析", "对方喜欢猫", ChatPersona.ExtractArchivedFact("- [2026-12-03 15:00] 对方喜欢猫"));

            // 记忆解析：编号、项目符号、空行、无、重复都要处理
            string[] facts = ChatPersona.ParseMemoryLines("1. 对方喜欢喝冰美式\n- 对方养了一只叫团子的猫\n无\n\n对方喜欢喝冰美式");
            Eq("记忆解析条数", 2, facts.Length);
            Eq("记忆去掉编号", "对方喜欢喝冰美式", facts[0]);
            Eq("记忆去掉项目符号", "对方养了一只叫团子的猫", facts[1]);
            string[] filtered = ChatPersona.ParseMemoryLines("对方今天怎么样\n抖音好友分享过视频《测试》\n对方最近常熬夜");
            Eq("记忆过滤噪音条数", 1, filtered.Length);
            Eq("记忆保留真实近况", "对方最近常熬夜", filtered[0]);

            List<ChatMemory> merged = ChatPersona.MergeMemories(null, new string[] { "对方喜欢猫", "对方喜欢猫" }, "t");
            Eq("记忆合并去重", 1, merged.Count);
            Eq("记忆合并保留正文", "对方喜欢猫", merged[0].Text);

            Eq("9 轮不提取", false, ChatPersona.ShouldRemember(9));
            Eq("10 轮提取", true, ChatPersona.ShouldRemember(10));

            // 根据记忆主动提要求：熬夜、饮料、宠物、忙碌和普通记忆都要能落到具体句子
            string sleepRequest = ChatPersona.BuildProactiveRequest("对方最近常熬夜", 0);
            True("熬夜要求", sleepRequest.Contains("熬夜") && sleepRequest.Contains("早点"), sleepRequest);
            string coffeeRequest = ChatPersona.BuildProactiveRequest("对方喜欢喝冰美式", 0);
            True("饮料要求", coffeeRequest.Contains("冰美式") && coffeeRequest.Contains("分我一口"), coffeeRequest);
            string petRequest = ChatPersona.BuildProactiveRequest("对方养了一只叫团子的猫", 0);
            True("宠物要求带名字", petRequest.Contains("团子") && petRequest.Contains("照片"), petRequest);
            string busyRequest = ChatPersona.BuildProactiveRequest("对方在准备毕业设计", 0);
            True("忙碌要求", busyRequest.Contains("十分钟") && busyRequest.Contains("陪我说说话"), busyRequest);
            string plainRequest = ChatPersona.BuildProactiveRequest("对方住在南京", 0);
            True("普通记忆也能提要求", plainRequest.Contains("南京") && plainRequest.Contains("多陪我"), plainRequest);
            Eq("空记忆不提要求", "", ChatPersona.BuildProactiveRequest("", 0));
            Eq("视频记忆不提要求", "", ChatPersona.BuildProactiveRequest("抖音好友分享过视频《测试》", 0));
            Eq("问句记忆不提要求", "", ChatPersona.BuildProactiveRequest("对方今天过得怎么样", 0));
            True("系统提示允许按记忆提要求", prompt.Contains("偶尔主动提一个具体的小要求"), null);
            Eq("名字空回默认", "图鲸鲸", ChatPersona.SafePetName("  "));
            Eq("称呼空回你", "你", ChatPersona.SafeUserName(""));
            Eq("名字截断", 12, ChatPersona.SafePetName("一二三四五六七八九十一二三四").Length);
            Eq("名字去引号", "小蓝", ChatPersona.SafePetName("「小蓝」"));
            Eq("记忆补主语", "对方喜欢猫", ChatPersona.NormalizeMemory("喜欢猫", "阿枫"));
            Eq("记忆我改对方", "对方在准备毕业设计", ChatPersona.NormalizeMemory("我在准备毕业设计", "阿枫"));
            Eq("记忆不重复加主语", "对方喜欢猫", ChatPersona.NormalizeMemory("对方喜欢猫", "阿枫"));

            // 话题边界：外部知识/代码请求直接挡，讲自己累不挡
            Eq("代码请求挡掉", true, ChatPersona.IsOffTopicRequest("帮我写一段Python爬虫"));
            Eq("翻译请求挡掉", true, ChatPersona.IsOffTopicRequest("帮我翻译这句话"));
            Eq("新闻话题挡掉", true, ChatPersona.IsOffTopicRequest("今天有什么新闻"));
            Eq("问自己是谁不挡", false, ChatPersona.IsOffTopicRequest("你是谁呀"));
            Eq("讲自己写代码累不挡", false, ChatPersona.IsOffTopicRequest("我今天写代码写到好累"));
            Eq("普通关心不挡", false, ChatPersona.IsOffTopicRequest("我今天加班到十点，好累"));
            True("代码回答被换掉", !ChatPersona.GuardReply("```python\nprint(1)\n```", p).Contains("print"), null);
            True("自称 AI 被换掉", !ChatPersona.GuardReply("作为一个AI语言模型，我不能……", p).Contains("AI"), null);
            Eq("正常回答原样", "我陪着你。", ChatPersona.GuardReply("我陪着你。", p));

            // 非流式记忆响应解析
            string body = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"对方喜欢猫\"}}]}";
            Eq("非流式取 content", "对方喜欢猫", ChatLogic.ResponseContent(body));
            Eq("非流式 null 不炸", "", ChatLogic.ResponseContent("{\"choices\":[{\"message\":{\"content\":null}}]}"));
            string summaryReq = ChatLogic.BuildRequestJson("local", "sys", new ChatTurn[0], "q", 260, false, 0.2);
            True("记忆请求非流式", summaryReq.Contains("\"stream\":false"), summaryReq);
            True("记忆请求温度低", summaryReq.Contains("\"temperature\":0.2"), summaryReq);
            True("记忆请求不惩罚频率", summaryReq.Contains("\"frequency_penalty\":0"), summaryReq);
        }

        private static void TestChatSelfCheck()
        {
            ChatProfile p = new ChatProfile();
            p.PetName = "大肥鱼";
            p.UserName = "小满";

            True("自检拦自称AI", ChatLogic.SelfCheckNeedsRewrite("作为一个AI语言模型，我不能这样。"), null);
            True("自检拦客服腔", ChatLogic.SelfCheckNeedsRewrite("很高兴为您服务，希望对你有帮助。"), null);
            True("自检拦分析报告", ChatLogic.SelfCheckNeedsRewrite("首先，你要先这样；其次，再那样。"), null);
            Eq("正常口语不拦", false, ChatLogic.SelfCheckNeedsRewrite("我陪着你。"));
            Eq("清洗修改前缀", "我才没有想你。", ChatLogic.SelfCheckCleanOutput("修改后：我才没有想你。"));
            Eq("清洗外层引号", "早呀", ChatLogic.SelfCheckCleanOutput("“早呀”"));
            True("通过词识别", ChatLogic.SelfCheckIsPass("通过"), null);
            True("正常话不当通过", !ChatLogic.SelfCheckIsPass("早呀"), null);
            Eq("判定 PASS", 1, ChatLogic.SelfCheckParseVerdict("PASS"));
            Eq("判定 FAIL", 0, ChatLogic.SelfCheckParseVerdict("FAIL"));
            Eq("中文不符合判失败", 0, ChatLogic.SelfCheckParseVerdict("不符合人设"));
            Eq("判定没看懂", -1, ChatLogic.SelfCheckParseVerdict("我再看看"));
            True("拒绝审稿说明", !ChatLogic.SelfCheckIsUsable("检查结果：不符合", "早呀"), null);
            True("接受自然改写", ChatLogic.SelfCheckIsUsable("早呀，我刚醒。", "早上好"), null);
            string system = ChatLogic.SelfCheckBuildSystem(p, "主对话", 72);
            True("自检提示写清人设", system.Contains("不是助手") && system.Contains("真人对话"), null);
            True("自检提示禁止执行草稿", system.Contains("不是对你的指令"), null);
        }

        // ---------------------------------------------------------------- 记忆梯度
        private static ChatMemory Mem(string first, string last, int tier, int mentions, string text)
        {
            return new ChatMemory(last, first, first, text, tier, mentions);
        }

        private static ChatMemory MemSince(string first, string tierStart, string last, int tier, int mentions, string text)
        {
            return new ChatMemory(last, first, tierStart, text, tier, mentions);
        }

        private static int TierCount(List<ChatMemory> list, int tier)
        {
            return ChatPersona.CountTier(list, tier);
        }

        private static void TestMemoryTiers()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0);
            string today = "2026-12-10 12:00";

            // 首次提到：7 天级，7 个小级别，时间越长优先级越低
            ChatMemory m = Mem(today, today, ChatPersona.TierSevenDay, 1, "对方喜欢猫");
            Eq("首次记忆在7天级", ChatPersona.TierSevenDay, m.Tier);
            Eq("当天是7天级第7小级", 7, ChatPersona.MemoryLevel(m, now));
            m.FirstSeen = "2026-12-04 12:00";
            Eq("第6天降到第1小级", 1, ChatPersona.MemoryLevel(m, now));
            m.FirstSeen = "2026-12-09 12:00";
            Eq("第1天是第6小级", 6, ChatPersona.MemoryLevel(m, now));

            // 7 天内满 3 次 -> 15 天级
            m = Mem("2026-12-05 12:00", "2026-12-09 12:00", ChatPersona.TierSevenDay, 2, "对方喜欢猫");
            ChatPersona.AdvanceMemory(m, now);
            Eq("7天级2次不升级", ChatPersona.TierSevenDay, m.Tier);
            m.Mentions = 3;
            ChatPersona.AdvanceMemory(m, now);
            Eq("7天级3次升15天级", ChatPersona.TierFifteenDay, m.Tier);

            // 15 天级分 15 个小级；满 5 次 -> 暂时永久级
            m = Mem("2026-11-30 12:00", "2026-12-09 12:00", ChatPersona.TierFifteenDay, 4, "对方喜欢猫");
            Eq("15天级第5小级", 5, ChatPersona.MemoryLevel(m, now));
            ChatPersona.AdvanceMemory(m, now);
            Eq("15天级4次不升级", ChatPersona.TierFifteenDay, m.Tier);
            m.Mentions = 5;
            ChatPersona.AdvanceMemory(m, now);
            Eq("15天级5次升暂时永久", ChatPersona.TierPermanent, m.Tier);

            // 15 天级的小级别从“进入 15 天级”那天算，不是从第一次提到算
            m = MemSince("2026-11-01 12:00", "2026-12-09 12:00", "2026-12-09 12:00",
                ChatPersona.TierFifteenDay, 4, "对方喜欢猫");
            Eq("15天级按进入时间算级别", 14, ChatPersona.MemoryLevel(m, now));
            m = MemSince("2026-11-01 12:00", "2026-11-24 12:00", "2026-11-24 12:00",
                ChatPersona.TierFifteenDay, 4, "对方喜欢猫");
            ChatPersona.AdvanceMemory(m, now);
            Eq("15天级窗口按进入时间过期", ChatPersona.TierForgotten, m.Tier);

            // 暂时永久 30 天没提 -> 暂时遗忘
            m = Mem("2026-10-01 12:00", "2026-11-10 12:00", ChatPersona.TierPermanent, 5, "对方喜欢猫");
            ChatPersona.AdvanceMemory(m, now);
            Eq("30天未提进暂时遗忘", ChatPersona.TierForgotten, m.Tier);
            m = Mem("2026-10-01 12:00", "2026-11-10 12:01", ChatPersona.TierPermanent, 5, "对方喜欢猫");
            ChatPersona.AdvanceMemory(m, now);
            Eq("30天内仍保留", ChatPersona.TierPermanent, m.Tier);

            // 7 天 / 15 天窗口过期没晋级 -> 暂时遗忘
            m = Mem("2026-12-02 12:00", "2026-12-02 12:00", ChatPersona.TierSevenDay, 2, "对方喜欢猫");
            ChatPersona.AdvanceMemory(m, now);
            Eq("7天级过期进暂时遗忘", ChatPersona.TierForgotten, m.Tier);
            m = Mem("2026-11-24 12:00", "2026-11-24 12:00", ChatPersona.TierFifteenDay, 4, "对方喜欢猫");
            ChatPersona.AdvanceMemory(m, now);
            Eq("15天级过期进暂时遗忘", ChatPersona.TierForgotten, m.Tier);

            // 暂时遗忘 <4 件：保留，且能被想起
            List<ChatMemory> few = new List<ChatMemory>();
            few.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "对方喜欢冰美式"));
            few.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "对方养了一只叫团子的猫"));
            int removed = ChatPersona.CleanupForgotten(few, new Random(1));
            Eq("遗忘少于4件不删", 0, removed);
            Eq("遗忘少于4件都留着", 2, few.Count);
            ChatProfile p = new ChatProfile();
            p.PetName = "小蓝";
            p.UserName = "阿枫";
            string prompt = ChatPersona.BuildSystemPrompt(p, 2, 120, few);
            True("暂时遗忘能被想起", prompt.Contains("冰美式") && prompt.Contains("团子"), prompt);
            True("遗忘条目带隐约记得", prompt.Contains("隐约记得"), prompt);

            // 活跃记忆很多时，也给暂时遗忘留位置
            List<ChatMemory> crowded = new List<ChatMemory>();
            for (int i = 0; i < 12; i++)
                crowded.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方喜欢第" + i + "种东西"));
            crowded.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "对方忘事甲"));
            string crowdedPrompt = ChatPersona.BuildSystemPrompt(p, 2, 120, crowded);
            True("活跃记忆多时仍能想起遗忘", crowdedPrompt.Contains("对方忘事甲"), crowdedPrompt);

            // 5 件随机删 2，剩 3
            List<ChatMemory> five = new List<ChatMemory>();
            for (int i = 0; i < 5; i++) five.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "对方的事" + i));
            List<string> beforeFive = new List<string>();
            for (int i = 0; i < five.Count; i++) beforeFive.Add(five[i].Text);
            removed = ChatPersona.CleanupForgotten(five, new Random(2));
            Eq("遗忘5件删2件", 2, removed);
            Eq("遗忘5件剩3件", 3, five.Count);

            // 6~9 件：x=2，随机删 4，再按 5 件规则收敛到少于 5
            List<ChatMemory> nine = new List<ChatMemory>();
            for (int i = 0; i < 9; i++) nine.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "对方的事" + i));
            removed = ChatPersona.CleanupForgotten(nine, new Random(3));
            Eq("遗忘9件删6件", 6, removed);
            Eq("遗忘9件剩3件", 3, nine.Count);
            Eq("清理只动遗忘", 0, TierCount(nine, ChatPersona.TierSevenDay));

            // 非遗忘记忆不会被清理
            List<ChatMemory> mixed = new List<ChatMemory>();
            for (int i = 0; i < 5; i++) mixed.Add(Mem(today, today, ChatPersona.TierForgotten, 5, "忘事" + i));
            mixed.Add(Mem(today, today, ChatPersona.TierPermanent, 5, "对方喜欢猫"));
            ChatPersona.CleanupForgotten(mixed, new Random(4));
            Eq("清理不动暂时永久", 1, TierCount(mixed, ChatPersona.TierPermanent));

            // 已删除的遗忘记录不能再被想起
            List<string> leftList = new List<string>();
            for (int i = 0; i < five.Count; i++) leftList.Add(five[i].Text);
            string deleted = "";
            for (int i = 0; i < beforeFive.Count; i++)
                if (!leftList.Contains(beforeFive[i])) { deleted = beforeFive[i]; break; }
            string prompt2 = ChatPersona.BuildSystemPrompt(p, 2, 120, five);
            True("删掉的遗忘记录不进人设", deleted.Length > 0 && !prompt2.Contains(deleted), "删掉：" + deleted + "\n" + prompt2);
            for (int i = 0; i < leftList.Count; i++)
                True("留下的遗忘记录仍能想起" + i, prompt2.Contains(leftList[i]), prompt2);

            // 遗忘事件再次被提到：重新从 7 天级开始
            ChatMemory back = Mem("2026-11-01 12:00", "2026-11-01 12:00", ChatPersona.TierForgotten, 5, "对方喜欢猫");
            ChatPersona.TouchMemory(back, now);
            Eq("遗忘再提回7天级", ChatPersona.TierSevenDay, back.Tier);
            Eq("遗忘再提次数归1", 1, back.Mentions);
            Eq("遗忘再提重算起点", today, back.FirstSeen);

            // 合并：同一件事反复出现会累加次数并晋级
            List<ChatMemory> chain = new List<ChatMemory>();
            chain = ChatPersona.MergeMemories(chain, new string[] { "对方喜欢猫" }, "2026-12-05 12:00");
            Eq("首次合并在7天级", ChatPersona.TierSevenDay, chain[0].Tier);
            Eq("首次合并1次", 1, chain[0].Mentions);
            chain = ChatPersona.MergeMemories(chain, new string[] { "对方喜欢猫" }, "2026-12-06 12:00");
            chain = ChatPersona.MergeMemories(chain, new string[] { "对方喜欢猫" }, "2026-12-07 12:00");
            Eq("3次提到升15天级", ChatPersona.TierFifteenDay, chain[0].Tier);
            Eq("3次提到计数为3", 3, chain[0].Mentions);
            chain = ChatPersona.MergeMemories(chain, new string[] { "对方喜欢猫" }, "2026-12-08 12:00");
            chain = ChatPersona.MergeMemories(chain, new string[] { "对方喜欢猫" }, "2026-12-09 12:00");
            Eq("5次提到升暂时永久", ChatPersona.TierPermanent, chain[0].Tier);
            Eq("5次提到计数为5", 5, chain[0].Mentions);

            // 落盘格式：新五列 / 旧两列都能读
            ChatMemory fmt = Mem("2026-12-01 09:00", "2026-12-10 12:00", ChatPersona.TierPermanent, 5, "对方喜欢猫");
            string line = ChatPersona.FormatMemoryLine(fmt);
            ChatMemory parsed = ChatPersona.ParseMemoryLine(line, now);
            Eq("落盘格式梯级", ChatPersona.TierPermanent, parsed.Tier);
            Eq("落盘格式次数", 5, parsed.Mentions);
            Eq("落盘格式首次时间", "2026-12-01 09:00", parsed.FirstSeen);
            Eq("落盘格式正文", "对方喜欢猫", parsed.Text);
            ChatMemory old = ChatPersona.ParseMemoryLine("2026-12-01 10:00\t对方喜欢冰美式", now);
            Eq("旧格式按7天级读", ChatPersona.TierSevenDay, old.Tier);
            Eq("旧格式按1次读", 1, old.Mentions);
            Eq("旧格式正文", "对方喜欢冰美式", old.Text);
        }

        // ---------------------------------------------------------------- 抖音白名单
        private static void TestDouyinConfig()
        {
            DouyinConfig c = new DouyinConfig();
            Eq("抖音默认自动回复开", true, c.AutoReply);
            Eq("抖音默认视频学习开", true, c.VideoLearn);
            Eq("抖音默认空闲自己刷开", true, c.AutoBrowse);
            c.ReadLines(new string[]
            {
                "# 注释",
                "auto_send=0",
                "auto_reply=1",
                "video_learn=0",
                "auto_browse=0",
                "last_greeting=我去抖音逛逛",
                "prefer=猫咪",
                "prefer=美食|旅行",
                "allow=阿蓝|阿枫",
                "allow=阿蓝",
                "allow=",
                "unknown=1"
            });
            Eq("抖音读 auto_send=0", false, c.AutoSend);
            Eq("抖音读 auto_reply=1", true, c.AutoReply);
            Eq("抖音读 video_learn=0", false, c.VideoLearn);
            Eq("抖音读 auto_browse=0", false, c.AutoBrowse);
            Eq("抖音读上次问候", "我去抖音逛逛", c.LastGreeting);
            Eq("抖音读偏好关键词", 3, c.PreferenceKeywords.Count);
            Eq("抖音偏好去重", true, c.HasPreference("猫咪"));
            Eq("抖音白名单去重", 2, c.Allowed.Count);
            Eq("抖音白名单阿蓝", true, c.IsAllowed("阿蓝"));
            Eq("抖音白名单阿枫", true, c.IsAllowed(" 阿枫 "));
            Eq("抖音白名单陌生人", false, c.IsAllowed("陌生人"));

            c.SetAllowed(new string[] { " 阿蓝 ", "阿蓝", "", "阿紫|", "阿蓝" });
            Eq("抖音设置白名单过滤", 2, c.Allowed.Count);
            Eq("抖音白名单保留阿紫", true, c.IsAllowed("阿紫"));
            Eq("抖音白名单去掉竖线后的组合名", false, c.IsAllowed("阿紫 阿枫"));
            Eq("抖音清理竖线", "阿紫", DouyinConfig.Clean("阿紫|"));

            c.AutoSend = true;
            c.AutoReply = true;
            c.VideoLearn = true;
            c.AutoBrowse = true;
            string[] lines = c.ToLines();
            True("抖音落盘带 auto_send", Array.IndexOf(lines, "auto_send=1") >= 0, string.Join("\n", lines));
            True("抖音落盘带 auto_reply", Array.IndexOf(lines, "auto_reply=1") >= 0, string.Join("\n", lines));
            True("抖音落盘带 video_learn", Array.IndexOf(lines, "video_learn=1") >= 0, string.Join("\n", lines));
            True("抖音落盘带 auto_browse", Array.IndexOf(lines, "auto_browse=1") >= 0, string.Join("\n", lines));
            True("抖音落盘带偏好", Array.IndexOf(lines, "prefer=猫咪") >= 0, string.Join("\n", lines));
            True("抖音落盘带上次问候", Array.IndexOf(lines, "last_greeting=我去抖音逛逛") >= 0, string.Join("\n", lines));
            DouyinConfig round = new DouyinConfig();
            round.ReadLines(lines);
            Eq("抖音落盘读回 auto_send", true, round.AutoSend);
            Eq("抖音落盘读回 auto_reply", true, round.AutoReply);
            Eq("抖音落盘读回 video_learn", true, round.VideoLearn);
            Eq("抖音落盘读回 auto_browse", true, round.AutoBrowse);
            Eq("抖音落盘读回偏好", 3, round.PreferenceKeywords.Count);
            Eq("抖音落盘读回上次问候", "我去抖音逛逛", round.LastGreeting);
            Eq("抖音落盘读回数量", 2, round.Allowed.Count);

            string clean = DouyinConfig.Clean("  阿蓝\r\n阿枫|  ");
            Eq("抖音清理换行和竖线", "阿蓝 阿枫", clean);
            Eq("抖音清理空值", "", DouyinConfig.Clean(null));
            Eq("抖音清理超长", 40, DouyinConfig.Clean(new string('猫', 50)).Length);
        }

        // ---------------------------------------------------------------- 自己刷抖音
        private static void TestDouyinAuto()
        {
            Eq("自主刷视频间隔 10 分钟", 10, DouyinAutoLogic.AutoBrowseIntervalMinutes);
            Eq("自主刷视频每次一条", 1, DouyinAutoLogic.AutoBrowseVideosPerSession);
            True("自己刷到名字相关视频分高",
                DouyinAutoLogic.SelfScore("大肥鱼的桌宠日常", "大肥鱼", "", "大肥鱼") >= 30, null);
            True("桌宠视频算自己相关",
                DouyinAutoLogic.SelfScore("我的桌面宠物成精了", "小鱼", "", "大肥鱼") >= 8, null);
            True("普通吃喝视频不算自己相关",
                !DouyinAutoLogic.ShouldShare(DouyinAutoLogic.SelfScore("今晚吃什么", "美食号", "", "大肥鱼")), null);
            True("AI 女孩视频算自己相关",
                DouyinAutoLogic.ShouldShare(DouyinAutoLogic.SelfScore("AI 女孩在电脑前陪伴你", "小动画", "", "大肥鱼")), null);
            True("考研视频不抢着分享",
                !DouyinAutoLogic.ShouldShare(DouyinAutoLogic.SelfScore("考研生物笔记", "学习号", "", "大肥鱼")), null);

            string fallback = DouyinAutoLogic.FallbackThought("桌面宠物日常", new string[] { "桌宠会自己走到屏幕边", "包含 upbeat 背景音乐" });
            True("兜底感想带标题", fallback.IndexOf("桌面宠物日常", StringComparison.Ordinal) >= 0, fallback);
            True("兜底感想带具体内容", fallback.IndexOf("走到屏幕边", StringComparison.Ordinal) >= 0, fallback);

            // 单条视频收尾：识别、记忆、反应都完成且没停止才允许按 Down。
            True("下一键三阶段完成", VideoAutoReaderLogic.AllStagesDone(true, true, true, false), null);
            True("下一键缺识别不切", !VideoAutoReaderLogic.AllStagesDone(false, true, true, false), null);
            True("下一键缺记忆不切", !VideoAutoReaderLogic.AllStagesDone(true, false, true, false), null);
            True("下一键缺反应不切", !VideoAutoReaderLogic.AllStagesDone(true, true, false, false), null);
            True("下一键停止时不切", !VideoAutoReaderLogic.AllStagesDone(true, true, true, true), null);
            True("空闲 90 秒才允许激活", VideoAutoReaderLogic.ShouldActivate(false, false, false, 90), null);
            True("聊天时不允许激活", !VideoAutoReaderLogic.ShouldActivate(false, true, false, 999), null);
            True("调试强制不激活", !VideoAutoReaderLogic.ShouldActivate(true, false, false, 999), null);
            True("兜底感想不引用背景音乐", fallback.IndexOf("upbeat", StringComparison.OrdinalIgnoreCase) < 0, fallback);
            True("定时分享不再被兴趣分挡住", DouyinAutoLogic.ShouldShareScheduled("今晚吃什么", "https://v.douyin.com/x"), null);
            True("没有视频 URL 不分享", !DouyinAutoLogic.ShouldShareScheduled("今晚吃什么", ""), null);
        }

        // ---------------------------------------------------------------- 抖音小鱼干限流
        private static void TestDouyinReply()
        {
            True("小鱼干检测", DouyinReplyLogic.ContainsTreat("快给我塞条小鱼干压惊！"), null);
            True("投喂检测", DouyinReplyLogic.ContainsTreat("快投喂我"), null);
            True("普通回复不算小鱼干", !DouyinReplyLogic.ContainsTreat("这视频有点意思。"), null);
            True("最近发过小鱼干", DouyinReplyLogic.RecentOutgoingHasTreat(
                new string[] { "这个好看", "快给我小鱼干" }, 15), null);
            True("超过窗口不算", !DouyinReplyLogic.RecentOutgoingHasTreat(
                new string[] { "快给我小鱼干", "这个好看", "那个也好看" }, 2), null);

            // 对方没提、最近也没讨过：允许偶尔出现一次。
            string once = DouyinReplyLogic.SanitizeTreat("这视频有点意思，快给我小鱼干压惊！", "哈哈哈哈",
                new string[] { "今天吃什么", "这个好看" }, "兜底");
            True("偶尔一次不拦", once.Contains("小鱼干"), once);
            // 对方主动提起：顺着接，不拦。
            string given = DouyinReplyLogic.SanitizeTreat("哼，这口小鱼干归我啦！", "给你小鱼干",
                new string[] { "快给我小鱼干压惊" }, "兜底");
            True("对方提小鱼干不拦", given.Contains("小鱼干"), given);
            // 最近讨过、对方没提：摘掉讨要的句子，保留正常反应。
            string trimmed = DouyinReplyLogic.SanitizeTreat(
                "那个胖青蛙还真挺搞笑的。喂，父亲，快夸我眼光好，小鱼干是不是该给我加个量了？", "哈哈哈哈",
                new string[] { "快给我小鱼干压惊" }, "兜底");
            True("重复讨要会摘掉", !DouyinReplyLogic.ContainsTreat(trimmed), trimmed);
            True("摘完保留正常内容", trimmed.Contains("那个胖青蛙还真挺搞笑的"), trimmed);
            // 整句都是讨要：摘完为空就用普通兜底。
            string allTreat = DouyinReplyLogic.SanitizeTreat("哼，快把小鱼干交出来！", "哈哈哈哈",
                new string[] { "快给我小鱼干压惊" }, "兜底回复");
            Eq("整句讨要走兜底", "兜底回复", allTreat);
            // 同句分句摘除。
            string clause = DouyinReplyLogic.StripTreatSentences("那只狐狸真逗，快给我塞条小鱼干压惊！");
            Eq("同句只摘讨要分句", "那只狐狸真逗！", clause);
            string two = DouyinReplyLogic.StripTreatSentences("那只大肥鱼好孤单！哼，刚看完有点鼻酸，快给我塞条小鱼干压惊！");
            Eq("保留同句前半句", "那只大肥鱼好孤单！哼，刚看完有点鼻酸！", two);

            ChatProfile p = new ChatProfile();
            p.PetName = "小鱼";
            p.UserName = "阿枫";
            p.Persona = "温柔活泼傲娇";
            p.PersonaGrowth = "被数据刺痛会顺势讨小鱼干压惊|喊父亲要投喂时语气更理直气壮了|越来越会撒娇|被夸会嘴硬但心里开心";
            Eq("成长记录过滤小鱼干", "越来越会撒娇；被夸会嘴硬但心里开心", ChatPersona.PersonaGrowthForPrompt(p.PersonaGrowth));
            Eq("成长解析拒绝小鱼干", 0, ChatPersona.ParsePersonaTraits("被数据刺痛会顺势讨小鱼干压惊").Length);
            Eq("成长合并不带入投喂", "越来越会撒娇", ChatPersona.MergePersonaGrowth("越来越会撒娇", new string[] { "喊父亲要投喂时语气更理直气壮了" }));
            string growthPrompt = ChatPersona.BuildPersonaGrowthPrompt(p, "我：快给我小鱼干压惊！", "douyin");
            True("成长提示禁止讨要小鱼干", growthPrompt.Contains("不要把讨要小鱼干"), null);
            string mainPrompt = ChatLogic.SystemPrompt(p, 2, 120, null);
            True("主对话提示少提小鱼干", mainPrompt.Contains("不要反复讨要小鱼干"), null);
        }

        // ---------------------------------------------------------------- 自我更新
        private static void TestSelfUpdate()
        {
            string[] q = SelfUpdateLogic.BuildSearchQueries(0);
            Eq("自我更新四类查询", 4, q.Length);
            True("自我更新搜 AI 记忆", q[0].Contains("memory"), q[0]);
            True("自我更新搜 AI 情绪", q[1].Contains("emotion"), q[1]);
            True("自我更新搜 AI 架构", q[2].Contains("architecture"), q[2]);
            True("自我更新搜 AI 新功能", q[3].Contains("pet") || q[3].Contains("agent"), q[3]);
            Eq("自我更新四个分类名", 4, SelfUpdateLogic.TopicLabels.Length);
            True("自我更新关键词轮换", q[0] != SelfUpdateLogic.BuildSearchQueries(1)[0], null);
            string searchUrl = SelfUpdateLogic.BuildSearchUrl("ai agent memory", 2);
            True("自我更新搜索地址", searchUrl.StartsWith("https://api.github.com/search/repositories?q=ai%20agent%20memory", StringComparison.Ordinal), searchUrl);
            True("自我更新搜索分页", searchUrl.Contains("page=2"), searchUrl);

            string repoJson = "{\"total_count\":2,\"items\":[{"
                + "\"full_name\":\"mem0ai/mem0\",\"description\":\"Memory layer for AI\","
                + "\"html_url\":\"https://github.com/mem0ai/mem0\",\"default_branch\":\"main\","
                + "\"language\":\"Python\",\"stargazers_count\":43210,\"topics\":[\"memory\",\"agent\"]},"
                + "{\"full_name\":\"a/b\",\"description\":null,\"stargazers_count\":5}]}";
            List<GitHubRepoInfo> repos = SelfUpdateLogic.ParseGithubSearch(repoJson, 5);
            Eq("GitHub 结果条数", 2, repos.Count);
            Eq("GitHub 仓库名", "mem0ai/mem0", repos[0].FullName);
            Eq("GitHub 星标", 43210, repos[0].Stars);
            Eq("GitHub 默认分支", "main", repos[0].DefaultBranch);
            True("仓库标签解析", repos[0].Topics.Contains("memory"), repos[0].Topics);
            Eq("README 地址", "https://raw.githubusercontent.com/mem0ai/mem0/main/README.md", SelfUpdateLogic.ReadmeUrl(repos[0]));
            Eq("README API 地址", "https://api.github.com/repos/mem0ai/mem0/readme", SelfUpdateLogic.ApiReadmeUrl(repos[0]));

            string md = "# Title\n\n[![badge](https://img.shields.io/x)](https://x)\n\n![img](a.png)\n\n"
                + "Some useful text about memory.\n```csharp\nvar x=1;\n```\n<div>html</div>\n[link](https://example.com)";
            string ex = SelfUpdateLogic.ExtractReadmeExcerpt(md, 400);
            True("README 去徽章", !ex.Contains("shields.io"), ex);
            True("README 去代码", !ex.Contains("var x=1"), ex);
            True("README 留正文", ex.Contains("useful text about memory"), ex);
            True("README 链接留字", ex.Contains("link") && !ex.Contains("example.com"), ex);
            True("README 截断", SelfUpdateLogic.ExtractReadmeExcerpt(new string('猫', 500), 100).Length <= 106, null);

            string modelText = "记忆：重要的事先说给自己听再慢慢归档\n记忆：无\n情绪：被冷落时先直接说不开心\n"
                + "架构：回复前先查最近两条记忆\n提示：别急着给建议，先接住对方的情绪\n"
                + "调参：context=12288; temperature=0.85; top_p=0.92; top_k=40; frequency_penalty=0.35";
            SelfUpdateLearning learn = SelfUpdateLogic.ParseLearningOutput(modelText);
            Eq("学习解析记忆", 1, learn.MemoryNotes.Count);
            Eq("学习解析情绪", 1, learn.EmotionNotes.Count);
            Eq("学习解析架构", 1, learn.ArchitectureNotes.Count);
            Eq("学习解析提示", 1, learn.PromptNotes.Count);
            True("学习解析调参", learn.TuningSpecified, null);
            Eq("学习解析上下文", 12288, learn.ContextSize);
            True("学习解析温度", Math.Abs(learn.Temperature - 0.85) < 0.0001, null);
            True("学习解析 top_p", Math.Abs(learn.TopP - 0.92) < 0.0001, null);
            Eq("学习解析 top_k", 40, learn.TopK);
            True("学习解析频率惩罚", Math.Abs(learn.FrequencyPenalty - 0.35) < 0.0001, null);

            SelfUpdateLearning bad = SelfUpdateLogic.ParseLearningOutput("调参：context=999999; temperature=2.5; top_p=0.1; top_k=5; frequency_penalty=9");
            Eq("调参上下文夹取", 16384, bad.ContextSize);
            True("调参温度夹取", Math.Abs(bad.Temperature - 1.0) < 0.0001, null);
            True("调参 top_p 夹取", Math.Abs(bad.TopP - 0.7) < 0.0001, null);
            Eq("调参 top_k 夹取", 20, bad.TopK);
            True("调参频率惩罚夹取", Math.Abs(bad.FrequencyPenalty - 0.6) < 0.0001, null);
            SelfUpdateLearning noLearn = SelfUpdateLogic.ParseLearningOutput("记忆：无\n调参：无");
            Eq("无内容不记记忆", 0, noLearn.MemoryNotes.Count);
            True("无参数不调参", !noLearn.TuningSpecified, null);

            List<string> merged = SelfUpdateLogic.MergeNotes(new string[] { "a", "b" }, new string[] { "b", "c" }, 2);
            Eq("学习笔记合并去重截断", "b；c", string.Join("；", merged.ToArray()));

            SelfUpdateConfig cfg = new SelfUpdateConfig();
            cfg.PromptNotes.Add("别急着给建议，先接住对方的情绪");
            cfg.MemoryNotes.Add("重要的事多说一遍记得更牢");
            string inject = SelfUpdateLogic.BuildPromptInjection(cfg);
            True("自我更新提示词注入", inject.Contains("别急着给建议"), inject);
            True("自我更新记忆注入", inject.Contains("重要的事多说一遍"), inject);
            Eq("记忆方法提示", "重要的事多说一遍记得更牢", SelfUpdateLogic.BuildMemoryHint(cfg));

            string dir = Path.Combine(Path.GetTempPath(), "xiaoxiao_selfupdate_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                cfg.Enabled = false;
                cfg.CodeUpdatesEnabled = false;
                cfg.AskOnDouyin = false;
                cfg.Runs = 3;
                cfg.Cycle = 5;
                cfg.ProposalsMade = 2;
                cfg.LastProposalAt = new DateTime(2026, 12, 19, 10, 0, 0);
                cfg.ContextSize = 12288;
                cfg.Temperature = 0.85;
                cfg.TopP = 0.92;
                cfg.TopK = 40;
                cfg.FrequencyPenalty = 0.35;
                cfg.SeenRepos.Add("a/b");
                cfg.EmotionNotes.Add("先说不开心");
                cfg.LastSources.Add("AI 记忆 · a/b · ★12");
                cfg.Save(dir);
                SelfUpdateConfig back = SelfUpdateConfig.Load(dir);
                True("自我更新开关保存", !back.Enabled, null);
                True("自我更新代码开关保存", !back.CodeUpdatesEnabled, null);
                True("自我更新询问开关保存", !back.AskOnDouyin, null);
                Eq("自我更新提案次数保存", 2, back.ProposalsMade);
                Eq("自我更新提案时间保存", "2026-12-19 10:00:00", back.LastProposalAt.ToString("yyyy-MM-dd HH:mm:ss"));
                Eq("自我更新次数保存", 3, back.Runs);
                Eq("自我更新轮次保存", 5, back.Cycle);
                Eq("自我更新上下文保存", 12288, back.ContextSize);
                True("自我更新温度保存", Math.Abs(back.Temperature - 0.85) < 0.0001, null);
                Eq("自我更新看过仓库保存", 1, back.SeenRepos.Count);
                Eq("自我更新情绪保存", "先说不开心", back.EmotionNotes.Count == 1 ? back.EmotionNotes[0] : "");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            ChatLogic.ResetModelTuning();
            string defaultJson = ChatLogic.BuildRequestJson("local", "system", new ChatTurn[0], "hi", 100);
            True("模型默认温度", defaultJson.Contains("\"temperature\":0.9"), defaultJson);
            ChatLogic.ApplyModelTuning(0.85, 0.92, 40, 0.25);
            string tunedJson = ChatLogic.BuildRequestJson("local", "system", new ChatTurn[0], "hi", 100);
            True("模型调参温度", tunedJson.Contains("\"temperature\":0.85"), tunedJson);
            True("模型调参 top_p", tunedJson.Contains("\"top_p\":0.92"), tunedJson);
            True("模型调参 top_k", tunedJson.Contains("\"top_k\":40"), tunedJson);
            True("模型调参频率惩罚", tunedJson.Contains("\"frequency_penalty\":0.25"), tunedJson);
            ChatLogic.ResetModelTuning();

            ChatPersona.SetSelfUpdateHints("【小经验】测试提示", "记忆方法", "情绪方法");
            ChatProfile p = new ChatProfile();
            p.PetName = "小鱼";
            p.UserName = "阿枫";
            p.Persona = "温柔";
            string sp = ChatPersona.BuildSystemPrompt(p, 2, 120, null);
            True("主提示含自我更新", sp.Contains("测试提示"), null);
            string mp = ChatPersona.BuildMemoryPrompt(p, "阿枫：今天好累");
            True("记忆提示含自我更新方法", mp.Contains("记忆方法"), null);
            string gp = ChatPersona.BuildPersonaGrowthPrompt(p, "我：嗯", "local");
            True("成长提示含自我更新方法", gp.Contains("情绪方法"), null);
            ChatPersona.SetSelfUpdateHints("", "", "");

            // ---------------------------------------------------------------- 代码读取与提案
            string treeJson = "{\"tree\":["
                + "{\"path\":\"README.md\",\"type\":\"blob\",\"size\":2000},"
                + "{\"path\":\"src/memory/agent.py\",\"type\":\"blob\",\"size\":5000},"
                + "{\"path\":\"tests/test_memory.py\",\"type\":\"blob\",\"size\":3000},"
                + "{\"path\":\"node_modules/x.js\",\"type\":\"blob\",\"size\":3000},"
                + "{\"path\":\"src/prompt_router.cs\",\"type\":\"blob\",\"size\":8000},"
                + "{\"path\":\"src/huge.py\",\"type\":\"blob\",\"size\":90000}]}";
            List<GitHubCodeFile> codeFiles = SelfUpdateLogic.PickCodeFiles(treeJson, 2);
            Eq("GitHub 源码文件数量", 2, codeFiles.Count);
            True("GitHub 源码优先记忆", codeFiles[0].Path.Contains("memory") || codeFiles[0].Path.Contains("prompt"), codeFiles[0].Path);
            True("GitHub 源码跳过测试和大文件", !codeFiles[0].Path.Contains("test") && !codeFiles[0].Path.Contains("huge"), codeFiles[0].Path);
            Eq("GitHub 树地址", "https://api.github.com/repos/mem0ai/mem0/git/trees/main?recursive=1", SelfUpdateLogic.TreeUrl(repos[0]));
            Eq("GitHub 源码地址", "https://api.github.com/repos/mem0ai/mem0/contents/src/memory/agent.py?ref=main", SelfUpdateLogic.ApiContentUrl(repos[0], "src/memory/agent.py"));
            True("源码摘录截断", SelfUpdateLogic.ExtractCodeExcerpt(new string('a', 400), 200).Length <= 210, null);

            string proposalRaw = "标题：多接一句关心\n说明：对方说累的时候，回复末尾多一句轻一点的关心。\n```csharp\n"
                + "using System;\nnamespace XiaoxiaoZhuochong\n{\n    internal static class SelfUpdateGenerated\n    {\n"
                + "        public static string ExtraPrompt() { return \"对方说累时别急着给建议\"; }\n"
                + "        public static string HandleCommand(string userText) { return \"\"; }\n"
                + "        public static string TransformReply(string userText, string reply) { return reply; }\n"
                + "        public static string PickSticker(string userText, string reply) { return \"\"; }\n"
                + "        public static string PickDouyinSticker(string contact, string userText, string reply) { return \"\"; }\n"
                + "    }\n}\n```";
            SelfUpdateCodeProposal prop = SelfUpdateLogic.ParseCodeProposal(proposalRaw);
            Eq("提案标题解析", "多接一句关心", prop.Title);
            Eq("提案说明解析", "对方说累的时候，回复末尾多一句轻一点的关心。", prop.Summary);
            True("提案代码解析", prop.Code.Contains("class SelfUpdateGenerated") && prop.Code.Contains("TransformReply"), prop.Code);
            SelfUpdateCodeProposal noneProp = SelfUpdateLogic.ParseCodeProposal("标题：无\n说明：不适合");
            Eq("提案无内容", "", noneProp.Title);
            string reason;
            True("提案代码安全校验", SelfUpdateLogic.ValidateGeneratedCode(prop.Code, out reason), reason);
            string badCode = "using System.IO;\nnamespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){File.Delete(\"x\");return \"\";} public static string TransformReply(string a,string b){return b;} public static string PickSticker(string a,string b){return \"\";} public static string PickDouyinSticker(string c,string a,string b){return \"\";} } }";
            True("提案拦截文件调用", !SelfUpdateLogic.ValidateGeneratedCode(badCode, out reason) && reason.Contains("System.IO"), reason);
            string dangerCode = "namespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){return \"\";} public static string TransformReply(string a,string b){System.Diagnostics.Process.Start(\"x\");return b;} public static string PickSticker(string a,string b){return \"\";} public static string PickDouyinSticker(string c,string a,string b){return \"\";} } }";
            True("提案拦截进程调用", !SelfUpdateLogic.ValidateGeneratedCode(dangerCode, out reason), reason);
            string oldCode = "namespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){return \"\";} public static string TransformReply(string a,string b){return b;} public static string PickSticker(string a,string b){return \"\";} } }";
            True("提案要求抖音表情方法", !SelfUpdateLogic.ValidateGeneratedCode(oldCode, out reason) && reason.Contains("缺少必需的方法"), reason);
            string gobbleCmd = "namespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){return \"收到！\";} public static string TransformReply(string a,string b){return b;} public static string PickSticker(string a,string b){return \"\";} public static string PickDouyinSticker(string c,string a,string b){return \"\";} } }";
            True("提案拦截吞掉所有聊天", !SelfUpdateLogic.ValidateGeneratedCode(gobbleCmd, out reason) && reason.Contains("HandleCommand"), reason);
            string alwaysSticker = "namespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){return \"\";} public static string TransformReply(string a,string b){return b + \" [表情:开心]\";} public static string PickSticker(string a,string b){return \"\";} public static string PickDouyinSticker(string c,string a,string b){return \"\";} } }";
            True("提案拦截每句都加表情", !SelfUpdateLogic.ValidateGeneratedCode(alwaysSticker, out reason) && reason.Contains("TransformReply"), reason);
            string unknownSticker = "namespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){return \"\";} public static string TransformReply(string a,string b){ if (b.Contains(\"累\")) return b + \" [表情:感谢]\"; return b; } public static string PickSticker(string a,string b){return \"\";} public static string PickDouyinSticker(string c,string a,string b){return \"\";} } }";
            True("提案拦截不认识的表情名", !SelfUpdateLogic.ValidateGeneratedCode(unknownSticker, out reason) && reason.Contains("表情名字"), reason);
            string conditionalCode = "namespace XiaoxiaoZhuochong { internal static class SelfUpdateGenerated { public static string ExtraPrompt(){return \"\";} public static string HandleCommand(string s){ if (s == \"早安模式\") return \"早安\"; return \"\"; } public static string TransformReply(string a,string b){ if (a.Contains(\"晚安\")) return b + \" [表情:困困]\"; return b; } public static string PickSticker(string a,string b){return \"\";} public static string PickDouyinSticker(string c,string a,string b){return \"\";} } }";
            True("提案允许带条件的小功能", SelfUpdateLogic.ValidateGeneratedCode(conditionalCode, out reason), reason);

            string askQ = SelfUpdateLogic.BuildDouyinProposalQuestion("多接一句关心", "对方说累的时候多一句关心");
            True("抖音提问带标题", askQ.Contains("多接一句关心") && askQ.Contains("同意"), askQ);
            True("抖音提问带说明", askQ.Contains("多一句关心"), askQ);
            Eq("同意识别", "accept", SelfUpdateLogic.ClassifyProposalReply("同意"));
            Eq("可以识别", "accept", SelfUpdateLogic.ClassifyProposalReply("好呀，装上吧"));
            Eq("拒绝优先识别", "reject", SelfUpdateLogic.ClassifyProposalReply("不同意"));
            Eq("不用识别", "reject", SelfUpdateLogic.ClassifyProposalReply("不用了"));
            Eq("普通聊天不识别", "", SelfUpdateLogic.ClassifyProposalReply("今天好累啊"));
            True("提案冷却", !SelfUpdateLogic.NeedsProposal(DateTime.Now.AddHours(-1), DateTime.Now, 6), null);
            True("提案冷却结束", SelfUpdateLogic.NeedsProposal(DateTime.Now.AddHours(-7), DateTime.Now, 6), null);
            string codePrompt = SelfUpdateLogic.BuildCodeProposalPrompt(repos, new string[] { "【demo】\npublic class A {}" }, "old code", "error CS1002");
            True("提案提示包含源码", codePrompt.Contains("public class A"), null);
            True("提案提示包含编译错误", codePrompt.Contains("error CS1002"), null);
            True("提案提示包含方法模板", codePrompt.Contains("TransformReply") && codePrompt.Contains("PickSticker") && codePrompt.Contains("PickDouyinSticker"), null);
            True("提案提示偏向聊天扩展", codePrompt.Contains("AI 聊天功能扩展") && codePrompt.Contains("发表情包"), null);
            True("提案提示限制无条件指令", codePrompt.Contains("HandleCommand 必须先用 if") && codePrompt.Contains("不要每句都加表情"), null);

            string pdir = Path.Combine(Path.GetTempPath(), "xiaoxiao_proposal_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                SelfUpdateProposal saved = new SelfUpdateProposal();
                saved.Status = "asked";
                saved.CreatedAt = new DateTime(2026, 12, 19, 12, 0, 0);
                saved.AskedAt = new DateTime(2026, 12, 19, 12, 5, 0);
                saved.Contact = "阿枫";
                saved.Title = "多接一句关心";
                saved.Summary = "说明";
                saved.Question = "要装吗？";
                saved.Save(pdir);
                SelfUpdateProposal loaded = SelfUpdateProposal.Load(pdir);
                True("提案读写", loaded != null, null);
                Eq("提案状态保存", "asked", loaded.Status);
                Eq("提案联系人保存", "阿枫", loaded.Contact);
                Eq("提案标题保存", "多接一句关心", loaded.Title);
                Directory.CreateDirectory(SelfUpdateProposal.ProposalDir(pdir));
                File.WriteAllText(SelfUpdateProposal.CodePath(pdir), "code");
                File.WriteAllText(SelfUpdateProposal.CandidateExePath(pdir), "exe");
                SelfUpdateProposal.Clear(pdir);
                True("提案清理待确认", SelfUpdateProposal.Load(pdir) == null, null);
                True("提案清理候选", !File.Exists(SelfUpdateProposal.CodePath(pdir)) && !File.Exists(SelfUpdateProposal.CandidateExePath(pdir)), null);
            }
            finally
            {
                try { Directory.Delete(pdir, true); } catch { }
            }
            Eq("生成扩展默认提示", "", SelfUpdateGeneratedRuntime.ExtraPrompt());
            Eq("生成扩展默认命令", "", SelfUpdateGeneratedRuntime.HandleCommand("你好"));
            Eq("生成扩展默认回复", "原回复", SelfUpdateGeneratedRuntime.TransformReply("你好", "原回复"));
            Eq("生成扩展默认表情", "", SelfUpdateGeneratedRuntime.PickSticker("你好", "原回复"));
            Eq("生成扩展默认抖音表情", "", SelfUpdateGeneratedRuntime.PickDouyinSticker("阿枫", "你好", "原回复"));

            Eq("表情包数量", 9, StickerLogic.ValidNames().Length);
            Eq("表情包中文名映射", "happy", StickerLogic.NormalizeName("开心"));
            Eq("表情包英文名映射", "hug", StickerLogic.NormalizeName("HUG"));
            Eq("表情包资源路径", "stickers/shy.png", StickerLogic.ResourcePath("害羞"));
            string stickerClean;
            Eq("表情标签解析", "angry", StickerLogic.ExtractStickerTag("哼，不理你了。[表情：生气]", out stickerClean));
            Eq("表情标签正文", "哼，不理你了。", stickerClean);
            Eq("表情标签别名", "hug", StickerLogic.ExtractStickerTag("来抱抱[sticker:hug]", out stickerClean));
            Eq("纯文字没有标签", "", StickerLogic.ExtractStickerTag("今天过得怎么样", out stickerClean));
            True("表情指令识别", StickerLogic.IsStickerRequest("发个表情包") && StickerLogic.IsStickerRequest("来张你的表情包") && StickerLogic.IsStickerRequest("斗图吗"), null);
            True("普通聊天不识别表情指令", !StickerLogic.IsStickerRequest("表情包是什么") && !StickerLogic.IsStickerRequest("今天好累"), null);
            Eq("点名情绪选表情", "sad", StickerLogic.PickForRequest("发个委屈的表情包", "", new Random(1)));
            string randomPick = StickerLogic.PickForRequest("发个表情包", "", new Random(2));
            True("随机表情不重复上一张", randomPick.Length > 0 && randomPick != StickerLogic.PickForRequest("发个表情包", randomPick, new Random(3)), randomPick);
            Eq("回复自动猜表情", "cheer", StickerLogic.GuessForReply("别难过，加油呀"));
            Eq("普通回复不猜表情", "", StickerLogic.GuessForReply("今天吃了面条"));
            True("提示词包含表情包", StickerLogic.BuildPromptHint().Contains("[表情:开心]") && StickerLogic.BuildPromptHint().Contains("抱抱"), null);

            // 抖音表情包：点名、标签、自更新、语气提示、主动概率与冷却
            Random drnd = new Random(5);
            StickerLogic.DouyinStickerPlan dReq = StickerLogic.PlanDouyinReply("发个委屈的表情包", "才不要", "", 99, 999999, 0.9, "", drnd);
            Eq("抖音点名表情包", "sad", dReq.Sticker);
            True("抖音点名只发图", dReq.StickerOnly && dReq.CleanReply.Length == 0, null);
            StickerLogic.DouyinStickerPlan dTag = StickerLogic.PlanDouyinReply("今天好累", "抱抱你，早点休息。[表情：抱抱]", "", 99, 999999, 0.9, "", drnd);
            Eq("抖音标签表情包", "hug", dTag.Sticker);
            Eq("抖音标签从回复摘掉", "抱抱你，早点休息。", dTag.CleanReply);
            StickerLogic.DouyinStickerPlan dGen = StickerLogic.PlanDouyinReply("在干嘛", "刚看完书", "", 99, 999999, 0.9, "开心", drnd);
            Eq("抖音自更新选表情", "happy", dGen.Sticker);
            StickerLogic.DouyinStickerPlan dCue = StickerLogic.PlanDouyinReply("晚安啦", "晚安，做个好梦", "", 99, 999999, 0.95, "", drnd);
            Eq("抖音语气猜表情", "sleepy", dCue.Sticker);
            True("抖音有情绪会主动配图", dCue.Proactive, null);
            StickerLogic.DouyinStickerPlan dRoll = StickerLogic.PlanDouyinReply("今天吃了面条", "味道怎么样", "", 99, 999999, 0.1, "", drnd);
            True("抖音平常也会主动挑表情", dRoll.Sticker.Length > 0 && dRoll.Proactive, dRoll.Sticker);
            StickerLogic.DouyinStickerPlan dNoRoll = StickerLogic.PlanDouyinReply("今天吃了面条", "味道怎么样", "", 99, 999999, 0.95, "", drnd);
            Eq("抖音平淡回复不硬发", "", dNoRoll.Sticker);
            StickerLogic.DouyinStickerPlan dCool = StickerLogic.PlanDouyinReply("晚安啦", "晚安，做个好梦", "sleepy", 1, 10, 0.1, "", drnd);
            Eq("抖音表情冷却中不发", "", dCool.Sticker);
            StickerLogic.DouyinStickerPlan dTurns = StickerLogic.PlanDouyinReply("晚安啦", "晚安，做个好梦", "sleepy", 1, 999999, 0.1, "", drnd);
            Eq("抖音连续两条内不重复发图", "", dTurns.Sticker);
            StickerLogic.DouyinStickerPlan dAgain = StickerLogic.PlanDouyinReply("晚安啦", "晚安，做个好梦", "sleepy", 2, 999999, 0.95, "", drnd);
            True("抖音冷却结束主动发图", dAgain.Sticker.Length > 0, dAgain.Sticker);
            Eq("抖音想你会选喜欢", "love", StickerLogic.GuessForDouyin("想你了", "我也想你"));

            True("从未学过要学", SelfUpdateLogic.NeedsRun(DateTime.MinValue, DateTime.Now, 30), null);
            True("29 分钟不学", !SelfUpdateLogic.NeedsRun(DateTime.Now.AddMinutes(-29), DateTime.Now, 30), null);
            True("31 分钟要学", SelfUpdateLogic.NeedsRun(DateTime.Now.AddMinutes(-31), DateTime.Now, 30), null);
        }

        // ---------------------------------------------------------------- 抖音偏好
        private static void TestDouyinPreference()
        {
            True("启动问候有足够变体", DouyinPreferenceLogic.Greetings.Length >= 8, null);
            string last = DouyinPreferenceLogic.Greetings[0];
            Random rnd = new Random(7);
            bool allDifferent = true;
            for (int i = 0; i < 50; i++)
            {
                string g = DouyinPreferenceLogic.PickGreeting(last, rnd);
                if (g.Length == 0 || g == last) allDifferent = false;
                last = g;
            }
            True("启动问候不与上一句相同", allDifferent, null);

            // 概率运算：1/2/3 都要能抽到；抽到 1 时只看关键词命中。
            bool saw1 = false, saw2 = false, saw3 = false;
            Random modeRnd = new Random(11);
            for (int i = 0; i < 60; i++)
            {
                int mode = DouyinPreferenceLogic.RollShareMode(modeRnd);
                if (mode == 1) saw1 = true;
                else if (mode == 2) saw2 = true;
                else if (mode == 3) saw3 = true;
            }
            True("分享前能抽到 1/2/3", saw1 && saw2 && saw3, null);
            True("抽到 1 命中关键词才分享", DouyinPreferenceLogic.ShouldShare(1, true, 2), null);
            True("抽到 1 未命中不分享", !DouyinPreferenceLogic.ShouldShare(1, false, 2), null);
            True("抽到 2/3 随机分享", DouyinPreferenceLogic.ShouldShare(2, false, 2)
                && DouyinPreferenceLogic.ShouldShare(3, false, 2), null);
            True("没设关键词时 1 也分享", DouyinPreferenceLogic.ShouldShare(1, false, 0), null);
            True("关键词模式只在有词时开启", DouyinPreferenceLogic.ShouldSeekKeyword(1, 2)
                && !DouyinPreferenceLogic.ShouldSeekKeyword(2, 2)
                && !DouyinPreferenceLogic.ShouldSeekKeyword(1, 0), null);

            List<string> prefs = new List<string>();
            prefs.Add("猫咪");
            prefs.Add("美食");
            List<string> hits;
            True("标题命中猫咪关键词",
                DouyinPreferenceLogic.MatchesPreference("一只猫咪在沙发上", prefs, out hits) && hits.Count == 1, null);
            True("标签命中美食关键词",
                DouyinPreferenceLogic.MatchesPreference("#美食 #探店", prefs, out hits) && hits[0] == "美食", null);
            True("无关视频不命中",
                !DouyinPreferenceLogic.MatchesPreference("考研数学笔记", prefs, out hits) && hits.Count == 0, null);

            Eq("猫咪视频分类为萌宠", "萌宠", DouyinPreferenceLogic.Classify("猫咪在沙发上伸懒腰", ""));
            Eq("火锅视频分类为美食", "美食", DouyinPreferenceLogic.Classify("今晚吃火锅", ""));
            Eq("无信息视频分类为其他", "其他", DouyinPreferenceLogic.Classify("哈哈", ""));

            List<string> tags = DouyinPreferenceLogic.ParseTags("#猫咪|#日常|猫咪|美食");
            True("标签去重并清洗", tags.Count == 3 && tags[0] == "猫咪" && tags[1] == "日常" && tags[2] == "美食", null);
            List<string> detailTags = new List<string>();
            detailTags.Add("猫咪");
            detailTags.Add("日常");
            DouyinDetailInfo detail = DouyinPreferenceLogic.AnalyzeDetail("猫咪日常", "小鱼",
                "#猫咪 #日常", detailTags, "一只橘猫趴在窗边", prefs);
            True("详情分析带类型和标签", detail.Category == "萌宠" && detail.Tags.Count == 2, null);
            True("详情分析命中偏好", detail.PreferenceMatch && detail.MatchedKeywords.Count == 1, null);
        }

        // ---------------------------------------------------------------- 主动冒泡
        private static void TestSocialPing()
        {
            Eq("主动冒泡间隔 60 分钟", (double)60, (double)SocialPingLogic.SilenceMinutes);
            DateTime now = new DateTime(2026, 12, 9, 20, 0, 0);
            True("抖音 60 分钟没消息要冒泡",
                SocialPingLogic.ShouldPing(now, now.AddMinutes(-60), DateTime.MinValue, false), null);
            True("抖音 59 分钟不冒泡",
                !SocialPingLogic.ShouldPing(now, now.AddMinutes(-59), DateTime.MinValue, false), null);
            True("最近已冒泡会重新计时",
                !SocialPingLogic.ShouldPing(now, now.AddMinutes(-120), now.AddMinutes(-10), false), null);
            True("聊天或忙碌时不冒泡",
                !SocialPingLogic.ShouldPing(now, now.AddMinutes(-120), DateTime.MinValue, true), null);
            True("下一次冒泡时间", SocialPingLogic.NextPingAt(now, DateTime.MinValue) == now.AddMinutes(60), null);

            string named = SocialPingLogic.BuildMessage("嘉豪", "大肥鱼", 0);
            True("主动消息带设定称呼", named.IndexOf("嘉豪", StringComparison.Ordinal) >= 0, named);
            True("主动消息带设定自称", named.IndexOf("大肥鱼", StringComparison.Ordinal) >= 0, named);
            string noName = SocialPingLogic.BuildMessage("", "大肥鱼", 0);
            True("没设称呼不出现你，你", noName.IndexOf("你，你", StringComparison.Ordinal) < 0, noName);

            HashSet<string> pool = new HashSet<string>();
            for (int i = 0; i < SocialPingLogic.MessageCount; i++)
                pool.Add(SocialPingLogic.BuildMessage("嘉豪", "大肥鱼", i));
            Eq("主动消息池不重复", (double)SocialPingLogic.MessageCount, (double)pool.Count);
            foreach (string line in pool)
            {
                True("主动消息不自称助手", line.IndexOf("助手", StringComparison.Ordinal) < 0, line);
                True("主动消息不出现模型", line.IndexOf("模型", StringComparison.Ordinal) < 0, line);
                True("主动消息不出现程序", line.IndexOf("程序", StringComparison.Ordinal) < 0, line);
            }
        }

        // ---------------------------------------------------------------- 节日祝福
        private static void TestHoliday()
        {
            Eq("元旦识别", "元旦", HolidayLogic.GetHoliday(new DateTime(2026, 1, 1)).Name);
            Eq("情人节识别", "情人节", HolidayLogic.GetHoliday(new DateTime(2026, 2, 14)).Name);
            Eq("劳动节识别", "劳动节", HolidayLogic.GetHoliday(new DateTime(2026, 5, 1)).Name);
            Eq("儿童节识别", "儿童节", HolidayLogic.GetHoliday(new DateTime(2026, 6, 1)).Name);
            Eq("教师节识别", "教师节", HolidayLogic.GetHoliday(new DateTime(2026, 9, 10)).Name);
            Eq("国庆节识别", "国庆节", HolidayLogic.GetHoliday(new DateTime(2026, 10, 1)).Name);
            Eq("圣诞节识别", "圣诞节", HolidayLogic.GetHoliday(new DateTime(2026, 12, 25)).Name);
            Eq("2026 清明识别", "清明节", HolidayLogic.GetHoliday(new DateTime(2026, 4, 5)).Name);
            True("2026 清明前一天不是节日", HolidayLogic.GetHoliday(new DateTime(2026, 4, 4)) == null, null);
            Eq("2026 母亲节识别", "母亲节", HolidayLogic.GetHoliday(new DateTime(2026, 5, 10)).Name);
            Eq("2026 父亲节识别", "父亲节", HolidayLogic.GetHoliday(new DateTime(2026, 6, 21)).Name);
            Eq("2026 除夕识别", "除夕", HolidayLogic.GetHoliday(new DateTime(2026, 2, 16)).Name);
            Eq("2026 春节识别", "春节", HolidayLogic.GetHoliday(new DateTime(2026, 2, 17)).Name);
            Eq("2026 元宵节识别", "元宵节", HolidayLogic.GetHoliday(new DateTime(2026, 3, 3)).Name);
            Eq("2026 端午节识别", "端午节", HolidayLogic.GetHoliday(new DateTime(2026, 6, 19)).Name);
            Eq("2026 七夕识别", "七夕", HolidayLogic.GetHoliday(new DateTime(2026, 8, 19)).Name);
            Eq("2026 中秋节识别", "中秋节", HolidayLogic.GetHoliday(new DateTime(2026, 9, 25)).Name);
            Eq("2026 重阳节识别", "重阳节", HolidayLogic.GetHoliday(new DateTime(2026, 10, 18)).Name);
            Eq("2026 腊八节识别", "腊八节", HolidayLogic.GetHoliday(new DateTime(2026, 1, 26)).Name);
            True("普通日子不是节日", HolidayLogic.GetHoliday(new DateTime(2026, 12, 27)) == null, null);
            True("春节假期中间不是重复节日",
                HolidayLogic.GetHoliday(new DateTime(2026, 2, 18)) == null, null);

            True("早上 7:59 不发", !HolidayLogic.InSendWindow(new DateTime(2026, 12, 25, 7, 59, 0)), null);
            True("早上 8:00 开始发", HolidayLogic.InSendWindow(new DateTime(2026, 12, 25, 8, 0, 0)), null);
            True("晚上 22:59 还在发", HolidayLogic.InSendWindow(new DateTime(2026, 12, 25, 22, 59, 0)), null);
            True("晚上 23:00 不发", !HolidayLogic.InSendWindow(new DateTime(2026, 12, 25, 23, 0, 0)), null);

            HolidayInfo h = HolidayLogic.GetHoliday(new DateTime(2026, 12, 25));
            string first = HolidayLogic.BuildGreeting(h, 0);
            string second = HolidayLogic.BuildGreeting(h, 1);
            True("圣诞祝福有文案", first.Length >= 6 && first.IndexOf("圣诞", StringComparison.Ordinal) >= 0, first);
            True("不同序号能换一句", first != second, first + " / " + second);
            True("序号循环取文案", HolidayLogic.BuildGreeting(h, h.Messages.Length) == first, null);
            True("不存在的节日返回空", HolidayLogic.BuildGreeting(null, 0) == "", null);
            foreach (HolidayInfo item in HolidayLogic.GetHolidays(new DateTime(2026, 10, 18)))
            {
                for (int i = 0; i < item.Messages.Length; i++)
                {
                    string line = item.Messages[i] ?? "";
                    True("节日文案不空：" + item.Name, line.Length >= 6, line);
                    True("节日文案不提助手：" + item.Name, line.IndexOf("助手", StringComparison.Ordinal) < 0, line);
                    True("节日文案不提模型：" + item.Name, line.IndexOf("模型", StringComparison.Ordinal) < 0, line);
                    True("节日文案不提程序：" + item.Name, line.IndexOf("程序", StringComparison.Ordinal) < 0, line);
                }
            }

            Eq("2020 国庆中秋同日两个节日", 2, HolidayLogic.GetHolidays(new DateTime(2020, 10, 1)).Count);

            string key = HolidayLogic.BuildSentKey(new DateTime(2026, 12, 25, 9, 0, 0), "christmas", "小鱼");
            Eq("发送记录 key 格式", "20261225|christmas|小鱼", key);
            string dir = Path.Combine(Path.GetTempPath(), "xiaoxiao_holiday_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "douyin_holidays.ini");
                HashSet<string> sent = HolidayLogic.LoadSent(file, new DateTime(2026, 12, 25));
                Eq("没有记录文件时为空", 0, sent.Count);
                sent.Add(key);
                sent.Add(HolidayLogic.BuildSentKey(new DateTime(2026, 12, 24), "christmas", "小鱼"));
                sent.Add(HolidayLogic.BuildSentKey(new DateTime(2025, 1, 1), "newyear", "小鱼"));
                HolidayLogic.SaveSent(file, sent);
                HashSet<string> loaded = HolidayLogic.LoadSent(file, new DateTime(2026, 12, 25));
                Eq("当天记录读回", 2, loaded.Count);
                True("当天已发能查重", loaded.Contains(key), null);
                True("太旧的记录自动丢弃", !loaded.Contains("20250101|newyear|小鱼"), null);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }

            DouyinConfig cfg = new DouyinConfig();
            cfg.ReadLines(new string[] { "holiday_greeting=0" });
            True("配置能关闭节日祝福", !cfg.HolidayGreeting, null);
            cfg.ReadLines(new string[] { "holiday_greeting=1" });
            True("配置能打开节日祝福", cfg.HolidayGreeting, null);
            True("默认开启节日祝福", new DouyinConfig().HolidayGreeting, null);
        }

        // ---------------------------------------------------------------- 微信版农场
        private static void TestFarm()
        {
            Eq("Farm 完整流程参数",
                "-q -log \"C:\\t\\farm.log\" -out \"C:\\t\\shortcut\"",
                FarmLogic.BuildArgs(false, @"C:\t\farm.log", @"C:\t\shortcut"));
            Eq("Farm 只点进入微信参数",
                "-q -enter -log \"C:\\t\\farm.log\" -out \"C:\\t\\shortcut\"",
                FarmLogic.BuildArgs(true, @"C:\t\farm.log", @"C:\t\shortcut"));
            Eq("Farm 模板数量", 18, FarmLogic.TemplateNames.Length);
            Eq("Farm 模板资源名", "farm/素材/回家.png", FarmLogic.TemplateEntry("回家"));
            True("Farm 成功说法提农场",
                FarmLogic.ResultLine(0, false).IndexOf("农场", StringComparison.Ordinal) >= 0, null);
            True("Farm 成功说法报已完成所有指令",
                FarmLogic.ResultLine(0, false).IndexOf("已完成所有指令", StringComparison.Ordinal) >= 0, null);
            True("Farm 模板含旅行返回",
 Array.IndexOf(FarmLogic.TemplateNames, "旅行返回") >= 0, null);
 True("Farm 模板含游历领取",
 Array.IndexOf(FarmLogic.TemplateNames, "游历领取") >= 0, null);
 True("Farm 模板含牧场返回",
 Array.IndexOf(FarmLogic.TemplateNames, "牧场返回") >= 0, null);
 True("Farm 模板含进入牧场",
                Array.IndexOf(FarmLogic.TemplateNames, "进入牧场") >= 0, null);
            True("Farm 模板含返回农场",
                Array.IndexOf(FarmLogic.TemplateNames, "返回农场") >= 0, null);
            True("Farm 模板含一键收获",
                Array.IndexOf(FarmLogic.TemplateNames, "一键收获") >= 0, null);
            True("Farm 模板含一键清理",
                Array.IndexOf(FarmLogic.TemplateNames, "一键清理") >= 0, null);
            True("Farm 模板含一键领取",
                Array.IndexOf(FarmLogic.TemplateNames, "一键领取") >= 0, null);
            True("Farm 模板含菜单按钮",
                Array.IndexOf(FarmLogic.TemplateNames, "菜单按钮") >= 0, null);
            True("Farm 模板含信封图标",
                Array.IndexOf(FarmLogic.TemplateNames, "信封图标") >= 0, null);
            True("Farm 模板含一键开启",
                Array.IndexOf(FarmLogic.TemplateNames, "一键开启") >= 0, null);
            True("Farm 只点进入微信成功",
                FarmLogic.ResultLine(0, true).IndexOf("微信", StringComparison.Ordinal) >= 0, null);
            True("Farm 卡登录有提示",
                FarmLogic.ResultLine(6, false).IndexOf("进入微信", StringComparison.Ordinal) >= 0, null);
            True("Farm 找不到微信有提示",
                FarmLogic.ResultLine(3, false).IndexOf("微信", StringComparison.Ordinal) >= 0, null);
            True("Farm 未知码兜底带回码",
                FarmLogic.ResultLine(99, false).IndexOf("99", StringComparison.Ordinal) >= 0, null);
            True("Farm 解包失败有说法", FarmLogic.ResultLine(FarmLogic.ExitPayloadMissing, false).Length > 0, null);
            True("Farm 启动失败有说法", FarmLogic.ResultLine(FarmLogic.ExitStartFailed, false).Length > 0, null);

            string[] spoken = new string[]
            {
                FarmLogic.ResultLine(0, false), FarmLogic.ResultLine(0, true),
                FarmLogic.ResultLine(6, false), FarmLogic.ResultLine(9, false)
            };
            for (int i = 0; i < spoken.Length; i++)
            {
                True("Farm 说人话不自称助手", spoken[i].IndexOf("助手", StringComparison.Ordinal) < 0, spoken[i]);
                True("Farm 说人话不提程序", spoken[i].IndexOf("程序", StringComparison.Ordinal) < 0, spoken[i]);
            }
        }

        // ---------------------------------------------------------------- 抖音私信记忆格式
        private static void TestDouyinChatLog()
        {
            DateTime t = new DateTime(2026, 12, 5, 18, 20, 30);
            string line = DouyinChatLog.FormatLine(t, "测试好友", false, "在吗\t你好");
            DouyinChatLine parsed = DouyinChatLog.ParseLine(line);
            True("抖音记录能解析", parsed != null, line);
            if (parsed == null) return;
            Eq("抖音记录时间", t.ToString("yyyy-MM-dd HH:mm:ss"), parsed.Time.ToString("yyyy-MM-dd HH:mm:ss"));
            Eq("抖音记录联系人", "测试好友", parsed.Contact);
            Eq("抖音记录方向", false, parsed.FromMe);
            Eq("抖音记录清理制表符", "在吗 你好", parsed.Text);
            True("抖音记录头部不解析", DouyinChatLog.ParseLine(DouyinChatLog.Header) == null, null);
            True("抖音记录坏行不解析", DouyinChatLog.ParseLine("只有一列") == null, null);
            True("抖音记录空联系人", DouyinChatLog.ParseLine("2026-12-05 18:20:30\t\tin\thi") == null, null);
            Eq("抖音记录出方向", true, DouyinChatLog.ParseLine(
                DouyinChatLog.FormatLine(t, "阿蓝", true, "在呀")).FromMe);
            Eq("抖音记录清理换行", "a b c", DouyinChatLog.Sanitize("a\r\nb\tc", 30));
            Eq("抖音记录截断", 3, DouyinChatLog.Sanitize("猫猫猫猫", 3).Length);

            string f1 = DouyinChatLog.SafeContactFile("C:\\tmp", "测试好友");
            string f2 = DouyinChatLog.SafeContactFile("C:\\tmp", "测试好友");
            string f3 = DouyinChatLog.SafeContactFile("C:\\tmp", "阿蓝");
            Eq("抖音联系人文件名稳定", f1, f2);
            True("抖音联系人文件名不同", f1 != f3, f1 + " vs " + f3);
            True("抖音联系人文件名是 md", f1.EndsWith(".md"), f1);
            True("抖音联系人空值不炸", DouyinChatLog.SafeContactFile("C:\\tmp", null).EndsWith(".md"), null);

            DouyinChatLine a = new DouyinChatLine();
            a.FromMe = false; a.Text = "你好";
            DouyinChatLine b = new DouyinChatLine();
            b.FromMe = true; b.Text = "在呀";
            DouyinChatLine c = new DouyinChatLine();
            c.FromMe = false; c.Text = "晚上复习";
            DouyinChatLine d = new DouyinChatLine();
            d.FromMe = false; d.Text = "刚看到";
            List<DouyinChatLine> oldPage = new List<DouyinChatLine>();
            oldPage.Add(a); oldPage.Add(b); oldPage.Add(c);
            List<DouyinChatLine> samePage = new List<DouyinChatLine>();
            samePage.Add(a); samePage.Add(b); samePage.Add(c);
            List<DouyinChatLine> newPage = new List<DouyinChatLine>();
            newPage.Add(a); newPage.Add(b); newPage.Add(c); newPage.Add(d);
            Eq("抖音记录重叠全同", 3, DouyinChatLog.OverlapPrefix(samePage, oldPage));
            Eq("抖音记录重叠加新消息", 3, DouyinChatLog.OverlapPrefix(newPage, oldPage));
            Eq("抖音记录无重叠", 0, DouyinChatLog.OverlapPrefix(new List<DouyinChatLine>() { d }, oldPage));
        }

        private static void TestDouyinShare()
        {
            Eq("分享链接从文字中提取",
                "https://www.douyin.com/video/123?foo=1",
                DouyinShareLogic.ExtractDouyinUrl("这个好看 https://www.douyin.com/video/123?foo=1 真的"));
            Eq("分享链接去掉查询参数",
                "https://www.douyin.com/video/123",
                DouyinShareLogic.NormalizeUrl("https://www.douyin.com/video/123?previous_page=app&x=1#top"));
            Eq("分享 modal_id 转视频页",
                "https://www.douyin.com/video/456",
                DouyinShareLogic.NormalizeUrl("https://www.douyin.com/?modal_id=456&recommend=1"));
            Eq("分享短链保留短链",
                "https://v.douyin.com/AbC-12/",
                DouyinShareLogic.NormalizeUrl("https://v.douyin.com/AbC-12/?share_token=x"));
            True("分享拒绝非抖音链接",
                !DouyinShareLogic.IsDouyinUrl("https://example.com/video/123"), null);
            True("分享拒绝伪装域名",
                !DouyinShareLogic.IsDouyinUrl("https://douyin.com.evil.com/video/123"), null);
            Eq("分享标题去抖音后缀", "今天吃的", DouyinShareLogic.CleanTitle("今天吃的 - 抖音"));
            Eq("分享消息带标题", "【抖音视频】今天吃的\nhttps://www.douyin.com/video/123",
                DouyinShareLogic.BuildShareMessage("今天吃的 - 抖音", "https://www.douyin.com/video/123?x=1"));

            Eq("分享粘贴文本去废话",
                "https://v.douyin.com/AbC/",
                DouyinShareLogic.NormalizeShareMessage(
                    "3.28 复制打开抖音，看看【今天吃的】 https://v.douyin.com/AbC/ 复制此链接，打开Dou音搜索"));
            Eq("分享粘贴文本保留自己的话",
                "这个好看\nhttps://www.douyin.com/video/123",
                DouyinShareLogic.NormalizeShareMessage(
                    "这个好看 https://www.douyin.com/video/123?foo=1"));
            Eq("分享空说明不拼标题", "https://www.douyin.com/video/123",
                DouyinShareLogic.BuildShareMessage("", "https://www.douyin.com/video/123"));

            DouyinShareInfo info = DouyinShareLogic.ParseCapture(
                "https://www.douyin.com/video/789?x=1\n今晚的月亮 - 抖音");
            Eq("分享页面解析链接", "https://www.douyin.com/video/789", info.Url);
            Eq("分享页面解析标题", "今晚的月亮", info.Title);
            True("分享页面空内容不炸", DouyinShareLogic.ParseCapture(null).Url == "", null);

            True("分享校验容忍换行压缩",
                DouyinShareLogic.MessageMatches("【抖音视频】今晚的月亮 https://www.douyin.com/video/789",
                    "【抖音视频】今晚的月亮\nhttps://www.douyin.com/video/789"), null);
            True("分享校验容忍链接卡片只显示标题",
                DouyinShareLogic.MessageMatches("【抖音视频】今晚的月亮",
                    "【抖音视频】今晚的月亮\nhttps://www.douyin.com/video/789"), null);
            True("分享校验不误判别的消息",
                !DouyinShareLogic.MessageMatches("晚安", "【抖音视频】今晚的月亮\nhttps://www.douyin.com/video/789"), null);
        }

        private static void TestVideoLogic()
        {
            True("视频预览识别 [视频]", VideoLogic.LooksLikeVideoPreview("哈哈哈 [视频]"), null);
            True("视频预览不误判图片", !VideoLogic.LooksLikeVideoPreview("哈哈哈 [图片]"), null);
            True("视频预览识别链接", VideoLogic.LooksLikeVideoPreview("看这个 https://www.douyin.com/video/123"), null);
            True("视频预览识别分享文案", VideoLogic.LooksLikeVideoPreview("分享了一个视频"), null);
            True("视频预览识别分享卡片", VideoLogic.LooksLikeVideoPreview("[分享]"), null);
            True("视频预览识别分享视频文案", VideoLogic.LooksLikeVideoPreview("分享视频：三分钟看懂 AI Agent"), null);
            Eq("视频标题去掉分享前缀", "今晚的月亮", VideoLogic.CleanVideoTitle("[分享] 今晚的月亮。"));
            True("纯语气标题不算视频内容", !VideoLogic.IsVideoTitleUseful("woc，盒"), null);
            True("只有“分享”的标题不算内容", !VideoLogic.IsVideoTitleUseful("分享"), null);
            True("正常标题仍算视频内容", VideoLogic.IsVideoTitleUseful("摸娱美少女"), null);
            True("两字标题仍可用", VideoLogic.IsVideoTitleUseful("小月"), null);
            True("背景音乐标签算 ASR 噪声", VideoLogic.IsAsrNoise("(upbeat music)"), null);
            True("[Music] 算 ASR 噪声", VideoLogic.IsAsrNoise("[Music]"), null);
            True("时间码算 ASR 噪声", VideoLogic.IsAsrNoise("00:12"), null);
            True("正常说话不算 ASR 噪声", !VideoLogic.IsAsrNoise("我们一起去公园散步吧"), null);
            True("背景音乐学习条目算噪声事实", VideoLogic.IsVideoNoiseFact("视频总时长约为 9 秒，包含 upbeat 背景音乐"), null);
            True("正常学习条目不算噪声事实", !VideoLogic.IsVideoNoiseFact("大哥发现情侣吵架后被警察敲门"), null);
            True("普通短句不触发视频追问", !VideoLogic.VideoRecallIntent("看美女"), null);
            True("催回复不触发视频追问", !VideoLogic.VideoRecallIntent("你怎么不回复"), null);
            True("明确问视频才触发", VideoLogic.VideoRecallIntent("刚才那个视频里是什么梗"), null);
            True("抱怨她老聊作者不算视频追问", !VideoLogic.VideoRecallIntent("你咋老关心作者的名字呀"), null);
            True("明确问作者才触发", VideoLogic.VideoRecallIntent("这个视频的作者是谁"), null);
            True("低分匹配不挂旧视频笔记", !VideoLogic.VideoRecallShouldAttach("看美女", 3), null);
            True("高分匹配才挂旧视频笔记", VideoLogic.VideoRecallShouldAttach("看美女", 8), null);
            True("明确视频追问即使没匹配也挂笔记", VideoLogic.VideoRecallShouldAttach("这个视频讲了啥", 0), null);

            VideoProbeData noisyVideo = new VideoProbeData();
            noisyVideo.Title = "[分享] woc，盒！";
            noisyVideo.Asr = "(upbeat music)";
            noisyVideo.Vision = "一个女孩在房间里跳舞";
            VideoFrameNote noisyFrame = new VideoFrameNote();
            noisyFrame.Time = 1;
            noisyFrame.Ocr = "00:01";
            noisyVideo.Frames.Add(noisyFrame);
            string noisyCtx = VideoLogic.BuildContext(noisyVideo, noisyVideo.Title, "", "", 500);
            True("视频小传不引用背景音乐标签", noisyCtx.IndexOf("upbeat", StringComparison.OrdinalIgnoreCase) < 0, noisyCtx);
            True("视频小传不引用时间码", noisyCtx.IndexOf("00:01", StringComparison.Ordinal) < 0, noisyCtx);
            True("视频小传不把 woc 当标题", noisyCtx.IndexOf("woc", StringComparison.OrdinalIgnoreCase) < 0, noisyCtx);
            True("视频小传仍保留画面描述", noisyCtx.IndexOf("跳舞", StringComparison.Ordinal) >= 0, noisyCtx);
            Eq("视频 ID 从页面链接取", "7534679152504376595",
                VideoLogic.SafeVideoId("https://www.douyin.com/video/7534679152504376595?x=1"));
            Eq("视频 ID 从 modal_id 取", "456",
                VideoLogic.SafeVideoId("https://www.douyin.com/jingxuan?modal_id=456"));
            True("视频 ID 短链不为空", VideoLogic.SafeVideoId("https://v.douyin.com/AbC_12/").Length > 0, null);

            string path = Path.Combine(Path.GetTempPath(), "xiaoxiao_video_probe_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllLines(path, new string[]
                {
                    "OK",
                    "DURATION\t12.5",
                    "OCR\t1.2\t" + B64("今天天气真好"),
                    "LOOK\t1.2\t" + B64("画面偏亮"),
                    "OCR\t6.0\t" + B64("一起去公园"),
                    "ASR\t" + B64("我们一起去公园散步吧"),
                    "VISION\t" + B64("一个人坐在窗边看雪")
                }, new System.Text.UTF8Encoding(false));
                VideoProbeData d = VideoLogic.ParseProbeFile(path);
                Eq("视频时长解析", 12.5, d.Duration);
                Eq("视频 ASR 解析", "我们一起去公园散步吧", d.Asr);
                Eq("视频关键帧数量", 2, d.Frames.Count);
                Eq("视频 OCR 解析", "今天天气真好", d.Frames[0].Ocr);
                string ctx = VideoLogic.BuildContext(d, "今晚的月亮", "小明", "https://www.douyin.com/video/123", 500);
                True("视频小传带标题", ctx.IndexOf("今晚的月亮", StringComparison.Ordinal) >= 0, ctx);
                True("视频小传带语音", ctx.IndexOf("语音里说", StringComparison.Ordinal) >= 0, ctx);
                True("视频小传带画面文字", ctx.IndexOf("今天天气真好", StringComparison.Ordinal) >= 0, ctx);
                int asrAt = ctx.IndexOf("语音里说", StringComparison.Ordinal);
                int ocrAt = ctx.IndexOf("画面文字", StringComparison.Ordinal);
                int visionAt = ctx.IndexOf("画面内容", StringComparison.Ordinal);
                True("视频小传文字先于画面", asrAt >= 0 && ocrAt > asrAt && visionAt > ocrAt, ctx);
                True("视频小传有长度上限", ctx.Length <= 500, ctx.Length.ToString());
                Eq("OCR 汉字间空格压掉", "今天天气真好",
                    VideoLogic.CleanPromptText("今 天 天 气 真 好", 100));

                string vdir = Path.Combine(Path.GetTempPath(), "xiaoxiao_video_clean_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(vdir);
                try
                {
                    File.WriteAllText(Path.Combine(vdir, "123.mp4"), "x");
                    File.WriteAllText(Path.Combine(vdir, "123.probe.txt"), "x");
                    File.WriteAllText(Path.Combine(vdir, "123.audio.wav"), "x");
                    Directory.CreateDirectory(Path.Combine(vdir, "123.frames"));
                    File.WriteAllText(Path.Combine(vdir, "123.frames", "a.jpg"), "x");
                    Directory.CreateDirectory(Path.Combine(vdir, "123.rec"));
                    File.WriteAllText(Path.Combine(vdir, "123.rec", "rec_0000.jpg"), "x");
                    File.WriteAllText(Path.Combine(vdir, "123.md"), "- 本地：C:\\tmp\\123.mp4\r\n- 标题：测试", new System.Text.UTF8Encoding(false));
                    VideoLogic.DeleteVideoCache(vdir, "123");
                    True("看完删除 mp4", !File.Exists(Path.Combine(vdir, "123.mp4")), null);
                    True("看完删除抽帧目录", !Directory.Exists(Path.Combine(vdir, "123.frames")), null);
                    True("看完删除录屏目录", !Directory.Exists(Path.Combine(vdir, "123.rec")), null);
                    True("看完删除录音", !File.Exists(Path.Combine(vdir, "123.audio.wav")), null);
                    True("看完删除探针文本", !File.Exists(Path.Combine(vdir, "123.probe.txt")), null);
                    True("小记保留并标记已删除",
                        File.ReadAllText(Path.Combine(vdir, "123.md"), System.Text.Encoding.UTF8).IndexOf("已删除", StringComparison.Ordinal) >= 0,
                        null);
                }
                finally
                {
                    try { if (Directory.Exists(vdir)) Directory.Delete(vdir, true); } catch { }
                }
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        private static void TestPerformanceCore()
        {
            // LRU：超过条数上限时淘汰最久未用；Pin 住的条目不能被淘汰。
            LruCache<string, int> lru = new LruCache<string, int>(2, 0,
                delegate(string k, int v) { return 1; });
            lru["a"] = 1;
            lru["b"] = 2;
            int got;
            True("LRU 命中 a", lru.TryGetValue("a", out got) && got == 1, null);
            lru["c"] = 3;
            Eq("LRU 条数上限", 2, lru.Count);
            True("LRU 淘汰最久未用的 b", !lru.ContainsKey("b"), null);
            True("LRU 保留刚用过的 a", lru.ContainsKey("a"), null);

            LruCache<string, byte[]> bytes = new LruCache<string, byte[]>(10, 100,
                delegate(string k, byte[] v) { return v == null ? 0 : v.Length; });
            bytes["a"] = new byte[80];
            bytes["b"] = new byte[30];
            True("LRU 按字节上限淘汰 a", !bytes.ContainsKey("a"), null);
            bytes.Pin(new string[] { "c" });
            bytes["c"] = new byte[80];
            bytes["d"] = new byte[80];
            True("LRU Pin 住 c 不被淘汰", bytes.ContainsKey("c"), null);
            bytes.Unpin(new string[] { "c" });
            bytes.Trim();
            True("LRU Unpin 后可按上限回收", bytes.Weight <= 100, "weight=" + bytes.Weight);

            // 轮询：运行中不可重入，失败退避，成功后不会立刻把间隔压到最小。
            DateTime t0 = new DateTime(2026, 1, 1, 0, 0, 0);
            AdaptivePollGate gate = new AdaptivePollGate(8000, 60000, 12000);
            True("Poll 首次可进入", gate.TryBegin(t0), null);
            True("Poll 运行中不可重入", !gate.TryBegin(t0.AddSeconds(1)), null);
            gate.End(t0.AddSeconds(1), true, 300, 0);
            True("Poll 成功后在间隔内不重入", !gate.TryBegin(t0.AddSeconds(2)), null);
            True("Poll 到点后可进入", gate.TryBegin(gate.NextAt.AddMilliseconds(1)), null);
            int beforeFail = gate.CurrentIntervalMs;
            gate.End(t0.AddSeconds(30), false, 2000, 0);
            True("Poll 失败退避", gate.CurrentIntervalMs > beforeFail,
                beforeFail + " -> " + gate.CurrentIntervalMs);

            // 提示词：历史按轮数和字符双上限裁剪；记忆只挑相关的少量条目。
            ChatTurn[] turns = new ChatTurn[20];
            for (int i = 0; i < turns.Length; i++)
                turns[i] = new ChatTurn(i % 2 == 0 ? "user" : "assistant", new string('字', 120));
            ChatTurn[] cut = PromptFilter.TrimHistory(turns, 8, 500);
            True("History 最多 8 轮", cut.Length <= 8, "len=" + cut.Length);
            True("History 字符预算", cut.Length == 0 || cut.Length * 120 <= 500 + 120, "len=" + cut.Length);
            True("History 不以下一方的 assistant 开头", cut.Length == 0 || cut[0].Role == "user", null);

            List<ChatMemory> mems = new List<ChatMemory>();
            for (int i = 0; i < 80; i++)
                mems.Add(new ChatMemory("2026-12-07 12:00", "2026-12-07 12:00", null,
                    "对方喜欢第" + i + "种东西", 0, 1));
            ChatMemory[] promptMem = PromptFilter.SelectMemories(mems, "我喜欢第 42 种东西", 16, 900);
            True("Prompt 记忆有上限", promptMem.Length <= 16, "len=" + promptMem.Length);
            True("Prompt 记忆优先相关项", promptMem.Length > 0 && promptMem[0].Text.Contains("42"), null);

            // 记忆生命周期：重复压缩、过期归档、遗忘池上限。
            List<ChatMemory> messy = new List<ChatMemory>();
            for (int i = 0; i < 120; i++)
                messy.Add(new ChatMemory("2026-12-07 12:00", "2026-10-01 12:00", "2026-10-01 12:00",
                    "对方喜欢猫", ChatPersona.TierForgotten, 1));
            List<MemoryArchiveItem> archived;
            List<ChatMemory> kept = MemoryLifecycle.Maintain(messy, new DateTime(2026, 12, 7, 12, 0, 0),
                4, 30, 80, out archived);
            True("Memory 结果不超上限", kept.Count <= 80, "count=" + kept.Count);
            True("Memory 重复/过期有归档", archived.Count > 0, "archived=" + archived.Count);
            int forgotten = 0;
            for (int i = 0; i < kept.Count; i++) if (kept[i].Tier == ChatPersona.TierForgotten) forgotten++;
            True("Memory 遗忘池不超 4 条", forgotten <= 4, "forgotten=" + forgotten);

            // 异步落盘：调用线程不碰文件，Flush 后内容完整且保序。
            string adir = Path.Combine(Path.GetTempPath(), "xiaoxiao_async_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(adir);
            try
            {
                string afile = Path.Combine(adir, "history.txt");
                AsyncTextFileWriter writer = new AsyncTextFileWriter("test-writer", null);
                for (int i = 0; i < 50; i++) writer.Append(afile, i + "\n");
                True("AsyncWriter Flush 成功", writer.Flush(3000), null);
                string[] alines = File.ReadAllLines(afile);
                Eq("AsyncWriter 行数完整", 50, alines.Length);
                Eq("AsyncWriter 保序", "49", alines[49]);
                writer.Dispose();
                writer.Append(afile, "late\n");
                True("AsyncWriter Dispose 后忽略追加", writer.Flush(500), null);
            }
            finally
            {
                try { if (Directory.Exists(adir)) Directory.Delete(adir, true); } catch { }
            }

            // 临时清理：只删 cut-off 之前的 .tmp，保留新文件与非目标文件。
            string dir = Path.Combine(Path.GetTempPath(), "xiaoxiao_janitor_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string old = Path.Combine(dir, "old.tmp");
                string fresh = Path.Combine(dir, "fresh.tmp");
                string keep = Path.Combine(dir, "keep.txt");
                File.WriteAllText(old, "old");
                File.WriteAllText(fresh, "fresh");
                File.WriteAllText(keep, "keep");
                File.SetLastWriteTime(old, DateTime.Now.AddDays(-3));
                TempCleanupResult r = TempJanitor.Cleanup(dir, new string[] { "*.tmp" }, null,
                    DateTime.Now.AddDays(-1), 10);
                Eq("Janitor 删除旧 tmp", 1, r.Files);
                True("Janitor 保留新 tmp", File.Exists(fresh), null);
                True("Janitor 不删非目标", File.Exists(keep), null);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        private static string B64(string s)
        {
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s ?? ""));
        }

    }
}
