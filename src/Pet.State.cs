// 小小桌宠 · 状态机与数值：动作入口、超时、喂饭/看书/捏脸/抱摸、好感度分档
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
        private void Poke()
        {
            if (IsSitState()) return;      // 坐着的时候不蹦不叫，只管陪坐
            if (selfStudyActive)
            {
                Say("等我把这一页看完嘛。", 2.6);
                return;
            }
            if (state == St.Crying || state == St.AskHug)
            {
                Say(Lines.Pick(rnd, Lines.Soothe), 3.2);
                return;
            }
            Say(Lines.Pick(rnd, Lines.Poke), 2.8);
            AddAffection(0.8);
            Hop();
            SpawnMark("♪", 1);
        }

        // -------------------------------------------------------- 状态机

        private void SetState(St s, double seconds)
        {
            St prev = state;
            if (s != state)
            {
                actionsTotal++;
                Log("state " + state + " -> " + s + (seconds > 0 ? " (" + seconds + "s)" : ""));
            }
            state = s;
            stateStart = now;
            timeLimited = seconds > 0;
            stateUntil = now.AddSeconds(seconds);
            // 卡顿的根子之一：定时器原来固定 40ms，而走路每帧要么 86ms 要么 43ms，
            // 都不是 40 的整数倍，帧与帧的间隔只能凑成 80/120ms 之类，忽长忽短；
            // 窗口位置也跟着 40ms 一跳一跳。走路时把刷新改成 21.5ms（86 和 43 都是它的整数倍），
            // 每帧停留时长精确、位移也细到 1 个 DIP 左右。不走的时候仍是 40ms，不多吃 CPU
            SyncTimerInterval();
            if (s == St.Walk)
            {
                walkPhaseMs = 0;
                walkRampAt = now;
                walkBraking = false;
                walkTurning = false;
            }
            else if (flipT != null)
            {
                // 离开走路时立刻回到正面（别让她在待机里还转一圈）
                flipCur = 1.0;
                flipTarget = 1.0;
                flipT.ScaleX = 1.0;
            }
            if (s == St.Idle)
            {
                hugButton.Visibility = Visibility.Collapsed;
            }
            if (s == St.SitIdle)
            {
                sitBlinkUntil = DateTime.MinValue;
                sitBlinkChained = false;
                nextSitBlink = now.AddSeconds(3.0 + rnd.NextDouble() * 5.0);
            }
            if (s == St.AskHug)
            {
                SetImage("asking_hug");
            }
            // 大动作的帧不常驻：离开走路/抱狐狸就把那组帧还掉（几十 MB），下次开演前再预取
            if (prev == St.Walk && s != St.Walk) ReleaseFrames("walk_");
            if (prev == St.Toy && s != St.Toy) ReleaseFrames("toy_");
            // 坐下动作播完只留一张坐姿常态图，序列帧（几十 MB）还掉；站起来时连常态图一起还
            if (prev == St.SitDown && s != St.SitDown) ReleaseFrames("sit_");
            if (prev == St.SitUp && s != St.SitUp) ReleaseFrames("up_");
            if (prev == St.SitIdle && s != St.SitIdle) ReleaseFrames("sitidle");
            if (IsSitState() != (prev == St.SitDown || prev == St.SitIdle || prev == St.SitUp))
                FitWindowForPose();
            // 交互引起的状态变化立刻反映到画面（Tick 内部调用时 PushFrameNow 会自动跳过）
            PushFrameNow();
        }

        private void OnTimeout()
        {
            switch (state)
            {
                case St.PinchL:
                case St.PinchR:
                    if (pinchCount >= 4)
                    {
                        SetState(St.Crying, 0);
                        Say(Lines.Pick(rnd, Lines.Cry), 6.0);
                        SpawnMark("！", 2);
                    }
                    else
                    {
                        St lv = pinchCount == 1 ? St.Annoyed1 : (pinchCount == 2 ? St.Annoyed2 : St.Annoyed3);
                        SetState(lv, 2.8);
                    }
                    break;
                case St.Annoyed1:
                case St.Annoyed2:
                case St.Annoyed3:
                    SetState(St.Idle, 0);
                    break;
                case St.FeedBase:
                    SetImage("feeding_ready");
                    SetState(St.FeedReady, 2.0);
                    break;
                case St.FeedReady:
                    chewLeft = 6;
                    chewTimer = 0.3;
                    SetState(St.Chew, 0);
                    break;
                case St.Hug:
                    SetState(St.Idle, 0);
                    Say(Lines.Pick(rnd, Lines.HugDone), 4.0);
                    SpawnHeart(4);
                    break;
                case St.Pet:
                    SetState(St.Idle, 0);
                    break;
                case St.Toy:
                    SetState(St.Idle, 0);
                    ScheduleToy(150, 260);
                    break;
                case St.Walk:
                    SetState(St.Idle, 0);
                    Log("walk end left=" + Left.ToString("0"));
                    ScheduleWalk(40, 90);
                    break;
                case St.SitDown:
                    SetState(St.SitIdle, 0);          // 坐定：不再计时，也不许自动走动
                    Log("sit done");
                    break;
                case St.SitUp:
                    SetState(St.Idle, 0);
                    ScheduleWalk(45, 95);             // 站起来后重新排自动走路/抱狐狸
                    ScheduleToy(160, 300);
                    Log("stand done");
                    break;
            }
        }

        private void DoPinch(bool left)
        {
            if (IsSitState()) return;
            if (now < pinchCooldown) return;
            if (state == St.Crying || state == St.AskHug) return;
            if (selfStudyActive)
            {
                Say("别捏，我在看书呢。", 2.6);
                SpawnMark("✕", 1);
                return;
            }
            pinchCooldown = now.AddSeconds(1.0);
            pinchCount++;
            lastPinch = now;
            Log("DoPinch left=" + left + " count=" + pinchCount);
            AddAffection(-4.0);
            SetState(left ? St.PinchL : St.PinchR, 0.55);
            SpawnMark("✕", 1);
            if (pinchCount == 1) Say(Lines.Pick(rnd, Lines.Pinch1), 3.4);
            else if (pinchCount == 2) Say(Lines.Pick(rnd, Lines.Pinch2), 3.4);
            else if (pinchCount == 3) Say(Lines.Pick(rnd, Lines.Pinch3), 3.6);
            else Say("……真的哭了。", 3.0);
        }

        private void DoHug()
        {
            if (IsSitState()) return;
            if (state == St.Hug) return;
            if (selfStudyActive)
            {
                Say("等我看完这页再抱。", 2.8);
                return;
            }
            if (AffTier() == 0)
            {
                Say("才、才不给你抱。", 3.0);
                SpawnMark("✕", 2);
                return;
            }
            pinchCount = 0;
            SetState(St.Hug, 6.5);
            AddAffection(10.0);            // 抱一抱 +10
            lastTouch = now;
            Say("抱抱——", 2.0);
            SpawnHeart(6);
            SpawnCloudRing(13, 0.95);
            SetImage("hugging");
        }

        // 摸头这一整套业务只在这里实现一次：鼠标摸头（Pet.cs OnCharMove）和菜单「摸摸头」（Pet.Ui.cs）都调它。
        // 返回 false 表示这次没摸成（正在吃饭 / 正在哭）。
        private bool PetOnce(bool fromMenu)
        {
            if (IsSitState()) return false;
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return false;
            if (state == St.Crying) return false;               // 哭的时候得先抱一抱
            if (selfStudyActive)
            {
                AddAffection(5.0);
                SpawnCloudRing(12, 0.8);
                Say("轻一点，我正看到这儿呢。", 2.8);
                return true;
            }
            AddAffection(5.0);                                  // 摸一次头 +5
            SpawnCloudRing(12, 0.8);                            // 被摸时身边浮起一圈云泡
            if (studyWaitingPet)
            {
                studyWaitingPet = false;
                StartStudy(cfg.StudyMinutes);                   // 看书暂停后摸头 = 她接着看
                return true;
            }
            SetState(St.Pet, fromMenu ? 2.6 : 0);
            if (fromMenu) SpawnHeart(4);
            if (fromMenu || rnd.Next(3) == 0) Say(Lines.Pick(rnd, Lines.Pet), fromMenu ? 3.6 : 3.5);
            return true;
        }

        private void Feed()
        {
            if (IsSitState()) return;
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (state == St.Crying || state == St.AskHug)
            {
                Say(Lines.Pick(rnd, Lines.NoFeed), 3.5);
                return;
            }
            if (selfStudyActive)
            {
                Say("等我看完这页再吃。", 2.8);
                return;
            }
            // 顺序很关键：先判断"她到底吃不吃"，确认要吃才允许暂停看书计时。
            // 以前是先暂停再判断，好感度低时在看书期间点喂饭，会把计时永久冻住。
            if (AffTier() == 0)
            {
                Say("不吃。拿走。", 3.0);
                SpawnMark("✕", 2);
                return;
            }
            if (state == St.Study) studyPaused = true;
            pinchCount = 0;
            SetState(St.FeedBase, 1.5);
            SetImage("feeding_base");
            Say(Lines.Pick(rnd, Lines.Feed), 3.0);
        }

        private void FinishFeed()
        {
            hungerBase = PetLogic.HungerAfterMeal(HungerNow());   // 一顿饭抵掉 45 点，重新起算
            lastFeed = now;
            AddAffection(5.0);            // 喂一顿 +5
            lastTouch = now;
            Say(Lines.Pick(rnd, Lines.FeedDone), 4.0);
            SpawnHeart(3);
            if (studyPaused)
            {
                studyPaused = false;
                SetState(St.Study, 0);
            }
            else
            {
                SetState(St.Idle, 0);
            }
        }

        private void StartStudy(int minutes)
        {
            if (IsSitState()) return;
            if (state == St.FeedBase || state == St.FeedReady || state == St.Chew) return;
            if (selfStudyActive)
            {
                Say("已经在看书啦。", 2.4);
                return;
            }
            if (AffTier() == 0)
            {
                Say("不看书。今天不看书。", 3.0);
                return;
            }
            // 以前存进配置的是夹取后的值，算总时长却用原始 minutes，两边可能对不上（传 0 会当场结束）
            int m = PetLogic.ClampStudyMinutes(minutes);
            cfg.StudyMinutes = m;
            SaveCfg();
            lastTouch = now;
            studyTotal = m * 60.0;
            studyLeft = studyTotal;
            studyWaitingPet = false;
            studyPaused = false;
            onceStudyTip = true;
            pinchCount = 0;
            SetState(St.Study, 0);
            SetImage("study");
            Say(Lines.Pick(rnd, Lines.Study), 4.0);
            SpawnMark("✎", 1);
        }

        private void StopStudy()
        {
            if (state != St.Study) return;
            if (selfStudyActive)
            {
                Say("这页还没看完呢。", 2.4);
                return;
            }
            studyWaitingPet = true;
            SetState(St.Idle, 0);
            Say("好，休息一下。", 3.0);
        }

        // 自学习开始：切到已有的看书姿态；不设时长、不占互动看书的计时和进度条。
        private void StartSelfStudy()
        {
            if (selfStudyActive) return;
            now = DateTime.Now;
            selfStudyActive = true;
            if (state == St.Study)
            {
                selfStudyKeepManual = true;
                lastTouch = now;
                Log("selfupdate study keep");
                return;
            }
            selfStudyKeepManual = false;
            studyPaused = false;
            studyWaitingPet = false;
            onceStudyTip = false;
            pinchCount = 0;
            lastTouch = now;
            SetState(St.Study, 0);
            SetImage("study");
            if (hugButton != null) hugButton.Visibility = Visibility.Collapsed;
            SpawnMark("✎", 1);
            Log("selfupdate study begin");
        }

        // 自学习完成或中断：恢复常态，顺手把自动走路/抱狐狸往后排，别刚抬头就冲出去。
        private void EndSelfStudy()
        {
            if (!selfStudyActive) return;
            now = DateTime.Now;
            selfStudyActive = false;
            bool keepManual = selfStudyKeepManual;
            selfStudyKeepManual = false;
            if (!keepManual && state == St.Study)
            {
                SetState(St.Idle, 0);
                ScheduleWalk(35, 75);
                ScheduleToy(120, 220);
                nextChatter = now.AddSeconds(20 + rnd.NextDouble() * 20);
                Log("selfupdate study end");
            }
            else
            {
                Log("selfupdate study end state=" + state + " keep=" + keepManual);
            }
        }

        private void FinishStudy()
        {
            studyWaitingPet = true;
            SetState(St.Idle, 0);
            AddAffection(studyTotal / 300.0);    // 每陪看书 5 分钟 +1
            lastTouch = now;
            Say(Lines.Pick(rnd, Lines.StudyDone), 5.5);
            SpawnHeart(2);
        }

        // -------------------------------------------------------- 每帧

        // 定时器频率按"现在有没有事要动"来定，而不是一直 25fps：
        //   走路 20.83ms（每帧 41.67ms 拆两刷，位置细到 1 DIP）
        //   有粒子/气泡/条在淡入淡出 40ms
        //   完全静止（待机、没粒子、气泡收起）100ms —— 这一档占了绝大部分时间
        //   收进托盘 500ms（Tick 里还会直接 return，等于只剩心跳）
        private void SyncTimerInterval()
        {
            if (timer == null) return;
            TimeSpan want;
            if (!IsVisible || WindowState == WindowState.Minimized) want = TimeSpan.FromMilliseconds(500);
            else if (state == St.Walk || state == St.SitDown || state == St.SitUp) want = TimeSpan.FromMilliseconds(20.83);
            else if (IsCalm()) want = TimeSpan.FromMilliseconds(state == St.SitIdle ? 60 : 100);
            else want = TimeSpan.FromMilliseconds(40);
            if (timer.Interval != want) timer.Interval = want;
        }

        // 真的没什么在动：这时不需要 25fps，眨眼延迟 60ms 也看不出来
        private bool IsCalm()
        {
            if ((state != St.Idle && state != St.SitIdle) || dragging) return false;
            if (particles.Count > 0) return false;
            if (bubbleAlpha > 0.004 || hugButton.Opacity > 0.004) return false;
            if (affBar != null && affBar.Opacity > 0.005) return false;   // 好感条默认藏着，露出来时别降帧
            if (studyBar != null && studyBar.Opacity > 0.005) return false;
            return true;
        }

        // 以前每帧都在累加饥饿、衰减情绪，其实这两件事都不是每帧需要的：
        //   hunger 改成按时间戳求值（HungerNow，只在挑台词这种真要用的地方算）；
        //   mood 全仓只写不读，是彻底的死状态，已删除。
        // 于是这里只剩"手贱计数"的衰减，一次比较。
        private void UpdateStats()
        {
            if (now - lastPinch > TimeSpan.FromSeconds(26)) pinchCount = 0;
        }

        // 饥饿模型（宽限期 / 每秒涨幅 / 一顿饭抵多少）在 PetLogic，单元测试覆盖了边界值
        private double HungerNow()
        {
            return PetLogic.HungerAt(now, lastFeed, hungerBase);
        }

        private void UpdateProgress()
        {
            if (state == St.Study && !selfStudyActive && !studyPaused)
            {
                studyLeft -= dt;
                if (studyLeft <= 0)
                {
                    studyLeft = 0;
                    FinishStudy();
                }
            }

            if (state == St.Chew)
            {
                chewTimer -= dt;
                if (now >= nextSteam)
                {
                    nextSteam = now.AddSeconds(0.5);
                    SpawnSteam(1 + rnd.Next(2));
                }
                if (chewTimer <= 0)
                {
                    chewTimer = 0.34;
                    chewLeft--;
                    if (chewLeft <= 0) FinishFeed();
                }
            }

            if (dragging && dragZone == Zone.Head && state == St.Crying)
            {
                sootheSeconds += dt;
            }
        }

        private void UpdateBlink()
        {
            if (state == St.SitIdle) { UpdateSitBlink(); return; }
            if (state != St.Idle) return;

            // 排查用（同目录有 debug.flag 时）：眨眼拉长到 650ms、0.8 秒一循环，方便截图核对
            if (DebugOn)
            {
                blinkUntil = now.AddMilliseconds(650);
                nextBlink = now.AddSeconds(0.8);
                return;
            }

            // 眨眼：3.5~8.5 秒一次，闭眼 120ms；大约三成机会紧接着再眨一下（连眨两下更自然，
            // 但只允许连两下，不然会一路眨下去）
            if (now >= nextBlink)
            {
                blinkUntil = now.AddMilliseconds(120);
                Log("blink");
                if (rnd.NextDouble() < 0.28 && !blinkChained)
                {
                    blinkChained = true;
                    nextBlink = now.AddSeconds(0.19 + rnd.NextDouble() * 0.06);
                }
                else
                {
                    blinkChained = false;
                    nextBlink = now.AddSeconds(3.5 + rnd.NextDouble() * 5.0);
                }
            }

            // 眯眼笑：隔二三十秒弯一下眼睛
            if (now >= nextSmile)
            {
                smileUntil = now.AddSeconds(1.6);
                Log("smile");
                nextSmile = now.AddSeconds(22 + rnd.NextDouble() * 40);
            }
        }

        private void UpdateSitBlink()
        {
            if (DebugOn)
            {
                sitBlinkUntil = now.AddMilliseconds(650);
                nextSitBlink = now.AddSeconds(0.8);
                return;
            }
            if (now >= nextSitBlink)
            {
                sitBlinkUntil = now.AddMilliseconds(130);
                Log("sit blink");
                if (rnd.NextDouble() < 0.28 && !sitBlinkChained)
                {
                    sitBlinkChained = true;
                    nextSitBlink = now.AddSeconds(0.2 + rnd.NextDouble() * 0.06);
                }
                else
                {
                    sitBlinkChained = false;
                    nextSitBlink = now.AddSeconds(4.0 + rnd.NextDouble() * 5.5);
                }
            }
        }

        // 好感度分档在一帧里会被问四五次（画面选帧、动作门槛、进度条配色），
        // 每次都要比较两遍浮点；这里缓存一次，好感度真正变化时再失效。
        private int affTierCache = -1;

        private int AffTier()
        {
            if (affTierCache < 0)
            {
                affTierCache = PetLogic.TierOf(cfg.Affection);
            }
            return affTierCache;
        }

        private void AddAffection(double d)
        {
            int before = AffTier();
            cfg.Affection = Math.Max(0.0, Math.Min(PetLogic.AffMax, cfg.Affection + d));
            affTierCache = -1;                     // 缓存在这里失效，下一句 AffTier() 重新算
            int after = AffTier();
            if (before != after)
            {
                Log("affection tier " + before + " -> " + after + " (" + cfg.Affection.ToString("0") + ")");
                OnTierChanged(before, after);
            }
        }

        private void OnTierChanged(int before, int after)
        {
            SaveCfg();
            if (after == 0)
            {
                SetState(St.Idle, 0);
                resistDragSaid = false;
                resistShowUntil = DateTime.MinValue;
                GoCorner(true);
                Say("哼，不跟你玩了。", 4.0);
                SpawnMark("✕", 2);
            }
            else if (after == 1)
            {
                SetState(St.Idle, 0);
                Say("……勉强理你一下。", 4.0);
            }
            else
            {
                SetState(St.Idle, 0);
                Say("好啦好啦，最喜欢你了 (〃ω〃)", 4.0);
                SpawnHeart(5);
            }
        }

        private void UpdateAffection()
        {
            // 正在对话就是在陪她，不算冷落：不扣好感，也不突然抱怨
            if (IsChatOpen()) { lastTouch = now; return; }

            // 三十分钟没人理：好感 -1，并小声抱怨一句
            if (now - lastTouch > TimeSpan.FromMinutes(30))
            {
                lastTouch = now;
                int before = AffTier();
                AddAffection(-1.0);
                if (before == AffTier() && state == St.Idle)
                {
                    Say(Lines.Pick(rnd, Lines.Neglect), 6.0);
                    Log("neglect -1 -> " + cfg.Affection.ToString("0.#"));
                }
            }

            if (AffTier() == 0)
            {
                KeepCorner();
                return;
            }

            // 小心翼翼期：偶尔突然摆出扣盆抗议的样子
            if (AffTier() == 1)
            {
                if (now >= nextResistShow && state == St.Idle && !dragging)
                {
                    resistShowUntil = now.AddSeconds(2.6);
                    nextResistShow = now.AddSeconds(45 + rnd.NextDouble() * 70);
                    Log("resist show");
                }
            }
        }

        private bool CanIdleAct()
        {
            if (AffTier() < 1) return false;
            if (state != St.Idle) return false;
            if (dragging) return false;
            if (IsChatOpen()) return false;
            if (autoDouyinBusy) return false;
            if (chatBusy || memoryBusy || personaBusy) return false;
            return true;
        }

        private double AffChatterScale()
        {
            int tier = AffTier();
            if (tier == 0) return 1.5;      // 闹脾气，话少
            if (tier == 1) return 1.1;
            return 0.65;                    // 好感满档也不吵，只是稍微多一点
        }

    }
}
