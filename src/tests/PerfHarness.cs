// 小小桌宠 · 性能/内存基准（独立控制台，不依赖 WPF / 模型 / 网络）
// 运行：pwsh -NoProfile -File src\tests\run_perf.ps1
// 指标只做相对比较，跑在用户机器上，能被复现即可。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal static class PerfHarness
    {
        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("小小桌宠 perf harness");
            Console.WriteLine("cpu=" + Environment.ProcessorCount + " os=" + Environment.OSVersion.VersionString);
            BenchLru();
            BenchPollGate();
            BenchPromptFilter();
            BenchMemoryLifecycle();
            BenchTempJanitor();
            BenchAsyncWriter();
            return 0;
        }

        private static void BenchLru()
        {
            const int ops = 200000;
            LruCache<string, byte[]> cache = new LruCache<string, byte[]>(48, 48L * 1024 * 1024,
                delegate(string k, byte[] v) { return v == null ? 0 : v.Length; });
            byte[] payload = new byte[256 * 1024];
            long before = GC.GetTotalMemory(true);
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < ops; i++)
            {
                string key = "k" + (i % 200);
                cache[key] = payload;
                byte[] got;
                cache.TryGetValue("k" + ((i * 7) % 200), out got);
            }
            sw.Stop();
            long after = GC.GetTotalMemory(false);
            Console.WriteLine("PERF lru ops=" + ops + " ms=" + sw.ElapsedMilliseconds
                + " count=" + cache.Count + " weightMB=" + (cache.Weight / (1024 * 1024))
                + " managedDeltaKB=" + ((after - before) / 1024));
        }

        private static void BenchPollGate()
        {
            AdaptivePollGate gate = new AdaptivePollGate(8000, 60000, 12000);
            DateTime now = new DateTime(2026, 1, 1, 0, 0, 0);
            int ran = 0;
            int overlaps = 0;
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < 100000; i++)
            {
                now = now.AddMilliseconds(200);
                if (!gate.TryBegin(now)) continue;
                ran++;
                if (gate.TryBegin(now)) overlaps++;
                bool ok = (i % 37) != 0;
                gate.End(now, ok, ok ? 300 : 2400, i % 11);
            }
            sw.Stop();
            Console.WriteLine("PERF poll cycles=" + ran + " overlaps=" + overlaps
                + " ms=" + sw.ElapsedMilliseconds + " interval=" + gate.CurrentIntervalMs
                + "ms next=" + gate.NextAt.ToString("HH:mm:ss"));
        }

        private static void BenchPromptFilter()
        {
            List<ChatMemory> all = new List<ChatMemory>();
            for (int i = 0; i < 80; i++)
                all.Add(new ChatMemory("2026-12-07 12:00", "2026-11-01 12:00", "2026-11-01 12:00",
                    "对方喜欢第" + i + "种东西，最近在忙第" + i + "个项目", ChatPersona.TierSevenDay, 2));
            ChatTurn[] turns = new ChatTurn[20];
            for (int i = 0; i < turns.Length; i++)
                turns[i] = new ChatTurn(i % 2 == 0 ? "user" : "assistant",
                    "这是第" + i + "轮测试对话，内容长度大概三十个字，用来验证历史裁剪不会把提示词撑爆。");
            Stopwatch sw = Stopwatch.StartNew();
            int chars = 0;
            for (int i = 0; i < 10000; i++)
            {
                ChatMemory[] picked = PromptFilter.SelectMemories(all, "我今天在忙项目，喜欢什么", 16, 900);
                ChatTurn[] hist = PromptFilter.TrimHistory(turns, 8, 1600);
                chars += picked.Length * 10 + hist.Length;
            }
            sw.Stop();
            Console.WriteLine("PERF prompt ops=10000 ms=" + sw.ElapsedMilliseconds + " checksum=" + chars);
        }

        private static void BenchMemoryLifecycle()
        {
            DateTime now = new DateTime(2026, 12, 7, 12, 0, 0);
            List<ChatMemory> all = new List<ChatMemory>();
            for (int i = 0; i < 120; i++)
            {
                string last = now.AddDays(-(i % 45)).ToString("yyyy-MM-dd HH:mm");
                string first = now.AddDays(-(i % 60) - 2).ToString("yyyy-MM-dd HH:mm");
                string tierStart = now.AddDays(-(i % 25)).ToString("yyyy-MM-dd HH:mm");
                int tier = i % 4;
                all.Add(new ChatMemory(last, first, tierStart, "对方喜欢第" + (i % 30) + "种东西，测试重复内容",
                    tier, (i % 6) + 1));
            }
            List<MemoryArchiveItem> archived;
            Stopwatch sw = Stopwatch.StartNew();
            List<ChatMemory> kept = MemoryLifecycle.Maintain(all, now, 4, 30, 80, out archived);
            sw.Stop();
            Console.WriteLine("PERF memory input=" + all.Count + " output=" + kept.Count
                + " archived=" + archived.Count + " ms=" + sw.ElapsedMilliseconds);
        }

        private static void BenchTempJanitor()
        {
            string root = Path.Combine(Path.GetTempPath(), "xiaoxiao_janitor_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                for (int i = 0; i < 300; i++)
                {
                    string path = Path.Combine(root, "old_" + i + ".tmp");
                    File.WriteAllBytes(path, new byte[4096]);
                    File.SetLastWriteTime(path, DateTime.Now.AddDays(-3));
                }
                for (int i = 0; i < 30; i++)
                {
                    string path = Path.Combine(root, "keep_" + i + ".txt");
                    File.WriteAllText(path, "keep");
                }
                Stopwatch sw = Stopwatch.StartNew();
                TempCleanupResult r = TempJanitor.Cleanup(root, new string[] { "*.tmp" }, null,
                    DateTime.Now.AddDays(-2), 1000);
                sw.Stop();
                Console.WriteLine("PERF janitor files=" + r.Files + " bytes=" + r.Bytes
                    + " ms=" + sw.ElapsedMilliseconds + " left=" + Directory.GetFiles(root).Length);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }
        private static void BenchAsyncWriter()
        {
            string root = Path.Combine(Path.GetTempPath(), "xiaoxiao_async_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string path = Path.Combine(root, "history.txt");
                AsyncTextFileWriter writer = new AsyncTextFileWriter("bench-writer", null);
                string line = "user\t这是用来测试异步落盘的聊天记录，长度大约五十个字，重复很多次。\n";
                Stopwatch sw = Stopwatch.StartNew();
                for (int i = 0; i < 5000; i++) writer.Append(path, line);
                long enqueueMs = sw.ElapsedMilliseconds;
                sw.Restart();
                bool flushed = writer.Flush(10000);
                long flushMs = sw.ElapsedMilliseconds;
                writer.Dispose();
                Console.WriteLine("PERF async writes=5000 enqueueMs=" + enqueueMs
                    + " flushMs=" + flushMs + " ok=" + flushed
                    + " fileKB=" + (new FileInfo(path).Length / 1024));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

    }
}
