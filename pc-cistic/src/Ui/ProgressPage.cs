using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using UnimonterCistic.Core;

namespace UnimonterCistic.Ui
{
    /// <summary>Průběh práce, po dokončení i výsledek.</summary>
    internal sealed class ProgressPage : UserControl
    {
        public event Action StopRequested, UndoRequested, OpenReportRequested, RestartRequested, CloseRequested;

        private sealed class Row { public Label State, Title, Result; }

        private readonly Label heading = Theme.Label("", 17f, Theme.Ink, FontStyle.Bold);
        private readonly Label status = Theme.Label("", 10f, Theme.Muted);
        private readonly ProgressBar bar = new ProgressBar { Dock = DockStyle.Fill, Height = 10, Margin = new Padding(0, 10, 0, 6) };
        private readonly TableLayoutPanel table = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(24, 4, 24, 16),
        };
        private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        private readonly Dictionary<Step, Row> rows = new Dictionary<Step, Row>();
        private readonly Button stop = Theme.Secondary("Zastavit");
        private readonly Button undo = Theme.Secondary("Vrátit změny nastavení");
        private readonly Button open = Theme.Secondary("Otevřít zprávu");
        private readonly Button restart = Theme.Secondary("Restartovat počítač");
        private readonly Button close = Theme.Primary("Zavřít");

        public ProgressPage()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.White;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(table);

            var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Padding = new Padding(24, 18, 24, 6), Margin = Padding.Empty };
            heading.Margin = status.Margin = Padding.Empty;
            top.Controls.Add(heading);
            top.Controls.Add(status);
            top.Controls.Add(bar);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
                BackColor = Theme.Soft, Padding = new Padding(24, 12, 24, 12), Margin = Padding.Empty,
            };
            footer.Controls.AddRange(new Control[] { close, restart, open, undo, stop });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(top);
            layout.Controls.Add(scroll);
            layout.Controls.Add(footer);
            Controls.Add(layout);

            stop.Click += (s, e) =>
            {
                stop.Enabled = false;
                stop.Text = "Zastavuji…";
                StopRequested?.Invoke();
            };
            undo.Click += (s, e) => UndoRequested?.Invoke();
            open.Click += (s, e) => OpenReportRequested?.Invoke();
            restart.Click += (s, e) => RestartRequested?.Invoke();
            close.Click += (s, e) => CloseRequested?.Invoke();
        }

        public bool UndoAvailable { set => undo.Visible = value; }

        public void Begin(IReadOnlyCollection<Step> steps)
        {
            heading.Text = "Pracuji, nemusíte nic dělat";
            bar.Maximum = Math.Max(1, steps.Count);
            bar.Value = 0;
            rows.Clear();
            table.SuspendLayout();
            table.Controls.Clear();
            float scale;
            using (var graphics = CreateGraphics()) scale = graphics.DpiX / 96f;
            Padding Scaled(int left, int top, int right, int bottom) =>
                new Padding((int)(left * scale), (int)(top * scale), (int)(right * scale), (int)(bottom * scale));
            foreach (var step in steps)
            {
                var row = new Row
                {
                    State = Theme.Label("", 9.5f, Theme.Muted, FontStyle.Bold),
                    Title = Theme.Label(step.Title, 10.5f, Theme.Ink, FontStyle.Bold),
                    Result = Theme.Label("", 9.5f, Theme.Muted),
                };
                row.State.Margin = Scaled(0, 8, 14, 0);
                row.State.MinimumSize = new Size((int)(92 * scale), 0);
                row.Title.Margin = Scaled(0, 7, 0, 0);
                row.Result.Margin = Scaled(0, 1, 0, 2);
                row.Result.Dock = DockStyle.Fill;
                row.Result.Visible = false;
                table.Controls.Add(row.State);
                table.Controls.Add(row.Title);
                table.Controls.Add(row.Result);
                table.SetCellPosition(row.Result, new TableLayoutPanelCellPosition(1, rows.Count * 2 + 1));
                table.SetCellPosition(row.State, new TableLayoutPanelCellPosition(0, rows.Count * 2));
                table.SetCellPosition(row.Title, new TableLayoutPanelCellPosition(1, rows.Count * 2));
                rows.Add(step, row);
                Update(step);
            }
            table.ResumeLayout();
            foreach (var button in new[] { undo, open, restart, close }) button.Visible = false;
            stop.Visible = stop.Enabled = true;
            stop.Text = "Zastavit";
        }

        public void Update(Step step)
        {
            var row = rows[step];
            row.State.Text = step.State == StepState.Waiting ? "Čeká" : Core.Report.StateName(step.State);
            row.State.ForeColor = Theme.StateColor(step.State);
            if (step.State == StepState.Running)
            {
                status.Text = step.Title;
                scroll.ScrollControlIntoView(row.Title);
            }
            if (step.Result == null) return;
            row.Result.Text = string.Join("\n", new[] { step.Result.Summary }.Concat(step.Result.Details));
            row.Result.Visible = true;
            bar.Value = rows.Keys.Count(s => s.Result != null);
        }

        public void ShowStatus(string text)
        {
            if (text.Length > 0) status.Text = text;
        }

        public void End(Core.Report report, bool undoAvailable)
        {
            var problems = report.Steps.Count(s => s.State == StepState.Failed || s.State == StepState.Warning);
            heading.Text = report.Cancelled ? "Zastaveno" : problems > 0 ? "Hotovo, něco si zaslouží pozornost" : "Hotovo";
            var parts = new List<string> { "Uvolněno " + Format.Size(report.FreedBytes) };
            if (report.Removed > 0) parts.Add("odebráno " + Format.Count(report.Removed, "program", "programy", "programů"));
            if (report.Threats > 0) parts.Add("nalezeno " + Format.Count(report.Threats, "hrozba", "hrozby", "hrozeb"));
            status.Text = string.Join(", ", parts) + "." + (report.RestartNeeded ? " Změny se dokončí po restartu počítače." : "");
            bar.Value = bar.Maximum;
            stop.Visible = false;
            close.Visible = true;
            open.Visible = report.FilePath != null;
            restart.Visible = report.RestartNeeded;
            undo.Visible = undoAvailable;
            scroll.AutoScrollPosition = Point.Empty;
            close.Focus();
        }
    }
}
