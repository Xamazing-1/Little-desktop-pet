// 小小桌宠 · 桌面宠物主程序
// 素材与动作来自 Wallpaper Engine 工程 3820189840 的图鲸鲸立绘。
// 编译：见 src\build.bat（.NET Framework 4.8 + csc，无需安装任何运行时之外的依赖）

// 配置读写：settings.ini 的解析与落盘。
// 刻意不引用任何 WPF 命名空间——src\tests 的测试项目只编译 Settings.cs + Logic.cs + Lines.cs，
// 没有 /r WPF 也能过；日志通过 LogSink 委托交给 PetWindow，不直接依赖窗口类型。

using System;
using System.Globalization;
using System.IO;

namespace XiaoxiaoZhuochong
{
    internal sealed class Settings
    {
        // 日志出口，由 Program.Main 注入 PetWindow.Log。为 null 时静默（测试环境就是这样）。
        internal static Action<string> LogSink = null;

        public double Scale = 1.0;
        public double X = double.NaN;
        public double Y = double.NaN;
        public bool TopMost = true;
        public bool Chatter = true;
        public int ChatterInterval = 45;
        public bool EnablePet = true;
        public bool EnablePinch = true;
        public int StudyMinutes = 10;
        public bool Autostart = false;
        public double Affection = 60.0;      // 好感度 0~200，初始 60
        public bool ChatPanel = false;       // 启动时是否把对话面板一起摆出来（默认藏着，右键唤出）
        public string AiModel = "";          // 指定 models\ 下的 gguf 文件名；空 = 自动选择

        // 本地画面组件：和对话组件分开跑，文件放 models\vision\。
        public bool VisionEnabled = true;
        public string VisionModel = "";      // 画面组件文件名；空 = models\vision 下第一个非 mmproj 的 gguf
        public string VisionMmproj = "";     // mmproj 文件名；空 = 第一个 mmproj*.gguf
        public int VisionGpuLayers = 0;      // 默认 0 = CPU，避免和对话组件抢显存
        public int VisionMaxFrames = 2;      // 每条视频最多看几张关键帧

        public static Settings Load(string path)
        {
            Settings s = new Settings();
            if (!File.Exists(path)) return s;

            // 配置被占用/读不了时不硬崩：退避重试两次，仍失败就把坏文件改名留档、用默认值继续。
            // 配置文件坏了不该让桌宠起不来。
            string[] lines;
            try { lines = ReadLinesRetry(path); }
            catch (Exception ex)
            {
                try { File.Move(path, path + ".bad"); } catch { }
                if (LogSink != null) LogSink("settings load fail: " + ex.Message + " -> 已隔离为 settings.ini.bad");
                return s;
            }

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                try
                {
                    switch (k)
                    {
                        case "scale": s.Scale = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "x": s.X = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "y": s.Y = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "topmost": s.TopMost = v == "1"; break;
                        case "chatter": s.Chatter = v == "1"; break;
                        case "chatter_interval": s.ChatterInterval = int.Parse(v, CultureInfo.InvariantCulture); break;
                        case "pet": s.EnablePet = v == "1"; break;
                        case "pinch": s.EnablePinch = v == "1"; break;
                                    case "study_minutes": s.StudyMinutes = int.Parse(v, CultureInfo.InvariantCulture); break;
                        case "autostart": s.Autostart = v == "1"; break;
                        case "affection": s.Affection = double.Parse(v, CultureInfo.InvariantCulture); break;
                        case "chat_panel": s.ChatPanel = v == "1"; break;
                        case "ai_model": s.AiModel = v; break;
                        case "vision": s.VisionEnabled = v != "0"; break;
                        case "vision_model": s.VisionModel = v; break;
                        case "vision_mmproj": s.VisionMmproj = v; break;
                        case "vision_gpu_layers": s.VisionGpuLayers = int.Parse(v, CultureInfo.InvariantCulture); break;
                        case "vision_max_frames": s.VisionMaxFrames = int.Parse(v, CultureInfo.InvariantCulture); break;
                    }
                }
                catch { }
            }
            return s;
        }

        private static string[] ReadLinesRetry(string path)
        {
            const int attempts = 3;
            for (int i = 0; i < attempts; i++)
            {
                try { return File.ReadAllLines(path); }
                catch (IOException)
                {
                    if (i == attempts - 1) throw;
                    System.Threading.Thread.Sleep(40 * (i + 1));
                }
            }
            return new string[0];
        }

        public void Save(string path)
        {
            string[] lines = new string[]
            {
                "# 小小桌宠配置（可直接编辑，重启生效）",
                "[window]",
                "scale=" + Scale.ToString("0.###", CultureInfo.InvariantCulture),
                "x=" + (double.IsNaN(X) ? "" : X.ToString("0.##", CultureInfo.InvariantCulture)),
                "y=" + (double.IsNaN(Y) ? "" : Y.ToString("0.##", CultureInfo.InvariantCulture)),
                "topmost=" + (TopMost ? "1" : "0"),
                "",
                "[behavior]",
                    "pet=" + (EnablePet ? "1" : "0"),
                "pinch=" + (EnablePinch ? "1" : "0"),
                "chatter=" + (Chatter ? "1" : "0"),
                "chatter_interval=" + ChatterInterval,
                "study_minutes=" + StudyMinutes,
                "autostart=" + (Autostart ? "1" : "0"),
                "affection=" + Affection.ToString("0.#", CultureInfo.InvariantCulture),
                "",
                "[ai]",
                "# 本地对话组件。文件放 exe 同级的 models\\ 下。",
                "chat_panel=" + (ChatPanel ? "1" : "0"),
                "ai_model=" + AiModel,
                "",
                "[vision]",
                "# 本地画面组件。文件放 exe 同级的 models\\vision\\ 下。",
                "# 没有画面组件时会自动跳过视觉，文字/OCR/ASR 回复仍然可用。",
                "vision=" + (VisionEnabled ? "1" : "0"),
                "vision_model=" + VisionModel,
                "vision_mmproj=" + VisionMmproj,
                "vision_gpu_layers=" + VisionGpuLayers,
                "vision_max_frames=" + VisionMaxFrames,
            };
            try { File.WriteAllLines(path, lines); } catch { }
        }
    }
}
