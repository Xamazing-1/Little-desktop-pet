// 小小桌宠 卸载程序
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

public class UninstallForm : Form
{
    const string AppName = "小小桌宠";
    Button btnGo, btnCancel;
    Label lbl;

    public UninstallForm()
    {
        Text = "卸载 " + AppName;
        ClientSize = new Size(430, 180);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(250, 248, 252);
        Font = new Font("Microsoft YaHei", 9F);

        Label title = new Label();
        title.Text = "卸载 " + AppName;
        title.Font = new Font("Microsoft YaHei", 14F, FontStyle.Bold);
        title.ForeColor = Color.FromArgb(70, 70, 110);
        title.SetBounds(24, 18, 300, 32);
        Controls.Add(title);

        lbl = new Label();
        lbl.Text = "会关掉正在运行的小小桌宠，并删除程序、桌面与开始菜单快捷方式、开机启动项。\n你的设置文件 settings.ini 会一起删除，好感度也会清空。";
        lbl.ForeColor = Color.FromArgb(110, 110, 130);
        lbl.SetBounds(24, 58, 390, 60);
        Controls.Add(lbl);

        btnGo = new Button();
        btnGo.Text = "确认卸载";
        btnGo.SetBounds(210, 128, 100, 30);
        btnGo.Click += delegate { Uninstall(); };
        Controls.Add(btnGo);

        btnCancel = new Button();
        btnCancel.Text = "取消";
        btnCancel.SetBounds(318, 128, 88, 30);
        btnCancel.Click += delegate { Close(); };
        Controls.Add(btnCancel);
    }

    void Uninstall()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        btnGo.Enabled = false;
        btnCancel.Enabled = false;
        lbl.Text = "正在卸载…";
        lbl.Refresh();

        foreach (Process p in Process.GetProcessesByName("小小桌宠"))
        {
            try { p.Kill(); p.WaitForExit(2000); } catch { }
        }

        TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"));
        string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        TryDelete(Path.Combine(programs, AppName + ".lnk"));

        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
        {
            if (k != null) { try { k.DeleteValue(AppName, false); } catch { } }
        }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName, false); }
        catch { }
        try { if (Directory.Exists(programs) && Directory.GetFileSystemEntries(programs).Length == 0) Directory.Delete(programs); }
        catch { }

        MessageBox.Show("已卸载。文件夹会在几秒后自动清理干净。", AppName);

        // 自己退出后由 cmd 删掉整个目录（含本程序）
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + dir + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }
        catch { }
        Application.Exit();
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

public class UninstallMain
{
    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new UninstallForm());
    }
}
