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
    }
}
