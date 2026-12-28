using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using KlimaMonsterCistic.Core;
using KlimaMonsterCistic.Ui;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace KlimaMonsterCistic
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // Aplikace běží s právy správce: knihovny smí načítat jen ze složky Windows,
            // ne ze složky, ve které zrovna leží (typicky Stažené soubory).
            SetDefaultDllDirectories(LoadLibrarySearchSystem32);

            using (var single = new Mutex(true, @"Global\KlimaMonsterCisticPC", out var first))
            {
                var automatic = args.Contains("/auto", StringComparer.OrdinalIgnoreCase);
                if (!first)
                {
                    if (!automatic)
                        MessageBox.Show("Čistič už běží, možná právě probíhá týdenní údržba. Zkuste to za chvíli.",
                            "KlimaMonster Čistič PC", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
                if (automatic) return RunAutomatically();

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(Snapshot.Load, Engine.Run));
                GC.KeepAlive(single);
                return 0;
            }
        }

        private static int RunAutomatically()
        {
            var plan = Plan.Maintenance();
            var report = Engine.Run(plan, TargetUser.Detect(), plan.Steps(), _ => { }, _ => { }, CancellationToken.None);
            return report.Steps.Any(s => s.State == StepState.Failed) ? 2 : 0;
        }

        private const uint LoadLibrarySearchSystem32 = 0x800;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetDefaultDllDirectories(uint flags);
    }
}
