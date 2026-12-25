// 小小桌宠 安装程序 1.10.17
// 无管理员权限即可安装：默认装到 %LOCALAPPDATA%\小小桌宠，写 HKCU 免安装项与快捷方式。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyVersion("1.10.17.0")]
[assembly: AssemblyFileVersion("1.10.17.0")]
[assembly: AssemblyProduct("小小桌宠")]

public class SetupForm : Form
{
    const string AppName = "小小桌宠";
    const string Version = "1.10.17";
    const string ExeName = "小小桌宠.exe";
    const string UninstName = "卸载小小桌宠.exe";

    TextBox pathBox;
    CheckBox chkDesk, chkStart, chkAuto, chkRun;
    Button btnGo, btnCancel;
    ProgressBar bar;
    Label lblStatus;

    public SetupForm()
    {
        Text = AppName + " 安装程序";
        ClientSize = new Size(520, 300);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(250, 248, 252);
        Font = new Font("Microsoft YaHei", 9F);

        Label title = new Label();
        title.Text = "小小桌宠  " + Version;
        title.Font = new Font("Microsoft YaHei", 16F, FontStyle.Bold);
        title.ForeColor = Color.FromArgb(70, 70, 110);
        title.SetBounds(24, 18, 300, 40);
        Controls.Add(title);

        Label sub = new Label();
        sub.Text = "会说话、会撒娇的桌面小女仆。安装到本机后从桌面或开始菜单即可启动，可随时在右键菜单里卸载。";
        sub.ForeColor = Color.FromArgb(110, 110, 130);
        sub.SetBounds(26, 60, 470, 36);
        Controls.Add(sub);

        Label lblDir = new Label();
        lblDir.Text = "安装位置";
        lblDir.SetBounds(26, 106, 80, 22);
        Controls.Add(lblDir);

        pathBox = new TextBox();
        pathBox.SetBounds(26, 128, 400, 26);
        pathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
        Controls.Add(pathBox);

        Button browse = new Button();
        browse.Text = "浏览…";
        browse.SetBounds(432, 127, 68, 28);
        browse.Click += delegate
        {
            FolderBrowserDialog d = new FolderBrowserDialog();
            d.Description = "选择安装文件夹";
            if (d.ShowDialog() == DialogResult.OK) pathBox.Text = Path.Combine(d.SelectedPath, AppName);
        };
        Controls.Add(browse);

        chkDesk = new CheckBox();
        chkDesk.Text = "创建桌面快捷方式";
        chkDesk.Checked = true;
        chkDesk.SetBounds(28, 168, 190, 24);
        Controls.Add(chkDesk);

        chkStart = new CheckBox();
        chkStart.Text = "创建开始菜单项";
        chkStart.Checked = true;
        chkStart.SetBounds(228, 168, 180, 24);
        Controls.Add(chkStart);

        chkAuto = new CheckBox();
        chkAuto.Text = "开机自动启动";
        chkAuto.Checked = true;
        chkAuto.SetBounds(28, 194, 160, 24);
        Controls.Add(chkAuto);

        chkRun = new CheckBox();
        chkRun.Text = "装好后立即运行";
        chkRun.Checked = true;
        chkRun.SetBounds(228, 194, 180, 24);
        Controls.Add(chkRun);

        bar = new ProgressBar();
        bar.SetBounds(26, 226, 470, 14);
        bar.Maximum = 100;
        Controls.Add(bar);

        lblStatus = new Label();
        lblStatus.Text = "准备安装";
        lblStatus.ForeColor = Color.FromArgb(120, 120, 140);
        lblStatus.SetBounds(26, 244, 320, 20);
        Controls.Add(lblStatus);

        btnGo = new Button();
        btnGo.Text = "立即安装";
        btnGo.SetBounds(300, 262, 100, 30);
        btnGo.Click += delegate { DoInstall(); };
        Controls.Add(btnGo);

        btnCancel = new Button();
        btnCancel.Text = "取消";
        btnCancel.SetBounds(408, 262, 88, 30);
        btnCancel.Click += delegate { Close(); };
        Controls.Add(btnCancel);
    }

    void SetStatus(string s)
    {
        lblStatus.Text = s;
        lblStatus.Refresh();
    }

    void DoInstall()
    {
        string dir = pathBox.Text.Trim().TrimEnd('\\');
        if (dir.Length == 0)
        {
            MessageBox.Show("请先选择安装位置。", AppName);
            return;
        }
        try
        {
            Directory.CreateDirectory(dir);
        }
        catch
        {
            MessageBox.Show("无法创建该文件夹，请换一个位置（例如装到当前用户目录下）。", AppName);
            return;
        }

        btnGo.Enabled = false;
        btnCancel.Enabled = false;
        chkDesk.Enabled = chkStart.Enabled = chkAuto.Enabled = chkRun.Enabled = pathBox.Enabled = false;

        // 先把正在运行的旧版本关掉，避免文件占用
        KillRunning(dir);

        SetStatus("正在解压角色素材…");
        int n = ExtractPayload(dir);
        SetStatus("解压完成，共 " + n + " 个文件");

        // 卸载程序
        CopyUninstaller(dir);

        if (chkDesk.Checked) MakeShortcut(SafePath(Environment.SpecialFolder.DesktopDirectory, AppName + ".lnk"), dir);
        if (chkStart.Checked) MakeShortcut(StartMenuPath(), dir);

        WriteRegistry(dir);
        if (chkAuto.Checked) SetRunKey(dir); else ClearRunKey();

        bar.Value = 100;
        SetStatus("安装完成");
        MessageBox.Show("装好啦！\n\n安装位置：" + dir + "\n\n右键托盘里的图标可以打开菜单，也可以从「设置-应用」里卸载。",
            AppName + " 安装程序");

        if (chkRun.Checked)
        {
            try { Process.Start(Path.Combine(dir, ExeName)); }
            catch { }
        }
        Close();
    }

    public static void KillRunning(string dir)
    {
        try
        {
            foreach (Process p in Process.GetProcessesByName("小小桌宠"))
            {
                try { p.Kill(); p.WaitForExit(2000); } catch { }
            }
        }
        catch { }
    }

    public static int ExtractPayload(string dir)
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        Stream s = asm.GetManifestResourceStream("payload.zip");
        int count = 0;
        using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                string rel = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                string full = Path.Combine(dir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                if (e.Length == 0 && e.Name.Length == 0) continue;   // 目录项
                using (Stream src = e.Open())
                using (FileStream dst = new FileStream(full, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[81920];
                    while (true)
                    {
                        int r = src.Read(buf, 0, buf.Length);
                        if (r <= 0) break;
                        dst.Write(buf, 0, r);
                    }
                }
                count++;
            }
        }
        return count;
    }

    public static void CopyUninstaller(string dir)
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        Stream s = asm.GetManifestResourceStream("uninstall.exe");
        if (s == null) return;
        string dst = Path.Combine(dir, UninstName);
        using (FileStream f = new FileStream(dst, FileMode.Create, FileAccess.Write))
        {
            byte[] buf = new byte[81920];
            while (true)
            {
                int r = s.Read(buf, 0, buf.Length);
                if (r <= 0) break;
                f.Write(buf, 0, r);
            }
        }
    }

    public static string SafePath(Environment.SpecialFolder folder, string name)
    {
        return Path.Combine(Environment.GetFolderPath(folder), name);
    }

    public static string StartMenuPath()
    {
        string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        Directory.CreateDirectory(programs);
        return Path.Combine(programs, AppName + ".lnk");
    }

    public static void MakeShortcut(string lnkPath, string dir)
    {
        try
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { Path.Combine(dir, ExeName) });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { dir });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "小小桌宠 —— 会说话、会撒娇的桌面小女仆" });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { Path.Combine(dir, ExeName) + ",0" });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }
        catch { }
    }

    public static void WriteRegistry(string dir)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", "小小桌宠");
            k.SetValue("InstallLocation", dir);
            k.SetValue("DisplayIcon", Path.Combine(dir, ExeName));
            k.SetValue("UninstallString", "\"" + Path.Combine(dir, UninstName) + "\"");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            try
            {
                long size = 0;
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories)) size += f.Length;
                k.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
            }
            catch { }
        }
    }

    public static void SetRunKey(string dir)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
        {
            k.SetValue(AppName, "\"" + Path.Combine(dir, ExeName) + "\"");
        }
    }

    public static void ClearRunKey()
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
        {
            try { k.DeleteValue(AppName, false); } catch { }
        }
    }
}

public class SetupMain
{
    [STAThread]
    public static void Main(string[] args)
    {
        // 供自动化/静默解包用：Setup.exe /extract-only <目录>
        if (args.Length >= 2 && args[0] == "/extract-only")
        {
            int n = 0;
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("payload.zip"))
            using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    string rel = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string full = Path.Combine(args[1], rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    if (e.Length == 0 && e.Name.Length == 0) continue;
                    using (Stream src = e.Open())
                    using (FileStream dst = new FileStream(full, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buf = new byte[81920];
                        while (true)
                        {
                            int r = src.Read(buf, 0, buf.Length);
                            if (r <= 0) break;
                            dst.Write(buf, 0, r);
                        }
                    }
                    n++;
                }
            }
            Console.WriteLine("extracted " + n);
            return;
        }
        // 静默安装（供批量部署/自动化用）：Setup.exe /silent /target=<目录> [/no-desk] [/no-start] [/no-autostart] [/launch]
        if (args.Length >= 1 && (args[0] == "/silent" || args[0] == "-silent"))
        {
            string dir = null;
            bool desk = true, start = true, auto = true, launch = false;
            foreach (string a in args)
            {
                if (a.StartsWith("/target=")) dir = a.Substring(8).Trim('"').TrimEnd('\\');
                else if (a == "/no-desk") desk = false;
                else if (a == "/no-start") start = false;
                else if (a == "/no-autostart") auto = false;
                else if (a == "/launch") launch = true;
            }
            if (dir == null || dir.Length == 0)
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "小小桌宠");
            Directory.CreateDirectory(dir);
            SetupForm.KillRunning(dir);
            int n = SetupForm.ExtractPayload(dir);
            SetupForm.CopyUninstaller(dir);
            if (desk) SetupForm.MakeShortcut(SetupForm.SafePath(Environment.SpecialFolder.DesktopDirectory, "小小桌宠.lnk"), dir);
            if (start) SetupForm.MakeShortcut(SetupForm.StartMenuPath(), dir);
            SetupForm.WriteRegistry(dir);
            if (auto) SetupForm.SetRunKey(dir); else SetupForm.ClearRunKey();
            Console.WriteLine("installed " + n + " files -> " + dir);
            if (launch) Process.Start(Path.Combine(dir, "小小桌宠.exe"));
            return;
        }

        Application.EnableVisualStyles();
        Application.Run(new SetupForm());
    }
}
