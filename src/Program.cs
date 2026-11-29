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
    internal static class Program
    {
        private static Mutex mutex;

        [STAThread]
        private static void Main()
        {
            bool created;
            mutex = new Mutex(true, "XiaoxiaoZhuochong.SingleInstance", out created);
            if (!created)
            {
                System.Windows.MessageBox.Show("小小桌宠已经在桌面上了 (｡･ω･｡)ﾉ", "小小桌宠");
                return;
            }
            try
            {
                System.Windows.Application app = new System.Windows.Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                PetWindow win = new PetWindow();
                app.MainWindow = win;
                win.Show();
                app.Run();
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log"), ex.ToString());
                }
                catch { }
                System.Windows.MessageBox.Show(ex.ToString(), "小小桌宠 · 启动失败");
            }
        }
    }
}
