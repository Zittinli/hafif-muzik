using System;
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

        Equal("tırnak kaçışı", "\"a\\\" --exec b\"", TextUtil.QuoteArg("a\" --exec b"));
        Equal("sondaki ters bölü", "\"a\\\\\"", TextUtil.QuoteArg("a\\"));

        Equal("ilerleme okunur", 0.423, Math.Round(TextUtil.ProgressOf("[download]  42.3% of 3.10MiB at 1MiB/s"), 3));
        Equal("ilerleme değil", -1.0, TextUtil.ProgressOf("[ExtractAudio] Destination: a.mp3"));

        Equal("mp3 ses", true, Formats.IsAudio("mp3"));
        Equal("mp4 ses değil", false, Formats.IsAudio("mp4"));
        Equal("bilinen biçim", true, Formats.IsKnown("webm"));
        Equal("bilinmeyen biçim", false, Formats.IsKnown("exe"));

        Track t = Track.Parse("yw_azIKC9UY\tDönence\tAnadolu Rock\t409.0");
        Equal("başlık", "Dönence", t.Title);
        Equal("kanal sonucu atlanır", null, Track.Parse("UCabcdefghijklmnopqrstuv\tKanal\t\t0"));

        Equal("boyut", "1,5 MB", TextUtil.Size(1572864));

        Console.WriteLine(failed == 0 ? "Hepsi geçti." : failed + " test kaldı.");
        return failed;
    }
}
