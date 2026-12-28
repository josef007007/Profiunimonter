using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using KlimaMonsterCistic.Core;
using KlimaMonsterCistic.Ui;
using Xunit;

namespace KlimaMonsterCistic.Tests
{
    /// <summary>Projde okno aplikace s ukázkovými daty a uloží snímky do složky v KLIMAMONSTER_SNIMKY.</summary>
    public class WindowTests
    {
        private static Snapshot Demo() => new Snapshot
        {
            User = new TargetUser("S-1-5-21-1-2-3-1001", @"C:\Users\ukazka", true),
            Drive = "C:", DriveFree = 38L << 30, DriveTotal = 237L << 30, DefenderRuns = true,
            TempBytes = 2362232012, BrowserBytes = 912680550, RecycleBytes = 0, ErrorReportBytes = 48234496, UpdateBytes = 3543348019,
            RunningBrowsers = { "Google Chrome" },
            Programs =
            {
                new InstalledProgram { Name = "OneLaunch", Publisher = "OneLaunch Technologies", Recommended = true, SilentExe = "x", SizeBytes = 312 << 20, Installed = new DateTime(2026, 3, 2) },
                new InstalledProgram { Name = "7-Zip 24.08 (x64)", Publisher = "Igor Pavlov", SilentExe = "x", SizeBytes = 5 << 20, Installed = new DateTime(2025, 1, 14) },
                new InstalledProgram { Name = "Google Chrome", Publisher = "Google LLC" },
            },
            StoreApps =
            {
                StoreApps.Match("king.com.CandyCrushSaga", "a"), StoreApps.Match("Microsoft.WindowsFeedbackHub", "b"),
                StoreApps.Match("Microsoft.MicrosoftSolitaireCollection", "c"),
            },
            Startup =
            {
                new StartupItem { Name = "Spotify", Command = @"C:\Users\ukazka\AppData\Roaming\Spotify\Spotify.exe --autostart", Recommended = true },
                new StartupItem { Name = "Microsoft OneDrive", Command = "\"C:\\Program Files\\Microsoft OneDrive\\OneDrive.exe\" /background" },
            },
        };

        /// <summary>Ukázkový běh se u kontroly malwaru zastaví, dokud si test neuloží snímek průběhu.</summary>
        private static readonly ManualResetEventSlim Continue = new ManualResetEventSlim();

        private static Core.Report DemoRun(Plan plan, TargetUser user, List<Step> steps, Action<Step> changed, Action<string> status, CancellationToken cancel)
        {
            StepResult Demo(string title)
            {
                switch (title)
                {
                    case "Bod obnovení Windows":
                        return StepResult.Warn("Bod obnovení nevznikl, protože je ve Windows vypnutá Ochrana systému.");
                    case "Dočasné soubory":
                        return Cleanup.Report(new CleanStats { Files = 4312, Bytes = 2362232012, Skipped = 12 });
                    case "Malware: rychlá kontrola":
                        return new StepResult
                        {
                            State = StepState.Failed, Threats = 2,
                            Summary = "Neodstraněné hrozby: 1. Otevřete Zabezpečení Windows a dokončete odstranění.",
                            Details = { "Zneškodněno: PUA:Win32/OneLaunch", @"    file:_C:\Users\ukazka\Downloads\setup.exe", "STÁLE AKTIVNÍ: Trojan:Win32/Ukazka" },
                        };
                    default:
                        return new StepResult { Summary = "V pořádku.", RestartNeeded = true };
                }
            }
            foreach (var step in steps)
            {
                step.State = StepState.Running;
                changed(step);
                if (step.Title == "Malware: rychlá kontrola")
                {
                    status("Microsoft Defender kontroluje počítač.");
                    Assert.True(Continue.Wait(TimeSpan.FromSeconds(30)));
                }
                step.Result = Demo(step.Title);
                step.State = step.Result.State;
                changed(step);
            }
            return new Core.Report { Steps = steps, Finished = DateTime.Now, FilePath = "x" };
        }

        [Fact]
        public void WorksAt100Percent() => WindowShowsPlanAndResult(1f, "");

        [Fact]
        public void WorksAt150Percent() => WindowShowsPlanAndResult(1.5f, "150-");

        private static void WindowShowsPlanAndResult(float scale, string prefix) => OnUiThread(async () =>
        {
            Theme.Scale = scale;
            Continue.Reset();
            using (var form = new MainForm(_ => Demo(), DemoRun))
            {
                form.Show();
                await Until(() => form.StartPage.Enabled && Find<Button>(form, "Spustit vše").Enabled);
                for (var tab = 0; tab < 4; tab++)
                {
                    form.StartPage.ShowTab(tab);
                    await Save(form, prefix + "start-" + (tab + 1));
                    AssertNothingOverlaps(form);
                }

                var plan = form.StartPage.BuildPlan();
                Assert.Equal(new[] { "OneLaunch" }, plan.Programs.Select(p => p.Name));
                Assert.Equal(2, plan.StoreApps.Count);
                Assert.Equal(new[] { "Spotify" }, plan.Startup.Select(p => p.Name));
                Assert.Equal(ScanKind.Quick, plan.Scan);
                Assert.Null(plan.WeeklyMaintenance);
                Assert.False(plan.ReduceEffects);

                Find<Button>(form, "Spustit vše").PerformClick();
                await Until(() => Descendants(form).OfType<TextBlock>().Any(l => l.Text == "Microsoft Defender kontroluje počítač."));
                await Save(form, prefix + "prubeh");
                AssertNothingOverlaps(form);
                Continue.Set();
                await Until(() => Descendants(form).OfType<TextBlock>().Any(l => l.Text == "Hotovo, něco si zaslouží pozornost"));
                Assert.True(Find<Button>(form, "Zavřít").Visible);
                Assert.False(Find<Button>(form, "Zastavit").Visible);
                await Save(form, prefix + "vysledek");
                AssertNothingOverlaps(form);
                form.Size = form.MinimumSize;
                await Save(form, prefix + "vysledek-male-okno");
                AssertNothingOverlaps(form);
            }
        });

        /// <summary>Viditelné prvky vedle sebe se nesmí překrývat ani vyčnívat ze svého rámu do šířky.</summary>
        private static void AssertNothingOverlaps(Control parent)
        {
            var visible = parent.Controls.Cast<Control>().Where(c => c.Visible).ToList();
            foreach (var control in visible)
            {
                Assert.True(control.Left >= 0 && control.Right <= parent.Width, control.GetType().Name + " \"" + control.Text + "\" vyčnívá.");
                foreach (var other in visible.Where(o => o != control))
                    Assert.False(control.Bounds.IntersectsWith(other.Bounds), control.GetType().Name + " \"" + control.Text + "\" překrývá " + other.GetType().Name + " \"" + other.Text + "\".");
                AssertNothingOverlaps(control);
            }
        }

        private static T Find<T>(Control parent, string text) where T : Control =>
            Descendants(parent).OfType<T>().First(c => c.Text == text);

        private static IEnumerable<Control> Descendants(Control parent) =>
            parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));

        private static async Task Until(Func<bool> condition)
        {
            for (var i = 0; !condition(); i++)
            {
                Assert.True(i < 200, "Okno nereaguje.");
                await Task.Delay(50);
            }
        }

        private static async Task Save(Form form, string name)
        {
            await Task.Delay(250);
            await AssertCalm(name);
            AssertDark(form, name);
            var folder = Environment.GetEnvironmentVariable("KLIMAMONSTER_SNIMKY");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            using (var image = new Bitmap(form.Width, form.Height))
            {
                if (Type.GetType("Mono.Runtime") == null) form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                else using (var screen = Graphics.FromImage(image)) screen.CopyFromScreen(form.Location, Point.Empty, form.Size);
                image.Save(Path.Combine(folder, name + ".png"));
            }
        }

        /// <summary>Okno, ve kterém se nic neděje, nesmí zatěžovat procesor ani ukrajovat paměť.</summary>
        private static async Task AssertCalm(string name)
        {
            if (Type.GetType("Mono.Runtime") != null) return;
            using (var process = Process.GetCurrentProcess())
            {
                var cpu = process.TotalProcessorTime;
                await Task.Delay(500);
                process.Refresh();
                var busy = (process.TotalProcessorTime - cpu).TotalMilliseconds;
                var memory = process.PrivateMemorySize64 >> 20;
                Assert.True(busy < 250 && memory < 600, name + ": za půl sekundy " + busy + " ms procesoru, paměť " + memory + " MB.");
            }
        }

        /// <summary>Tmavý vzhled: světlých bodů smí být jen tolik, kolik zabere text, logo a příšera.</summary>
        private static void AssertDark(Form form, string name)
        {
            if (Type.GetType("Mono.Runtime") != null) return; // Mono neumí vykreslit okno do obrázku
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                var client = form.RectangleToScreen(form.ClientRectangle);
                client.Offset(-form.Left, -form.Top);
                int light = 0, all = 0;
                for (var y = client.Top; y < client.Bottom; y += 3)
                for (var x = client.Left; x < client.Right; x += 3)
                {
                    all++;
                    if (image.GetPixel(x, y).GetBrightness() > 0.6f) light++;
                }
                var share = 100.0 * light / all;
                Assert.True(share > 0.5 && share < 8, name + ": světlých bodů je " + share.ToString("0.0") + " %.");
            }
        }

        private static void OnUiThread(Func<Task> test)
        {
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, true);
                Application.ThreadException += (s, e) => error = error ?? ExceptionDispatchInfo.Capture(e.Exception);
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                var context = new ApplicationContext();
                SynchronizationContext.Current.Post(async _ =>
                {
                    try { await test(); }
                    catch (Exception e) { error = error ?? ExceptionDispatchInfo.Capture(e); }
                    finally { context.ExitThread(); }
                }, null);
                Application.Run(context);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true; // zaseknuté okno nesmí držet celý testovací proces
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromMinutes(2)), "Test okna nedoběhl.");
            error?.Throw();
        }
    }
}
