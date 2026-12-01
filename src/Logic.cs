// 小小桌宠 · 纯逻辑层（PetLogic）
// 只放"不碰 UI、不读文件、不依赖系统时间来源"的计算：好感分档、饥饿模型、
// 走路/抱狐狸的帧索引、各类夹取。
//
// 为什么单独拿出来：这些规则以前散在 3000 行的窗口类里，改一个阈值只能靠肉眼回放动画验证。
// 现在它们没有 WPF 依赖，src\tests 下的测试直接用 csc 编译 Logic.cs + Settings.cs + Lines.cs
// 就能跑，改完先跑测试，再启动桌宠看效果。
//
// 约定：这里只允许出现 System 命名空间的东西；不要引用 PetWindow、不要读 settings、不要 Log。

using System;

namespace XiaoxiaoZhuochong
{
    internal static class PetLogic
    {
        // ------------------------------------------------------------ 好感度

        public const double AffMax = 200.0;
        public const double AffLow = 50.0;      // 低于此值进入抗拒期
        public const double AffHigh = 100.0;    // 到这个值仍是 tier1，超过才解锁全部状态

        /// <summary>好感度分档：0 抗拒期、1 小心翼翼、2 全解锁。</summary>
        public static int TierOf(double affection)
        {
            if (affection < AffLow) return 0;
            if (affection <= AffHigh) return 1;
            return 2;
        }

        // ------------------------------------------------------------ 饥饿

        // 95 秒宽限期后每秒 +0.55，100 封顶；一顿饭 -45。
        // 想调"多久开始喊饿"只改这三个数，tick 里不会再出现魔法数字。
        public const double HungerGraceSeconds = 95.0;
        public const double HungerPerSecond = 0.55;
        public const double HungerPerMeal = 45.0;
        public const double HungerMax = 100.0;

        /// <summary>当前饥饿度：按"离上次喂饭过了多久"直接算，不逐帧累加。</summary>
        public static double HungerAt(DateTime now, DateTime lastFeed, double baseValue)
        {
            double seconds = (now - lastFeed).TotalSeconds - HungerGraceSeconds;
            if (seconds <= 0) return baseValue;
            return Math.Min(HungerMax, baseValue + seconds * HungerPerSecond);
        }

        /// <summary>吃完一顿之后的新基准值。</summary>
        public static double HungerAfterMeal(double current)
        {
            return Math.Max(0.0, current - HungerPerMeal);
        }

        // ------------------------------------------------------------ 走路帧

        // 源视频 24fps，一帧 41.67ms，27 帧一圈 1125ms；相位按播放速率累加，起步/收尾减速时步频跟着变慢。
        public const double WalkFrameMs = 41.67;
        public const long WalkTotalMs = 1125;
        public const int WalkFrameCount = 27;

        /// <summary>相位（毫秒）落在第几帧，0..26，负数按一轮取模。</summary>
        public static int WalkFrameIndex(double phaseMs)
        {
            double p = phaseMs % WalkTotalMs;
            if (p < 0) p += WalkTotalMs;
            int idx = (int)(p / WalkFrameMs);
            if (idx < 0) idx = 0;
            if (idx >= WalkFrameCount) idx = WalkFrameCount - 1;
            return idx;
        }

        // ------------------------------------------------------------ 走到边上

        // 走到屏幕边缘要"停—转—再走"，不能一边迈步一边翻面（那会像原地滑步）。
        // 三个数决定手感：刹车用多久、转身站多久、停的位置离边留多少。
        public const double WalkBrakeSeconds = 0.35;   // 从全速减到 0 的时间
        public const double WalkTurnSeconds = 0.34;    // 站定转身的停顿（镜像动画本身 0.16 秒）
        public const double WalkEdgeGap = 2.0;         // 停下时身体外沿离屏幕边留的空隙（DIP）

        /// <summary>
        /// 走路时窗口左边界可用的区间。按"身体外沿"算：窗口宽减去身体宽就是两侧的透明留白，
        /// 留白不算撞墙，身体贴到工作区边上才算。waLeft/waRight 是工作区左右边。
        /// </summary>
        public static void WalkLimits(double waLeft, double waRight, double windowWidth, double bodyWidth,
                                      out double minLeft, out double maxLeft)
        {
            double pad = Math.Max(0.0, (windowWidth - bodyWidth) * 0.5);
            minLeft = waLeft - pad + WalkEdgeGap;
            maxLeft = waRight - pad - bodyWidth - WalkEdgeGap;
            if (maxLeft < minLeft)
            {
                // 窗口比屏幕还宽之类的异常情况：钉在中间，别让区间反向
                double mid = (minLeft + maxLeft) * 0.5;
                minLeft = mid;
                maxLeft = mid;
            }
        }

        /// <summary>刹车触发距离：从全速用 smoothstep 减到 0，平均速度是一半。</summary>
        public static double WalkBrakeDistance(double speed, double seconds)
        {
            return Math.Max(0.0, speed) * Math.Max(0.0, seconds) * 0.5;
        }

        /// <summary>刹车进度 0..1 → 速度系数 1..0（smoothstep，两头都不"顿"）。</summary>
        public static double BrakeFactor(double progress)
        {
            double t = progress;
            if (t <= 0) return 1.0;
            if (t >= 1) return 0.0;
            return 1.0 - t * t * (3.0 - 2.0 * t);
        }

        // ------------------------------------------------------------ 抱小狐狸帧

        // 每一段的停留时长（ms）：按相邻帧实际位移量分配，位移大的一段短、位移小的一段长。
        public static readonly int[] ToyStepMs = new int[]
        {
            201, 143, 241, 187, 197, 213, 259, 223, 232, 245, 161
        };

        /// <summary>单程总时长（预计算）。</summary>
        public static readonly long ToyTotalMs = Sum(ToyStepMs);

        /// <summary>累计时间轴：ToyCum[i] = 第 i 帧的起始毫秒。</summary>
        public static readonly long[] ToyCum = Cum(ToyStepMs);

        /// <summary>pt 落在哪一帧（累计表上二分，最多 4 次比较）。</summary>
        public static int ToyIndexAt(long pt)
        {
            int lo = 0, hi = ToyStepMs.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (ToyCum[mid] <= pt) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        private static long Sum(int[] a)
        {
            long s = 0;
            for (int i = 0; i < a.Length; i++) s += a[i];
            return s;
        }

        private static long[] Cum(int[] a)
        {
            long[] c = new long[a.Length];
            long acc = 0;
            for (int i = 0; i < a.Length; i++) { c[i] = acc; acc += a[i]; }
            return c;
        }

        // ------------------------------------------------------------ 夹取

        public const double ScaleMin = 0.7;
        public const double ScaleMax = 1.6;

        /// <summary>窗口缩放夹在 0.7 ~ 1.6 倍。</summary>
        public static double ClampScale(double scale)
        {
            return Math.Max(ScaleMin, Math.Min(ScaleMax, scale));
        }

        public const int StudyMinutesMin = 1;
        public const int StudyMinutesMax = 120;

        /// <summary>看书时长夹在 1 ~ 120 分钟（配置与计时用同一个值，避免两边对不上）。</summary>
        public static int ClampStudyMinutes(int minutes)
        {
            return Math.Max(StudyMinutesMin, Math.Min(StudyMinutesMax, minutes));
        }
    }
}
