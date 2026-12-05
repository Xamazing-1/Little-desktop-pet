// 小小桌宠 · 视频理解离线探针
// 由主程序在收到白名单好友的视频后调用，不联网、不弹窗。
// 只用 Windows 自带的 Media Foundation（MediaComposition / MediaTranscoder）、
// Windows OCR 和 System.Speech，把视频拆成：时长、关键帧、画面文字、语音转写。
// 输出是简单的 TSV（文字用 Base64），主程序不需要 JSON 库。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Speech.Recognition;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Ocr;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

internal static class VideoProbe
{
    private const int MaxSamples = 90;
    private const int MaxKeyframes = 12;
    private const int MaxAsrChars = 900;

    private static int Main(string[] args)
    {
        string input = "", output = "", frames = "", framesIn = "", audio = "";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--in" && i + 1 < args.Length) input = args[++i];
            else if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
            else if (args[i] == "--frames" && i + 1 < args.Length) frames = args[++i];
            else if (args[i] == "--frames-in" && i + 1 < args.Length) framesIn = args[++i];
            else if (args[i] == "--audio" && i + 1 < args.Length) audio = args[++i];
        }
        if (output.Length == 0 || (framesIn.Length == 0 && (input.Length == 0 || !File.Exists(input))))
        {
            Console.Error.WriteLine("usage: videohelper --in <video> --out <txt> --frames <dir>");
            Console.Error.WriteLine("   or: videohelper --frames-in <recorded frames dir> --audio <wav> --out <txt> --frames <dir>");
            return 2;
        }
        try
        {
            if (frames.Length == 0) frames = Path.Combine(Path.GetDirectoryName(output), "frames");
            Directory.CreateDirectory(frames);
            if (framesIn.Length > 0) RunFrames(framesIn, audio, output, frames);
            else Run(input, output, frames);
            return 0;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(output, "ERR\t" + B64(ex.Message), new UTF8Encoding(false)); } catch { }
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void Run(string input, string output, string framesDir)
    {
        StorageFile file = Wait(StorageFile.GetFileFromPathAsync(input));
        MediaClip clip = Wait(MediaClip.CreateFromFileAsync(file));
        MediaComposition comp = new MediaComposition();
        comp.Clips.Add(clip);

        double duration = comp.Duration.TotalSeconds;
        List<string> lines = new List<string>();
        lines.Add("OK");
        lines.Add("DURATION\t" + duration.ToString("0.###", CultureInfo.InvariantCulture));

        // 先粗采样：短一点密，长一点疏；最多 90 帧，避免长视频把 UI 拖死。
        double interval = duration <= 20 ? 0.8 : duration <= 60 ? 1.5 : duration <= 180 ? 3.0 : 6.0;
        if (interval <= 0) interval = 1.0;
        List<double> times = new List<double>();
        for (double t = 0.15; t < duration && times.Count < MaxSamples; t += interval)
            times.Add(t);
        if (times.Count == 0 && duration > 0) times.Add(Math.Min(0.1, duration / 2));

        List<Sample> samples = new List<Sample>();
        for (int i = 0; i < times.Count; i++)
        {
            string tmp = Path.Combine(framesDir, "probe_" + i.ToString("000") + ".jpg");
            try
            {
                SaveThumb(comp, times[i], 320, 180, tmp);
                using (Bitmap bmp = new Bitmap(tmp))
                {
                    Sample s = new Sample();
                    s.Time = times[i];
                    s.Hash = AverageHash(bmp);
                    s.Brightness = Brightness(bmp);
                    samples.Add(s);
                }
                try { File.Delete(tmp); } catch { }
            }
            catch { }
        }

        // 动态选关键帧：画面一变就记，长时间不变也每 6 秒补一个。
        List<Sample> keys = new List<Sample>();
        double lastKey = -999;
        ulong lastHash = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            Sample s = samples[i];
            bool first = keys.Count == 0;
            int diff = first ? 64 : Hamming(s.Hash, lastHash);
            bool changed = diff >= 7;
            bool tooLong = (s.Time - lastKey) >= 6.0;
            if (first || changed || tooLong)
            {
                keys.Add(s);
                lastKey = s.Time;
                lastHash = s.Hash;
                if (keys.Count >= MaxKeyframes) break;
            }
        }
        if (keys.Count == 0 && samples.Count > 0) keys.Add(samples[0]);

        OcrEngine ocr = null;
        try { ocr = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN")); } catch { }
        if (ocr == null)
        {
            try { ocr = OcrEngine.TryCreateFromUserProfileLanguages(); } catch { }
        }

        for (int i = 0; i < keys.Count; i++)
        {
            Sample s = keys[i];
            string framePath = Path.Combine(framesDir, "frame_" + i.ToString("00") + ".jpg");
            string text = "";
            try
            {
                SaveThumb(comp, s.Time, 960, 540, framePath);
                if (ocr != null)
                {
                    StorageFile frameFile = Wait(StorageFile.GetFileFromPathAsync(framePath));
                    using (IRandomAccessStreamWithContentType stream = Wait(frameFile.OpenReadAsync()))
                    {
                        BitmapDecoder dec = Wait(BitmapDecoder.CreateAsync(stream));
                        SoftwareBitmap sb = Wait(dec.GetSoftwareBitmapAsync());
                        OcrResult r = Wait(ocr.RecognizeAsync(sb));
                        text = CleanText(r.Text, 220);
                    }
                }
                lines.Add("FRAME\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + framePath);
                lines.Add("OCR\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + B64(text));
                lines.Add("LOOK\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + B64(LookText(s.Brightness)));
            }
            catch (Exception ex)
            {
                lines.Add("FRAMEERR\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + B64(ex.Message));
            }
        }

        string asr = "";
        try { asr = Transcribe(input, Path.Combine(framesDir, "audio.wav")); } catch { }
        lines.Add("ASR\t" + B64(asr));

        File.WriteAllLines(output, lines.ToArray(), new UTF8Encoding(false));
    }

    // 录屏模式：主程序已经按时间顺序录好 JPEG 帧和一份 manifest，
    // 这里不再解码视频，只做画面哈希、关键帧选择、OCR，以及录音转写。
    private static void RunFrames(string recDir, string audio, string output, string framesDir)
    {
        string manifest = Path.Combine(recDir, "manifest.txt");
        List<string> lines = new List<string>();
        lines.Add("OK");
        if (!File.Exists(manifest))
        {
            File.WriteAllLines(output, lines.ToArray(), new UTF8Encoding(false));
            return;
        }

        double duration = 0;
        List<Sample> samples = new List<Sample>();
        string[] raw = File.ReadAllLines(manifest, Encoding.UTF8);
        for (int i = 0; i < raw.Length; i++)
        {
            string line = raw[i] ?? "";
            if (line.Length == 0) continue;
            if (line.StartsWith("DURATION\t", StringComparison.Ordinal))
            {
                double.TryParse(line.Substring(9), NumberStyles.Float, CultureInfo.InvariantCulture, out duration);
                continue;
            }
            string[] parts = line.Split('\t');
            if (parts.Length < 2) continue;
            double t;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out t)) continue;
            string path = Path.Combine(recDir, parts[1]);
            if (!File.Exists(path)) continue;
            try
            {
                using (Bitmap bmp = new Bitmap(path))
                {
                    Sample s = new Sample();
                    s.Time = t;
                    s.Path = path;
                    s.Hash = AverageHash(bmp);
                    s.Brightness = Brightness(bmp);
                    samples.Add(s);
                }
            }
            catch { }
        }
        if (duration <= 0 && samples.Count > 0) duration = samples[samples.Count - 1].Time;
        lines.Add("DURATION\t" + duration.ToString("0.###", CultureInfo.InvariantCulture));

        // 与视频模式同一套关键帧规则：画面一变就记，长时间不变也每 6 秒补一个。
        List<Sample> keys = new List<Sample>();
        double lastKey = -999;
        ulong lastHash = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            Sample s = samples[i];
            bool first = keys.Count == 0;
            int diff = first ? 64 : Hamming(s.Hash, lastHash);
            bool changed = diff >= 7;
            bool tooLong = (s.Time - lastKey) >= 6.0;
            if (first || changed || tooLong)
            {
                keys.Add(s);
                lastKey = s.Time;
                lastHash = s.Hash;
                if (keys.Count >= MaxKeyframes) break;
            }
        }
        if (keys.Count == 0 && samples.Count > 0) keys.Add(samples[0]);

        OcrEngine ocr = null;
        try { ocr = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN")); } catch { }
        if (ocr == null)
        {
            try { ocr = OcrEngine.TryCreateFromUserProfileLanguages(); } catch { }
        }

        for (int i = 0; i < keys.Count; i++)
        {
            Sample s = keys[i];
            string text = "";
            try
            {
                if (ocr != null) text = OcrFile(ocr, s.Path);
                lines.Add("FRAME\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + s.Path);
                lines.Add("OCR\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + B64(text));
                lines.Add("LOOK\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + B64(LookText(s.Brightness)));
            }
            catch (Exception ex)
            {
                lines.Add("FRAMEERR\t" + s.Time.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + B64(ex.Message));
            }
        }

        string asr = "";
        try
        {
            if (!string.IsNullOrEmpty(audio) && File.Exists(audio))
                asr = Transcribe(audio, Path.Combine(framesDir, "audio.wav"));
        }
        catch { }
        lines.Add("ASR\t" + B64(asr));

        File.WriteAllLines(output, lines.ToArray(), new UTF8Encoding(false));
    }

    private static string OcrFile(OcrEngine ocr, string path)
    {
        StorageFile frameFile = Wait(StorageFile.GetFileFromPathAsync(path));
        using (IRandomAccessStreamWithContentType stream = Wait(frameFile.OpenReadAsync()))
        {
            BitmapDecoder dec = Wait(BitmapDecoder.CreateAsync(stream));
            SoftwareBitmap sb = Wait(dec.GetSoftwareBitmapAsync());
            OcrResult r = Wait(ocr.RecognizeAsync(sb));
            return CleanText(r.Text, 220);
        }
    }

    private sealed class Sample
    {
        public double Time;
        public ulong Hash;
        public double Brightness;
        public string Path;
    }

    private static void SaveThumb(MediaComposition comp, double seconds, int w, int h, string path)
    {
        if (seconds < 0) seconds = 0;
        if (seconds > comp.Duration.TotalSeconds - 0.05) seconds = Math.Max(0, comp.Duration.TotalSeconds - 0.05);
        using (IRandomAccessStreamWithContentType thumb = Wait(comp.GetThumbnailAsync(
            TimeSpan.FromSeconds(seconds), w, h, VideoFramePrecision.NearestFrame)))
        {
            StorageFolder dir = Wait(StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(path)));
            StorageFile outFile = Wait(dir.CreateFileAsync(Path.GetFileName(path), CreationCollisionOption.ReplaceExisting));
            using (IRandomAccessStream os = Wait(outFile.OpenAsync(FileAccessMode.ReadWrite)))
            {
                thumb.Seek(0);
                Wait(RandomAccessStream.CopyAsync(thumb, os));
                Wait(os.FlushAsync());
            }
        }
    }

    private static ulong AverageHash(Bitmap src)
    {
        using (Bitmap bmp = new Bitmap(src, new Size(8, 8)))
        {
            int sum = 0;
            int[] gray = new int[64];
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    int g = (c.R * 30 + c.G * 59 + c.B * 11) / 100;
                    gray[y * 8 + x] = g;
                    sum += g;
                }
            }
            int avg = sum / 64;
            ulong h = 0;
            for (int i = 0; i < 64; i++)
                if (gray[i] >= avg) h |= (1UL << i);
            return h;
        }
    }

    private static int Hamming(ulong a, ulong b)
    {
        ulong x = a ^ b;
        int n = 0;
        while (x != 0) { x &= x - 1; n++; }
        return n;
    }

    private static double Brightness(Bitmap src)
    {
        using (Bitmap bmp = new Bitmap(src, new Size(16, 16)))
        {
            double sum = 0;
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    sum += (c.R * 30 + c.G * 59 + c.B * 11) / 100.0;
                }
            return sum / 256.0;
        }
    }

    private static string LookText(double brightness)
    {
        if (brightness >= 165) return "画面偏亮";
        if (brightness <= 70) return "画面偏暗";
        return "画面亮度正常";
    }

    private static string Transcribe(string videoPath, string wavPath)
    {
        StorageFile file = Wait(StorageFile.GetFileFromPathAsync(videoPath));
        StorageFolder dir = Wait(StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(wavPath)));
        StorageFile wav = Wait(dir.CreateFileAsync(Path.GetFileName(wavPath), CreationCollisionOption.ReplaceExisting));
        MediaEncodingProfile profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.Low);
        profile.Audio = AudioEncodingProperties.CreatePcm(16000, 1, 16);
        MediaTranscoder tr = new MediaTranscoder();
        PrepareTranscodeResult prep = Wait(tr.PrepareFileTranscodeAsync(file, wav, profile));
        if (!prep.CanTranscode) return "";
        Wait(prep.TranscodeAsync());

        string clean = Path.Combine(Path.GetDirectoryName(wavPath), "audio_clean.wav");
        if (!NormalizeWav(wavPath, clean)) return "";

        // 优先用随程序带的 whisper.cpp：中文识别比系统听写引擎稳得多。
        string whisper = TranscribeWhisper(clean);
        if (whisper.Length > 0) return whisper;

        SpeechRecognitionEngine engine = null;
        try
        {
            CultureInfo culture = CultureInfo.GetCultureInfo("zh-CN");
            engine = new SpeechRecognitionEngine(culture);
            engine.LoadGrammar(new DictationGrammar());
            engine.SetInputToWaveFile(clean);
            StringBuilder b = new StringBuilder();
            try
            {
                while (b.Length < MaxAsrChars)
                {
                    RecognitionResult r = engine.Recognize();
                    if (r == null || string.IsNullOrEmpty(r.Text)) break;
                    string t = CleanText(r.Text, 120);
                    if (t.Length == 0) continue;
                    if (b.Length > 0) b.Append('，');
                    b.Append(t);
                }
            }
            catch { }
            return b.ToString();
        }
        catch { return ""; }
        finally
        {
            try { if (engine != null) engine.Dispose(); } catch { }
            try { File.Delete(clean); } catch { }
        }
    }

    // 随程序带的 whisper.cpp：runtime\whisper\whisper-cli.exe + ggml-base.bin。
    // 没有这套文件时返回空串，外层会退回 Windows 自带的听写引擎。
    private static string TranscribeWhisper(string cleanWav)
    {
        try
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string root = Path.GetFullPath(Path.Combine(baseDir, "..", "whisper"));
            string cli = Path.Combine(root, "whisper-cli.exe");
            if (!File.Exists(cli)) cli = Path.Combine(root, "Release", "whisper-cli.exe");
            if (!File.Exists(cli)) return "";
            string model = Path.Combine(root, "ggml-base.bin");
            if (!File.Exists(model))
            {
                string[] models = Directory.GetFiles(root, "ggml-*.bin");
                if (models.Length == 0) return "";
                Array.Sort(models, StringComparer.OrdinalIgnoreCase);
                model = models[0];
            }

            // whisper.cpp 的 Windows 命令行版用窄字符 fopen，读不了中文路径。
            // 把模型和音频放到纯英文的临时目录里再跑；模型只复制一次。
            string cache = Path.Combine(Path.GetTempPath(), "pet_whisper_ascii");
            if (!IsAsciiPath(cache))
                cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PetWhisper", "cache");
            Directory.CreateDirectory(cache);
            string cachedModel = Path.Combine(cache, "ggml-base.bin");
            FileInfo srcModel = new FileInfo(model);
            bool needCopy = !File.Exists(cachedModel) || new FileInfo(cachedModel).Length != srcModel.Length;
            if (needCopy) File.Copy(model, cachedModel, true);
            string cachedWav = Path.Combine(cache, "audio.wav");
            File.Copy(cleanWav, cachedWav, true);
            string prefix = Path.Combine(cache, "out");
            string txt = prefix + ".txt";
            try { if (File.Exists(txt)) File.Delete(txt); } catch { }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = cli;
            psi.Arguments = "-m " + Q(cachedModel) + " -f " + Q(cachedWav)
                + " -l auto -otxt -of " + Q(prefix) + " -nt -t 4";
            psi.WorkingDirectory = Path.GetDirectoryName(cli);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return "";
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                if (!p.WaitForExit(180000))
                {
                    try { p.Kill(); } catch { }
                    return "";
                }
            }
            if (!File.Exists(txt)) return "";
            string text = File.ReadAllText(txt, Encoding.UTF8);
            return CleanText(text, MaxAsrChars);
        }
        catch { return ""; }
    }

    private static bool IsAsciiPath(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
            if (s[i] > 127) return false;
        return true;
    }

    private static string Q(string s)
    {
        return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
    }


    private static bool NormalizeWav(string input, string output)
    {
        try
        {
            byte[] b = File.ReadAllBytes(input);
            if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF") return false;
            int off = 12, fmtOff = -1, fmtSize = 0, dataOff = -1, dataSize = 0;
            while (off + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, off, 4);
                int size = BitConverter.ToInt32(b, off + 4);
                if (size < 0) break;
                if (id == "fmt ") { fmtOff = off + 8; fmtSize = size; }
                if (id == "data") { dataOff = off + 8; dataSize = size; break; }
                off += 8 + size + (size & 1);
            }
            if (fmtOff < 0 || dataOff < 0 || dataSize <= 0 || fmtSize < 16) return false;
            int use = Math.Min(dataSize, b.Length - dataOff);
            byte[] outB = new byte[44 + use];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(outB, 0);
            BitConverter.GetBytes(36 + use).CopyTo(outB, 4);
            Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(outB, 8);
            BitConverter.GetBytes(16).CopyTo(outB, 16);
            Array.Copy(b, fmtOff, outB, 20, 16);
            Encoding.ASCII.GetBytes("data").CopyTo(outB, 36);
            BitConverter.GetBytes(use).CopyTo(outB, 40);
            Array.Copy(b, dataOff, outB, 44, use);
            File.WriteAllBytes(output, outB);
            return true;
        }
        catch { return false; }
    }

    private static string CleanText(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\r' || c == '\n' || c == '\t') c = ' ';
            if (char.IsControl(c)) continue;
            if (b.Length > 0 && b[b.Length - 1] == ' ' && c == ' ') continue;
            b.Append(c);
            if (b.Length >= max) break;
        }
        return b.ToString().Trim();
    }

    private static string B64(string s)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));
    }

    private static T Wait<T>(IAsyncOperation<T> op)
    {
        while (op.Status == AsyncStatus.Started) Thread.Sleep(20);
        if (op.Status == AsyncStatus.Completed) return op.GetResults();
        throw op.ErrorCode;
    }

    private static void Wait(IAsyncAction op)
    {
        while (op.Status == AsyncStatus.Started) Thread.Sleep(20);
        if (op.Status == AsyncStatus.Completed) return;
        throw op.ErrorCode;
    }

    private static void Wait<P>(IAsyncActionWithProgress<P> op)
    {
        while (op.Status == AsyncStatus.Started) Thread.Sleep(20);
        if (op.Status == AsyncStatus.Completed) return;
        throw op.ErrorCode;
    }

    private static T Wait<T, P>(IAsyncOperationWithProgress<T, P> op)
    {
        while (op.Status == AsyncStatus.Started) Thread.Sleep(20);
        if (op.Status == AsyncStatus.Completed) return op.GetResults();
        throw op.ErrorCode;
    }
}
