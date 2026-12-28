using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using KlimaMonsterCistic.Core;

namespace KlimaMonsterCistic.Ui
{
    internal delegate Core.Report RunPlan(Plan plan, TargetUser user, List<Step> steps,
        Action<Step> changed, Action<string> status, CancellationToken cancel);

    internal sealed class MainForm : Form
    {
        private const string AppName = "KlimaMonster Čistič PC";
        private readonly Func<CancellationToken, Snapshot> load;
        private readonly RunPlan run;
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private readonly Header header = new Header() { Dock = DockStyle.Top, Height = Header.PreferredHeight };
        private readonly StartPage startPage = new StartPage { Dock = DockStyle.Fill };
        private readonly ProgressPage progressPage = new ProgressPage { Dock = DockStyle.Fill, Visible = false };
        private Snapshot snapshot;
        private Core.Report report;
        private bool working, closeWhenDone;

        public MainForm(Func<CancellationToken, Snapshot> load, RunPlan run)
        {
            this.load = load;
            this.run = run;
            SuspendLayout();
            Text = AppName;
            Font = Theme.Text(9.75f);
            // Rozměry se násobí přes Theme.Px, automatické zvětšování by je zvětšilo podruhé.
            AutoScaleMode = AutoScaleMode.None;
            var screen = Screen.PrimaryScreen.WorkingArea.Size;
            var frame = SystemInformation.CaptionHeight + 2 * SystemInformation.FrameBorderSize.Height;
            ClientSize = new Size(Math.Min(Theme.Px(1040), screen.Width - 2 * SystemInformation.FrameBorderSize.Width),
                Math.Min(Theme.Px(760), screen.Height - frame));
            MinimumSize = new Size(Math.Min(Theme.Px(820), screen.Width), Math.Min(Theme.Px(560), screen.Height));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Ground;
            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); }
            catch (ArgumentException) { /* spuštěno ze síťové složky */ }

            Controls.Add(startPage);
            Controls.Add(progressPage);
            Controls.Add(header);
            ResumeLayout(true);

            startPage.StartRequested += Start;
            startPage.UndoRequested += Undo;
            progressPage.UndoRequested += Undo;
            progressPage.StopRequested += cancel.Cancel;
            progressPage.CloseRequested += Close;
            progressPage.OpenReportRequested += () => Process.Start(Proc.System32("notepad.exe"), "\"" + report.FilePath + "\"");
            progressPage.RestartRequested += Restart;
        }

        /// <summary>Tmavý titulek okna. Starší Windows 10 volbu neznají a nechají ho světlý.</summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            var dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await Prepare();
        }

        private async Task Prepare()
        {
            try
            {
                snapshot = await Task.Run(() => load(cancel.Token));
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error)
            {
                if (!IsDisposed) header.Status = "Stav počítače se nepodařilo zjistit: " + error.GetBaseException().Message;
                return;
            }
            if (IsDisposed) return;
            var protection = snapshot.DefenderRuns ? "Počítač chrání Microsoft Defender."
                : snapshot.OtherAntiviruses.Count > 0 ? "Počítač chrání " + string.Join(", ", snapshot.OtherAntiviruses) + "."
                : "Počítač teď nechrání žádný antivirus.";
            header.Status = protection;
            header.ShowDisk(snapshot.Drive, snapshot.DriveFree, snapshot.DriveTotal);
            startPage.Fill(snapshot);
            startPage.UndoAvailable = UndoAvailable();
        }

        internal StartPage StartPage => startPage;

        private async void Start(Plan plan)
        {
            var steps = plan.Steps();
            if (steps.Count == 0)
            {
                MessageBox.Show(this, "Nic není zaškrtnuté.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            working = true;
            startPage.Visible = false;
            progressPage.Visible = true;
            progressPage.Begin(steps);
            var changed = new Progress<Step>(progressPage.Update);
            var status = new Progress<string>(progressPage.ShowStatus);
            report = await Task.Run(() => run(plan, snapshot.User, steps,
                ((IProgress<Step>)changed).Report, ((IProgress<string>)status).Report, cancel.Token));
            working = false;
            progressPage.End(report, UndoAvailable());
            if (closeWhenDone) Close();
        }

        private static bool UndoAvailable()
        {
            try { return new UndoStore().HasChanges; }
            catch (Exception e) when (SafeDelete.IsFileError(e)) { return false; }
        }

        private async void Undo()
        {
            if (MessageBox.Show(this,
                "Vrátit programy po startu, napájení, vzhled a nastavení Defenderu do stavu před čištěním?\n\n" +
                "Smazané soubory a odinstalované programy se nevrátí.", AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            Enabled = false;
            var errors = new List<string>();
            int restored;
            try { restored = await Task.Run(() => new UndoStore().RestoreAll(errors)); }
            finally { Enabled = true; }
            startPage.UndoAvailable = progressPage.UndoAvailable = UndoAvailable();
            MessageBox.Show(this, "Vráceno: " + Format.Count(restored, "nastavení", "nastavení", "nastavení") + "." +
                (errors.Count > 0 ? "\nNepodařilo se vrátit:\n" + string.Join("\n", errors) : ""), AppName,
                MessageBoxButtons.OK, errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private void Restart()
        {
            if (MessageBox.Show(this, "Restartovat počítač teď? Uložte si rozdělanou práci.", AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Process.Start(Proc.System32("shutdown.exe"), "/r /t 5");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (working)
            {
                e.Cancel = true;
                if (closeWhenDone || MessageBox.Show(this, "Práce ještě běží. Zastavit ji a zavřít aplikaci?", AppName,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                closeWhenDone = true;
            }
            cancel.Cancel();
        }
    }
}
