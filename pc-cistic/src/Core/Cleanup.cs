using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    /// <summary>
    /// Mazání souborů, které si Windows a programy v případě potřeby vytvoří znovu.
    /// Dokumenty, fotky, stažené soubory, hesla, historie ani cookies se nikdy nemažou.
    /// </summary>
    internal static class Cleanup
    {
        private static readonly TimeSpan TempAge = TimeSpan.FromHours(24);
        private static readonly TimeSpan ReportAge = TimeSpan.FromDays(7);
        public static readonly TimeSpan RecycleAge = TimeSpan.FromDays(30);

        private static string Windows => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        private static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        public static CleanStats Temp(TargetUser user, bool dryRun, CancellationToken cancel)
        {
            var stats = new CleanStats();
            var cutoff = DateTime.UtcNow - TempAge;
            SafeDelete.CleanContents(Path.Combine(Windows, "Temp"), cutoff, true, dryRun, stats, cancel);
            if (user != null)
                SafeDelete.CleanContents(Path.Combine(user.LocalAppData, "Temp"), cutoff, true, dryRun, stats, cancel);
            return stats;
        }

        public static CleanStats ErrorReports(TargetUser user, bool dryRun, CancellationToken cancel)
        {
            var stats = new CleanStats();
            var cutoff = DateTime.UtcNow - ReportAge;
            var folders = new List<string>
            {
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportQueue"),
                Path.Combine(Windows, "Minidump"),
                Path.Combine(Windows, "LiveKernelReports"),
            };
            if (user != null)
            {
                folders.Add(Path.Combine(user.LocalAppData, @"Microsoft\Windows\WER\ReportArchive"));
                folders.Add(Path.Combine(user.LocalAppData, @"Microsoft\Windows\WER\ReportQueue"));
                folders.Add(Path.Combine(user.LocalAppData, "CrashDumps"));
            }
            foreach (var folder in folders)
                SafeDelete.CleanContents(folder, cutoff, false, dryRun, stats, cancel);

            var dump = new FileInfo(Path.Combine(Windows, "MEMORY.DMP"));
            if (dump.Exists && !SafeDelete.IsLink(dump)) SafeDelete.DeleteFile(dump, cutoff, dryRun, stats);
            return stats;
        }

        // ---- Prohlížeče ----

        private sealed class Browser
        {
            public string Name, Process, DataFolder;
            public bool IsFirefox;
        }

        private static readonly Browser[] Browsers =
        {
            new Browser { Name = "Google Chrome", Process = "chrome", DataFolder = @"Google\Chrome\User Data" },
            new Browser { Name = "Microsoft Edge", Process = "msedge", DataFolder = @"Microsoft\Edge\User Data" },
            new Browser { Name = "Brave", Process = "brave", DataFolder = @"BraveSoftware\Brave-Browser\User Data" },
            new Browser { Name = "Vivaldi", Process = "vivaldi", DataFolder = @"Vivaldi\User Data" },
            new Browser { Name = "Opera", Process = "opera", DataFolder = @"Opera Software\Opera Stable" },
            new Browser { Name = "Opera GX", Process = "opera", DataFolder = @"Opera Software\Opera GX Stable" },
            new Browser { Name = "Firefox", Process = "firefox", DataFolder = @"Mozilla\Firefox\Profiles", IsFirefox = true },
        };

        private static readonly string[] ChromiumCaches = { "Cache", "Code Cache", "GPUCache" };

        /// <param name="running">Prohlížeče, které jsou otevřené. Těm se do dat nesahá.</param>
        public static CleanStats BrowserCaches(TargetUser user, bool dryRun, List<string> running, CancellationToken cancel)
        {
            var stats = new CleanStats();
            if (user == null) return stats;
            foreach (var browser in Browsers)
            {
                var data = Path.Combine(user.LocalAppData, browser.DataFolder);
                if (!Directory.Exists(data)) continue;
                if (IsRunning(browser.Process))
                {
                    running.Add(browser.Name);
                    if (!dryRun) continue;
                }
                foreach (var cache in CacheFolders(data, browser.IsFirefox))
                    SafeDelete.CleanContents(cache, DateTime.MaxValue, false, dryRun, stats, cancel);
            }
            return stats;
        }

        internal static IEnumerable<string> CacheFolders(string data, bool firefox)
        {
            string[] profiles;
            try { profiles = Directory.GetDirectories(data); }
            catch (Exception e) when (SafeDelete.IsFileError(e)) { return Enumerable.Empty<string>(); }

            if (firefox)
                return profiles.Select(p => Path.Combine(p, "cache2")).Where(Directory.Exists).ToList();

            return profiles
                .Where(p => Path.GetFileName(p) == "Default" || Path.GetFileName(p).StartsWith("Profile ", StringComparison.Ordinal))
                .Concat(new[] { data }) // Opera má mezipaměť přímo v hlavní složce
                .SelectMany(p => ChromiumCaches.Select(c => Path.Combine(p, c)))
                .Where(Directory.Exists).ToList();
        }

        private static bool IsRunning(string name)
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            return processes.Length > 0;
        }

        // ---- Koš ----

        public static CleanStats RecycleBin(TargetUser user, bool dryRun, CancellationToken cancel)
        {
            var stats = new CleanStats();
            if (user == null) return stats;
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                CleanBin(Path.Combine(drive.Name, "$Recycle.Bin", user.Sid),
                    DateTime.UtcNow - RecycleAge, dryRun, stats, cancel);
            return stats;
        }

        /// <summary>Smaže jen položky, které v koši leží déle než zadanou dobu.</summary>
        internal static void CleanBin(string folder, DateTime cutoffUtc, bool dryRun, CleanStats stats, CancellationToken cancel)
        {
            var path = SafeDelete.Extended(folder);
            if (!Directory.Exists(path)) return;
            List<FileInfo> records;
            try { records = new DirectoryInfo(path).EnumerateFiles("$I*").ToList(); }
            catch (Exception e) when (SafeDelete.IsFileError(e)) { stats.Skipped++; return; }

            foreach (var record in records)
            {
                cancel.ThrowIfCancellationRequested();
                var deleted = DeletedAt(record);
                if (deleted == null || deleted >= cutoffUtc) continue;

                // $Iabc.txt je záznam o smazání, $Rabc.txt vlastní obsah.
                var content = Path.Combine(path, "$R" + record.Name.Substring(2));
                if (File.Exists(content))
                {
                    var file = new FileInfo(content);
                    if (SafeDelete.IsLink(file)) { stats.Skipped++; continue; }
                    SafeDelete.DeleteFile(file, DateTime.MaxValue, dryRun, stats);
                }
                else if (Directory.Exists(content))
                {
                    var dir = new DirectoryInfo(content);
                    if (SafeDelete.IsLink(dir)) { stats.Skipped++; continue; }
                    SafeDelete.DeleteTree(dir, DateTime.MaxValue, dryRun, stats, cancel);
                }
                if (dryRun || File.Exists(content) || Directory.Exists(content)) continue;
                try { record.Delete(); }
                catch (Exception e) when (SafeDelete.IsFileError(e)) { stats.Skipped++; }
            }
        }

        private static DateTime? DeletedAt(FileInfo record)
        {
            try
            {
                using (var reader = new BinaryReader(record.OpenRead()))
                {
                    var version = reader.ReadInt64();
                    if (version != 1 && version != 2) return null;
                    reader.ReadInt64(); // velikost
                    return DateTime.FromFileTimeUtc(reader.ReadInt64());
                }
            }
            catch (Exception e) when (SafeDelete.IsFileError(e) || e is ArgumentOutOfRangeException)
            {
                return null;
            }
        }

        // ---- Windows Update ----

        private static string UpdateFolder => Path.Combine(Windows, @"SoftwareDistribution\Download");

        public static CleanStats UpdateCacheSize(CancellationToken cancel)
        {
            var stats = new CleanStats();
            SafeDelete.CleanContents(UpdateFolder, DateTime.UtcNow - TempAge, false, true, stats, cancel);
            return stats;
        }

        public static StepResult UpdateCache(StepContext context)
        {
            if (UpdateWaitsForRestart())
                return StepResult.Skip("Windows čeká na restart kvůli aktualizaci, její soubory zůstaly.");

            var stats = new CleanStats();
            var stopped = new List<string>();
            try
            {
                foreach (var name in new[] { "wuauserv", "bits" })
                {
                    using (var service = new ServiceController(name))
                    {
                        if (service.Status != ServiceControllerStatus.Running) continue;
                        stopped.Add(name);
                        service.Stop();
                        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));
                    }
                }
                SafeDelete.CleanContents(UpdateFolder, DateTime.UtcNow - TempAge, false, false, stats, context.Cancel);
            }
            catch (Exception e) when (e is InvalidOperationException || e is System.ServiceProcess.TimeoutException)
            {
                return StepResult.Skip("Služba Windows Update právě pracuje, její soubory zůstaly.");
            }
            finally
            {
                foreach (var name in stopped) StartService(name);
            }

            // Soubory aktualizací stažené pro ostatní počítače v síti. Na některých edicích příkaz chybí.
            Proc.PowerShell("Delete-DeliveryOptimizationCache -Force", TimeSpan.FromMinutes(5), context.Cancel);
            return Report(stats);
        }

        private static void StartService(string name)
        {
            using (var service = new ServiceController(name))
            {
                try
                {
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                    service.Start();
                }
                catch (Exception e) when (e is InvalidOperationException || e is System.ServiceProcess.TimeoutException)
                {
                    // Windows si obě služby spouští podle potřeby samy.
                }
            }
        }

        private static bool UpdateWaitsForRestart() =>
            KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") ||
            KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");

        private static bool KeyExists(string path)
        {
            using (var key = Registry.LocalMachine.OpenSubKey(path)) return key != null;
        }

        public static StepResult ComponentStore(StepContext context)
        {
            if (UpdateWaitsForRestart())
                return StepResult.Skip("Windows čeká na restart kvůli aktualizaci. Spusťte čištění znovu po něm.");
            var system = new DriveInfo(Path.GetPathRoot(Windows));
            var before = system.AvailableFreeSpace;
            context.Status("Odstraňuji staré verze součástí Windows, může to trvat i 20 minut.");
            var result = Proc.Run(Proc.System32("Dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup /NoRestart",
                TimeSpan.FromMinutes(60), context.Cancel);
            if (result.TimedOut) return StepResult.Warn("Nedokončeno do hodiny, Windows úklid dokončí sám později.");
            if (result.ExitCode != 0 && result.ExitCode != 3010)
                return StepResult.Warn("Windows úklid odmítl (kód " + result.ExitCode + ").");
            var freed = Math.Max(0, system.AvailableFreeSpace - before);
            return new StepResult
            {
                FreedBytes = freed,
                RestartNeeded = result.ExitCode == 3010,
                Summary = freed > 0 ? "Uvolněno " + Format.Size(freed) + "." : "Nebylo co odstranit.",
            };
        }

        public static StepResult Report(CleanStats stats)
        {
            var text = stats.Files == 0 ? "Nebylo co smazat."
                : "Smazáno " + Format.Count(stats.Files, "soubor", "soubory", "souborů") + ", " + Format.Size(stats.Bytes) + ".";
            if (stats.Skipped > 0)
                text += " Ponecháno " + Format.Count(stats.Skipped, "nová nebo používaná položka",
                    "nové nebo používané položky", "nových nebo používaných položek") + ".";
            return new StepResult { FreedBytes = stats.Bytes, Summary = text };
        }
    }
}
