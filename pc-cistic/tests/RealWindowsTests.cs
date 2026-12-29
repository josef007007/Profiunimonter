using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;
using KlimaMonsterCistic.Core;
using Xunit;

namespace KlimaMonsterCistic.Tests
{
    /// <summary>Spustí se jen na jednorázovém počítači v GitHub Actions. Skutečně maže a odinstalovává.</summary>
    public sealed class DisposableMachineFactAttribute : FactAttribute
    {
        public DisposableMachineFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("KLIMAMONSTER_JEDNORAZOVY_POCITAC") != "1")
                Skip = "Jen na jednorázovém počítači.";
        }
    }

    [Trait("Potrebuje", "Windows")]
    public class RealWindowsTests
    {
        private static readonly TargetUser User = TargetUser.Detect();

        private static StepContext Context() => new StepContext { Cancel = CancellationToken.None, User = User, Undo = new UndoStore() };

        /// <summary>Uloží text, který workflow vypíše k výsledku běhu.</summary>
        private static void Note(string name, string text)
        {
            var folder = Environment.GetEnvironmentVariable("KLIMAMONSTER_ZAZNAMY");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".txt"), text);
        }

        [DisposableMachineFact]
        public void ReadsComputerState()
        {
            var s = Snapshot.Load(CancellationToken.None);
            Note("stav", "Uživatel: " + s.User?.Sid + " " + s.User?.ProfilePath + " stejný účet: " + s.User?.IsCurrentAccount +
                "\nDefender: " + s.DefenderRuns + ", jiné: " + string.Join(", ", s.OtherAntiviruses) + ", baterie: " + s.HasBattery +
                "\nTemp " + Format.Size(s.TempBytes) + ", prohlížeče " + Format.Size(s.BrowserBytes) + ", aktualizace " + Format.Size(s.UpdateBytes) +
                "\nMRT: " + Malware.RemovalToolExists +
                "\nPo startu:\n" + string.Join("\n", s.Startup.Select(i => "  " + i.Name + " | " + i.Command)) +
                "\nAplikace:\n" + string.Join("\n", s.StoreApps.Select(a => "  " + a.Name + " | " + a.PackageName)) +
                "\nProgramy:\n" + string.Join("\n", s.Programs.Select(p => "  " + p.Name + " | " + (p.SilentExe ?? "jen ručně") + " " + p.SilentArgs)));
            Assert.NotNull(s.User);
            Assert.NotEmpty(s.Programs);
            Assert.DoesNotContain(s.Programs, p => p.Name.Contains("Visual C++"));
        }

        [DisposableMachineFact]
        public void UninstallsChosenProgramWithoutQuestions()
        {
            var program = Programs.Load(User).FirstOrDefault(p => p.Name.StartsWith("7-Zip"));
            Assert.True(program != null && program.CanRunUnattended, "7-Zip na počítači chybí nebo nemá tichou odinstalaci.");
            var result = Programs.Remove(Context(), new[] { program });
            Assert.True(result.Removed == 1, string.Join("\n", result.Details));
            Assert.DoesNotContain(Programs.Load(User), p => p.Name.StartsWith("7-Zip"));
        }

        [DisposableMachineFact]
        public void DisablesStartupItemAndRestoresIt()
        {
            Registry.SetValue(User.RegistryPath(@"Software\Microsoft\Windows\CurrentVersion\Run"), "KlimaMonsterTest",
                "\"C:\\Neexistuje\\Spotify.exe\" --autostart");
            StartupItem Find() => Startup.Load(User).SingleOrDefault(i => i.ValueName == "KlimaMonsterTest");
            Assert.True(Find().Recommended);
            Startup.Disable(Context(), new[] { Find() });
            Assert.Null(Find());
            var errors = new List<string>();
            new UndoStore().RestoreAll(errors);
            Assert.Empty(errors);
            Assert.NotNull(Find());
        }

        [DisposableMachineFact]
        public void DefenderFindsAndRemovesTestVirus()
        {
            if (!Malware.WaitForDefender(TimeSpan.FromMinutes(2), CancellationToken.None))
            {
                Note("defender", "Defender na tomto počítači neběží, nález se neověřil.");
                Assert.Equal(StepState.Warning, Malware.Defender(Context(), ScanKind.Quick, false).State);
                return;
            }
            // Počítače GitHubu mají z kontroly vyloučené celé disky. Aplikace na to musí upozornit.
            var excluded = Malware.Exclusions();
            var before = Malware.Defender(Context(), false, "-ScanType 3 -File \"" + Environment.SystemDirectory + "\\drivers\\etc\"", TimeSpan.FromMinutes(20));
            var beforeText = before.State + ": " + before.Summary + "\n" + string.Join("\n", before.Details);
            Assert.True(excluded != null, "Výjimky nejdou přečíst.");
            Assert.True(excluded.Count > 0 == before.Details.Any(d => d.StartsWith("Nekontroluje se: ")), beforeText);
            Assert.True(before.State == (excluded.Count > 0 ? StepState.Warning : StepState.Done), beforeText);
            var waited = RemoveExclusions();

            // EICAR: neškodný soubor, na který podle dohody výrobců reaguje každý antivirus.
            // Opakuje se, protože jeden nález by mohl být náhoda.
            var log = "Výjimky: " + string.Join(", ", excluded) + "\nPřed odebráním: " + before.State + ": " + before.Summary +
                "\n" + waited;
            var failures = 0;
            for (var round = 1; round <= 4; round++)
            {
                var folder = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "eicar-test-" + round);
                var file = Path.Combine(folder, "eicar.com");
                Directory.CreateDirectory(folder);
                // První dva soubory uvidí ochrana hned při zápisu. Další dva na disku leží už předem,
                // zapíšou se pod výjimkou, a najít je proto musí až kontrola.
                var alreadyThere = round > 2;
                if (alreadyThere) SetExclusion(folder, true);
                try { File.WriteAllText(file, @"X5O!P%@AP[4\PZX54(P^)7CC)7}$" + "EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*"); }
                catch (IOException) { /* zachytila ho už ochrana v reálném čase */ }
                if (alreadyThere)
                {
                    SetExclusion(folder, false);
                    Assert.True(File.Exists(file), "Soubor zmizel ještě před kontrolou.");
                }

                var written = File.Exists(file);
                var watch = Stopwatch.StartNew();
                var result = Malware.Defender(Context(), round == 1, "-ScanType 3 -File \"" + folder + "\"", TimeSpan.FromMinutes(20));
                // Stav Pozor na GitHubu: aplikace správně upozorňuje na výjimku pro provjobd.exe.
                if (result.Threats < 1 || result.State != (GitHubHelperRuns ? StepState.Warning : StepState.Done) || !result.Summary.StartsWith("Nalezeno a zneškodněno") || File.Exists(file)) failures++;
                log += "\n\nPokus " + round + (alreadyThere ? " (ležel tam předem)" : "") + ": soubor před kontrolou " + written + ", po kontrole " + File.Exists(file) + ", " +
                    watch.Elapsed.TotalSeconds.ToString("0") + " s, výjimky teď: " + string.Join(", ", Malware.Exclusions() ?? new List<string> { "nejdou přečíst" }) +
                    "\n" + result.State + ": " + result.Summary + "\n" + string.Join("\n", result.Details);
            }
            Note("defender", log);
            Assert.True(failures == 0, log);
        }

        private static bool GitHubHelperRuns => Process.GetProcesses().Any(p => p.ProcessName.StartsWith("provjobd"));

        /// <summary>
        /// Počítače GitHubu mají z kontroly vyloučené celé disky, domácí počítače ne. Po odebrání výjimek ale
        /// Defender označí za trojského koně pomocný program GitHubu provjobd.exe a stroj se přestane hlásit.
        /// Vyloučený proto zůstane jen tenhle jeden soubor.
        /// Odebraná výjimka zmizí z nastavení hned, proto se ptáme Defenderu, jestli už podle ní opravdu nejedná.
        /// </summary>
        private static string RemoveExclusions()
        {
            var cleared = Proc.PowerShell("$p = Get-MpPreference; " +
                "if (Get-Process provjobd*) { Add-MpPreference -ExclusionPath (@(Get-Process provjobd* | ForEach-Object { $_.Path; (Get-Item -LiteralPath $_.Path).FullName }) + 'C:\\Users\\*\\AppData\\Local\\Temp\\provjobd.exe*' | Select-Object -Unique) }; " +
                "$old = @($p.ExclusionPath | Where-Object { $_ -and $_ -notlike '*provjobd*' }); if ($old) { Remove-MpPreference -ExclusionPath $old }; " +
                "if ($p.ExclusionProcess) { Remove-MpPreference -ExclusionProcess $p.ExclusionProcess }; " +
                "if ($p.ExclusionExtension) { Remove-MpPreference -ExclusionExtension $p.ExclusionExtension }", TimeSpan.FromMinutes(2), CancellationToken.None);
            Assert.True(cleared.Ok, cleared.Output);
            var left = Malware.Exclusions();
            Assert.True(left != null && left.Count > 0 == GitHubHelperRuns && left.All(e => e.Contains("provjobd")), "Zbylé výjimky: " + string.Join(", ", left ?? new List<string>()));
            var path = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "kontrola-vyjimek");
            Directory.CreateDirectory(path);
            return WaitForExclusion(path, false);
        }

        private static void SetExclusion(string path, bool excluded)
        {
            var set = Proc.PowerShell((excluded ? "Add" : "Remove") + "-MpPreference -ExclusionPath '" + path + "'", TimeSpan.FromMinutes(2), CancellationToken.None);
            Assert.True(set.Ok, set.Output);
            WaitForExclusion(path, excluded);
        }

        private static string WaitForExclusion(string path, bool excluded)
        {
            var log = "";
            for (var watch = Stopwatch.StartNew(); ; Thread.Sleep(1000))
            {
                var check = Proc.Run(Malware.MpCmdRun(), "-CheckExclusion -Path \"" + path + "\"", TimeSpan.FromMinutes(1), CancellationToken.None);
                log += "Dotaz na výjimku po " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s: kód " + check.ExitCode + ", " + check.Output.Trim() + "\n";
                if (check.ExitCode == 0 == excluded) return log;
                Assert.True(watch.Elapsed < TimeSpan.FromMinutes(3), log);
            }
        }

        private static Plan WholePlan()
        {
            var s = Snapshot.Load(CancellationToken.None);
            var plan = Plan.Maintenance();
            plan.RestorePoint = plan.ComponentStore = plan.HighPerformance = plan.ReduceEffects = plan.DetectUnwantedApps = true;
            plan.StoreApps = s.StoreApps;
            plan.Startup = s.Startup.Where(i => i.Recommended).ToList();
            plan.WeeklyMaintenance = true;
            return plan;
        }

        [DisposableMachineFact]
        public void WholePlanRunsUnattended()
        {
            Note("vyjimky", RemoveExclusions()); // jako na domácím počítači, kde Defender hlídá všechno
            // Ochrana systému bývá na čistých Windows vypnutá a Windows Server ji nemá vůbec.
            var protection = Proc.PowerShell("Enable-ComputerRestore -Drive 'C:\\' -ErrorAction Stop", TimeSpan.FromMinutes(2), CancellationToken.None).Ok;
            var plan = WholePlan();

            var watch = Stopwatch.StartNew();
            var times = new List<string>();
            var report = Engine.Run(plan, User, plan.Steps(), step =>
            {
                if (step.Result != null) times.Add(step.Title + ": " + watch.Elapsed.TotalSeconds.ToString("0") + " s");
            }, _ => { }, CancellationToken.None);
            Note("cely-beh", report + "\nČas od začátku:\n" + string.Join("\n", times));
            Assert.DoesNotContain(report.Steps, step => step.State == StepState.Failed || step.State == StepState.Waiting);
            Assert.True(File.Exists(report.FilePath));
            Assert.Equal(protection ? StepState.Done : StepState.Warning, report.Steps.Single(step => step.Title == "Bod obnovení Windows").State);

            // Naplánovaná úloha musí opravdu doběhnout pod účtem SYSTEM a napsat zprávu.
            Assert.True(Schedule.Exists);
            var reports = Path.GetDirectoryName(report.FilePath);
            Thread.Sleep(1100);
            Assert.True(Proc.Run(Proc.System32("schtasks.exe"), "/Run /TN \"\\KlimaMonster\\Cistic PC\"", TimeSpan.FromMinutes(1), CancellationToken.None).Ok);
            for (watch.Restart(); Directory.GetFiles(reports).Length < 2 && watch.Elapsed < TimeSpan.FromMinutes(30);) Thread.Sleep(2000);
            var scheduled = Directory.GetFiles(reports).OrderBy(f => f).Last();
            Assert.NotEqual(report.FilePath, scheduled);
            Note("tydenni-udrzba", File.ReadAllText(scheduled));
            Assert.Equal(StepState.Done, Schedule.Set(Context(), false).State);
            Assert.False(Schedule.Exists);

            var errors = new List<string>();
            var restored = new UndoStore().RestoreAll(errors);
            Note("vraceni", "Vráceno " + restored + ", chyby: " + string.Join("; ", errors));
            Assert.Empty(errors);
            Assert.True(restored >= 3);
        }
    }
}
