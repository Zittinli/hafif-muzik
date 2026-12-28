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

        public string ToLine()
        {
            return string.Join("\t", new[]
            {
                Id, Clean(Title), Clean(Channel), Seconds.ToString(CultureInfo.InvariantCulture)
            });
        }

        /// <summary>Geçersiz ya da oynatılamayacak satırlarda null döner (kanal sonuçları, silinmiş videolar).</summary>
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

        static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }
    }

    public static class TextUtil
    {
        public static string Duration(double seconds)
        {
            if (seconds <= 0 || double.IsNaN(seconds)) return "0:00";
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1
                ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        /// <summary>
        /// Metni Windows'un argüman ayrıştırma kurallarına göre tek bir argüman yapar.
        /// Bu olmazsa aramaya yazılan bir tırnak işareti, yt-dlp'ye ek parametre geçirebilir.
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
        /// yt-dlp yüzlerce siteyi açabildiği için geri kalan her şey aramaya gider.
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

        public static string FriendlyError(string raw)
        {
            string s = (raw ?? "").ToLowerInvariant().Replace('\u2019', '\'');
            if (s.Contains("not a bot") || s.Contains("http error 429"))
                return "YouTube bu bağlantıdan gelen istekleri geçici olarak engelledi. VPN açıksa kapatıp biraz sonra dene.";
            if (s.Contains("getaddrinfo") || s.Contains("failed to resolve") || s.Contains("timed out") || s.Contains("unable to connect"))
                return "İnternete ulaşılamıyor. Bağlantını kontrol et.";
            if (s.Contains("private") || s.Contains("playlist does not exist"))
                return "Bu içerik gizli. Listeyi \"liste dışı\" ya da \"herkese açık\" yaparsan açılır.";
            if (s.Contains("video unavailable") || s.Contains("not available"))
                return "Bu şarkı kaldırılmış ya da bulunduğun ülkede açılmıyor.";
            if (s.Contains("confirm your age"))
                return "Bu şarkı yaş sınırlı olduğu için hesapsız açılmıyor.";
            return "Açılamadı. Tekrarlarsa sağ üstteki menüden \"YouTube desteğini güncelle\"yi dene.";
        }
    }

    public sealed class Store
    {
        readonly string favoritesPath;
        readonly string volumePath;
        public readonly List<Track> Favorites = new List<Track>();
        public int Volume = 70;

        public Store(string dir)
        {
            Directory.CreateDirectory(dir);
            favoritesPath = Path.Combine(dir, "favoriler.txt");
            volumePath = Path.Combine(dir, "ses.txt");

            if (File.Exists(favoritesPath))
                foreach (string line in File.ReadAllLines(favoritesPath, Encoding.UTF8))
                {
                    Track t = Track.Parse(line);
                    if (t != null) Favorites.Add(t);
                }

            int v;
            if (File.Exists(volumePath) && int.TryParse(File.ReadAllText(volumePath), out v))
                Volume = Math.Max(0, Math.Min(100, v));
        }

        public bool IsFavorite(Track t)
        {
            return t != null && Favorites.Exists(delegate(Track f) { return f.Id == t.Id; });
        }

        public void ToggleFavorite(Track t)
        {
            if (Favorites.RemoveAll(delegate(Track f) { return f.Id == t.Id; }) == 0)
                Favorites.Insert(0, t);

            // Yazma yarıda kesilirse eski liste kaybolmasın diye önce geçici dosyaya yazılır.
            string temp = favoritesPath + ".yeni";
            File.WriteAllLines(temp, Favorites.ConvertAll(delegate(Track f) { return f.ToLine(); }), new UTF8Encoding(false));
            if (File.Exists(favoritesPath)) File.Replace(temp, favoritesPath, null);
            else File.Move(temp, favoritesPath);
        }

        public void SaveVolume()
        {
            File.WriteAllText(volumePath, Volume.ToString(CultureInfo.InvariantCulture));
        }
    }
}
