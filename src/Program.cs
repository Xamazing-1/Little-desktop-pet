// 小小桌宠 · 入口：单实例、全局异常兜底、崩溃记录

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
    internal static class Program
    {
        private static Mutex mutex;
        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;

        [STAThread]
        private static void Main()
        {
            // 先把 exe 内置的托管依赖/WebView2 原生加载器接上，再碰 WPF 和窗口类型。
            EmbeddedAssemblies.Register();

            bool created;
            mutex = new Mutex(true, "XiaoxiaoZhuochong.SingleInstance", out created);
            if (!created)
            {
                System.Windows.MessageBox.Show("小小桌宠已经在桌面上了 (｡･ω･｡)ﾉ", "小小桌宠");
                return;
            }

            // Settings 不直接引用窗口类型（这样测试项目不带 WPF 也能编译），日志出口在这里接上
            Settings.LogSink = PetWindow.Log;

            // 三层兜底：UI 线程异常（标 Handled 不让它直接崩，但要留记录）、
            // 后台线程异常、未被观察的 Task 异常
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                CrashLog("appdomain", e.ExceptionObject as Exception);
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += delegate(object s, System.Threading.Tasks.UnobservedTaskExceptionEventArgs e)
            {
                CrashLog("task", e.Exception);
                e.SetObserved();
            };

            try
            {
                System.Windows.Application app = new System.Windows.Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                // 绘制/输入回调里的异常不致命：记一笔、交给模块熔断，别把整只带走
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    CrashLog("dispatcher", e.Exception);
                    e.Handled = true;
                };
                PetWindow win = new PetWindow();
                app.MainWindow = win;
                win.Show();
                app.Run();
            }
            catch (Exception ex)
            {
                CrashLog("startup", ex);
                // 启动失败给用户看得懂的一句话，完整堆栈在 error.log 里
                string msg = ex is FileNotFoundException
                    ? "内置素材读取失败：\n" + ex.Message + "\n\n请确认 exe 没有被杀软截断；开发时也可以把 assets 目录放在 exe 旁边。"
                    : ex.Message;
                System.Windows.MessageBox.Show(msg, "小小桌宠 · 启动失败");
            }
        }

        // 崩溃/异常记录：追加写、带时间与来源，超过 1MB 轮转一份，不让日志无限长大
        internal static void CrashLog(string source, Exception ex)
        {
            try
            {
                string path = Path.Combine(AppDir, "error.log");
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 1024 * 1024)
                {
                    string old = Path.Combine(AppDir, "error.log.1");
                    try { if (File.Exists(old)) File.Delete(old); File.Move(path, old); } catch { }
                }
                string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + source + "] "
                    + (ex == null ? "(no exception object)" : ex.ToString()) + Environment.NewLine + Environment.NewLine;
                File.AppendAllText(path, text);
            }
            catch { }
        }
    }
}
