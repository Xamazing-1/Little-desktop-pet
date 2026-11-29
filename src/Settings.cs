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
    internal sealed class Settings
    {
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
                PetWindow.Log("settings load fail: " + ex.Message + " -> 已隔离为 settings.ini.bad");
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
            };
            try { File.WriteAllLines(path, lines); } catch { }
        }
    }
}
