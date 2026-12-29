using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    internal static class Tuning
    {
        private const string HighPerformancePlan = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

        public static StepResult HighPerformance(StepContext context)
        {
            var powercfg = Proc.System32("powercfg.exe");
            var timeout = TimeSpan.FromSeconds(30);
            var active = Regex.Match(Proc.Run(powercfg, "/getactivescheme", timeout, context.Cancel).Output,
                @"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value;
            if (active.Equals(HighPerformancePlan, StringComparison.OrdinalIgnoreCase))
                return StepResult.Ok("Vysoký výkon už je zapnutý.");
            var available = Proc.Run(powercfg, "/list", timeout, context.Cancel).Output;
            if (active.Length == 0 || available.IndexOf(HighPerformancePlan, StringComparison.OrdinalIgnoreCase) < 0)
                return StepResult.Skip("Tento počítač si výkon řídí sám a jiný režim nenabízí.");

            context.Undo.RecordPowerPlan(active);
            return Proc.Run(powercfg, "/setactive " + HighPerformancePlan, timeout, context.Cancel).Ok
                ? StepResult.Ok("Zapnuto napájení Vysoký výkon.")
                : StepResult.Warn("Windows změnu napájení nepovolil.");
        }

        public static StepResult ReduceEffects(StepContext context)
        {
            var user = context.User;
            const string explorer = @"Software\Microsoft\Windows\CurrentVersion\";
            context.Undo.SetRegistry(user.RegistryPath(@"Control Panel\Desktop\WindowMetrics"), "MinAnimate", "0", RegistryValueKind.String);
            context.Undo.SetRegistry(user.RegistryPath(explorer + @"Explorer\Advanced"), "TaskbarAnimations", 0, RegistryValueKind.DWord);
            context.Undo.SetRegistry(user.RegistryPath(explorer + @"Themes\Personalize"), "EnableTransparency", 0, RegistryValueKind.DWord);
            return new StepResult { Summary = "Animace a průhlednost vypnuty, projeví se po restartu.", RestartNeeded = true };
        }

        public static StepResult OptimizeDisks(StepContext context)
        {
            var result = new StepResult();
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                var letter = drive.Name.TrimEnd('\\');
                context.Status("Optimalizuji disk " + letter);
                // /O zvolí správný postup podle disku: TRIM pro SSD, defragmentaci pro HDD.
                var run = Proc.Run(Proc.System32("defrag.exe"), letter + " /O", TimeSpan.FromMinutes(90), context.Cancel);
                result.Details.Add("Disk " + letter + ": " + (run.Ok ? "optimalizován"
                    : run.TimedOut ? "nedokončeno, Windows bude pokračovat sám"
                    : "optimalizace není možná (kód " + run.ExitCode + ")"));
                if (!run.Ok) result.State = StepState.Warning;
            }
            result.Summary = result.State == StepState.Done ? "Disky jsou optimalizované." : "Některé disky optimalizovat nešly.";
            return result;
        }

        public static StepResult RestorePoint(StepContext context)
        {
            const int ModifySettings = 12, BeginSystemChange = 100;
            // Vypnutou Ochranu systému Windows při vytváření nehlásí, volání skončí jako úspěšné.
            var protection = Convert.ToInt32(Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval", 0) ?? 0) != 0;
            var failed = protection
                ? "Windows bod obnovení nevytvořily, i když je Ochrana systému zapnutá."
                : "Bod obnovení nevznikl, protože je ve Windows vypnutá Ochrana systému.";
            try
            {
                using (var restore = new ManagementClass(@"root\default", "SystemRestore", null))
                {
                    var code = Convert.ToInt32(restore.InvokeMethod("CreateRestorePoint",
                        new object[] { "KlimaMonster Čistič PC", ModifySettings, BeginSystemChange }));
                    if (code != 0) return StepResult.Warn(failed);
                }
                // Windows vytvoří nejvýš jeden bod za 24 hodin a další pokusy mlčky ignoruje.
                // Nový bod se v seznamu objeví až pár sekund po vytvoření.
                bool Recent(DateTime created) => created > DateTime.Now.AddHours(-25);
                var newest = Malware.Retry(() => Malware.Query(@"root\default", "SELECT CreationTime FROM SystemRestore")
                    .Select(p => ManagementDateTimeConverter.ToDateTime((string)p["CreationTime"]))
                    .DefaultIfEmpty(DateTime.MinValue).Max(), Recent, TimeSpan.FromSeconds(protection ? 60 : 5), context.Cancel);
                return Recent(newest)
                    ? StepResult.Ok("K dispozici je bod obnovení z " + newest.ToString("d. M. yyyy H:mm") + ".")
                    : StepResult.Warn(failed);
            }
            catch (Exception e) when (Malware.IsWmiError(e))
            {
                return StepResult.Warn(failed);
            }
        }
    }
}
