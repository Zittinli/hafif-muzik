using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace HafifMuzik
{
    public sealed class Track
    {
        static readonly Regex IdPattern = new Regex("^[A-Za-z0-9_-]{11}$");

        public string Id;
        public string Title;
        public string Channel;
        public int Seconds;

        public string Url
        {
            get { return "https://www.youtube.com/watch?v=" + Id; }
        }

        public static Track Parse(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string[] p = line.Split('\t');
            if (p.Length < 4 || !IdPattern.IsMatch(p[0])) return null;
            if (p[1] == "[Private video]" || p[1] == "[Deleted video]") return null;

            double seconds;
            double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds);
            return new Track { Id = p[0], Title = p[1], Channel = p[2], Seconds = (int)seconds };
        }
    }

    public sealed class SavedFile
    {
        public string Path;
        public string Name;
        public string Format;
        public long Bytes;
        public DateTime SavedAt;

        public static List<SavedFile> List(string dir)
        {
            List<SavedFile> files = new List<SavedFile>();
            if (!Directory.Exists(dir)) return files;
            foreach (string path in Directory.GetFiles(dir))
            {
                string ext = System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
                if (Array.IndexOf(Formats.Extensions, ext) < 0) continue;
                FileInfo info = new FileInfo(path);
                files.Add(new SavedFile
                {
                    Path = path,
                    Name = System.IO.Path.GetFileNameWithoutExtension(path),
                    Format = ext,
                    Bytes = info.Length,
                    SavedAt = info.LastWriteTime
                });
            }
            files.Sort(delegate(SavedFile a, SavedFile b) { return b.SavedAt.CompareTo(a.SavedAt); });
            return files;
        }
    }

    public static class Formats
    {
        public static readonly string[] All = { "mp3", "m4a", "opus", "wav", "flac", "mp4", "webm", "mkv" };
        public static readonly string[] Extensions = All;

        public static bool IsAudio(string format)
        {
            return format == "mp3" || format == "m4a" || format == "opus" || format == "wav" || format == "flac";
        }

        public static bool IsKnown(string format)
        {
            return Array.IndexOf(All, format) >= 0;
        }
    }

    public static class TextUtil
    {
        public static string Duration(double seconds)
        {
            if (seconds <= 0 || double.IsNaN(seconds)) return "";
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1
                ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        public static string Size(long bytes)
        {
            if (bytes < 1024 * 1024) return Math.Max(1, bytes / 1024) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.GetCultureInfo("tr-TR")) + " MB";
        }

        /// <summary>
        /// Metni Windows'un argüman ayrıştırma kurallarına göre tek bir argüman yapar.
        /// Bu olmazsa kutuya yazılan bir tırnak, yt-dlp'ye ek parametre geçirebilir.
        /// </summary>
        public static string QuoteArg(string arg)
        {
            StringBuilder sb = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') sb.Append('\\', slashes * 2 + 1);
                else sb.Append('\\', slashes);
                slashes = 0;
                sb.Append(c);
            }
            return sb.Append('\\', slashes * 2).Append('"').ToString();
        }

        /// <summary>
        /// Kutuya yazılanı yt-dlp hedefine çevirir. Yalnızca YouTube bağlantıları adres sayılır;
        /// geri kalan her şey aramaya gider.
        /// </summary>
        public static string ToTarget(string input, int searchCount)
        {
            string s = (input ?? "").Trim();
            Uri uri;
            string candidate = Regex.IsMatch(s, "^(www\\.|m\\.|music\\.)?(youtube\\.com|youtu\\.be)/", RegexOptions.IgnoreCase)
                ? "https://" + s : s;
            if (Uri.TryCreate(candidate, UriKind.Absolute, out uri)
                && (uri.Scheme == "https" || uri.Scheme == "http")
                && IsYouTubeHost(uri.Host))
                return uri.AbsoluteUri;
            return "ytsearch" + searchCount + ":" + s;
        }

        static bool IsYouTubeHost(string host)
        {
            host = host.ToLowerInvariant();
            return host == "youtu.be" || host == "youtube.com" || host.EndsWith(".youtube.com");
        }

        /// <summary>yt-dlp'nin ilerleme satırından 0-1 arası oranı okur. Satır ilerleme değilse -1 döner.</summary>
        public static double ProgressOf(string line)
        {
            if (string.IsNullOrEmpty(line)) return -1;
            Match m = Regex.Match(line, @"\[download\]\s+(\d+(?:\.\d+)?)%");
            if (!m.Success) return -1;
            double percent;
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out percent)) return -1;
            return Math.Max(0, Math.Min(1, percent / 100.0));
        }

        public static string FriendlyError(string raw)
        {
            string s = (raw ?? "").ToLowerInvariant().Replace('\u2019', '\'');
            if (s.Contains("not a bot") || s.Contains("http error 429"))
                return "YouTube isteği engelledi. VPN varsa kapat, biraz sonra dene.";
            if (s.Contains("getaddrinfo") || s.Contains("failed to resolve") || s.Contains("timed out") || s.Contains("unable to connect"))
                return "İnternete ulaşılamıyor. Bağlantını kontrol et.";
            if (s.Contains("private") || s.Contains("playlist does not exist"))
                return "Bulunamadı ya da gizli. Listeni \"liste dışı\" yaparsan açılır.";
            if (s.Contains("video unavailable") || s.Contains("not available"))
                return "Bu kayıt kaldırılmış ya da ülkende açılmıyor.";
            if (s.Contains("confirm your age"))
                return "Bu kayıt yaş sınırlı olduğu için hesapsız indirilemiyor.";
            if (s.Contains("ffmpeg") || s.Contains("ffprobe"))
                return "Dönüştürücü eksik. Menüden kurulumu yeniden dene.";
            return "İndirilemedi. Tekrarlarsa menüden YouTube desteğini güncelle.";
        }
    }
}
