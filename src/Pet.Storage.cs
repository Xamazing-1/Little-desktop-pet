// 小小桌宠 · 持久化与诊断：配置读写、开机自启、异步日志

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
        // ------------------------------------------------------------ 日志（异步 + 批量）
        // 原来每条日志一次 File.AppendAllText：打开、写、关闭、刷盘，都是 UI 线程上的同步 IO。
        // 现在先进内存缓冲，满 32 条或 250ms 到点再一次性追加，写盘次数降到原来的几十分之一。
        private static readonly object logGate = new object();
        private static readonly List<string> logBuf = new List<string>();
        private static Timer logTimer;

        internal static void Log(string text)
        {
            if (!DebugOn) return;
            lock (logGate)
            {
                logBuf.Add(DateTime.Now.ToString("HH:mm:ss.fff ") + text);
                if (logBuf.Count >= 32)
                {
                    FlushLogLocked();
                    return;
                }
                if (logTimer == null)
                {
                    logTimer = new Timer(delegate
                    {
                        lock (logGate)
                        {
                            FlushLogLocked();
                            logTimer = null;
                        }
                    }, null, 250, Timeout.Infinite);
                }
            }
        }

        private static void FlushLogLocked()
        {
            if (logBuf.Count == 0) return;
            try
            {
                File.AppendAllText(Path.Combine(AppDir, "debug.log"),
                    string.Join(Environment.NewLine, logBuf.ToArray()) + Environment.NewLine);
            }
            catch { }
            logBuf.Clear();
        }

        internal static void FlushLog()
        {
            if (!DebugOn) return;
            lock (logGate) FlushLogLocked();
        }

        // 同一类问题一秒内只记一条：异常风暴时不能把磁盘写爆，也不能把日志刷成一片重复
        private static readonly Dictionary<string, DateTime> logLastAt = new Dictionary<string, DateTime>();

        internal static void LogThrottled(string key, string text, double seconds)
        {
            if (!DebugOn) return;
            DateTime t = DateTime.Now;
            DateTime last;
            if (logLastAt.TryGetValue(key, out last) && (t - last).TotalSeconds < seconds) return;
            logLastAt[key] = t;
            Log(text);
        }

        // 本地文件也可能被占用（杀软扫描、同步盘）：读失败短暂退避后重试两次。
        // 只重试"可恢复"的错误，不做无限重试，避免把启动拖死。
        internal static string[] ReadAllLinesRetry(string path)
        {
            const int attempts = 3;
            for (int i = 0; i < attempts; i++)
            {
                try { return File.ReadAllLines(path); }
                catch (IOException)
                {
                    if (i == attempts - 1) throw;
                    Thread.Sleep(40 * (i + 1));
                }
                catch (UnauthorizedAccessException)
                {
                    if (i == attempts - 1) throw;
                    Thread.Sleep(40 * (i + 1));
                }
            }
            return new string[0];
        }

        // ------------------------------------------------------------ 配置（防抖合并写）
        // 滚轮改大小、连续点菜单时，400ms 内的多次改动只落盘一次
        private void SaveCfg()
        {
            if (saveTimer == null) { cfg.Save(ConfigPath); return; }
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void FlushCfg()
        {
            if (saveTimer != null) saveTimer.Stop();
            cfg.Save(ConfigPath);
        }

        // ------------------------------------------------------------ 开机自启
        private static string RunKeyPath()
        {
            return @"Software\Microsoft\Windows\CurrentVersion\Run";
        }

        // 注册表读一次就缓存：右键菜单每次弹出都会问一次"是否自启"，
        // 只有自己改过（SetAutoStart）时才让缓存失效
        private bool? autoStartCache;

        private bool IsAutoStartEnabled()
        {
            if (autoStartCache.HasValue) return autoStartCache.Value;
            bool on = false;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath(), false))
                {
                    if (k != null) on = k.GetValue("XiaoxiaoZhuochong") != null;
                }
            }
            catch { }
            autoStartCache = on;
            return on;
        }

        private void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath(), true))
                {
                    if (k == null) return;
                    if (on)
                    {
                        string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                        k.SetValue("XiaoxiaoZhuochong", "\"" + exe + "\"");
                    }
                    else
                    {
                        k.DeleteValue("XiaoxiaoZhuochong", false);
                    }
                }
                autoStartCache = on;
                cfg.Autostart = on;
                SaveCfg();
            }
            catch { }
        }
    }
}
