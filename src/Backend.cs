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

    /// <summary>mpv, yt-dlp ve deno'yu resmi GitHub sayfalarından indirir, SHA-256 özetlerini doğrular.</summary>
    sealed class Components
    {
        const string MpvUrl = "https://github.com/mpv-player/mpv/releases/download/v0.42.0/mpv-v0.42.0-x86_64-w64-mingw32-full.zip";
        const string MpvHash = "c7d4ff6a67dd33659f71d81efa56335fea2213c7522fd67235f3abf0d9ea1dbd";
        const string DenoUrl = "https://github.com/denoland/deno/releases/download/v2.9.10/deno-x86_64-pc-windows-msvc.zip";
        const string DenoHash = "a450f28de01bcad49005eb4a1963883e871c19a0a1f642292882e5d079f3482d";
        const string YtDlpBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
        const string YtDlpZip = "yt-dlp_win.zip";

        readonly string bin;
        public readonly string Mpv, YtDlp;
        readonly string deno, ytDlpDir;

        public Components(string dataDir)
        {
            bin = Path.Combine(dataDir, "bin");
            Mpv = Path.Combine(bin, "mpv.exe");
            deno = Path.Combine(bin, "deno.exe");
            ytDlpDir = Path.Combine(bin, "yt-dlp");
            YtDlp = Path.Combine(ytDlpDir, "yt-dlp.exe");
        }

        public bool Ready
        {
            get { return File.Exists(Mpv) && File.Exists(deno) && File.Exists(YtDlp); }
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
            if (!File.Exists(Mpv))
                InstallSingle(MpvUrl, MpvHash, "mpv.exe", Mpv, delegate(double p) { progress("Müzik oynatıcı indiriliyor (1/3)", p); });
            if (!File.Exists(YtDlp))
                InstallYtDlp(delegate(double p) { progress("YouTube desteği indiriliyor (2/3)", p); });
            if (!File.Exists(deno))
                InstallSingle(DenoUrl, DenoHash, "deno.exe", deno, delegate(double p) { progress("Yardımcı parça indiriliyor (3/3)", p); });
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

    /// <summary>Penceresiz mpv'yi adlandırılmış kanal üzerinden JSON komutlarıyla yönetir.</summary>
    sealed class Player : IDisposable
    {
        readonly Components components;
        readonly Action<Action> post;
        readonly object writeLock = new object();
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly Dictionary<int, Action<object>> replies = new Dictionary<int, Action<object>>();

        ProcessJob job;
        Process process;
        NamedPipeClientStream pipe;
        int nextRequest, volume;
        int currentEntry = -1;
        string lastLog;
        bool disposed, starting;
        Track pending;

        public double Position { get; private set; }
        public double Duration { get; private set; }
        public bool Paused { get; private set; }
        public bool Loading { get; private set; }
        public bool Active { get; private set; }

        public event Action Changed;
        public event Action Finished;
        public event Action<string> Failed;

        /// <summary>post, verilen işi arayüz iş parçacığında çalıştırır; bütün durum yalnızca orada değişir.</summary>
        public Player(Components components, Action<Action> post)
        {
            this.components = components;
            this.post = post;
        }

        public long MemoryBytes
        {
            get { return process == null ? 0 : Memory.Of(process.Handle); }
        }

        public void Play(Track track, int volume)
        {
            this.volume = volume;
            Active = Loading = true;
            Paused = false;
            Position = 0;
            Duration = track.Seconds;
            lastLog = null;
            pending = track;
            if (pipe != null) LoadPending();
            else if (!starting) Launch();
            Raise(Changed);
        }

        void LoadPending()
        {
            // Yanıt gelene kadar -1: önceki parçanın kapanış olayı yeni parçanınki sanılmasın.
            currentEntry = -1;
            Send(null, "set_property", "pause", false);
            Send(delegate(object data)
            {
                Dictionary<string, object> d = data as Dictionary<string, object>;
                if (d != null && d.ContainsKey("playlist_entry_id")) currentEntry = Convert.ToInt32(d["playlist_entry_id"]);
            }, "loadfile", "ytdl://" + pending.Url, "replace");
        }

        /// <summary>mpv ilk şarkıda başlatılır. Yavaş bilgisayarda pencere donmasın diye bağlantı arka planda kurulur.</summary>
        void Launch()
        {
            starting = true;
            string name = "hafifmuzik-" + Guid.NewGuid().ToString("N");
            string args = "--no-config --idle=yes --no-video --no-terminal --audio-display=no"
                + " --osc=no --load-stats-overlay=no --load-console=no --load-commands=no --load-select=no"
                + " --load-positioning=no --load-auto-profiles=no --load-scripts=no"
                + " --input-default-bindings=no --input-media-keys=no --media-controls=no"
                + " --demuxer-max-bytes=16MiB --demuxer-max-back-bytes=4MiB"
                + " --ytdl-format=bestaudio/best --ytdl-raw-options=ignore-config="
                + " --audio-client-name=" + TextUtil.QuoteArg("Hafif Müzik")
                + @" --input-ipc-server=\\.\pipe\" + name;

            Thread t = new Thread(delegate()
            {
                ProcessJob newJob = new ProcessJob();
                Process newProcess = null;
                NamedPipeClientStream newPipe = null;
                try
                {
                    newProcess = Process.Start(components.StartInfo(components.Mpv, args));
                    newJob.Add(newProcess);
                    newPipe = Connect(name, newProcess);
                }
                catch (Exception ex)
                {
                    newJob.Dispose();
                    string message = ex.Message;
                    post(delegate { starting = false; if (!disposed) Fail(message); });
                    return;
                }
                post(delegate
                {
                    starting = false;
                    if (disposed) { newPipe.Dispose(); newJob.Dispose(); return; }
                    job = newJob;
                    process = newProcess;
                    pipe = newPipe;
                    Thread reader = new Thread(delegate() { ReadLoop(newPipe); });
                    reader.IsBackground = true;
                    reader.Start();
                    Send(null, "observe_property", 1, "pause");
                    Send(null, "observe_property", 2, "duration");
                    Send(null, "request_log_messages", "error");
                    Send(null, "set_property", "volume", volume);
                    LoadPending();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        static NamedPipeClientStream Connect(string name, Process process)
        {
            NamedPipeClientStream p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            DateTime limit = DateTime.UtcNow.AddSeconds(30);
            while (true)
            {
                try { p.Connect(500); return p; }
                catch (Exception ex)
                {
                    if (!(ex is TimeoutException || ex is IOException)) throw;
                    if (process.HasExited || DateTime.UtcNow > limit)
                    {
                        p.Dispose();
                        throw new IOException("Oynatıcı başlatılamadı.");
                    }
                    Thread.Sleep(50);
                }
            }
        }

        public void TogglePause()
        {
            if (Active) Send(null, "set_property", "pause", !Paused);
        }

        public void Seek(double seconds)
        {
            if (!Active || Loading) return;
            Position = seconds;
            Send(null, "seek", seconds, "absolute");
        }

        public void SetVolume(int volume)
        {
            this.volume = volume;
            Send(null, "set_property", "volume", volume);
        }

        public void PollPosition()
        {
            if (!Active || Loading || Paused) return;
            Send(delegate(object data) { if (data != null) Position = Convert.ToDouble(data); }, "get_property", "time-pos");
        }

        void Send(Action<object> reply, params object[] command)
        {
            NamedPipeClientStream p = pipe;
            if (p == null) return;
            int id = ++nextRequest;
            if (reply != null) replies[id] = reply;
            Dictionary<string, object> message = new Dictionary<string, object>();
            message["command"] = command;
            message["request_id"] = id;
            byte[] bytes = Encoding.UTF8.GetBytes(json.Serialize(message) + "\n");
            try { lock (writeLock) { p.Write(bytes, 0, bytes.Length); p.Flush(); } }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }

        void ReadLoop(NamedPipeClientStream source)
        {
            JavaScriptSerializer parser = new JavaScriptSerializer();
            try
            {
                using (StreamReader reader = new StreamReader(source, new UTF8Encoding(false)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        Dictionary<string, object> m = parser.DeserializeObject(line) as Dictionary<string, object>;
                        if (m != null) post(delegate { if (pipe == source) Handle(m); });
                    }
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            post(delegate
            {
                if (disposed || pipe != source) return;
                bool wasActive = Active;
                Shutdown();
                if (wasActive) Fail("Oynatıcı beklenmedik şekilde kapandı.");
            });
        }

        void Handle(Dictionary<string, object> m)
        {
            object value;
            if (!m.TryGetValue("event", out value))
            {
                Action<object> reply;
                int id = m.TryGetValue("request_id", out value) ? Convert.ToInt32(value) : 0;
                if (!replies.TryGetValue(id, out reply)) return;
                replies.Remove(id);
                m.TryGetValue("data", out value);
                reply(value);
                return;
            }

            switch ((string)value)
            {
                case "property-change":
                    m.TryGetValue("data", out value);
                    if ((string)m["name"] == "pause" && value is bool) Paused = (bool)value;
                    if ((string)m["name"] == "duration" && value != null) Duration = Convert.ToDouble(value);
                    Raise(Changed);
                    break;
                case "playback-restart":
                    if (!Active) break;
                    Loading = false;
                    Raise(Changed);
                    break;
                case "log-message":
                    lastLog = (lastLog + " " + m["text"]).Trim();
                    break;
                case "end-file":
                    if (!m.TryGetValue("playlist_entry_id", out value) || Convert.ToInt32(value) != currentEntry) break;
                    string reason = (string)m["reason"];
                    if (reason == "eof")
                    {
                        Active = Loading = false;
                        Raise(Changed);
                        Raise(Finished);
                    }
                    else if (reason == "error") Fail(lastLog);
                    break;
            }
        }

        void Fail(string raw)
        {
            Active = Loading = false;
            Raise(Changed);
            if (Failed != null) Failed(raw);
        }

        static void Raise(Action handler)
        {
            if (handler != null) handler();
        }

        void Shutdown()
        {
            NamedPipeClientStream p = pipe;
            pipe = null;
            replies.Clear();
            if (p != null) p.Dispose();
            if (job != null) job.Dispose();
            job = null;
            if (process != null) process.Dispose();
            process = null;
        }

        public void Dispose()
        {
            disposed = true;
            Shutdown();
        }
    }
}
