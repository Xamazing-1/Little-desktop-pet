// 小小桌宠 · 画面与素材：帧选择、解码加载、图片框、影子
// 小小桌宠 · 桌面宠物主程序
// 素材与动作来自 Wallpaper Engine 工程 3820189840 的图鲸鲸立绘。
// 编译：见 src\build.bat（.NET Framework 4.8 + csc，无需安装任何运行时之外的依赖）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        // 小狐狸单程总时长、累计表、二分查帧都在 PetLogic（Logic.cs，带单元测试）
        // 帧解码宽度：源图 896×1485，但屏幕上最大也就 1.6 倍缩放后再乘 DPI 那么宽
        // （150% DPI 下约 390 物理像素）。按原图解码每帧要 1~5MB，59 帧白占几百 MB；
        // 这里按"最大显示尺寸"解码，正好 1:1 命中像素，再大的分辨率在屏幕上也看不出来。
        private static int FrameDecodeWidth()
        {
            double dpi = 1.0;
            try
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                    dpi = g.DpiX / 96.0;
            }
            catch { }
            if (dpi <= 0.1 || dpi > 4.0) dpi = 1.0;
            double maxCharW = BASE_HEIGHT * 1.6 * 0.605;      // 最大缩放（1.6 倍）下的角色宽度（DIP）
            int w = (int)Math.Ceiling(maxCharW * dpi);        // 换算成物理像素
            if (w < 360) w = 360;
            if (w > 896) w = 896;
            return w;
        }

        // 帧缓存不是“越多越好”：常驻只保留最近用过的若干帧，长动作整组 Pin 住，动作结束立刻 Unpin。
        // 48 帧 / 64MB 是屏幕显示尺寸下的上限；超过就按 LRU 淘汰，下一次用到再后台解码。
        private const int FrameCacheMaxCount = 48;
        private const long FrameCacheMaxBytes = 64L * 1024 * 1024;
        // 私有内存超过这个水位、且距上次回收超过 45 秒，才在后台做一次 full GC。
        // 只按托管堆判断会漏掉 BitmapImage 的 WIC 非托管内存：缓存明明只剩 9MB，进程却还挂着几十 MB。
        private const long FrameGcPrivateBytes = 150L * 1024 * 1024;
        private long lastFrameGcTicks;

        // 启动只同步 idle，后台只暖这一小撮最常用的状态；其余全部按状态首次使用时再解码。
        private static readonly string[] WarmFrames = new string[]
        {
            "idle", "idle_blink", "blink", "petting",
            "pinch_left", "pinch_right", "resist_a", "resist_b", "cling",
            "sitidle", "sitidle_blink"
        };

        private static long FrameWeight(string name, BitmapImage bmp)
        {
            if (bmp == null || bmp.PixelWidth <= 0 || bmp.PixelHeight <= 0) return 0;
            return (long)bmp.PixelWidth * bmp.PixelHeight * 4L;
        }

        private static long PrivateMemoryBytes()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess()) return p.PrivateMemorySize64;
            }
            catch { return 0; }
        }

        // 同步解码只留 idle 一帧：窗口尺寸、宽高比、第一眼画面都靠它，约 25ms；
        // 其余常用帧后台解码，长动作帧等到动作前再预取。
        private static readonly string[] SyncFrames = new string[] { "idle" };

        private static BitmapImage DecodeFrame(string name, int decodeW)
        {
            string path = Path.Combine(FrameDir, name + ".png");
            byte[] embedded = ResourceBundle.ReadAllBytes("body_v1/" + name + ".png");
            if (embedded == null && !File.Exists(path)) return null;
            // 解码失败可能只是文件被杀软/同步盘短暂占用：退避 60ms 再试一次，仍失败才算真失败
            for (int attempt = 0; attempt < 2; attempt++)
            {
                MemoryStream ms = null;
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (embedded == null) bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    if (decodeW < 896) bmp.DecodePixelWidth = decodeW;
                    if (embedded != null)
                    {
                        ms = new MemoryStream(embedded);
                        bmp.StreamSource = ms;
                    }
                    else
                    {
                        bmp.UriSource = new Uri(path);
                    }
                    bmp.EndInit();
                    bmp.Freeze();       // 冻结后可跨线程使用，后台线程建好、UI 线程直接用
                    return bmp;
                }
                catch (Exception ex)
                {
                    if (attempt == 0) { Thread.Sleep(60); continue; }
                    Log("decode fail " + name + ": " + ex.GetType().Name + " " + ex.Message);
                }
                finally
                {
                    if (ms != null) ms.Dispose();
                }
            }
            return null;
        }

        // 加载策略：先同步解码 4 帧"开门就要用"的（约 20~30ms），窗口立刻能显示；
        // 其余 55 帧丢给后台线程解码，完成后再回 UI 线程并入字典。
        // 这样启动不再被 44MB PNG 的解码卡住，主线程也不用等 IO。
        private void LoadFrames()
        {
            int decodeW = FrameDecodeWidth();
            string[] names = FrameNames;
            Log("frames begin ms=" + clock.ElapsedMilliseconds);

            for (int i = 0; i < SyncFrames.Length; i++)
            {
                BitmapImage b = DecodeFrame(SyncFrames[i], decodeW);
                if (b != null) frames[SyncFrames[i]] = b;
            }
            Log("frames sync=" + frames.Count + " ms=" + clock.ElapsedMilliseconds);
            if (!frames.ContainsKey("idle"))
            {
                throw new FileNotFoundException("找不到角色素材：内置资源包读取失败，且 assets\\body_v1\\idle.png 不存在。", "idle.png");
            }
            BitmapImage idleImg = frames["idle"];
            if (idleImg.PixelHeight > 0)
            {
                frameAspect = idleImg.PixelWidth / (double)idleImg.PixelHeight;
            }

            // 每帧的可见区域（归一化到整块画布），用来算摸头/捏脸热区
            string boxPath = Path.Combine(FrameDir, "frames.txt");
            string boxText = ResourceBundle.ReadAllText("body_v1/frames.txt");
            string[] boxLines = boxText != null
                ? boxText.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                : (File.Exists(boxPath) ? ReadAllLinesRetry(boxPath) : new string[0]);
            for (int lineIndex = 0; lineIndex < boxLines.Length; lineIndex++)
            {
                string line = boxLines[lineIndex].Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) continue;
                try
                {
                    frameBox[parts[0]] = new Rect(
                        double.Parse(parts[1], CultureInfo.InvariantCulture),
                        double.Parse(parts[2], CultureInfo.InvariantCulture),
                        double.Parse(parts[3], CultureInfo.InvariantCulture) - double.Parse(parts[1], CultureInfo.InvariantCulture),
                        double.Parse(parts[4], CultureInfo.InvariantCulture) - double.Parse(parts[2], CultureInfo.InvariantCulture));
                }
                catch { }
            }

            Log("decodeW=" + decodeW + " sync=" + frames.Count + " px=" + idleImg.PixelWidth + "x" + idleImg.PixelHeight + " ms=" + clock.ElapsedMilliseconds);
            StartAsyncFrameLoad();
        }

        // 启动后台只暖常用帧；其余状态帧由 SetImage 在第一次需要时单帧补，长动作仍走 PrefetchFrames。
        private void StartAsyncFrameLoad()
        {
            PrefetchFrames(WarmFrames, null);
        }

        /// <summary>单帧按需解码：状态第一次切过来时先保持当前画面，下一 tick 自动补上。</summary>
        private void EnsureFrameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (frames.ContainsKey(name) || lazyLoading.Contains(name)) return;
            lazyLoading.Add(name);
            int decodeW = FrameDecodeWidth();
            System.Threading.Tasks.Task.Run(delegate
            {
                BitmapImage bmp = DecodeFrame(name, decodeW);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    lazyLoading.Remove(name);
                    if (bmp != null)
                    {
                        frames[name] = bmp;
                        Log("frame on demand " + name + " total=" + frames.Count);
                        UpdateTrayTip();
                    }
                }));
            });
        }

        private void LoadPuff()
        {
            string path = Path.Combine(AppDir, "assets", "fx", "puff.png");
            byte[] embedded = ResourceBundle.ReadAllBytes("fx/puff.png");
            if (embedded == null && !File.Exists(path)) return;
            MemoryStream ms = null;
            try
            {
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                if (embedded == null) b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                if (embedded != null)
                {
                    ms = new MemoryStream(embedded);
                    b.StreamSource = ms;
                }
                else
                {
                    b.UriSource = new Uri(path);
                }
                b.EndInit();
                b.Freeze();
                puff = b;
            }
            catch (Exception ex)
            {
                Log("puff fail " + ex.Message);
            }
            finally
            {
                if (ms != null) ms.Dispose();
            }
        }

        // 说话用的可爱字体：优先用随素材带的站酷快乐体（assets\fonts\zcool_kuaile.ttf），
        // 文件缺失或加载失败时退回系统自带的幼圆，再退不回就用雅黑
        private FontFamily LoadCuteFont()
        {
            try
            {
                string file = Path.Combine(AppDir, "assets", "fonts", "zcool_kuaile.ttf");
                if (!File.Exists(file)) file = ResourceBundle.ExtractToCache("fonts/zcool_kuaile.ttf");
                if (!string.IsNullOrEmpty(file) && File.Exists(file))
                {
                    string dir = Path.GetDirectoryName(file);
                    FontFamily ff = new FontFamily(new Uri(dir + Path.DirectorySeparatorChar), "./#ZCOOL KuaiLe");
                    Typeface tf = new Typeface(ff, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                    GlyphTypeface gt;
                    if (tf.TryGetGlyphTypeface(out gt)) return ff;
                }
            }
            catch { }
            return new FontFamily("YouYuan, 幼圆, Microsoft YaHei UI, Microsoft YaHei");
        }

        private string FrameForState()
        {
            // 坐/起两段是一次性序列，按时间取帧；坐定后停在一张常态图上
            if (state == St.SitDown) return SeqFrameAt(SitDownFrames);
            if (state == St.SitUp) return SeqFrameAt(SitUpFrames);
            if (state == St.SitIdle) return now < sitBlinkUntil ? "sitidle_blink" : "sitidle";

            int tier = AffTier();
            if (dragging && tier == 0) return "cling";      // 拉她也不动，死抓住地面
            if (tier == 0 && (state == St.Idle || state == St.Pet)) return "resist_a";

            switch (state)
            {
                case St.Pet: return "petting";
                case St.PinchL: return "pinch_left";
                case St.PinchR: return "pinch_right";
                case St.Annoyed1: return "annoyed_1";
                case St.Annoyed2: return "annoyed_2";
                case St.Annoyed3: return "annoyed_3";
                case St.Crying: return "crying";
                case St.AskHug: return "asking_hug";
                case St.Hug: return "hugging";
                case St.FeedBase: return "feeding_base";
                case St.FeedReady: return "feeding_ready";
                case St.Chew:
                    return ((int)(now - stateStart).TotalMilliseconds / 340) % 2 == 0 ? "feeding_chew" : "feeding_base";
                case St.Study:
                    if (selfStudyActive) return "study";
                    return studyLeft < studyTotal * 0.35 ? "study_tired" : "study";
                case St.Toy:
                    {
                        // 抱小狐狸：12 帧来回循环。每段时长按相邻帧位移量分配（跨度大的段走得快、跨度小的段走得慢），
                        // 整体节奏均匀，单程约 2.3 秒，比原先每帧 150ms 明显慢一些
                        long el2 = (long)(now - stateStart).TotalMilliseconds;
                        long per = PetLogic.ToyTotalMs;                     // 预计算，不再每帧求和
                        long pt = el2 % (per * 2);
                        if (pt >= per) pt = per * 2 - pt;   // 往返
                        return ToyFrames[PetLogic.ToyIndexAt(pt)];
                    }
                case St.Walk:
                    {
                        // 走路：27 帧按源视频 24fps 原速播放（每帧 41.67ms），循环闭合。
                        // 相位用 walkPhaseMs（按播放速率累加），起步/收尾减速时步频跟着变慢，脚不打滑
                        return WalkFrames[PetLogic.WalkFrameIndex(walkPhaseMs)];
                    }
                default:
                    if (tier == 0) return "resist_a";       // 抗拒期：扣着盆抱臂，赖在原地
                    if (now < resistShowUntil) return "resist_b";   // 小心翼翼期偶尔抗议一下
                    if (now < blinkUntil) return "idle_blink";
                    if (now < smileUntil) return "blink";
                    return "idle";
            }
        }

        // 一次性序列按时间轴取帧：24fps，正好一帧一步，播完停在最后一帧
        private string SeqFrameAt(string[] seq)
        {
            int i = (int)((now - stateStart).TotalMilliseconds / SIT_FRAME_MS);
            if (i < 0) i = 0;
            if (i >= seq.Length) i = seq.Length - 1;
            return seq[i];
        }

        // -------------------------------------------------------- 按需加载

        private readonly HashSet<string> lazyLoading = new HashSet<string>();

        /// <summary>后台预取一组帧；已经有的、正在解码的都跳过，完成后回 UI 线程并入字典。</summary>
        private void PrefetchFrames(string[] names, Action done)
        {
            List<string> todo = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                if (frames.ContainsKey(names[i]) || lazyLoading.Contains(names[i])) continue;
                todo.Add(names[i]);
            }
            if (todo.Count == 0)
            {
                if (done != null) done();
                return;
            }
            string[] want = todo.ToArray();
            for (int i = 0; i < want.Length; i++) lazyLoading.Add(want[i]);
            // 长序列（坐下 60 帧等）整组 Pin 住，防止加载到一半被 LRU 淘汰；动作结束 ReleaseFrames 会 Unpin。
            if (names.Length > FrameCacheMaxCount - 8) frames.Pin(names);
            int decodeW = FrameDecodeWidth();
            System.Threading.Tasks.Task.Run(delegate
            {
                BitmapImage[] imgs = new BitmapImage[want.Length];
                System.Threading.Tasks.ParallelOptions po = new System.Threading.Tasks.ParallelOptions();
                po.MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
                System.Threading.Tasks.Parallel.For(0, want.Length, po, i => { imgs[i] = DecodeFrame(want[i], decodeW); });
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    for (int i = 0; i < want.Length; i++)
                    {
                        lazyLoading.Remove(want[i]);
                        if (imgs[i] != null) frames[want[i]] = imgs[i];
                    }
                    Log("prefetch " + want.Length + " frames total=" + frames.Count
                        + " weight=" + (frames.Weight / (1024 * 1024)) + "MB");
                    UpdateTrayTip();
                    if (done != null) done();
                }));
            });
        }

        /// <summary>动作结束、这组帧暂时用不到：还掉，回到「只常驻常用帧」的内存水位。</summary>
        private void ReleaseFrames(string prefix)
        {
            List<string> drop = null;
            foreach (string key in frames.Keys)
            {
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (drop == null) drop = new List<string>();
                drop.Add(key);
            }
            if (drop == null) return;
            frames.Unpin(drop);
            for (int i = 0; i < drop.Count; i++) frames.Remove(drop[i]);
            int trimmed = frames.Trim();
            Log("release " + prefix + " n=" + drop.Count + " trimmed=" + trimmed
                + " left=" + frames.Count + " weight=" + (frames.Weight / (1024 * 1024)) + "MB");
            UpdateTrayTip();
            // 只有缓存真的压下来、且工作集明显高于目标时才做一次后台 GC；
            // 不再每走一次路/抱一次狐狸都强制 full GC，避免抢主线程和 CPU。
            long cacheBytes = frames.Weight;
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    long managed = GC.GetTotalMemory(false);
                    long privateBytes = PrivateMemoryBytes();
                    long ageMs = (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastFrameGcTicks)) / TimeSpan.TicksPerMillisecond;
                    if ((cacheBytes > FrameCacheMaxBytes || managed > 160L * 1024 * 1024
                        || privateBytes > FrameGcPrivateBytes)
                        && ageMs > 45000)
                    {
                        Interlocked.Exchange(ref lastFrameGcTicks, DateTime.UtcNow.Ticks);
                        long beforeMb = privateBytes / (1024 * 1024);
                        GC.Collect(2, GCCollectionMode.Forced, false, true);
                        GC.WaitForPendingFinalizers();
                        long afterMb = PrivateMemoryBytes() / (1024 * 1024);
                        Log("frame gc private=" + beforeMb + "->" + afterMb + "MB managed="
                            + (managed / (1024 * 1024)) + "MB");
                    }
                }
                catch { }
            });
        }

        // 动作要用的帧没就绪时先排进队列（并给一句提示），等预取完成后的那一帧再执行
        private Action pendingAction;
        private string[] pendingGroup;

        private void DeferUntilFrames(string[] group, string hint, Action start)
        {
            pendingAction = start;
            pendingGroup = group;
            if (hint != null) Say(hint, 2.0);
            PrefetchFrames(group, null);
        }

        private void RunPendingAction()
        {
            if (pendingAction == null) return;
            if (pendingGroup != null)
            {
                for (int i = 0; i < pendingGroup.Length; i++)
                    if (!frames.ContainsKey(pendingGroup[i])) return;
            }
            Action act = pendingAction;
            pendingAction = null;
            pendingGroup = null;
            act();
        }

        // 素材齐了就直接开始，没齐就先排队——返回 false 表示这次没开始
        private bool ReadyThen(string[] group, string hint, Action start)
        {
            for (int i = 0; i < group.Length; i++)
            {
                if (frames.ContainsKey(group[i])) continue;
                DeferUntilFrames(group, hint, start);
                return false;
            }
            start();
            return true;
        }

        private void UpdateFrame()
        {
            string name = FrameForState();
            if (name != currentFrame) SetImage(name);
            // 走路素材本身朝左：往右走时水平镜像
            bool flip = (state == St.Walk && walkDir > 0);
            ApplyFlip(flip);
            // 坐/起时影子逐帧跟着身体收放
            AnimateShadow();
        }

        private void SetImage(string name)
        {
            BitmapImage bmp;
            if (frames.TryGetValue(name, out bmp))
            {
                charImage.Source = bmp;
                currentFrame = name;
                ApplyImageBox();
                return;
            }
            // 这一帧还没解码：先保持当前画面，同时后台补这一张；下一帧自然会重试
            EnsureFrameAsync(name);
            if (currentFrame.Length == 0 && frames.TryGetValue("idle", out bmp))
            {
                charImage.Source = bmp;
                ApplyImageBox();
            }
        }

        // 行走帧统一放大 11%，让她走路时和站着一样高；其余帧按原尺寸。
        // 坐姿帧画布更宽（900×1061），按帧自己的宽高比给框，人物像素密度始终一致
        private double appliedBoxW = -1;
        private double appliedBoxH = -1;

        private void ApplyImageBox()
        {
            // 尺寸只有「走路放大 11%」和「原尺寸」两档：同一档内换帧不该再写 Width/Height。
            // 以前走路 24fps 每帧都写一次宽高，等于每帧触发一次布局计算。
            double k = (currentFrame.StartsWith("walk_")) ? WALK_ZOOM : 1.0;
            double aspect = frameAspect;
            BitmapImage bmp = charImage.Source as BitmapImage;
            if (bmp != null && bmp.PixelHeight > 0) aspect = bmp.PixelWidth / (double)bmp.PixelHeight;
            double w = charSize * aspect * k;
            double h = charSize * k;
            if (Math.Abs(w - appliedBoxW) < 0.01 && Math.Abs(h - appliedBoxH) < 0.01) return;
            appliedBoxW = w;
            appliedBoxH = h;
            charImage.Width = w;
            charImage.Height = h;
        }

    }
}
