using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KlimaMonsterCistic.Core;

namespace KlimaMonsterCistic.Ui
{
    /// <summary>Průběh práce, po dokončení i výsledek.</summary>
    internal sealed class ProgressPage : Panel
    {
        public event Action StopRequested, UndoRequested, OpenReportRequested, RestartRequested, CloseRequested;

        private readonly TextBlock heading = new TextBlock("", 18, Theme.Ink, FontStyle.Bold) { BackColor = Theme.Ground };
        private readonly TextBlock status = new TextBlock("", 10.5f, Theme.Muted) { BackColor = Theme.Ground };
        private readonly Bar bar = new Bar();
        private readonly Figure freed = new Figure("Uvolněné místo");
        private readonly Figure removed = new Figure("Odebrané programy a aplikace");
        private readonly Figure threats = new Figure("Nalezené hrozby");
        private readonly Columns figures;
        private readonly Stack content = new Stack(14);
        private readonly Scroller scroller;
        private readonly Dictionary<Step, StepRow> rows = new Dictionary<Step, StepRow>();
        private readonly ActionButton stop = new ActionButton("Zastavit", ButtonLook.Quiet);
        private readonly ActionButton undo = new ActionButton("Vrátit nastavení", ButtonLook.Quiet);
        private readonly ActionButton open = new ActionButton("Otevřít zprávu", ButtonLook.Quiet);
        private readonly ActionButton restart = new ActionButton("Restartovat počítač", ButtonLook.Quiet);
        private readonly ActionButton close = new ActionButton("Zavřít", ButtonLook.Primary);
        private readonly Footer footer;
        private bool done;

        public ProgressPage()
        {
            BackColor = Theme.Ground;
            DoubleBuffered = true;
            figures = new Columns(12, freed, removed, threats);
            scroller = new Scroller(content, 24);
            footer = new Footer("", close, restart, open, undo, stop);
            Controls.AddRange(new Control[] { heading, status, bar, scroller, footer });
            stop.Click += (s, e) =>
            {
                stop.Enabled = false;
                stop.Text = "Zastavuji…";
                footer.PerformLayout();
                StopRequested?.Invoke();
            };
            undo.Click += (s, e) => UndoRequested?.Invoke();
            open.Click += (s, e) => OpenReportRequested?.Invoke();
            restart.Click += (s, e) => RestartRequested?.Invoke();
            close.Click += (s, e) => CloseRequested?.Invoke();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var side = Theme.Px(24);
            var width = Math.Max(1, Width - 2 * side);
            var y = Theme.Px(16);
            foreach (var line in new[] { heading, status })
            {
                var height = Math.Max(Theme.Px(18), line.GetPreferredSize(new Size(width, 0)).Height);
                line.SetBounds(side, y, width, height);
                y += height + Theme.Px(4);
            }
            bar.SetBounds(side, y + Theme.Px(6), width, Theme.Px(12));
            if (!done) y += Theme.Px(24);
            y += Theme.Px(8);
            footer.SetBounds(0, Height - Footer.PreferredHeight, Width, Footer.PreferredHeight);
            scroller.SetBounds(0, y, Width, Math.Max(1, Height - y - Footer.PreferredHeight));
        }

        public bool UndoAvailable { set => footer.Show(undo, value); }

        public void Begin(IReadOnlyCollection<Step> steps)
        {
            done = false;
            heading.Text = "Pracuji, nemusíte nic dělat";
            status.Text = "Připravuji se…";
            bar.Value = 0;
            bar.Visible = true;
            rows.Clear();
            foreach (var step in steps) rows.Add(step, new StepRow(step));
            content.Controls.Clear();
            content.Controls.Add(new Card(null, rows.Values.ToArray<Control>()));
            foreach (var button in new[] { undo, open, restart, close }) footer.Show(button, false);
            footer.Show(stop, true);
            scroller.Refit();
            PerformLayout();
        }

        public void Update(Step step)
        {
            var row = rows[step];
            row.Sync();
            if (step.State == StepState.Running) ShowStatus(step.Title);
            bar.Value = (double)rows.Values.Count(r => r.Finished) / rows.Count;
            scroller.Refit();
            scroller.ScrollControlIntoView(row);
        }

        public void ShowStatus(string text)
        {
            if (text.Length > 0) status.Text = text;
        }

        public void End(Core.Report report, bool undoAvailable)
        {
            done = true;
            var problems = report.Steps.Count(s => s.State == StepState.Failed || s.State == StepState.Warning);
            heading.Text = report.Cancelled ? "Zastaveno" : problems > 0 ? "Hotovo, něco si zaslouží pozornost" : "Hotovo, počítač je uklizený";
            status.Text = (problems > 0 ? "Podívejte se na položky označené vykřičníkem nebo křížkem. " : "") +
                (report.RestartNeeded ? "Některé změny se dokončí po restartu počítače." : problems > 0 ? "" : "Všechny kroky proběhly v pořádku.");
            freed.Set(Format.Size(report.FreedBytes), Theme.Ice);
            removed.Set(report.Removed.ToString(), Theme.Ice);
            var active = report.Steps.Any(s => s.State == StepState.Failed && s.Result?.Threats > 0);
            threats.Set(report.Threats.ToString(), active ? Theme.Bad : report.Threats > 0 ? Theme.Caution : Theme.Good);
            bar.Visible = false;
            content.Controls.Add(figures);
            content.Controls.SetChildIndex(figures, 0);
            footer.Show(stop, false);
            footer.Show(close, true);
            footer.Show(open, report.FilePath != null);
            footer.Show(restart, report.RestartNeeded);
            footer.Show(undo, undoAvailable);
            PerformLayout();
            scroller.Refit();
            scroller.AutoScrollPosition = Point.Empty;
            close.Focus();
        }
    }
}
