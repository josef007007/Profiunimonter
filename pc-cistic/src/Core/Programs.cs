using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    internal sealed class InstalledProgram
    {
        public string Name, Publisher = "", KeyPath;
        public long SizeBytes;
        public DateTime? Installed;
        /// <summary>Příkaz pro odinstalaci bez dotazů; null, když ho program nenabízí.</summary>
        public string SilentExe, SilentArgs;
        public bool Recommended;
        public bool CanRunUnattended => SilentExe != null;
    }

    internal static class Programs
    {
        private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private const string Uninstall32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        // Součásti, které potřebují jiné programy nebo hardware. V nabídce by jen lákaly k chybě.
        private static readonly Regex Shared = new Regex(
            @"Visual C\+\+|\.NET|DirectX|WebView2|Windows SDK|Redistributable|Runtime|Ovlada[čc]|Chipset|" +
            @"\bDrivers?\b(?! (Booster|Easy|Updater|Support|Genius))|" +
            @"Update Health Tools|KlimaMonster|^Microsoft Edge",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Známé nevyžádané programy: přesměrování prohlížeče, falešné „opraváře“ a lišty.
        private static readonly Regex Unwanted = new Regex(
            @"\b(Ask Toolbar|Babylon|Conduit|Search ?Protect|MyWebSearch|Mindspark|OneLaunch|Wave ?Browser|WebDiscover|" +
            @"Segurazo|SAntivirus|ByteFence|PC Accelerate|PC App Store|Web Companion|Delta Toolbar|SweetIM|" +
            @"Reimage Repair|OneSafe PC Cleaner|WinZip Driver Updater|Driver Tonic)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static List<InstalledProgram> Load(TargetUser user)
        {
            var programs = new List<InstalledProgram>();
            Add(programs, @"HKEY_LOCAL_MACHINE\" + Uninstall);
            Add(programs, @"HKEY_LOCAL_MACHINE\" + Uninstall32);
            // Program nainstalovaný jen pro jiný účet umí správně odebrat zase jen ten účet.
            if (user != null && user.IsCurrentAccount) Add(programs, user.RegistryPath(Uninstall));
            return programs
                .GroupBy(p => p.Name + "|" + p.SilentExe + "|" + p.SilentArgs, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderByDescending(p => p.Recommended)
                .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static void Add(List<InstalledProgram> programs, string root)
        {
            using (var key = UndoStore.Open(root, false))
            {
                if (key == null) return;
                foreach (var id in key.GetSubKeyNames())
                using (var entry = key.OpenSubKey(id))
                {
                    var name = (entry?.GetValue("DisplayName") as string)?.Trim();
                    var command = entry?.GetValue("UninstallString") as string;
                    if (string.IsNullOrEmpty(name) || string.IsNullOrWhiteSpace(command)) continue;
                    if (IsSet(entry, "SystemComponent") || IsSet(entry, "NoRemove")) continue;
                    if (entry.GetValue("ParentKeyName") != null) continue;
                    if (Shared.IsMatch(name) && !Unwanted.IsMatch(name)) continue;

                    var program = new InstalledProgram
                    {
                        Name = name,
                        Publisher = (entry.GetValue("Publisher") as string ?? "").Trim(),
                        KeyPath = root + @"\" + id,
                        SizeBytes = entry.GetValue("EstimatedSize") is int kb ? (uint)kb * 1024L : 0,
                        Recommended = Unwanted.IsMatch(name),
                    };
                    if (DateTime.TryParseExact(entry.GetValue("InstallDate") as string, "yyyyMMdd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var date)) program.Installed = date;

                    // Předvybrat jde jen to, co aplikace zvládne odebrat sama.
                    program.Recommended &= TrySilentCommand(id, command,
                        entry.GetValue("QuietUninstallString") as string, IsSet(entry, "WindowsInstaller"),
                        IsNsis, out program.SilentExe, out program.SilentArgs);
                    programs.Add(program);
                }
            }
        }

        private static bool IsSet(RegistryKey key, string name) => key.GetValue(name) is int i && i == 1;

        internal static bool TrySilentCommand(string keyName, string command, string quiet, bool windowsInstaller,
            Func<string, bool> isNsis, out string exe, out string args)
        {
            exe = args = null;
            if (windowsInstaller || Regex.IsMatch(command, @"^""?([^""]*\\)?msiexec(\.exe)?\b", RegexOptions.IgnoreCase))
            {
                var product = Regex.Match(keyName, @"^\{[0-9A-Fa-f-]{36}\}$");
                if (!product.Success) product = Regex.Match(command, @"\{[0-9A-Fa-f-]{36}\}");
                if (!product.Success) return false;
                exe = Proc.System32("msiexec.exe");
                args = "/x " + product.Value + " /qn /norestart";
                return true;
            }
            if (!string.IsNullOrWhiteSpace(quiet))
            {
                CommandLine.Split(Environment.ExpandEnvironmentVariables(quiet), out exe, out args);
                return true;
            }
            CommandLine.Split(Environment.ExpandEnvironmentVariables(command), out var program, out var given);
            if (Regex.IsMatch(program, @"\\unins\d{3}\.exe$", RegexOptions.IgnoreCase)) // Inno Setup
                given = (given + " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART").Trim();
            else if (isNsis(program))
                given = (given + " /S").Trim();
            else return false;
            exe = program;
            args = given;
            return true;
        }

        private static bool IsNsis(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return false;
                using (var file = File.OpenRead(exe))
                {
                    var head = new byte[Math.Min(file.Length, 1024 * 1024)];
                    var read = file.Read(head, 0, head.Length);
                    return Encoding.ASCII.GetString(head, 0, read).Contains("Nullsoft.NSIS");
                }
            }
            catch (Exception e) when (SafeDelete.IsFileError(e))
            {
                return false;
            }
        }

        public static StepResult Remove(StepContext context, IReadOnlyCollection<InstalledProgram> programs)
        {
            var result = new StepResult();
            var failed = 0;
            foreach (var program in programs)
            {
                context.Cancel.ThrowIfCancellationRequested();
                context.Status("Odinstalovávám " + program.Name);
                string problem;
                try { problem = Remove(program, result); }
                catch (Exception e) when (SafeDelete.IsFileError(e)) { problem = e.Message; }

                if (problem == null)
                {
                    result.Removed++;
                    result.FreedBytes += program.SizeBytes;
                    result.Details.Add("Odinstalováno: " + program.Name);
                }
                else
                {
                    failed++;
                    result.Details.Add("Neodinstalováno: " + program.Name + " (" + problem + ")");
                }
            }
            result.Summary = "Odinstalováno " + result.Removed + " z " + programs.Count + ".";
            if (failed > 0) result.State = StepState.Warning;
            return result;
        }

        /// <summary>Vrátí null při úspěchu, jinak důvod neúspěchu.</summary>
        internal static string Remove(InstalledProgram program, StepResult result)
        {
            const int AnotherInstallRunning = 1618;
            ProcResult run;
            var attempt = 0;
            while (true)
            {
                run = Proc.RunInstaller(program.SilentExe, program.SilentArgs, TimeSpan.FromMinutes(20));
                if (run.ExitCode != AnotherInstallRunning || ++attempt == 6) break;
                Thread.Sleep(TimeSpan.FromSeconds(20));
            }
            if (run.TimedOut) return "odinstalátor nedoběhl do 20 minut";
            if (run.ExitCode == 3010 || run.ExitCode == 1641) result.RestartNeeded = true;

            // Návratovým kódům odinstalátorů se věřit nedá a některé dobíhají na pozadí.
            // Rozhoduje, jestli program zmizel ze seznamu nainstalovaných.
            var watch = Stopwatch.StartNew();
            var limit = run.ExitCode == 0 || result.RestartNeeded ? TimeSpan.FromMinutes(3) : TimeSpan.FromSeconds(15);
            while (IsInstalled(program))
            {
                if (watch.Elapsed > limit) return "odinstalátor skončil s kódem " + run.ExitCode + ", program zůstal";
                Thread.Sleep(1000);
            }
            return null;
        }

        private static bool IsInstalled(InstalledProgram program)
        {
            using (var key = UndoStore.Open(program.KeyPath, false)) return key?.GetValue("DisplayName") != null;
        }
    }
}
