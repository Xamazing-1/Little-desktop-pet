// 小小桌宠 · 把托管依赖和 WebView2 原生加载器也收进 exe
// csc 编译时用 /resource 嵌入；运行时 AssemblyResolve 直接从内存加载。
// WebView2Loader.dll 必须落盘，首次启动释放到 LocalAppData 缓存并加入 DLL 搜索目录。

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace XiaoxiaoZhuochong
{
    internal static class EmbeddedAssemblies
    {
        private static readonly string[] Managed =
        {
            "Microsoft.Web.WebView2.Core",
            "Microsoft.Web.WebView2.Wpf",
            "NAudio"
        };

        private static bool registered;

        public static void Register()
        {
            if (registered) return;
            registered = true;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            ExtractNative("WebView2Loader.dll");
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            try
            {
                string simple = new AssemblyName(args.Name).Name;
                bool wanted = false;
                for (int i = 0; i < Managed.Length; i++)
                    if (string.Equals(Managed[i], simple, StringComparison.OrdinalIgnoreCase)) { wanted = true; break; }
                if (!wanted) return null;

                string resource = simple + ".dll";
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return Assembly.Load(ms.ToArray());
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static void ExtractNative(string name)
        {
            try
            {
                byte[] data;
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (s == null) return;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        data = ms.ToArray();
                    }
                }

                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "XiaoxiaoZhuochong", "native");
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, name);
                bool same = false;
                try
                {
                    FileInfo fi = new FileInfo(target);
                    same = fi.Exists && fi.Length == data.Length;
                }
                catch { }
                if (!same) File.WriteAllBytes(target, data);

                // WebView2Loader 是 DllImport 按文件名加载的，把它所在目录加入搜索路径。
                SetDllDirectory(dir);
            }
            catch
            {
                // 没有 WebView2 时桌宠本体仍能运行，刷抖音会按原逻辑提示初始化失败
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);
    }
}
