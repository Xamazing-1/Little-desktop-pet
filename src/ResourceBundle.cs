// 小小桌宠 · 内置资源包
// 运行时素材（帧、字体、图标、对话框、说明）打包成 assets.pak 嵌进 exe。
// 开发目录里仍有 assets 时优先读文件，方便改素材；发布版只带 exe 也能跑。

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SD = System.Drawing;

namespace XiaoxiaoZhuochong
{
    internal static class ResourceBundle
    {
        private const string ArchiveName = "assets.pak";
        private static readonly object Gate = new object();
        private static Stream pak;
        private static Dictionary<string, Entry> entries;
        private static bool tried;

        private sealed class Entry
        {
            public int Offset;
            public int Length;
        }

        private static void Ensure()
        {
            if (tried) return;
            lock (Gate)
            {
                if (tried) return;
                tried = true;
                try
                {
                    Stream s = typeof(ResourceBundle).Assembly.GetManifestResourceStream(ArchiveName);
                    if (s == null) return;
                    // 清单资源通常是可定位的；万一不是，整包读进内存也能用。
                    if (!s.CanSeek)
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            s.Dispose();
                            s = new MemoryStream(ms.ToArray(), false);
                        }
                    }

                    byte[] magic = new byte[5];
                    ReadExact(s, magic, 5);
                    if (Encoding.ASCII.GetString(magic) != "XXPK1") throw new InvalidDataException("bad pak magic");
                    int count = ReadInt(s);
                    Dictionary<string, Entry> map = new Dictionary<string, Entry>(count, StringComparer.Ordinal);
                    for (int i = 0; i < count; i++)
                    {
                        int nameLen = ReadInt(s);
                        if (nameLen < 0 || nameLen > 4096) throw new InvalidDataException("bad name length");
                        byte[] nameBytes = new byte[nameLen];
                        ReadExact(s, nameBytes, nameLen);
                        Entry e = new Entry();
                        e.Offset = ReadInt(s);
                        e.Length = ReadInt(s);
                        if (e.Offset < 0 || e.Length < 0) throw new InvalidDataException("bad entry");
                        map[Encoding.UTF8.GetString(nameBytes)] = e;
                    }
                    entries = map;
                    pak = s;
                }
                catch
                {
                    pak = null;
                    entries = null;
                }
            }
        }

        public static bool Available
        {
            get { Ensure(); return pak != null; }
        }

        public static bool Exists(string path)
        {
            Ensure();
            if (pak == null) return false;
            lock (Gate)
            {
                return entries.ContainsKey(Normalize(path));
            }
        }

        public static byte[] ReadAllBytes(string path)
        {
            Ensure();
            if (pak == null || entries == null) return null;
            lock (Gate)
            {
                Entry e;
                if (!entries.TryGetValue(Normalize(path), out e)) return null;
                try
                {
                    pak.Position = e.Offset;
                    byte[] data = new byte[e.Length];
                    ReadExact(pak, data, e.Length);
                    return data;
                }
                catch
                {
                    return null;
                }
            }
        }

        public static string ReadAllText(string path)
        {
            byte[] data = ReadAllBytes(path);
            return data == null ? null : Encoding.UTF8.GetString(data);
        }

        public static SD.Icon CreateIcon(string path)
        {
            byte[] data = ReadAllBytes(path);
            if (data == null) return null;
            using (MemoryStream ms = new MemoryStream(data))
            {
                return new SD.Icon(ms);
            }
        }

        /// <summary>把内置文件释放到 LocalAppData 缓存，返回路径；用于字体/说明等必须落盘的场景。</summary>
        public static string ExtractToCache(string path)
        {
            byte[] data = ReadAllBytes(path);
            if (data == null) return null;
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "XiaoxiaoZhuochong", "cache");
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, Path.GetFileName(path));
                bool same = false;
                try
                {
                    FileInfo fi = new FileInfo(target);
                    same = fi.Exists && fi.Length == data.Length;
                }
                catch { }
                if (!same) File.WriteAllBytes(target, data);
                return target;
            }
            catch
            {
                return null;
            }
        }

        private static int ReadInt(Stream s)
        {
            byte[] b = new byte[4];
            ReadExact(s, b, 4);
            return BitConverter.ToInt32(b, 0);
        }

        private static void ReadExact(Stream s, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = s.Read(buffer, read, count - read);
                if (n <= 0) throw new EndOfStreamException();
                read += n;
            }
        }

        private static string Normalize(string path)
        {
            return (path ?? "").Replace('\\', '/').TrimStart('/');
        }
    }
}
