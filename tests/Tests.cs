using System;
using System.IO;
using HafifMuzik;

static class Tests
{
    static int failed;

    static void Equal(string name, object expected, object actual)
    {
        bool ok = Equals(expected, actual);
        if (!ok) failed++;
        Console.WriteLine((ok ? "geçti  " : "KALDI  ") + name + (ok ? "" : "\n   beklenen: " + expected + "\n   gelen:    " + actual));
    }

    static int Main()
    {
        Equal("düz metin aranır", "ytsearch5:barış manço", TextUtil.ToTarget("  barış manço ", 5));
        Equal("müzik listesi bağlantısı", "https://music.youtube.com/playlist?list=PL1", TextUtil.ToTarget("https://music.youtube.com/playlist?list=PL1", 5));
        Equal("https'siz bağlantı", "https://youtu.be/abc", TextUtil.ToTarget("youtu.be/abc", 5));
        Equal("başka site adres sayılmaz", "ytsearch5:https://ornek.com/x", TextUtil.ToTarget("https://ornek.com/x", 5));
        Equal("taklit alan adı adres sayılmaz", "ytsearch5:https://youtube.com.kotu.net/", TextUtil.ToTarget("https://youtube.com.kotu.net/", 5));
        Equal("yerel dosya adres sayılmaz", "ytsearch5:file:///C:/x", TextUtil.ToTarget("file:///C:/x", 5));

        Equal("tırnak kaçışı", "\"a\\\" --exec b\"", TextUtil.QuoteArg("a\" --exec b"));
        Equal("sondaki ters bölü", "\"a\\\\\"", TextUtil.QuoteArg("a\\"));
        Equal("ters bölü + tırnak", "\"\\\\\\\"\"", TextUtil.QuoteArg("\\\""));

        Track t = Track.Parse("yw_azIKC9UY\tDönence\tAnadolu Rock\t409.0");
        Equal("başlık", "Dönence", t.Title);
        Equal("süre", 409, t.Seconds);
        Equal("kanal sonucu atlanır", null, Track.Parse("UCabcdefghijklmnopqrstuv\tKanal\t\t0"));
        Equal("silinmiş video atlanır", null, Track.Parse("yw_azIKC9UY\t[Deleted video]\t\t0"));
        Equal("eksik satır atlanır", null, Track.Parse("bozuk"));

        Equal("kısa süre", "6:49", TextUtil.Duration(409));
        Equal("uzun süre", "1:01:05", TextUtil.Duration(3665));

        string dir = Path.Combine(Path.GetTempPath(), "hm-" + Guid.NewGuid().ToString("N"));
        Store s = new Store(dir);
        s.ToggleFavorite(t);
        s.ToggleFavorite(new Track { Id = "aRsi3SHma6c", Title = "Sekmeli\tbaşlık", Channel = null, Seconds = 1 });
        Store again = new Store(dir);
        Equal("favoriler kalıcı", 2, again.Favorites.Count);
        Equal("sekme temizlenir", "Sekmeli başlık", again.Favorites[0].Title);
        again.ToggleFavorite(again.Favorites[0]);
        Equal("favori kaldırılır", "yw_azIKC9UY", new Store(dir).Favorites[0].Id);
        Directory.Delete(dir, true);

        Console.WriteLine(failed == 0 ? "Hepsi geçti." : failed + " test kaldı.");
        return failed;
    }
}
