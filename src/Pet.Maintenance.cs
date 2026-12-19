// 小小桌宠 · 周期维护
// 主循环只做“到点判断”，真正的记忆归档、临时文件清理都丢后台线程，避免 UI 卡一下。

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private DateTime nextTempCleanupAt = DateTime.MinValue;
        private int tempCleanupBusy;

        private void MaybeRunMaintenance()
        {
            MaybeMaintainMemories();
            MaybeCleanTempFiles();
            MaybeRunSelfUpdate();
        }

        private void MaybeCleanTempFiles()
        {
            DateTime now = DateTime.Now;
            if (nextTempCleanupAt == DateTime.MinValue)
            {
                nextTempCleanupAt = now.AddSeconds(35);
                return;
            }
            if (now < nextTempCleanupAt) return;
            if (Interlocked.CompareExchange(ref tempCleanupBusy, 1, 0) != 0) return;
            nextTempCleanupAt = now.AddHours(6);
            Task.Run(delegate
            {
                try { CleanTempFilesOnce(now.AddDays(-2)); }
                catch (Exception ex) { Log("temp cleanup fail " + ex.Message); }
                finally { Interlocked.Exchange(ref tempCleanupBusy, 0); }
            });
        }

        /// <summary>只清 data 下的 .tmp / 视频中间产物 / 超过两天的录屏目录；不动用户文件与最近正在用的视频。</summary>
        private TempCleanupResult CleanTempFilesOnce(DateTime cutoff)
        {
            TempCleanupResult total = new TempCleanupResult();
            string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
            MergeCleanup(total, TempJanitor.Cleanup(root, new string[] { "*.tmp" }, null, cutoff, 80));
            if (!string.IsNullOrEmpty(memoryDir))
                MergeCleanup(total, TempJanitor.Cleanup(memoryDir, new string[] { "*.tmp" }, null, cutoff, 40));
            string videoDir = Path.Combine(root, "douyin_videos");
            MergeCleanup(total, TempJanitor.Cleanup(videoDir,
                new string[] { "*.part", "*.probe.txt", "*.audio.wav", "*.wav.part" },
                new string[] { "*.frames", "*.rec" }, cutoff, 40));
            if (total.Total > 0)
                Log("temp cleanup files=" + total.Files + " dirs=" + total.Directories
                    + " bytes=" + total.Bytes);
            else
                Log("temp cleanup nothing");
            return total;
        }

        private static void MergeCleanup(TempCleanupResult total, TempCleanupResult one)
        {
            if (total == null || one == null) return;
            total.Files += one.Files;
            total.Directories += one.Directories;
            total.Bytes += one.Bytes;
        }
    }
}
