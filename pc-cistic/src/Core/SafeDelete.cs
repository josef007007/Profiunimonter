using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace KlimaMonsterCistic.Core
{
    internal sealed class CleanStats
    {
        public long Bytes;
        public int Files;
        /// <summary>Položky ponechané, protože jsou nové, používané nebo nepřístupné.</summary>
        public int Skipped;
    }

    /// <summary>
    /// Mazání, které nikdy neopustí zadanou složku.
    ///
    /// Aplikace běží s právy správce, ale maže ve složkách, kam smí zapisovat každý program.
    /// Kdyby se tam objevil odkaz (junction/symlink) třeba na Dokumenty, prosté rekurzivní
    /// mazání by smazalo Dokumenty. Proto se odkazy přeskakují a každá složka je po dobu
    /// práce otevřená tak, že ji nikdo nemůže přejmenovat ani vyměnit za odkaz.
    /// </summary>
    internal static class SafeDelete
    {
        /// <param name="wholeFoldersOnly">
        /// Podsložky první úrovně se berou jako celek: je-li v některé cokoli nového nebo
        /// právě používaného, zůstane celá. Běžící program tak nepřijde o část svých souborů.
        /// </param>
        public static void CleanContents(string root, DateTime cutoffUtc, bool wholeFoldersOnly,
            bool dryRun, CleanStats stats, CancellationToken cancel)
        {
            var path = Extended(root);
            if (!Directory.Exists(path)) return;

            using (var pin = Pin(path, dryRun))
            {
                // Kontrola cesty odhalí odkaz v nadřazených složkách, IsRealDirectory odkaz místo složky samotné.
                if (pin == null || !IsRealDirectory(pin) ||
                    !string.Equals(FinalPath(pin), path, StringComparison.OrdinalIgnoreCase))
                {
                    stats.Skipped++;
                    return;
                }
                foreach (var entry in Entries(path, stats))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (IsLink(entry)) { stats.Skipped++; continue; }
                    if (entry is DirectoryInfo dir)
                    {
                        if (ContainsThisApp(dir.FullName) ||
                            (wholeFoldersOnly && !IsIdle(dir, cutoffUtc, cancel)))
                        {
                            stats.Skipped++;
                            continue;
                        }
                        DeleteTree(dir, cutoffUtc, dryRun, stats, cancel);
                    }
                    else DeleteFile((FileInfo)entry, cutoffUtc, dryRun, stats);
                }
            }
        }

        public static void DeleteTree(DirectoryInfo dir, DateTime cutoffUtc, bool dryRun,
            CleanStats stats, CancellationToken cancel)
        {
            var isOld = Newest(dir) < cutoffUtc;
            using (var pin = Pin(dir.FullName, dryRun))
            {
                if (pin == null || !IsRealDirectory(pin)) { stats.Skipped++; return; }
                foreach (var entry in Entries(dir.FullName, stats))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (IsLink(entry)) { stats.Skipped++; continue; }
                    if (entry is DirectoryInfo child) DeleteTree(child, cutoffUtc, dryRun, stats, cancel);
                    else DeleteFile((FileInfo)entry, cutoffUtc, dryRun, stats);
                }
            }
            if (dryRun || !isOld) return;
            try { Directory.Delete(dir.FullName, false); }
            catch (Exception e) when (IsFileError(e)) { /* není prázdná nebo ji někdo používá */ }
        }

        public static void DeleteFile(FileInfo file, DateTime cutoffUtc, bool dryRun, CleanStats stats)
        {
            try
            {
                if (Newest(file) >= cutoffUtc) { stats.Skipped++; return; }
                var size = file.Length;
                if (!dryRun)
                {
                    if (file.IsReadOnly) File.SetAttributes(file.FullName, FileAttributes.Normal);
                    File.Delete(file.FullName);
                }
                stats.Bytes += size;
                stats.Files++;
            }
            catch (Exception e) when (IsFileError(e))
            {
                stats.Skipped++;
            }
        }

        /// <summary>Předpona \\?\ dovolí pracovat i s cestami delšími než 260 znaků.</summary>
        public static string Extended(string path)
        {
            path = path.TrimEnd('\\');
            return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path : @"\\?\" + path;
        }

        public static bool IsLink(FileSystemInfo entry) =>
            (entry.Attributes & FileAttributes.ReparsePoint) != 0;

        public static bool IsFileError(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is SecurityException || e is Win32Exception;

        private static DateTime Newest(FileSystemInfo entry) =>
            entry.CreationTimeUtc > entry.LastWriteTimeUtc ? entry.CreationTimeUtc : entry.LastWriteTimeUtc;

        private static bool ContainsThisApp(string dir)
        {
            var app = Extended(AppDomain.CurrentDomain.BaseDirectory) + @"\";
            return app.StartsWith(dir + @"\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsIdle(DirectoryInfo dir, DateTime cutoffUtc, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                if (Newest(dir) >= cutoffUtc) return false;
                foreach (var entry in dir.EnumerateFileSystemInfos())
                {
                    if (IsLink(entry)) continue;
                    if (entry is DirectoryInfo child)
                    {
                        if (!IsIdle(child, cutoffUtc, cancel)) return false;
                    }
                    else if (Newest(entry) >= cutoffUtc || IsInUse(entry.FullName)) return false;
                }
                return true;
            }
            catch (Exception e) when (IsFileError(e))
            {
                return false;
            }
        }

        private static bool IsInUse(string file)
        {
            try
            {
                // Otevření pro zápis odhalí i načtené knihovny DLL. Nic se nezapisuje.
                using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false;
            }
            catch (UnauthorizedAccessException) { return false; } // jen pro čtení
            catch (IOException) { return true; }
        }

        private static IEnumerable<FileSystemInfo> Entries(string path, CleanStats stats)
        {
            try { return new DirectoryInfo(path).EnumerateFileSystemInfos().ToList(); }
            catch (Exception e) when (IsFileError(e))
            {
                stats.Skipped++;
                return Enumerable.Empty<FileSystemInfo>();
            }
        }

        private static SafeFileHandle Pin(string path, bool dryRun)
        {
            var share = dryRun ? ShareRead | ShareWrite | ShareDelete : ShareRead;
            var handle = CreateFile(path, ListDirectory | ReadAttributes, share, IntPtr.Zero,
                OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
            if (!handle.IsInvalid) return handle;
            handle.Dispose();
            return null;
        }

        private static bool IsRealDirectory(SafeFileHandle handle) =>
            GetFileInformationByHandle(handle, out var info) &&
            (info.Attributes & (uint)FileAttributes.Directory) != 0 &&
            (info.Attributes & (uint)FileAttributes.ReparsePoint) == 0;

        private static string FinalPath(SafeFileHandle handle)
        {
            var buffer = new StringBuilder(32768);
            var length = GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0);
            return length > 0 && length < buffer.Capacity ? buffer.ToString() : null;
        }

        private const uint ListDirectory = 0x1, ReadAttributes = 0x80;
        private const uint ShareRead = 1, ShareWrite = 2, ShareDelete = 4;
        private const uint OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
            IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, int size, uint flags);
    }
}
