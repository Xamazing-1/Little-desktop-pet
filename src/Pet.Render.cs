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

        // 同步解码只留 idle 一帧：窗口尺寸、宽高比、第一眼画面都靠它，约 25ms；
        // 其余 58 帧（含眨眼、摸头）全部后台解码，启动主线程不再为 44MB PNG 等 100ms 以上。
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
            StartAsyncFrameLoad(decodeW);
        }

        // 剩下 55 帧后台解码。解码出来的 BitmapImage 已 Freeze，可以安全地跨线程传递；
        // 字典本身只在 UI 线程写（Dispatcher 回调里合并），所以不需要锁。
        private void StartAsyncFrameLoad(int decodeW)
        {
            string[] names = FrameNames;
            HashSet<string> already = new HashSet<string>(frames.Keys);   // 后台线程只读这份快照，不碰字典
            System.Threading.Tasks.Task.Run(delegate
            {
                BitmapImage[] imgs = new BitmapImage[names.Length];
                // 后台同样并行，但最多 4 路：55 张同时解码会在 8 核以上机器上堆出很高的瞬时内存。
                System.Threading.Tasks.ParallelOptions po = new System.Threading.Tasks.ParallelOptions();
                po.MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
                System.Threading.Tasks.Parallel.For(0, names.Length, po, i =>
                {
                    if (already.Contains(names[i])) return;
                    // 走路 27 帧 + 抱狐狸 12 帧合计约 40MB 解码内存，平时用不到：
                    // 不随启动一起加载，等这次动作排到点前 4 秒再后台预取（见 UpdateIdleActs）
                    if (IsLazyGroup(names[i])) return;
                    imgs[i] = DecodeFrame(names[i], decodeW);
                });
                List<KeyValuePair<string, BitmapImage>> done = new List<KeyValuePair<string, BitmapImage>>();
                for (int i = 0; i < names.Length; i++)
                {
                    if (imgs[i] != null) done.Add(new KeyValuePair<string, BitmapImage>(names[i], imgs[i]));
                }
                if (done.Count == 0) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    for (int i = 0; i < done.Count; i++) frames[done[i].Key] = done[i].Value;
                    UpdateTrayTip();
                    Log("async frames merged=" + done.Count + " total=" + frames.Count + " ms=" + clock.ElapsedMilliseconds);
                    // 素材缺帧不是致命错误：缺的帧继续用当前/idle 顶着，但要留一条能被定位的记录
                    int missing = FrameNames.Length - frames.Count;
                    if (missing > 0)
                    {
                        LogThrottled("missing-frames", "warn 缺帧 " + missing + " 张，相关动作会用 idle 兜底", 60.0);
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

        // 这两组帧只在特定动作里用：走路 27 帧、抱狐狸 12 帧。启动不加载，动作前预取、动作后释放。
        private static bool IsLazyGroup(string name)
        {
            return name.StartsWith("walk_", StringComparison.Ordinal)
                || name.StartsWith("toy_", StringComparison.Ordinal)
                || name.StartsWith("sit_", StringComparison.Ordinal)
                || name.StartsWith("up_", StringComparison.Ordinal);
        }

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
                    Log("prefetch " + want.Length + " frames total=" + frames.Count);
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
            for (int i = 0; i < drop.Count; i++) frames.Remove(drop[i]);
            Log("release " + prefix + " n=" + drop.Count + " left=" + frames.Count);
            UpdateTrayTip();
            // 主动回收一次：默认 GC 不会立刻把刚放掉的几十 MB 还给系统，工作集会停在动作峰值上。
            // 放到后台线程做，避免像以前那样在坐起/站起的切换帧上阻塞十几毫秒。
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    GC.Collect(2, GCCollectionMode.Forced, true, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(2, GCCollectionMode.Forced, true, true);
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
            // 这一帧还在后台解码：保持当前画面，不更新 currentFrame，下一帧自然会重试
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
