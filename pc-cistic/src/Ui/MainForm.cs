using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using UnimonterCistic.Core;

namespace UnimonterCistic.Ui
{
    internal delegate Core.Report RunPlan(Plan plan, TargetUser user, List<Step> steps,
        Action<Step> changed, Action<string> status, CancellationToken cancel);

    internal sealed class MainForm : Form
    {
        private const string AppName = "Unimonter Čistič PC";
        private readonly Func<CancellationToken, Snapshot> load;
        private readonly RunPlan run;
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private readonly Label subtitle = Theme.Label("Zjišťuji stav počítače…", 10f, Color.FromArgb(203, 213, 225));
        private readonly StartPage startPage = new StartPage();
        private readonly ProgressPage progressPage = new ProgressPage { Visible = false };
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
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(960, 720);
            MinimumSize = new Size(760, 520);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); }
            catch (ArgumentException) { /* spuštěno ze síťové složky */ }

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Ink, Padding = new Padding(24, 14, 24, 14),
            };
            var title = Theme.Label(AppName, 16f, Color.White, FontStyle.Bold);
            title.Margin = subtitle.Margin = Padding.Empty;
            header.Controls.Add(title);
            header.Controls.Add(subtitle);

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
                if (!IsDisposed) subtitle.Text = "Stav počítače se nepodařilo zjistit: " + error.GetBaseException().Message;
                return;
            }
            if (IsDisposed) return;
            var protection = snapshot.DefenderRuns ? "chrání ho Microsoft Defender"
                : snapshot.OtherAntiviruses.Count > 0 ? "chrání ho " + string.Join(", ", snapshot.OtherAntiviruses)
                : "počítač teď nechrání žádný antivirus";
            subtitle.Text = "Disk " + snapshot.Drive + " má volno " + Format.Size(snapshot.DriveFree) + " z " +
                Format.Size(snapshot.DriveTotal) + ", " + protection + ".";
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
