// 小小桌宠 · 主窗口：字段、构造、Tick 主循环、鼠标输入、尺寸锚点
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
    internal sealed partial class PetWindow : Window
    {
        private const double BASE_HEIGHT = 267.0;      // 角色全身高度（DIP），原来是 200，放大到 4/3
        private const double BUBBLE_SPACE = 128.0;
        private const double AFF_BAR_W = 152.0;        // 好感度条宽度（DIP）

        // 排查用：同目录放 debug.flag 时会写 debug.log
        private static readonly bool DebugOn = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug.flag"));

        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string ConfigPath = Path.Combine(AppDir, "settings.ini");
        private static readonly string FrameDir = Path.Combine(AppDir, "assets", "body_v1");
        private static readonly string IconPath = Path.Combine(AppDir, "assets", "tray.ico");

        private static readonly string[] FrameNames = new string[]
        {
            "idle", "idle_blink", "blink", "petting",
            "pinch_left", "pinch_right",
            "resist_a", "resist_b", "cling",
            "toy_a", "toy_1", "toy_2", "toy_3", "toy_4", "toy_5", "toy_6", "toy_7", "toy_8", "toy_9", "toy_10", "toy_b",
            "walk_01", "walk_02", "walk_03", "walk_04", "walk_05", "walk_06", "walk_07",
            "walk_08", "walk_09", "walk_10", "walk_11", "walk_12", "walk_13", "walk_14",
            "walk_15", "walk_16", "walk_17", "walk_18", "walk_19", "walk_20", "walk_21",
            "walk_22", "walk_23", "walk_24", "walk_25", "walk_26", "walk_27",
            "annoyed_1", "annoyed_2", "annoyed_3", "crying", "asking_hug", "hugging",
            "feeding_base", "feeding_ready", "feeding_chew", "study", "study_tired",
        };

        // 走路：27 帧一个循环（取自三视图行走视频里侧身那只，光影已对齐原帧）
        // 窗口 START=76 / 27 帧，是整帧搜索出来的真实周期：第 27 帧接回第 1 帧这一步的
        // 姿势差异和中间任何一步完全一样（比值 1.01），所以首尾天然闭合，不用再补一帧
        private static readonly string[] WalkFrames = new string[]
        {
            "walk_01", "walk_02", "walk_03", "walk_04", "walk_05", "walk_06", "walk_07", "walk_08", "walk_09",
            "walk_10", "walk_11", "walk_12", "walk_13", "walk_14", "walk_15", "walk_16", "walk_17", "walk_18",
            "walk_19", "walk_20", "walk_21", "walk_22", "walk_23", "walk_24", "walk_25", "walk_26", "walk_27"
        };

        // 走路的帧率/时长常量在 PetLogic.WalkFrameMs / WalkTotalMs（那边有单元测试）

        // 抱小狐狸的动作序列：12 帧（胸前沿弧线举到脸边，中间 10 帧过渡）
        private static readonly string[] ToyFrames = new string[]
        {
            "toy_a", "toy_1", "toy_2", "toy_3", "toy_4", "toy_5",
            "toy_6", "toy_7", "toy_8", "toy_9", "toy_10", "toy_b"
        };

        // 抱小狐狸每段停留时长放在 PetLogic.ToyStepMs（带累计表与二分查帧，见 Logic.cs）

        // 坐下 / 站起：素材是按 24fps 从动作视频里等间隔抽出来的，播一遍就切常态。
        // 帧不进启动包，点菜单时后台预取，播完立刻还掉（和走路同一套惰性加载）
        private const double SIT_FRAME_MS = 1000.0 / 24.0;
        private static readonly string[] SitDownFrames = Seq("sit_", 60);
        private static readonly string[] SitUpFrames = Seq("up_", 66);
        // 坐姿常态：睁眼 / 闭眼两张，坐定后随机眨；不跟着坐下序列一起还掉
        private static readonly string[] SitIdleGroup = new string[] { "sitidle", "sitidle_blink" };
        private static readonly string[] SitReadyGroup = Concat(SitDownFrames, SitIdleGroup);

        private static string[] Seq(string prefix, int n)
        {
            string[] a = new string[n];
            for (int i = 0; i < n; i++) a[i] = prefix + (i + 1).ToString("00");
            return a;
        }

        private static string[] Concat(string[] a, string[] b)
        {
            string[] r = new string[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }

        // 坐姿帧是一块更宽的画布（900×1061）：腿摊开后比站着宽约四成，用独立宽高比显示
        private const double SIT_ASPECT = 900.0 / 1061.0;

        private double frameAspect = 0.603;   // 帧画布宽高比，启动时按 idle 帧实际尺寸修正

        private Settings cfg = new Settings();
        private readonly LruCache<string, BitmapImage> frames =
            new LruCache<string, BitmapImage>(FrameCacheMaxCount, FrameCacheMaxBytes, FrameWeight);
        private BitmapImage puff;      // 云朵/热气用的软光斑
        private readonly Dictionary<string, Rect> frameBox = new Dictionary<string, Rect>();
        private readonly Random rnd = new Random();

        // 界面
        private Grid root;
        private Grid bubbleHost;
        private Border bubble;
        private TextBlock bubbleText;
        private Image bubbleSticker;
        private Border hugButton;
        private System.Windows.Shapes.Polygon bubbleTail;
        private Grid charHost;
        private Grid charWrap;
        private Image charImage;
        private Canvas fx;
        private ScaleTransform scaleT;
        private RotateTransform rotateT;
        private TranslateTransform translateT;

        private double charSize;
        private double charW;
        private DispatcherTimer timer;
        private DateTime now = DateTime.Now;
        private DateTime startedAt = DateTime.Now;
        private double dt = 0.033;
        private readonly Stopwatch clock = Stopwatch.StartNew();   // dt 的高精度来源
        private long lastClockTicks = 0;

        // 状态
        private St state = St.Idle;
        private bool timeLimited;
        private DateTime stateUntil;
        private DateTime stateStart;
        private string currentFrame = "";
        private System.Windows.Shapes.Ellipse shadowOval;
        // 行走帧的侧身天然比正面矮（1335 对 1480），画面上要跟待机一样高：
        // 只把行走帧的显示框按 1480/1335 放大约 11%，她的身高就不随走路变化了
        private const double WALK_ZOOM = 1.1086;

        // ---- 预建并冻结的画刷 / 字体 / 字表（性能优化）
        // 原来好感度条每 40ms 都 new 一个 LinearGradientBrush 赋给 Background，等于每帧告诉 WPF
        // "背景变了"，整条进度条跟着重绘，25fps 白烧 CPU；现在只在档位切换时换一次静态引用。
        // 粒子同理：每颗爱心/星光都新建 Brush、FontFamily，现在共用这几个冻结对象。
        private static readonly Brush AffFillLow = FrozenGrad(158, 182, 199, 121, 143, 159);
        private static readonly Brush AffFillMid = FrozenGrad(245, 167, 184, 238, 123, 150);
        private static readonly Brush AffFillHigh = FrozenGrad(255, 150, 176, 240, 82, 124);
        private static readonly Brush AffHeartLow = FrozenSolid(139, 164, 182);
        private static readonly Brush AffHeartMid = FrozenSolid(238, 108, 138);
        private static readonly Brush AffHeartHigh = FrozenSolid(232, 62, 106);
        private static readonly Brush StudyFillRun = FrozenGrad(246, 208, 138, 233, 168, 84);
        private static readonly Brush StudyFillPause = FrozenGrad(222, 205, 182, 190, 168, 140);
        private static readonly Brush HeartBrush = FrozenSolidA(235, 226, 118, 148);
        private static readonly Brush MarkBrush = FrozenSolidA(240, 92, 78, 62);
        private static readonly Brush SparkleBrush = FrozenSolidA(225, 255, 247, 220);
        private static readonly FontFamily SymbolFont = new FontFamily("Segoe UI Symbol");
        private static readonly FontFamily SymbolFont2 = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI");
        private static readonly FontFamily MarkFont = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
        private static readonly string[] SparkleGlyph = new string[] { "✧", "✦", "·" };

        private static Brush FrozenGrad(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
        {
            LinearGradientBrush b = new LinearGradientBrush(Color.FromRgb(r1, g1, b1), Color.FromRgb(r2, g2, b2), 0);
            b.Freeze();
            return b;
        }

        private static Brush FrozenSolid(byte r, byte g, byte bl)
        {
            SolidColorBrush sb = new SolidColorBrush(Color.FromRgb(r, g, bl));
            sb.Freeze();
            return sb;
        }

        private static Brush FrozenSolidA(byte a, byte r, byte g, byte bl)
        {
            SolidColorBrush sb = new SolidColorBrush(Color.FromArgb(a, r, g, bl));
            sb.Freeze();
            return sb;
        }

        // 进度条/时间条的"脏值"缓存：值没变就一个属性都不写，避免无谓的布局与重绘
        private int affShownTier = -1;
        private int affShownVal = -1;
        private double affShownW = -1.0;
        private int studyShownSec = -1;
        private double studyShownW = -1.0;
        private bool studyShownPaused;
        private double lastTy = double.NaN;
        private double lastRot = double.NaN;
        private IntPtr hwndCache = IntPtr.Zero;

        // 粒子的对象池：爱心/标记/星光反复生成，元素和文字对象直接复用，不再每颗 new 一套
        private readonly Stack<TextBlock> txtPool = new Stack<TextBlock>();
        private readonly Stack<System.Windows.Controls.Image> imgPool = new Stack<System.Windows.Controls.Image>();

        private int pinchCount;
        private DateTime lastPinch = DateTime.MinValue;
        private DateTime pinchCooldown = DateTime.MinValue;

        // 数值
// 饥饿度不逐帧累加：只记住上次喂饭时间，需要用的时候按时间差算（见 HungerNow）
private double hungerBase = 22.0;
        private DateTime lastFeed = DateTime.Now;
        private DateTime lastTouch = DateTime.Now;

        // 好感度
        // 好感档位阈值在 PetLogic.AffLow / AffHigh（见 Logic.cs，带单元测试）
        private DateTime resistShowUntil = DateTime.MinValue;
        private DateTime nextResistShow = DateTime.MinValue;
        private bool resistDragSaid;
        private Canvas affBar;
        private DateTime affBarShowUntil = DateTime.MinValue;   // 默认藏起来，点“查看好感度”才临时露 6 秒
        private Border affTrack;
        private Border affFill;
        private TextBlock affHeart;
        private Grid affKnob;
        private Canvas studyBar;
        private Border studyTrack;
        private Border studyFill;
        private TextBlock studyIcon;
        private TextBlock studyLabel;
        private TextBlock affLabel;

        // 抚摸 / 拖动
        private Zone dragZone = Zone.Move;
        private bool inTick;               // 是否正在 Tick 里（交互触发的立即渲染要跳过）
        private bool dragging;
        private bool gotPet;
        private bool gotPinch;
        private Point dragStartCursor;
        private Point dragStartWindow;
        private double dragTravel;
        private double sootheSeconds;
        private DateTime petHeartAt = DateTime.MinValue;
        private DateTime pressAt = DateTime.MinValue;

        // 读书
        private double studyTotal;
        private double studyLeft;
        private bool studyPaused;
        private bool studyWaitingPet;
        private bool onceStudyTip;
        private bool selfStudyActive;        // 自学习期间临时看书：不跑倒计时、不显示时间条，学习结束自动回常态
        private bool selfStudyKeepManual;    // 开始自学习时她本来就在自己看书：学完不打断原来的计时

        // 吃饭
        private int chewLeft;
        private double chewTimer;

        // 气泡
        private double bubbleAlpha;
        private double bubbleTarget;
        private DateTime bubbleHideAt = DateTime.MinValue;
        private DateTime lastLineAt = DateTime.MinValue;

        // 闲聊
        private DateTime nextChatter = DateTime.MinValue;
        private string lastChatter = "";
        // 根据长期记忆主动提要求：不要跟普通闲聊一样频繁
        private DateTime nextMemoryRequest = DateTime.MinValue;
        private string lastMemoryRequest = "";
        private string lastMemoryRequestMemory = "";

        // 眨眼：idle_blink 只把原画的眼睑/睫毛贴到 idle 上（整只不重画），闭眼 120ms
        private DateTime blinkUntil = DateTime.MinValue;
        private DateTime nextBlink = DateTime.MinValue;
        private bool blinkChained;
        // 坐姿常态眨眼：和站立用同一套节奏，但单独计时，避免切姿态时串帧
        private DateTime sitBlinkUntil = DateTime.MinValue;
        private DateTime nextSitBlink = DateTime.MinValue;
        private bool sitBlinkChained;
        // 眯眼笑：偶尔一段 1.6 秒的弯眼睛表情（原画的 blink 帧，整身略有差异，所以停久一点才不闪）
        private DateTime smileUntil = DateTime.MinValue;
        private DateTime nextSmile = DateTime.MinValue;

        // 粒子
        private sealed class Particle
        {
            public FrameworkElement El;
            public TranslateTransform Tt;     // 用变换搬运，而不是每帧改 Canvas.Left/Top（后者会触发布局）
            public double Ox;                 // 生成时的画布坐标，变换量 = 当前 - 原点
            public double Oy;
            public double X;
            public double Y;
            public double Vx;
            public double Vy;
            public double Life;
            public double Age;
            public double G = 3.0;      // 重力加速度，云朵/星光设为 0
        }
        private readonly List<Particle> particles = new List<Particle>();

        // 托盘
        private WF.NotifyIcon notify;
        private WF.ContextMenuStrip menu;
        private WF.ToolStripMenuItem topMostItem;
        private WF.ToolStripMenuItem autoStartItem;
        private WF.ToolStripMenuItem studyByCfgItem;   // 「按设置时长」那一条，文字要跟着配置变
        private WF.ToolStripMenuItem chatMenuItem;     // 「和她说说话 / 收起对话框」随面板开关变字
        private WF.ToolStripMenuItem sitMenuItem;      // 「让她坐下 / 让她站起来」随姿态变字
        private DispatcherTimer saveTimer;             // 配置写盘防抖（400ms 合并）

        private DateTime nextToy = DateTime.MinValue;
        private DateTime nextSparkle = DateTime.MinValue;
        private DateTime nextSteam = DateTime.MinValue;

        // 自动左右走
        private DateTime nextWalk = DateTime.MinValue;
        private DateTime walkLogAt = DateTime.MinValue;
        private int walkDir = -1;              // -1 往左，+1 往右（素材本身朝左）
        private double walkPos = 0;            // 走路时自己维护的窗口横坐标（DIP），不依赖 Left 的取整回写
        private ScaleTransform flipT;
        private double flipCur = 1.0;         // 当前镜像系数（-1 = 镜像朝右，1 = 原样朝左），转身时在两者之间过渡
        private double flipTarget = 1.0;
        private double walkPhaseMs = 0;       // 走路帧的相位（ms），按播放速率累加，不等同于经过的时间
        private DateTime walkRampAt = DateTime.MinValue;   // 本段起步的时刻：速度从 0 缓到 1 的基准（转身后重新起算）
        private bool walkBraking = false;                  // 正在往边缘刹车
        private DateTime walkBrakeAt = DateTime.MinValue;
        private bool walkTurning = false;                  // 正在原地转身（位置与相位都锁住）
        private DateTime walkTurnDoneAt = DateTime.MinValue;
        private int walkTestDir = 0;          // 仅 debug.flag 含 walktest 时非 0：强制方向，方便贴边验证
        private DateTime walkTestAt = DateTime.MinValue;

        // 站着蹲一会儿（以前躲猫猫时蹲下的那个姿势）

        // 久坐/久躺的小变化
        private DateTime lastMove = DateTime.Now;

        // 全屏让位
        private bool yielded;
        private int fsFull;
        private int fsFree;
        private DateTime nextFsCheck = DateTime.MinValue;

        // -------------------------------------------------------- 构造

        public PetWindow()
        {
            cfg = Settings.Load(ConfigPath);
            AiEngine.PreferredModel = cfg.AiModel ?? "";
            VisionEngine.Enabled = cfg.VisionEnabled;
            VisionEngine.PreferredModel = cfg.VisionModel ?? "";
            VisionEngine.PreferredMmproj = cfg.VisionMmproj ?? "";
            VisionEngine.GpuLayers = cfg.VisionGpuLayers;
            VisionEngine.MaxFrames = cfg.VisionMaxFrames;
            historyWriter = new AsyncTextFileWriter("pet-history", delegate(string s) { Log(s); });
            InitChatData();
            InitSelfUpdate();
            LoadFrames();
            LoadPuff();

            Title = "小小桌宠";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = cfg.TopMost;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;

            BuildUi();
            ApplyScale(cfg.Scale, false);

            Loaded += OnLoaded;
            Closing += OnClosing;
            Closed += delegate { System.Windows.Application.Current.Shutdown(); };
            StateChanged += delegate { SyncTimerInterval(); };
            MouseRightButtonUp += delegate { ShowMenuAtCursor(); };
            MouseWheel += OnWheel;

            timer = new DispatcherTimer(DispatcherPriority.Render);
            timer.Interval = TimeSpan.FromMilliseconds(40);
            timer.Tick += Tick;
            InitModules();
            timer.Start();

            // 配置写盘防抖：连续微调只在停手 400ms 后写一次
            saveTimer = new DispatcherTimer(DispatcherPriority.Background);
            saveTimer.Interval = TimeSpan.FromMilliseconds(400);
            saveTimer.Tick += delegate { saveTimer.Stop(); cfg.Save(ConfigPath); };

            now = DateTime.Now;
            startedAt = now;
            // 启动打一行版本：用户发来的 debug.log 第一条就能确认跑的是哪一版
            Log("boot " + AppInfo.Version + " " + Environment.OSVersion.VersionString);
            nextBlink = now.AddSeconds(2.5 + rnd.NextDouble() * 3);
            nextSmile = now.AddSeconds(18 + rnd.NextDouble() * 20);
            nextChatter = now.AddSeconds(45 + rnd.NextDouble() * 30);
            nextToy = now.AddSeconds(130 + rnd.NextDouble() * 110);
            nextWalk = now.AddSeconds(38 + rnd.NextDouble() * 55);
            if (DebugOn)
            {
                // debug.flag 里写 demo 时，几秒后依次演示打瞌睡、抱玩偶
                try
                {
                    string flag = File.ReadAllText(Path.Combine(AppDir, "debug.flag"));
                    if (flag.IndexOf("demo", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        nextToy = now.AddSeconds(8);
                        nextWalk = now.AddSeconds(10);
                        lastMove = now.AddSeconds(-95);
                    }
                    // 坐/起自测：3 秒后自己坐下，坐稳 6 秒再站起来（只在 debug.flag 里写 sittest 时生效）
                    if (flag.IndexOf("sittest", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sitTestStage = 0;
                        sitTestAt = now.AddSeconds(3);
                    }
                    // 故障注入：用来验证模块隔离与熔断（正常使用不会带这个 flag）
                    if (flag.IndexOf("fault", StringComparison.OrdinalIgnoreCase) >= 0) faultMode = true;
                    // 贴边转身自测：先把窗口挪到左（walktest）或右（walktestr）边缘，2 秒后朝那一侧开走
                    if (flag.IndexOf("walktest", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bool right = flag.IndexOf("walktestr", StringComparison.OrdinalIgnoreCase) >= 0;
                        walkTestDir = right ? 1 : -1;
                        lastMove = now.AddSeconds(-95);
                        // 摆位必须等 OnLoaded 把上次位置恢复完再做，否则会被 cfg.X 覆盖
                        walkTestAt = now.AddSeconds(2.5);
                    }
                }
                catch { }
            }
            nextSparkle = now.AddSeconds(2 + rnd.NextDouble() * 2);
            nextResistShow = now.AddSeconds(40 + rnd.NextDouble() * 50);
            blinkUntil = DateTime.MinValue;
            smileUntil = DateTime.MinValue;
        }

        private FontFamily CuteFont;

        // 仅 debug.flag=sittest 用：自动走一遍「坐下—站起」，方便抓图核对
        private int sitTestStage = -1;
        private DateTime sitTestAt = DateTime.MinValue;

        private void RunSitTest()
        {
            if (sitTestStage < 0 || now < sitTestAt) return;
            if (sitTestStage == 0)
            {
                sitTestStage = 1;
                sitTestAt = now.AddSeconds(7);
                SitFromMenu();
            }
            else if (sitTestStage == 1)
            {
                sitTestStage = 2;
                sitTestAt = now.AddSeconds(30);
                Log("sittest state=" + state);
                StandUpFromMenu();
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!double.IsNaN(cfg.X) && !double.IsNaN(cfg.Y))
            {
                Left = cfg.X;
                Top = cfg.Y;
            }
            else
            {
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 16;
                Top = wa.Bottom - Height;
            }
            ClampToScreen();
            if (AffTier() == 0) GoCorner(false);      // 抗拒期只在右下角蹲着
            BuildTray();
            DouyinStartupAsync();
            if (AffTier() == 0)
                Say("……哼。", 4.0);
            else
                Say("下来啦，我就在这儿陪着你 (｡･ω･｡)ﾉ", 5.0);

            if (cfg.ChatPanel) ShowChat();     // 上次开着，这次也开着
            if (DebugOn)
            {
                try
                {
                    string flag = File.ReadAllText(Path.Combine(AppDir, "debug.flag"));
                    if (flag.IndexOf("chattest", StringComparison.OrdinalIgnoreCase) >= 0) ShowChat();
                    if (flag.IndexOf("autodouyin", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        autoDouyinDebugForce = true;
                        nextAutoDouyin = DateTime.Now.AddSeconds(8);
                        Log("auto douyin debug force");
                    }
                }
                catch { }
            }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            closingApp = true;
            HideChat();
            StopFarmRun();              // 农场小工具是独立进程，别让它继续点鼠标
            StopAutoDouyin();
            StopDouyinMonitor();
            AiEngine.Stop();            // 把 llama-server 一起带走，别留后台进程
            VisionEngine.Stop();        // 视觉模型也是按需起的，退出时一起收掉
            cfg.X = Left;
            cfg.Y = Top;
            FlushCfg();                 // 退出前把防抖中的改动立刻落盘
            FlushLog();
            if (historyWriter != null) historyWriter.Dispose();
            if (notify != null) { notify.Visible = false; notify.Dispose(); notify = null; }
        }

        private void ExitApp()
        {
            closingApp = true;
            HideChat();
            StopFarmRun();              // 退出时把小工具一起收掉，别留后台点鼠标
            StopAutoDouyin();
            StopDouyinMonitor();
            AiEngine.Stop();
            VisionEngine.Stop();
            cfg.X = Left;
            cfg.Y = Top;
            FlushCfg();
            FlushLog();
            if (historyWriter != null) historyWriter.Dispose();
            if (notify != null) { notify.Visible = false; notify.Dispose(); }
            System.Windows.Application.Current.Shutdown();
        }

        // -------------------------------------------------------- 输入

        private Point CursorDip()
        {
            POINT p;
            Desk.GetCursorPos(out p);
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src == null) return new Point(p.X, p.Y);
            return src.CompositionTarget.TransformFromDevice.Transform(new Point(p.X, p.Y));
        }

        private Zone ZoneAt(double nx, double ny)
        {
            Rect b = CurrentBox();
            double rx = (nx - b.X) / Math.Max(0.01, b.Width);
            double ry = (ny - b.Y) / Math.Max(0.01, b.Height);
            if (rx < -0.03 || rx > 1.03 || ry < -0.03 || ry > 1.03) return Zone.Move;

            if (ry >= 0.23 && ry <= 0.34)
            {
                if (rx >= 0.31 && rx <= 0.47) return cfg.EnablePinch ? Zone.CheekL : Zone.Head;
                if (rx >= 0.53 && rx <= 0.69) return cfg.EnablePinch ? Zone.CheekR : Zone.Head;
            }
            if (ry <= 0.40 && rx >= 0.12 && rx <= 0.88) return Zone.Head;
            return Zone.Move;
        }

        private Rect CurrentBox()
        {
            Rect r;
            if (currentFrame != null && frameBox.TryGetValue(currentFrame, out r) && r.Width > 0.02 && r.Height > 0.02) return r;
            if (frameBox.TryGetValue("idle", out r)) return r;
            return new Rect(0.1, 0.06, 0.8, 0.93);
        }

        private void OnCharDown(object sender, MouseButtonEventArgs e)
        {
            if (state == St.Walk) SetState(St.Idle, 0);     // 一碰就停下站好
            Point p = e.GetPosition(charImage);
            double nx = p.X / Math.Max(1.0, charImage.ActualWidth);
            double ny = p.Y / Math.Max(1.0, charImage.ActualHeight);
            dragZone = ZoneAt(nx, ny);
            dragStartCursor = CursorDip();
            dragStartWindow = new Point(Left, Top);
            dragTravel = 0;
            gotPet = false;
            gotPinch = false;
            dragging = true;
            pressAt = now;
            charImage.CaptureMouse();
            lastTouch = now;
            lastMove = now;
            Log("down zone=" + dragZone + " nx=" + nx.ToString("0.000") + " ny=" + ny.ToString("0.000") + " act=" + charImage.ActualWidth.ToString("0") + "x" + charImage.ActualHeight.ToString("0") + " win=" + Left.ToString("0") + "," + Top.ToString("0"));

            if (dragZone == Zone.Head && state == St.Crying)
            {
                sootheSeconds = 0;
            }
            e.Handled = true;
        }

        private void OnCharMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            Point cur = CursorDip();
            double dx = cur.X - dragStartCursor.X;
            double dy = cur.Y - dragStartCursor.Y;
            dragTravel = Math.Max(dragTravel, Math.Abs(dx) + Math.Abs(dy));

            if (dragZone == Zone.Move)
            {
                if (AffTier() == 0)
                {
                    // 好感太低，拉不动她；只是死抓着地面
                    if (!resistDragSaid && dragTravel > 10)
                    {
                        resistDragSaid = true;
                        Say("不、不动！(＞﹏＜)", 3.0);
                        SpawnMark("✕", 2);
                    }
                    return;
                }
                Left = dragStartWindow.X + dx;
                Top = dragStartWindow.Y + dy;
                ClampToScreen();
                    return;
            }

            if (dragZone == Zone.Head)
            {
                if (state == St.Crying)
                {
                    return;
                }
                if (cfg.EnablePet && !gotPet && dragTravel > 9)
                {
                    // 摸头的整套业务（好感、云泡、看书恢复、状态、随机撒娇）统一在 PetOnce 里，
                    // 菜单「摸摸头」走的是同一个函数，不会两边规则慢慢走偏。
                    gotPet = PetOnce(false);
                }
                if (gotPet && now >= petHeartAt)
                {
                    if (AffTier() >= 1) SpawnHeart(2);
                    petHeartAt = now.AddMilliseconds(230);
                }
                // 抓着脑袋也能把她挪走：拖得远一点就是“拎起来走”，轻轻挪只是摸头
                if (dragTravel > 26 && AffTier() != 0)
                {
                    Left = dragStartWindow.X + dx;
                    Top = dragStartWindow.Y + dy;
                    ClampToScreen();
                        }
                return;
            }

            if ((dragZone == Zone.CheekL || dragZone == Zone.CheekR) && cfg.EnablePinch)
            {
                if (!gotPinch && dragTravel > 10)
                {
                    gotPinch = true;
                    Log("pinch trigger travel=" + dragTravel.ToString("0.0"));
                    DoPinch(dragZone == Zone.CheekL);
                }
            }
        }

        private void OnCharUp(object sender, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            charImage.ReleaseMouseCapture();

            if (dragZone == Zone.Move)
            {
                if (AffTier() == 0) { resistDragSaid = false; return; }
                cfg.X = Left;
                cfg.Y = Top;
                SaveCfg();
                return;
            }

            if (dragZone == Zone.Head)
            {
                if (gotPet)
                {
                    if (state == St.Pet) SetState(St.Idle, 0);
                }
                else if (dragTravel < 8 && (now - pressAt).TotalSeconds < 0.55)
                {
                    Poke();
                }
                if (dragTravel > 26 && AffTier() != 0)
                {
                    cfg.X = Left;
                    cfg.Y = Top;
                    SaveCfg();
                }
            }
            sootheSeconds = 0;
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            double step = e.Delta > 0 ? 0.05 : -0.05;
            ApplyScale(cfg.Scale + step, true);
            SaveCfg();
            e.Handled = true;
        }

        // 交互后立刻把画面推到位：以前点她一下、换一次状态，要等下一次 Tick（安静档 100ms）才换帧，
        // 现在鼠标抬起这类离散操作直接同步刷一次，视觉延迟从「最多 100ms」降到毫秒级。
        // Tick 内部调用时 inTick=true，直接跳过——那一帧本来就会画。
        private void PushFrameNow()
        {
            if (inTick || !IsVisible || charImage == null) return;
            framePushes++;
            long t0 = DebugOn ? clock.ElapsedTicks : 0;
            try
            {
                now = DateTime.Now;
                UpdateFrame();
                UpdateTransforms();
            }
            catch { }               // 渲染出问题不能反过来影响交互本身
            SyncTimerInterval();
            if (DebugOn)
            {
                double ms = (clock.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency;
                if (ms > 1.0) Log("push render " + ms.ToString("0.00") + "ms");
            }
        }

        private void Tick(object sender, EventArgs e)
        {
            if (degraded) return;       // 降级后定时器已停，这里只是双保险
            MaybeRunMaintenance();       // 即使收进托盘也按 6 小时做一次记忆归档/临时文件清理
            UpdateSocialPing();          // 即使收进托盘也要能冒泡；到点会走托盘气泡
            MaybeRunHolidayGreeting();   // 到了节日，白天给白名单发一句祝福（每个节日每人一次）

            long t0 = clock.ElapsedTicks;

            // 收进托盘 / 被 Win+D 最小化时不推进任何动画：直接返回，CPU 降到 0。
            // （以前这里照样 25fps 跑完整套 UI 计算，只是画不出来，纯浪费）
            long ticksNow = t0;
            if (!IsVisible || WindowState == WindowState.Minimized)
            {
                lastClockTicks = ticksNow;
                return;
            }

            // dt 用高精度计时器算，不用 DateTime.Now：系统时钟只有 ~15.6ms 的粒度，
            // 刷新提到 21.5ms 之后两次 Tick 常常读到同一个时刻（dt=0），会被下面的兜底值 0.033 顶掉，
            // 位置就被多推进一大截——走路会比设定的速度还快 7 成
            inTick = true;
            now = DateTime.Now;
            if (walkTestAt != DateTime.MinValue && now >= walkTestAt)
            {
                walkTestAt = DateTime.MinValue;
                BeginWalkTest();
            }
            if (lastClockTicks > 0)
                dt = (ticksNow - lastClockTicks) / (double)Stopwatch.Frequency;
            lastClockTicks = ticksNow;
            if (dt <= 0.0 || dt > 0.5) dt = 0.033;

            // 每一组都单独 try：粒子算炸了不该让画面不刷新，气泡炸了不该让走路停摆。
            // 某组连续失败 3 次会被熔断 5 秒（直接跳过），累计 30 次则整体降级。
            // 委托在构造时建好一次，避免每帧生成 6 个闭包。
            RunModule("stats", modStats);

            if (timeLimited && now >= stateUntil)
            {
                RunModule("timeout", modTimeout);
            }

            RunModule("logic", modLogic);
            RunModule("render", modRender);
            RunModule("particles", modParticles);
            RunModule("text", modText);
            RunModule("bars", modBars);

            UpdateChatFollow(false);    // 她走一步，对话框跟一步

            SyncTimerInterval();     // 按"这一帧之后还有没有东西在动"决定下一帧的间隔

            // 帧耗时：指数平均（0.05）+ 峰值，用来在"运行状态"里给个直观的数。
            // 前 10 帧包含首帧布局/纹理上传，属于冷启动成本，不计入平均，免得状态里显示 18ms 吓人
            double costMs = (clock.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency;
            if (tickSamples < 10) tickSamples++;
            else
            {
                tickCostMsEma = tickCostMsEma < 0 ? costMs : tickCostMsEma * 0.95 + costMs * 0.05;
                if (costMs > tickCostMsMax) tickCostMsMax = costMs;
            }
            inTick = false;

            // 慢帧留证据：超过 16ms（约一帧 60Hz 的预算）记一条，带状态名，方便事后翻日志找规律。
            // 用 LogThrottled 限流到每 0.5 秒最多一条，避免卡顿时日志自己把磁盘写满。
            if (tickSamples >= 10 && costMs > 16.0)
                LogThrottled("slowtick", "slow tick " + costMs.ToString("0.0") + "ms state=" + state
                    + " frames=" + frames.Count + " particles=" + particlesPeak, 0.5);

            ReportMetrics();
        }

        // 模块执行器：熔断期间直接跳过；失败只记账，不向上抛
        private void RunModule(string name, Action body)
        {
            if (ModuleBlocked(name)) return;
            try
            {
                body();
                ModuleOk(name);
            }
            catch (Exception ex)
            {
                ModuleFail(name, ex);
            }
        }

        // 每个动画模块一个固定委托，构造时建一次，热路径上不再产生闭包
        private Action modStats, modTimeout, modLogic, modRender, modParticles, modText, modBars;

        private void InitModules()
        {
            modStats = delegate
            {
                UpdateStats();
                UpdateAffection();
            };
            modTimeout = delegate
            {
                timeLimited = false;
                OnTimeout();
            };
            modLogic = delegate
            {
                RunPendingAction();     // 素材没就绪时排队的动作，到齐了在这里补上
                RunSitTest();
                UpdateProgress();
                UpdateIdleActs();
                UpdateWalk();
                UpdateSparkle();
                UpdateFullscreen();
                UpdateBlink();
            };
            modRender = delegate
            {
                UpdateFrame();
                UpdateFlip();
                UpdateTransforms();
                if (state == St.Crying && sootheSeconds > 1.4)
                {
                    sootheSeconds = 0;
                    SetState(St.AskHug, 0);
                    Say(Lines.Pick(rnd, Lines.AskHug), 8.0);
                    SetImage("asking_hug");
                    hugButton.Visibility = Visibility.Visible;
                }
            };
            modParticles = delegate
            {
                FaultIfInjected();      // 仅 debug.flag=fault 时才抛
                UpdateParticles();
                if (particles.Count > particlesPeak) particlesPeak = particles.Count;
            };
            modText = delegate
            {
                UpdateBubble();
                UpdateChatter();
            };
            modBars = delegate
            {
                UpdateAffBar();
                UpdateStudyBar();
            };
        }

        private void UpdateStudyBar()
        {
            if (studyBar == null) return;
            bool show = state == St.Study && !selfStudyActive && IsVisible;
            if (show)
            {
                // 暂停时的配色只在切换那一刻换，别每帧 new 一个渐变刷
                if (studyPaused != studyShownPaused)
                {
                    studyShownPaused = studyPaused;
                    studyFill.Background = studyPaused ? StudyFillPause : StudyFillRun;
                }

                double ratio = studyTotal > 0 ? Math.Max(0.0, Math.Min(1.0, studyLeft / studyTotal)) : 0.0;
                double fw = Math.Max(4.0, (AFF_BAR_W - 12.0) * ratio);
                if (studyShownW < 0 || Math.Abs(fw - studyShownW) > 0.4)
                {
                    studyShownW = fw;
                    studyFill.Width = fw;
                    Canvas.SetLeft(studyIcon, 5 + fw - 8);
                    Canvas.SetTop(studyIcon, -1);
                }

                int left = (int)Math.Round(studyLeft);
                if (left != studyShownSec)
                {
                    studyShownSec = left;
                    studyLabel.Text = "看书 " + (left / 60) + ":" + (left % 60).ToString("00");
                }
            }
            FadeCanvas(studyBar, (show && bubbleAlpha <= 0.35) ? 1.0 : 0.0, 6.0);
        }


        private void UpdateAffBar()
        {
            if (affBar == null) return;

            // 宽度、文字、配色只在值真的变了才写。以前三段每帧都赋值，WPF 会认为
            // "进度条变了"并重画整条，25fps 不停歇，是待机时最大的 CPU 开销
            double ratio = Math.Max(0.0, Math.Min(1.0, cfg.Affection / PetLogic.AffMax));
            double fillW = Math.Max(6.0, (AFF_BAR_W - 12.0) * ratio);
            if (affShownW < 0 || Math.Abs(fillW - affShownW) > 0.4)
            {
                affShownW = fillW;
                affFill.Width = fillW;
                Canvas.SetLeft(affKnob, 5 + fillW - 7.5);
                Canvas.SetTop(affKnob, 2);
            }

            int val = (int)Math.Round(cfg.Affection, MidpointRounding.AwayFromZero);
            if (val != affShownVal)
            {
                affShownVal = val;
                affLabel.Text = val.ToString() + " / 200";
            }

            int tier = AffTier();
            if (tier != affShownTier)
            {
                affShownTier = tier;
                if (tier == 0) { affFill.Background = AffFillLow; affHeart.Foreground = AffHeartLow; }
                else if (tier == 1) { affFill.Background = AffFillMid; affHeart.Foreground = AffHeartMid; }
                else { affFill.Background = AffFillHigh; affHeart.Foreground = AffHeartHigh; }
            }

            FadeCanvas(affBar, (DateTime.Now < affBarShowUntil && bubbleAlpha <= 0.35 && IsVisible) ? 1.0 : 0.0, 6.0);
        }

        // 统一透明度缓动：接近目标就一步到位，免得小数点后无穷小的变化逼 WPF 每帧重绘
        private void FadeCanvas(Canvas el, double target, double speed)
        {
            double cur = el.Opacity;
            double diff = target - cur;
            if (Math.Abs(diff) < 0.004)
            {
                if (cur != target) el.Opacity = target;
                return;
            }
            double next = cur + diff * Math.Min(1.0, dt * speed);
            el.Opacity = (Math.Abs(target - next) < 0.01) ? target : next;
        }


        private DateTime hopAt = DateTime.MinValue;

    }
}
