using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace HafifMuzik
{
    /// <summary>
    /// İçine konan işlemleri ve onların alt işlemlerini, uygulama çökse bile kapatır.
    /// Bu sayede arkada sahipsiz bir mpv kalıp RAM yemez.
    /// </summary>
    sealed class ProcessJob : IDisposable
    {
        const int ExtendedLimitInformation = 9;
        const uint KillOnJobClose = 0x2000;

        [StructLayout(LayoutKind.Sequential)]
        struct BasicLimits
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ExtendedLimits
        {
            public BasicLimits Basic;
            public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemory, PeakJobMemory;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll")]
        static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, int size);
        [DllImport("kernel32.dll")]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        IntPtr handle;

        public ProcessJob()
        {
            handle = CreateJobObject(IntPtr.Zero, null);
            ExtendedLimits limits = new ExtendedLimits();
            limits.Basic.LimitFlags = KillOnJobClose;
            SetInformationJobObject(handle, ExtendedLimitInformation, ref limits, Marshal.SizeOf(limits));
        }

        public void Add(Process p)
        {
            AssignProcessToJobObject(handle, p.Handle);
        }

        public void Dispose()
        {
            IntPtr h = Interlocked.Exchange(ref handle, IntPtr.Zero);
            if (h != IntPtr.Zero) CloseHandle(h);
        }
    }

    static class Memory
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Counters
        {
            public int Size, PageFaults;
            public UIntPtr PeakWorkingSet, WorkingSet, QuotaPeakPaged, QuotaPaged, QuotaPeakNonPaged, QuotaNonPaged, Pagefile, PeakPagefile;
        }

        [DllImport("psapi.dll")]
        static extern bool GetProcessMemoryInfo(IntPtr process, ref Counters counters, int size);
        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        /// <summary>Process.WorkingSet64 her okumada sistemdeki bütün işlemleri tarar; bu yalnızca istenene bakar.</summary>
        public static long Of(IntPtr process)
        {
            Counters c = new Counters();
            c.Size = Marshal.SizeOf(c);
            return GetProcessMemoryInfo(process, ref c, c.Size) ? (long)c.WorkingSet.ToUInt64() : 0;
        }

        public static long OfSelf() { return Of(GetCurrentProcess()); }
    }

    /// <summary>yt-dlp, ffmpeg ve deno'yu resmi sayfalarından indirir, SHA-256 özetlerini doğrular.</summary>
    sealed class Components
    {
        const string DenoUrl = "https://github.com/denoland/deno/releases/download/v2.9.10/deno-x86_64-pc-windows-msvc.zip";
        const string DenoHash = "a450f28de01bcad49005eb4a1963883e871c19a0a1f642292882e5d079f3482d";
        const string YtDlpBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
        const string YtDlpZip = "yt-dlp_win.zip";
        const string FfmpegUrl = "https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip";
        const string FfmpegHash = "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";

        readonly string bin;
        public readonly string YtDlp, Folder;
        readonly string deno, ffmpeg, ffprobe, ytDlpDir;

        public Components(string dataDir)
        {
            bin = Path.Combine(dataDir, "bin");
            Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Hafif Müzik");
            deno = Path.Combine(bin, "deno.exe");
            ffmpeg = Path.Combine(bin, "ffmpeg.exe");
            ffprobe = Path.Combine(bin, "ffprobe.exe");
            ytDlpDir = Path.Combine(bin, "yt-dlp");
            YtDlp = Path.Combine(ytDlpDir, "yt-dlp.exe");
        }

        public bool Ready
        {
            get { return File.Exists(deno) && File.Exists(ffmpeg) && File.Exists(ffprobe) && File.Exists(YtDlp); }
        }

        public ProcessStartInfo StartInfo(string exe, string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(exe, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = bin;
            info.EnvironmentVariables["PATH"] = ytDlpDir + ";" + bin + ";" + Environment.GetEnvironmentVariable("PATH");
            return info;
        }

        /// <summary>Eksik parçaları indirir. progress: (açıklama, 0-1 arası ilerleme).</summary>
        public void Install(Action<string, double> progress)
        {
            Directory.CreateDirectory(bin);
            Directory.CreateDirectory(Folder);
            if (!File.Exists(YtDlp))
                InstallYtDlp(delegate(double p) { progress("İndirme motoru geliyor (1/3)", p); });
            if (!File.Exists(ffmpeg) || !File.Exists(ffprobe))
                InstallFfmpeg(delegate(double p) { progress("Dönüştürücü geliyor (2/3)", p); });
            if (!File.Exists(deno))
                InstallSingle(DenoUrl, DenoHash, "deno.exe", deno, delegate(double p) { progress("Yardımcı parça geliyor (3/3)", p); });
        }

        public void InstallYtDlp(Action<double> progress)
        {
            string hash = null;
            using (WebClient web = new WebClient())
                foreach (string line in web.DownloadString(YtDlpBase + "SHA2-256SUMS").Split('\n'))
                {
                    string[] p = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 2 && p[1] == YtDlpZip) hash = p[0];
                }
            if (hash == null) throw new InvalidDataException("yt-dlp doğrulama özeti bulunamadı.");

            string fresh = ytDlpDir + ".yeni", old = ytDlpDir + ".eski";
            DeleteDir(fresh);
            DeleteDir(old);
            string zip = Download(YtDlpBase + YtDlpZip, hash, progress);
            try { ZipFile.ExtractToDirectory(zip, fresh); }
            finally { File.Delete(zip); }

            // Klasör yeniden adlandırma ya tamamen olur ya hiç olmaz; dosyalar kullanımdaysa eski sürüm sağlam kalır.
            if (Directory.Exists(ytDlpDir)) Directory.Move(ytDlpDir, old);
            Directory.Move(fresh, ytDlpDir);
            try { DeleteDir(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        void InstallFfmpeg(Action<double> progress)
        {
            string zip = Download(FfmpegUrl, FfmpegHash, progress);
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zip))
                {
                    ExtractNamed(archive, "ffmpeg.exe", ffmpeg);
                    ExtractNamed(archive, "ffprobe.exe", ffprobe);
                }
            }
            finally { File.Delete(zip); }
        }

        static void ExtractNamed(ZipArchive archive, string fileName, string target)
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (!entry.FullName.Replace('\\', '/').EndsWith("/bin/" + fileName, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(entry.Name, fileName, StringComparison.OrdinalIgnoreCase))
                    continue;
                entry.ExtractToFile(target + ".yeni", true);
                if (File.Exists(target)) File.Delete(target);
                File.Move(target + ".yeni", target);
                return;
            }
            throw new InvalidDataException(fileName + " arşivde yok.");
        }

        void InstallSingle(string url, string hash, string entryName, string target, Action<double> progress)
        {
            string zip = Download(url, hash, progress);
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zip))
                {
                    ZipArchiveEntry entry = archive.GetEntry(entryName);
                    if (entry == null) throw new InvalidDataException(entryName + " arşivde yok.");
                    entry.ExtractToFile(target + ".yeni", true);
                }
                File.Move(target + ".yeni", target);
            }
            finally { File.Delete(zip); }
        }

        string Download(string url, string expectedHash, Action<double> progress)
        {
            string path = Path.Combine(bin, Path.GetFileName(new Uri(url).LocalPath) + ".indiriliyor");
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "HafifMuzik";
            request.ReadWriteTimeout = 30000;
            using (SHA256 sha = SHA256.Create())
            {
                using (WebResponse response = request.GetResponse())
                using (Stream input = response.GetResponseStream())
                using (FileStream output = File.Create(path))
                {
                    byte[] buffer = new byte[81920];
                    long done = 0, total = response.ContentLength;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        sha.TransformBlock(buffer, 0, read, null, 0);
                        done += read;
                        if (total > 0) progress((double)done / total);
                    }
                    sha.TransformFinalBlock(buffer, 0, 0);
                }
                string actual = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                if (actual != expectedHash.ToLowerInvariant())
                {
                    File.Delete(path);
                    throw new InvalidDataException("İndirilen dosya doğrulanamadı: " + Path.GetFileName(url));
                }
            }
            return path;
        }

        static void DeleteDir(string dir)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    /// <summary>Tek bir arama ya da liste sorgusu. yt-dlp yalnızca sorgu sürerken çalışır.</summary>
    sealed class Query
    {
        const int SearchCount = 20;
        const int PlaylistLimit = 300;

        readonly ProcessJob job = new ProcessJob();
        volatile bool cancelled;

        /// <summary>done arka plan iş parçacığında çağrılır: (sonuçlar, ham hata ya da null).</summary>
        public static Query Start(Components components, string input, Action<Query, List<Track>, string> done)
        {
            Query q = new Query();
            Thread t = new Thread(delegate() { q.Run(components, input, done); });
            t.IsBackground = true;
            t.Start();
            return q;
        }

        public void Cancel()
        {
            cancelled = true;
            job.Dispose();
        }

        void Run(Components components, string input, Action<Query, List<Track>, string> done)
        {
            List<Track> tracks = new List<Track>();
            string error = null;
            try
            {
                string args = "--ignore-config --no-warnings --encoding utf-8 --flat-playlist --playlist-end " + PlaylistLimit
                    + " --print " + TextUtil.QuoteArg("%(id)s\t%(title)s\t%(channel,uploader|)s\t%(duration|0)s")
                    + " -- " + TextUtil.QuoteArg(TextUtil.ToTarget(input, SearchCount));
                ProcessStartInfo info = components.StartInfo(components.YtDlp, args);
                info.RedirectStandardOutput = info.RedirectStandardError = true;
                info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;

                StringBuilder stderr = new StringBuilder();
                using (Process p = Process.Start(info))
                {
                    job.Add(p);
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { stderr.AppendLine(e.Data); };
                    p.BeginErrorReadLine();
                    string line;
                    while ((line = p.StandardOutput.ReadLine()) != null)
                    {
                        Track track = Track.Parse(line);
                        if (track != null) tracks.Add(track);
                    }
                    p.WaitForExit();
                    if (p.ExitCode != 0 && tracks.Count == 0) error = stderr.ToString();
                }
            }
            catch (Exception ex) { error = ex.Message; }
            finally { job.Dispose(); }
            if (!cancelled) done(this, tracks, error);
        }
    }


    /// <summary>Seçilen kaydı istenen biçimde indirir. Aynı anda tek indirme çalışır.</summary>
    sealed class DownloadJob
    {
        readonly ProcessJob job = new ProcessJob();
        volatile bool cancelled;

        public static DownloadJob Start(Components components, Track track, string format,
            Action<double, string> progress, Action<string, string> done)
        {
            DownloadJob job = new DownloadJob();
            Thread t = new Thread(delegate() { job.Run(components, track, format, progress, done); });
            t.IsBackground = true;
            t.Start();
            return job;
        }

        public void Cancel()
        {
            cancelled = true;
            job.Dispose();
        }

        void Run(Components components, Track track, string format, Action<double, string> progress, Action<string, string> done)
        {
            string error = null, saved = null;
            try
            {
                Directory.CreateDirectory(components.Folder);
                string output = Path.Combine(components.Folder, "%(title).180B [%(id)s].%(ext)s");
                // ffmpeg, yt-dlp klasörünün bir üstündeki bin klasöründedir.
                string bin = Path.GetDirectoryName(Path.GetDirectoryName(components.YtDlp));
                StringBuilder args = new StringBuilder();
                args.Append("--ignore-config --no-warnings --newline --no-mtime --no-playlist --encoding utf-8 ");
                args.Append("--ffmpeg-location ").Append(TextUtil.QuoteArg(bin));
                args.Append(" -o ").Append(TextUtil.QuoteArg(output));
                if (Formats.IsAudio(format))
                    args.Append(" -x --audio-format ").Append(format).Append(" --audio-quality 0");
                else if (format == "mp4")
                    args.Append(" -f ").Append(TextUtil.QuoteArg("bv*[ext=mp4]+ba[ext=m4a]/b[ext=mp4]/bv*+ba/b")).Append(" --merge-output-format mp4");
                else
                    args.Append(" -f ").Append(TextUtil.QuoteArg("bv*+ba/b")).Append(" --merge-output-format ").Append(format);
                args.Append(" --print after_move:filepath -- ").Append(TextUtil.QuoteArg(track.Url));

                ProcessStartInfo info = components.StartInfo(components.YtDlp, args.ToString());
                info.RedirectStandardOutput = info.RedirectStandardError = true;
                info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
                StringBuilder stderr = new StringBuilder();
                using (Process p = Process.Start(info))
                {
                    job.Add(p);
                    p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        if (File.Exists(e.Data)) saved = e.Data;
                    };
                    p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        stderr.AppendLine(e.Data);
                        double part = TextUtil.ProgressOf(e.Data);
                        if (part >= 0) progress(part, "İndiriliyor");
                        else if (e.Data.IndexOf("[ExtractAudio]", StringComparison.OrdinalIgnoreCase) >= 0
                            || e.Data.IndexOf("[Merger]", StringComparison.OrdinalIgnoreCase) >= 0)
                            progress(1, "Dönüştürülüyor");
                    };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    p.WaitForExit();
                    if (cancelled) return;
                    if (p.ExitCode != 0 || saved == null || !File.Exists(saved))
                        error = stderr.Length > 0 ? stderr.ToString() : "Dosya oluşmadı.";
                }
            }
            catch (Exception ex) { if (!cancelled) error = ex.Message; }
            finally { job.Dispose(); }
            if (!cancelled) done(saved, error);
        }
    }
}
