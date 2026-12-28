using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KlimaMonsterCistic.Core
{
    /// <summary>Vše, co uživatel odsouhlasil na začátku. Po spuštění už se aplikace na nic neptá.</summary>
    internal sealed class Plan
    {
        public bool RestorePoint, Temp, Browsers, ErrorReports, UpdateCache, RecycleBin, ComponentStore;
        public ScanKind Scan;
        /// <summary>Zapnout v Defenderu i hledání nevyžádaných programů (trvalé nastavení).</summary>
        public bool DetectUnwantedApps;
        public bool HighPerformance, OptimizeDisks, ReduceEffects;
        public List<InstalledProgram> Programs = new List<InstalledProgram>();
        public List<StoreApp> StoreApps = new List<StoreApp>();
        public List<StartupItem> Startup = new List<StartupItem>();
        /// <summary>null = pravidelnou údržbu neměnit.</summary>
        public bool? WeeklyMaintenance;

        /// <summary>Týdenní údržba: jen čištění, kontrola malwaru a disky. Nic neodinstalovává a nemění nastavení.</summary>
        public static Plan Maintenance() => new Plan
        {
            Temp = true, Browsers = true, ErrorReports = true, UpdateCache = true, RecycleBin = true,
            Scan = ScanKind.Quick, OptimizeDisks = true,
        };

        public List<Step> Steps()
        {
            var steps = new List<Step>();
            void Add(bool wanted, string title, Func<StepContext, StepResult> run)
            {
                if (wanted) steps.Add(new Step(title, run));
            }

            Add(RestorePoint, "Bod obnovení Windows", Tuning.RestorePoint);
            Add(Temp, "Dočasné soubory", c => Cleanup.Report(Cleanup.Temp(c.User, false, c.Cancel)));
            Add(Browsers, "Mezipaměť prohlížečů", c =>
            {
                var running = new List<string>();
                var result = Cleanup.Report(Cleanup.BrowserCaches(c.User, false, running, c.Cancel));
                if (running.Count > 0) result.Summary += " Přeskočeno, protože běží: " + string.Join(", ", running) + ".";
                return result;
            });
            Add(ErrorReports, "Hlášení o chybách", c => Cleanup.Report(Cleanup.ErrorReports(c.User, false, c.Cancel)));
            Add(RecycleBin, "Koš (položky starší než 30 dnů)", c => Cleanup.Report(Cleanup.RecycleBin(c.User, false, c.Cancel)));
            Add(Scan != ScanKind.None, Scan == ScanKind.Full ? "Malware: úplná kontrola" : "Malware: rychlá kontrola",
                c => Malware.Defender(c, Scan, DetectUnwantedApps));
            Add(Scan != ScanKind.None && Malware.RemovalToolExists, "Malware: druhá kontrola", Malware.RemovalTool);
            Add(Programs.Count > 0, "Odinstalace programů", c => Core.Programs.Remove(c, Programs));
            Add(StoreApps.Count > 0, "Zbytečné aplikace Windows", c => Core.StoreApps.Remove(c, StoreApps));
            Add(Startup.Count > 0, "Programy po startu", c => Core.Startup.Disable(c, Startup));
            Add(UpdateCache, "Stažené aktualizace Windows", Cleanup.UpdateCache);
            Add(ComponentStore, "Staré součásti Windows", Cleanup.ComponentStore);
            Add(HighPerformance, "Napájení", Tuning.HighPerformance);
            Add(ReduceEffects, "Animace a průhlednost", Tuning.ReduceEffects);
            Add(OptimizeDisks, "Optimalizace disků", Tuning.OptimizeDisks);
            Add(WeeklyMaintenance.HasValue, "Pravidelná údržba", c => Schedule.Set(c, WeeklyMaintenance.Value));
            return steps;
        }
    }

    internal sealed class Report
    {
        public DateTime Started = DateTime.Now;
        public DateTime Finished;
        public bool Cancelled;
        public List<Step> Steps;
        public string FilePath;

        public long FreedBytes => Results.Sum(r => r.FreedBytes);
        public int Threats => Results.Sum(r => r.Threats);
        public int Removed => Results.Sum(r => r.Removed);
        public bool RestartNeeded => Results.Any(r => r.RestartNeeded);
        private IEnumerable<StepResult> Results => Steps.Where(s => s.Result != null).Select(s => s.Result);

        public override string ToString()
        {
            var text = new StringBuilder();
            text.AppendLine("KlimaMonster Čistič PC");
            text.AppendLine("Spuštěno " + Started.ToString("d. M. yyyy H:mm") + ", dokončeno " + Finished.ToString("H:mm") +
                (Cancelled ? " (zastaveno uživatelem)" : ""));
            text.AppendLine("Uvolněno: " + Format.Size(FreedBytes));
            text.AppendLine();
            foreach (var step in Steps)
            {
                text.AppendLine("[" + StateName(step.State) + "] " + step.Title);
                if (step.Result == null) continue;
                text.AppendLine("    " + step.Result.Summary);
                foreach (var detail in step.Result.Details) text.AppendLine("    - " + detail);
            }
            return text.ToString();
        }

        public static string StateName(StepState state)
        {
            switch (state)
            {
                case StepState.Waiting: return "Neprovedeno";
                case StepState.Running: return "Probíhá";
                case StepState.Done: return "Hotovo";
                case StepState.Warning: return "Pozor";
                case StepState.Failed: return "Chyba";
                default: return "Přeskočeno";
            }
        }
    }

    internal static class Engine
    {
        private const int ReportsToKeep = 20;
        private static string ReportFolder => Path.Combine(Schedule.Folder, "Zpravy");

        /// <param name="changed">Volá se při každé změně stavu kroku.</param>
        /// <param name="status">Krátký popis právě prováděné práce.</param>
        public static Report Run(Plan plan, TargetUser user, List<Step> steps, Action<Step> changed,
            Action<string> status, CancellationToken cancel)
        {
            var report = new Report { Steps = steps };
            var context = new StepContext { Cancel = cancel, User = user, Undo = new UndoStore(), Status = status };
            SetThreadExecutionState(Continuous | SystemRequired); // počítač během práce neusne
            try
            {
                foreach (var step in steps)
                {
                    if (cancel.IsCancellationRequested) { report.Cancelled = true; break; }
                    step.State = StepState.Running;
                    status("");
                    changed(step);
                    try { step.Result = step.Run(context); }
                    catch (OperationCanceledException)
                    {
                        report.Cancelled = true;
                        step.Result = StepResult.Skip("Zastaveno.");
                    }
                    catch (Exception e)
                    {
                        // Chyba jednoho kroku nesmí zastavit ostatní.
                        step.Result = new StepResult { State = StepState.Failed, Summary = e.Message };
                    }
                    step.State = step.Result.State;
                    changed(step);
                }
            }
            finally { SetThreadExecutionState(Continuous); }

            report.Finished = DateTime.Now;
            Save(report);
            return report;
        }

        private static void Save(Report report)
        {
            try
            {
                Directory.CreateDirectory(ReportFolder);
                var file = Path.Combine(ReportFolder, report.Started.ToString("yyyy-MM-dd HH-mm-ss") + ".txt");
                File.WriteAllText(file, report.ToString(), Encoding.UTF8);
                report.FilePath = file;
                foreach (var old in new DirectoryInfo(ReportFolder).GetFiles("*.txt")
                    .OrderByDescending(f => f.Name).Skip(ReportsToKeep)) old.Delete();
            }
            catch (Exception e) when (SafeDelete.IsFileError(e)) { /* zpráva je i tak vidět v okně */ }
        }

        private const uint Continuous = 0x80000000, SystemRequired = 1;

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint flags);
    }
}
