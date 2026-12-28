using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace HafifMuzik
{
    /// <summary>
    /// Uygulamayı veri klasörüne kopyalar ve masaüstü kısayolunu o kopyaya bağlar.
    /// Böylece indirilen klasör silinse ya da taşınsa da kısayol çalışır.
    /// </summary>
    static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        // Yöntem sırası COM arayüzünün kendisidir; kullanılmayanlar da yerinde durmalı.
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        static string InstalledPath(string dataDir) { return Path.Combine(dataDir, "HafifMuzik.exe"); }

        /// <summary>
        /// Kopyayı güncel tutar. Kısayolu yalnızca ilk kopyada oluşturur; kullanıcı silerse her açılışta geri gelmez.
        /// Yeni kısayol oluştuysa true döner.
        /// </summary>
        public static bool Install(string dataDir, string runningExe)
        {
            bool first = !File.Exists(InstalledPath(dataDir));
            CopySelf(dataDir, runningExe);
            if (first) Create(dataDir, runningExe);
            return first;
        }

        public static void Create(string dataDir, string runningExe)
        {
            CopySelf(dataDir, runningExe);
            string target = InstalledPath(dataDir);
            IShellLinkW link = (IShellLinkW)new ShellLink();
            link.SetPath(target);
            link.SetWorkingDirectory(dataDir);
            link.SetIconLocation(target, 0);
            link.SetDescription("Tarayıcı açmadan YouTube'dan müzik dinle");
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            ((IPersistFile)link).Save(Path.Combine(desktop, "Hafif Müzik.lnk"), true);
            Marshal.ReleaseComObject(link);
        }

        static void CopySelf(string dataDir, string runningExe)
        {
            string target = InstalledPath(dataDir);
            if (string.Equals(Path.GetFullPath(runningExe), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
            byte[] own = File.ReadAllBytes(runningExe);
            if (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(own)) return;
            File.WriteAllBytes(target, own);
        }
    }
}
