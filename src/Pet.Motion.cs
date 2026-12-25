// 小小桌宠 · 运动与位移：走路、抱狐狸、转身、变换、全屏让位、角落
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
        private void ApplyFlip(bool flip)
        {
            if (flipT == null)
            {
                flipT = new ScaleTransform(1, 1);
                charImage.RenderTransformOrigin = new Point(0.5, 0.5);
                charImage.RenderTransform = flipT;
            }
            // 只是设定目标：真正的镜像由 UpdateFlip 在 0.16 秒里把 ScaleX 从 1 走到 -1，
            // 中间会经过 0（侧面对着你），看着就是"转身"，不再是瞬间翻面
            flipTarget = flip ? -1.0 : 1.0;
        }

        private void UpdateFlip()
        {
            if (flipT == null) return;
            double step = dt / 0.16;
            if (flipCur < flipTarget) flipCur = Math.Min(flipTarget, flipCur + step);
            else if (flipCur > flipTarget) flipCur = Math.Max(flipTarget, flipCur - step);
            // 转身时给一点"挤压"：越过 0 附近稍微变窄，像真的转了个身
            double squash = 1.0 - 0.18 * Math.Max(0.0, 1.0 - Math.Abs(flipCur) * 1.6);
            flipT.ScaleX = flipCur * squash;
        }

        // 开步的瞬间直接到位：站着是正面、走路要侧身，这一步是换整套图，不需要再转一圈
        private void SnapFlip()
        {
            flipCur = flipTarget;
            if (flipT != null) flipT.ScaleX = flipCur;
        }

        // -------------------------------------------------------- 好感度
        // 0~49 抗拒期：扣着盆抱臂、赖在右下角、拉不动；50~100 小心翼翼；101~200 全解锁

        // 右下角：她贴到屏幕右下边缘蹲守
        private Point CornerPos()
        {
            Rect wa = SystemParameters.WorkArea;
            double l = wa.Right - charW * 0.5 - Width * 0.5 - 8;
            double t = wa.Bottom - Height;
            if (double.IsNaN(l)) l = wa.Right - Width;
            return new Point(l, t);
        }

        private void GoCorner(bool animate)
        {
            Point p = CornerPos();
            Left = p.X;
            Top = p.Y;
            ClampToScreen();
        }

        private void KeepCorner()
        {
            Point p = CornerPos();
            if (Math.Abs(Left - p.X) > 8 || Math.Abs(Top - p.Y) > 8) GoCorner(true);
        }

        private void ScheduleToy(double a, double b)
        {
            nextToy = now.AddSeconds(a + rnd.NextDouble() * (b - a));
        }

        private void StartToy()
        {
            if (!CanIdleAct()) return;
            ReadyThen(ToyFrames, "我这就去抱小狐狸…", delegate
            {
                if (IsChatOpen()) return;
                BeginToy();
                if (rnd.Next(2) == 0) Say("抱着小狐狸，就不无聊了。", 3.2);
                Log("toy");
            });
        }

        private void StartToy2()
        {
            if (dragging || IsSitState()) return;
            if (selfStudyActive)
            {
                Say("等我看完这页嘛。", 2.4);
                return;
            }
            ReadyThen(ToyFrames, "我这就去抱小狐狸…", delegate
            {
                BeginToy();
                Say("抱着小狐狸，就不无聊了。", 3.2);
                Log("toy menu");
            });
        }

        // 两个入口只差"前置条件"和"说不说话"，公共的三步收在这里
        private void BeginToy()
        {
            SetState(St.Toy, 9.5);
            lastMove = now;
            SpawnSparkle(2);
        }

        // -------------------------------------------------------- 坐下 / 站起

        private void ToggleSit()
        {
            if (state == St.SitIdle) StandUpFromMenu();
            else SitFromMenu();
        }

        private void SitFromMenu()
        {
            if (dragging) return;
            if (IsSitState()) return;
            if (selfStudyActive)
            {
                Say("等我看完这页再坐。", 2.6);
                return;
            }
            if (state == St.Study) StopStudy();
            // 走路、抱狐狸、摸头这类可以立刻打断的动作，先收回站立再坐；
            // 吃饭/嚼东西有碗和计时，等它吃完这口再坐。
            if (state == St.Walk || state == St.Toy || state == St.Pet || state == St.Hug)
                SetState(St.Idle, 0);
            if (state != St.Idle)
            {
                // 正在摸头/喂饭之类的小动作：等它自己结束，先不硬切
                Say("等我一下下…", 2.0);
                return;
            }
            ReadyThen(SitReadyGroup, "我坐一下…", delegate { BeginSit(); });
        }

        private void BeginSit()
        {
            SetState(St.SitDown, SitDownFrames.Length * SIT_FRAME_MS / 1000.0);
            Log("sit begin frames=" + SitDownFrames.Length);
        }

        private void StandUpFromMenu()
        {
            if (dragging) return;
            if (state != St.SitIdle) return;
            ReadyThen(SitUpFrames, "起——", delegate { BeginStandUp(); });
        }

        private void BeginStandUp()
        {
            SetState(St.SitUp, SitUpFrames.Length * SIT_FRAME_MS / 1000.0);
            Log("stand begin frames=" + SitUpFrames.Length);
        }

        // -------------------------------------------------------- 自动左右走

        private void ScheduleWalk(double a, double b)
        {
            nextWalk = now.AddSeconds(a + rnd.NextDouble() * (b - a));
        }

        private void StartWalk()
        {
            if (!CanIdleAct()) return;
            ReadyThen(WalkFrames, "等我穿好鞋…", delegate
            {
                if (IsChatOpen()) return;
                BeginWalk(5.0 + rnd.NextDouble() * 4.0, rnd.Next(3) == 0);   // 走 5~9 秒
            });
        }

        private void StartWalkFromMenu()
        {
            if (dragging || IsSitState()) return;
            if (state != St.Idle) return;
            ReadyThen(WalkFrames, "等我穿好鞋…", delegate { BeginWalk(8.0, false); });
        }

        // 仅 debug.flag=walktest 时用：把窗口摆到左/右边缘再朝那一侧开走，验证"刹停—转身—再走"
        private void BeginWalkTest()
        {
            Rect wa = SystemParameters.WorkArea;
            double bw = charW * WALK_ZOOM;
            double minL, maxL;
            PetLogic.WalkLimits(wa.Left, wa.Right, Width, bw, out minL, out maxL);
            Left = walkTestDir > 0 ? maxL - 70 : minL + 70;    // 70 DIP ≈ 1.5 秒的步程，看得清刹车
            Top = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
            Log("walktest dir=" + walkTestDir + " left=" + Left.ToString("0") + " bounds=" + minL.ToString("0") + ".." + maxL.ToString("0"));
            ReadyThen(WalkFrames, "等我穿好鞋…", delegate { BeginWalk(6.0, false); });
        }

        // 真正开走：自动/菜单两个入口只差时长与说不说话
        private void BeginWalk(double seconds, bool speak)
        {
            walkDir = walkTestDir != 0 ? walkTestDir : (rnd.Next(2) == 0 ? -1 : 1);
            walkPos = Left;                                   // 每次开走都以窗口当前位置为起点
            SetState(St.Walk, seconds);                        // 走到边上自己掉头
            lastMove = now;
            ApplyFlip(walkDir > 0);
            SnapFlip();
            if (speak) Say("走两步～坐得腿都麻了。", 3.2);
            Log("walk dir=" + walkDir);
        }

        private void UpdateWalk()
        {
            if (state != St.Walk) return;
            if (dragging) { SetState(St.Idle, 0); return; }

            Rect wa = SystemParameters.WorkArea;
            // 走路帧放大了 11%，边界按放大后的身体外沿算；窗口两侧的透明留白不算"撞墙"
            double bodyW = charW * WALK_ZOOM;
            double minLeft, maxLeft;
            PetLogic.WalkLimits(wa.Left, wa.Right, Width, bodyW, out minLeft, out maxLeft);

            // 第一步：正在转身。位置和步频都锁住，只让 UpdateFlip 把身子从一侧慢慢转到另一侧，
            // 加一点下蹲（UpdateTransforms 里），看着是"站定—转身—再迈步"，不是边滑边翻面
            if (walkTurning)
            {
                Left = walkPos;
                if (now >= walkTurnDoneAt)
                {
                    walkTurning = false;
                    walkRampAt = now;         // 新方向重新从 0 起步
                    walkPhaseMs = 0.0;        // 从"双脚并拢"的第一帧迈出去，接得上
                    Log("walk turn done dir=" + walkDir + " left=" + walkPos.ToString("0"));
                }
                return;
            }

            // 0.2 身位/秒：慢悠悠地挪。这个速度正好和 27 帧×41.67ms 的步频对得上
            // （一圈 1.125 秒走 0.225 个身位，和素材里支撑脚的位移实测一致），脚底不会打滑
            double speed = charSize * 0.20;

            // 速度系数 f：起步 0.35 秒从 0 缓到 1；收尾（还剩不到 0.4 秒）再缓回 0；
            // 快到边缘时单独走"刹车曲线"，在刹停的那一刻正好贴上边界。
            // 帧相位和位移用同一个 f 推进，迈一步的距离随速度一起缩，减速时脚也不打滑
            double tIn = Math.Min(1.0, (now - walkRampAt).TotalSeconds / 0.35);
            double fIn = tIn * tIn * (3.0 - 2.0 * tIn);
            double remS = (stateUntil - now).TotalSeconds;
            double tOut = Math.Min(1.0, Math.Max(0.0, remS) / 0.40);
            double fOut = tOut * tOut * (3.0 - 2.0 * tOut);

            // 离身体外沿还有多远（右走看右边、左走看左边）
            double dist = walkDir > 0 ? (maxLeft - walkPos) : (walkPos - minLeft);
            if (!walkBraking && dist <= PetLogic.WalkBrakeDistance(speed, PetLogic.WalkBrakeSeconds))
            {
                walkBraking = true;
                walkBrakeAt = now;
                Log("walk brake dist=" + dist.ToString("0.0") + " dir=" + walkDir);
            }
            double fBrake = walkBraking
                ? PetLogic.BrakeFactor((now - walkBrakeAt).TotalSeconds / PetLogic.WalkBrakeSeconds)
                : 1.0;
            double f = fIn * fOut * fBrake * Math.Abs(flipCur);

            // 位置在程序里自己累加（walkPos），不读回窗口的 Left。
            // Window.Left 会被窗口实际位置（整像素）同步回去，慢速下每跳只走 1.3 个 DIP，
            // 取整会吃掉零头：走一会儿就比该走的速度慢一截，而且位移是一格一格蹦的
            walkPos += walkDir * speed * f * dt;
            walkPhaseMs += dt * 1000.0 * f;

            double distAfter = walkDir > 0 ? (maxLeft - walkPos) : (walkPos - minLeft);
            if (distAfter <= 0.8 || (walkBraking && fBrake <= 0.02))
            {
                // 贴边了：夹回边界，停在这里开始转身
                walkPos = walkDir > 0 ? Math.Min(walkPos, maxLeft) : Math.Max(walkPos, minLeft);
                BeginTurn();
            }

            Left = walkPos;
            if (DebugOn && now >= walkLogAt)
            {
                // 只有开了调试才拼字符串：以前每 0.5 秒都要 ToString 三次再丢掉
                walkLogAt = now.AddMilliseconds(500);
                Log("walk left=" + Left.ToString("0") + " dir=" + walkDir + " f=" + f.ToString("0.00"));
            }
        }

        // 到边、刹停、原地掉头：方向立刻换（UpdateFrame 会据此把镜像动画从这一侧转到另一侧），
        // 但接下来 WalkTurnSeconds 里位置不动、步频不走，等身子转正了才迈第一步
        private void BeginTurn()
        {
            walkTurning = true;
            walkBraking = false;
            walkDir = -walkDir;
            walkPhaseMs = 0.0;
            walkTurnDoneAt = now.AddSeconds(PetLogic.WalkTurnSeconds);
            ApplyFlip(walkDir > 0);
            Log("walk turn dir=" + walkDir + " left=" + walkPos.ToString("0"));
        }

        private void UpdateIdleActs()
        {
            if (IsChatOpen()) return;   // 聊天时她留在原地，不自动走、不去抱狐狸
            if (!CanIdleAct()) return;
            // 快到点才预取：惰性帧不进启动包，也不一直常驻；预取是后台线程，UI 不卡
            if ((nextWalk - now).TotalSeconds < 4) PrefetchFrames(WalkFrames, null);
            if ((nextToy - now).TotalSeconds < 4) PrefetchFrames(ToyFrames, null);
            if (now >= nextToy)
            {
                StartToy();
                ScheduleToy(160, 300);
            }
            else if (now >= nextWalk)
            {
                StartWalk();
                ScheduleWalk(45, 95);
            }
        }

        private IntPtr Handle()
        {
            // 句柄不会变，缓存一次就够：之前全屏检测每 0.7 秒都 new 一个 WindowInteropHelper
            if (hwndCache == IntPtr.Zero)
                hwndCache = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            return hwndCache;
        }

        // -------------------------------------------------------- 全屏让位

        private void UpdateFullscreen()
        {
            if (walkTestDir != 0) return;   // 仅 walktest：别让全屏让位把自测窗口藏到后面
            if (now < nextFsCheck) return;
            nextFsCheck = now.AddSeconds(0.7);
            if (!IsVisible) return;

            bool full = Desk.IsForegroundFullscreen(Handle());
            if (full) { fsFull++; fsFree = 0; }
            else { fsFree++; fsFull = 0; }

            if (!yielded && fsFull >= 2 && cfg.TopMost)
            {
                // 别的软件全屏了：取消置顶，并把自己压到那个窗口下面
                yielded = true;
                Topmost = false;
                IntPtr fg = Desk.GetForegroundWindow();
                Desk.SetWindowPos(Handle(), fg, 0, 0, 0, 0,
                    Desk.SWP_NOMOVE | Desk.SWP_NOSIZE | Desk.SWP_NOACTIVATE);
                Log("fullscreen: yield");
            }
            else if (yielded && fsFree >= 3)
            {
                yielded = false;
                Topmost = cfg.TopMost;
                Desk.SetWindowPos(Handle(), Desk.HWND_TOPMOST, 0, 0, 0, 0,
                    Desk.SWP_NOMOVE | Desk.SWP_NOSIZE | Desk.SWP_NOACTIVATE);
                Log("fullscreen: back");
            }
        }

        // -------------------------------------------------------- 久坐久躺

        private void Hop()
        {
            hopAt = now;
        }

        private void UpdateTransforms()
        {
            double t = (now - startedAt).TotalSeconds;
            // 呼吸动作已删除：常态不再有胸口起伏、也不再有随呼吸的微缩放与上下浮动，站着就是站着
            double sway = Math.Sin(t * 1.15);
            int tier = AffTier();          // 一帧只算一次（原来是每处都调一遍）

            double bob = 0.0;
            double rot = 0.0;
            double sx = 1.0;
            double sy = 1.0;

            if (state == St.Idle)
            {
                if (tier == 0 && !dragging)
                {
                    // 顶着盆，站着一拱一拱地闹别扭
                    rot = Math.Sin(t * 1.1) * 2.4;
                    bob = sway * 0.6;
                }
            }

            switch (state)
            {
                case St.Pet:
                    if (tier == 0 && dragging)
                    {
                        // 死抓着地面，被拽得直晃
                        rot = Math.Sin(t * 13.0) * 2.0;
                        bob = Math.Sin(t * 11.0) * 1.0;
                        break;
                    }
                    bob = Math.Sin(t * 7.0) * 1.4 + 1.0;
                    rot += Math.Sin(t * 5.0) * 0.9;
                    break;
                case St.PinchL:
                    rot = -3.2 + Math.Sin(t * 26.0) * 1.6;
                    break;
                case St.PinchR:
                    rot = 3.2 + Math.Sin(t * 26.0) * 1.6;
                    break;
                case St.Annoyed1:
                case St.Annoyed2:
                case St.Annoyed3:
                    bob = Math.Abs(Math.Sin(t * 8.0)) * -1.2;
                    rot += Math.Sin(t * 12.0) * 0.5;
                    break;
                case St.Crying:
                    rot = Math.Sin(t * 15.0) * 0.9;
                    bob = Math.Sin(t * 9.0) * 0.9;
                    break;
                case St.AskHug:
                    bob = sway * 1.4 - 1.0;
                    break;
                case St.Hug:
                    bob = sway * 1.2 - 1.6;
                    break;
                case St.Chew:
                    // 咀嚼只做轻微的上下点头，整只不再额外放大——喂饭三个阶段都和待机同一尺寸
                    bob = Math.Abs(Math.Sin(t * 9.5)) * -1.0;
                    break;
                case St.FeedBase:
                case St.FeedReady:
                    // 原来这里把整只放大 1.13（"镜头推近"），导致端碗时比她本人大一圈；
                    // 现在取消，喂饭帧和 idle 是同一张画布、同一个人，尺寸完全对齐
                    bob = sway * 0.6 - 0.6;
                    break;
                case St.Toy:
                    // 抱着小狐狸，慢慢左右晃着哄它
                    bob = sway * 1.4 - 1.0;
                    rot = Math.Sin(t * 1.5) * 2.2;
                    break;
                case St.Study:
                    bob = sway * 1.2;
                    break;
                case St.Walk:
                    if (walkTurning)
                    {
                        // 转身时轻轻沉一下腰，像真的踩住了地面借力
                        double p = 1.0 - Math.Max(0.0, (walkTurnDoneAt - now).TotalSeconds) / PetLogic.WalkTurnSeconds;
                        bob = -1.6 * Math.Sin(Math.PI * Math.Min(1.0, Math.Max(0.0, p)));
                    }
                    break;
            }

            // 轻轻跳一下
            double hop = 0;
            if ((now - hopAt).TotalSeconds < 0.5)
            {
                double p = (now - hopAt).TotalSeconds / 0.5;
                hop = -Math.Sin(p * Math.PI) * 5.0;
            }

            // 只在值真的变了才写：待机（全解锁档）这一帧的 bob/rot 恒为 0，
            // 以前每 40ms 都往 Transform 里写一次同样的数，现在写完一次就静止
            double ty = bob + hop;
            if (double.IsNaN(lastTy) || Math.Abs(ty - lastTy) > 0.01)
            {
                lastTy = ty;
                translateT.X = 0.0;
                translateT.Y = ty;
            }
            if (double.IsNaN(lastRot) || Math.Abs(rot - lastRot) > 0.02)
            {
                lastRot = rot;
                rotateT.Angle = rot;
            }
            if (scaleT.ScaleX != sx) scaleT.ScaleX = sx;
            if (scaleT.ScaleY != sy) scaleT.ScaleY = sy;

            // 呼吸动作已删除：不再做胸口缩放，整只也不再有呼吸带来的微缩放/上下浮动
        }

        // -------------------------------------------------------- 粒子

    }
}
