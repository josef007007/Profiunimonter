using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using UnimonterCistic.Core;

namespace UnimonterCistic.Ui
{
    /// <summary>Jediná obrazovka, kde se něco vybírá a potvrzuje.</summary>
    internal sealed class StartPage : UserControl
    {
        public event Action<Plan> StartRequested;
        public event Action UndoRequested;

        private sealed class OptionRow
        {
            public CheckBox Check;
            public Label Description, Size;
        }

        private readonly TableLayoutPanel options = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(24, 4, 24, 16),
        };
        private readonly OptionRow temp, browsers, errors, bin, updates, components, malware, disks, power, effects, restore, weekly;
        private readonly RadioButton quick = new RadioButton { Text = "Rychlá (asi 10 minut)", AutoSize = true, Checked = true };
        private readonly RadioButton full = new RadioButton { Text = "Úplná, celý disk (i několik hodin)", AutoSize = true };

        private readonly ListView programs = List("Program", 300, "Vydavatel", 210, "Nainstalováno", 120, "Velikost", 90, "Odinstalace", 130);
        private readonly ListView storeApps = List("Aplikace", 420, "Balíček", 430);
        private readonly ListView startup = List("Program", 330, "Co se spouští", 520);

        private readonly FlowLayoutPanel tabs = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(20, 12, 20, 8), WrapContents = false,
        };
        private readonly Panel pages = new Panel { Dock = DockStyle.Fill };
        private readonly RadioButton programsTab, storeTab, startupTab;
        private readonly Button start = Theme.Primary("Spustit vše");
        private readonly Button undo = Theme.Secondary("Vrátit změny nastavení");
        private Snapshot snapshot;

        public StartPage()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.White;
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Heading("Čištění");
            temp = Option("Dočasné soubory", "Zbytky po programech a instalacích starší než 24 hodin.", true);
            browsers = Option("Mezipaměť prohlížečů", "Hesla, historie i přihlášení zůstanou. Otevřené prohlížeče se přeskočí.", true);
            bin = Option("Koš", "Jen položky, které v něm leží déle než 30 dnů.", true);
            errors = Option("Hlášení o chybách", "Záznamy o pádech programů starší než 7 dnů.", true);
            updates = Option("Stažené aktualizace Windows", "Instalační soubory. Kdyby Windows některý ještě potřeboval, stáhne si ho znovu.", true);
            components = Option("Staré součásti Windows", "Předchozí verze systémových souborů. Trvá až 20 minut a dříve nainstalované aktualizace pak nejde odebrat.", true);

            Heading("Malware");
            malware = Option("Najít a odstranit malware", "Zkontroluje počítač nástroji Microsoft Defender a MRT s nejnovější databází.", true);
            var kinds = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(18, 2, 0, 8), WrapContents = false };
            kinds.Controls.AddRange(new Control[] { quick, full });
            options.Controls.Add(kinds);
            options.SetColumnSpan(kinds, 2);

            Heading("Výkon");
            disks = Option("Optimalizovat disky", "TRIM pro SSD, defragmentace pro klasické disky. U velkého klasického disku trvá i přes hodinu.", true);
            power = Option("Napájení Vysoký výkon", "Počítač nebude šetřit výkonem, spotřebuje trochu víc elektřiny.", true);
            effects = Option("Vypnout animace a průhlednost", "Pomůže hlavně starším a slabším počítačům.", false);

            Heading("Jistota a pravidelnost");
            restore = Option("Nejdřív vytvořit bod obnovení", "Kdyby něco nesedělo, Windows se dá vrátit do stavu před čištěním.", true);
            weekly = Option("Opakovat samo každý týden",
                "V neděli vyčistí soubory, zkontroluje malware a disky. Už bez dotazu na oprávnění. Nic neodinstaluje.", false);

            malware.Check.CheckedChanged += (s, e) => quick.Enabled = full.Enabled = malware.Check.Checked;
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            scroll.Controls.Add(options);

            AddTab("Co se provede", scroll).Checked = true;
            programsTab = AddTab("Programy", Page(programs,
                "Zaškrtněte programy, které už nepoužíváte. Odinstalují se bez dalšího dotazu. Předvybrané jsou jen známé nevyžádané programy."));
            storeTab = AddTab("Aplikace Windows", Page(storeApps,
                "Předinstalované aplikace. Předvybrané jsou reklamní hry a nástroje, které Microsoft ukončil nebo které jen propagují jeho služby."));
            startupTab = AddTab("Po startu", Page(startup,
                "Zaškrtnuté programy se přestanou spouštět s Windows. Zůstanou nainstalované a normálně je otevřete, až je budete chtít."));

            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, BackColor = Theme.Soft, Padding = new Padding(24, 12, 24, 12),
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var note = Theme.Label("Kliknutím vše potvrdíte. Pak už se aplikace na nic neptá.\nPředtím si uložte rozdělanou práci a zavřete prohlížeč.", 9.5f, Theme.Muted);
            note.Anchor = AnchorStyles.Left;
            footer.Controls.Add(note);
            footer.Controls.Add(undo);
            footer.Controls.Add(start);
            undo.Visible = false;
            start.Enabled = false;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(tabs);
            layout.Controls.Add(pages);
            layout.Controls.Add(footer);
            footer.Margin = pages.Margin = tabs.Margin = Padding.Empty;
            Controls.Add(layout);

            foreach (var list in new[] { programs, storeApps, startup }) list.ItemChecked += (s, e) => UpdateTabs();
            programs.ItemCheck += (s, e) =>
            {
                if (!((InstalledProgram)programs.Items[e.Index].Tag).CanRunUnattended) e.NewValue = CheckState.Unchecked;
            };
            start.Click += (s, e) => StartRequested?.Invoke(BuildPlan());
            undo.Click += (s, e) => UndoRequested?.Invoke();
        }

        public bool UndoAvailable { set => undo.Visible = value; }

        public void ShowTab(int index) => ((RadioButton)tabs.Controls[index]).Checked = true;

        public void Fill(Snapshot s)
        {
            snapshot = s;
            SetSize(temp, s.TempBytes);
            SetSize(browsers, s.BrowserBytes);
            SetSize(bin, s.RecycleBytes);
            SetSize(errors, s.ErrorReportBytes);
            SetSize(updates, s.UpdateBytes);
            if (s.RunningBrowsers.Count > 0)
            {
                browsers.Description.Text = "Hesla, historie i přihlášení zůstanou. Zavřete " +
                    string.Join(", ", s.RunningBrowsers.Distinct()) + ", jinak se přeskočí.";
                browsers.Description.ForeColor = Theme.Caution;
            }
            if (!s.DefenderRuns)
            {
                malware.Description.Text = s.OtherAntiviruses.Count > 0
                    ? "Defender je vypnutý, protože počítač chrání " + string.Join(", ", s.OtherAntiviruses) + ". Proběhne jen kontrola nástrojem MRT."
                    : "Microsoft Defender je vypnutý. Zapněte ho v aplikaci Zabezpečení Windows, jinak proběhne jen kontrola nástrojem MRT.";
                malware.Description.ForeColor = Theme.Caution;
            }
            if (s.HasBattery)
            {
                power.Check.Checked = power.Check.Enabled = false;
                power.Description.Text = "Na notebooku se nezapíná, zkracovalo by výdrž baterie.";
            }
            weekly.Check.Checked = s.WeeklyMaintenance;

            Fill(programs, s.Programs, p => p.Recommended, p => new[]
            {
                p.Name, p.Publisher, p.Installed?.ToString("d. M. yyyy") ?? "",
                p.SizeBytes > 0 ? Format.Size(p.SizeBytes) : "", p.CanRunUnattended ? "automaticky" : "jen ručně",
            });
            foreach (ListViewItem item in programs.Items)
                if (!((InstalledProgram)item.Tag).CanRunUnattended) item.ForeColor = SystemColors.GrayText;
            Fill(storeApps, s.StoreApps, a => a.Recommended, a => new[] { a.Name, a.PackageName });
            Fill(startup, s.Startup, i => i.Recommended, i => new[] { i.Name, i.Command });
            UpdateTabs();
            start.Enabled = true;
            start.Focus();
        }

        internal Plan BuildPlan()
        {
            var scan = !malware.Check.Checked ? ScanKind.None : full.Checked ? ScanKind.Full : ScanKind.Quick;
            return new Plan
            {
                RestorePoint = restore.Check.Checked,
                Temp = temp.Check.Checked,
                Browsers = browsers.Check.Checked,
                RecycleBin = bin.Check.Checked,
                ErrorReports = errors.Check.Checked,
                UpdateCache = updates.Check.Checked,
                ComponentStore = components.Check.Checked,
                Scan = scan,
                DetectUnwantedApps = scan != ScanKind.None,
                OptimizeDisks = disks.Check.Checked,
                HighPerformance = power.Check.Checked,
                ReduceEffects = effects.Check.Checked,
                Programs = Checked<InstalledProgram>(programs),
                StoreApps = Checked<StoreApp>(storeApps),
                Startup = Checked<StartupItem>(startup),
                WeeklyMaintenance = weekly.Check.Checked == snapshot.WeeklyMaintenance ? (bool?)null : weekly.Check.Checked,
            };
        }

        private static List<T> Checked<T>(ListView list) =>
            list.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (T)i.Tag).ToList();

        private static void Fill<T>(ListView list, IEnumerable<T> data, Func<T, bool> check, Func<T, string[]> columns)
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var entry in data)
                list.Items.Add(new ListViewItem(columns(entry)) { Tag = entry, Checked = check(entry) });
            list.EndUpdate();
        }

        private void UpdateTabs()
        {
            programsTab.Text = "Programy (" + CheckedCount(programs) + ")";
            storeTab.Text = "Aplikace Windows (" + CheckedCount(storeApps) + ")";
            startupTab.Text = "Po startu (" + CheckedCount(startup) + ")";
        }

        private static int CheckedCount(ListView list) => list.Items.Cast<ListViewItem>().Count(i => i.Checked);

        private static void SetSize(OptionRow row, long bytes) => row.Size.Text = bytes > 0 ? Format.Size(bytes) : "čisto";

        private void Heading(string text)
        {
            var label = Theme.Label(text, 12f, Theme.Ink, FontStyle.Bold);
            label.Margin = new Padding(0, 14, 0, 4);
            options.Controls.Add(label);
            options.SetColumnSpan(label, 2);
        }

        private OptionRow Option(string title, string description, bool on)
        {
            var row = new OptionRow
            {
                Check = new CheckBox
                {
                    Text = title, Checked = on, AutoSize = true, Font = Theme.Text(10.5f, FontStyle.Bold),
                    ForeColor = Theme.Ink, Margin = new Padding(0, 4, 0, 0), AccessibleDescription = description,
                },
                Size = Theme.Label("", 10.5f, Theme.Brand, FontStyle.Bold),
                Description = Theme.Label(description, 9.5f, Theme.Muted),
            };
            row.Size.Anchor = AnchorStyles.Right;
            row.Size.Margin = new Padding(12, 4, 0, 0);
            row.Description.Dock = DockStyle.Fill;
            row.Description.Margin = new Padding(18, 0, 0, 6);
            options.Controls.Add(row.Check);
            options.Controls.Add(row.Size);
            options.Controls.Add(row.Description);
            options.SetColumnSpan(row.Description, 2);
            return row;
        }

        private RadioButton AddTab(string text, Control page)
        {
            page.Visible = false;
            pages.Controls.Add(page);
            var tab = new RadioButton
            {
                Text = text, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = true,
                Font = Theme.Text(10.5f), ForeColor = Theme.Muted, Padding = new Padding(8, 4, 8, 4), Margin = new Padding(0, 0, 6, 0),
            };
            tab.FlatAppearance.BorderSize = 0;
            tab.FlatAppearance.CheckedBackColor = ColorTranslator.FromHtml("#e0eaff");
            tab.FlatAppearance.MouseOverBackColor = Theme.Soft;
            tab.CheckedChanged += (s, e) =>
            {
                page.Visible = tab.Checked;
                tab.ForeColor = tab.Checked ? Theme.BrandDark : Theme.Muted;
            };
            tabs.Controls.Add(tab);
            return tab;
        }

        private static Control Page(ListView list, string explanation)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(24, 6, 24, 14) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var label = Theme.Label(explanation, 9.5f, Theme.Muted);
            label.Dock = DockStyle.Fill;
            label.Margin = new Padding(0, 0, 0, 10);
            layout.Controls.Add(label);
            layout.Controls.Add(list);
            return layout;
        }

        private static ListView List(params object[] columns)
        {
            var list = new ListView
            {
                View = View.Details, CheckBoxes = true, FullRowSelect = true, Dock = DockStyle.Fill, ShowItemToolTips = true,
                BorderStyle = BorderStyle.FixedSingle, HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = Padding.Empty,
            };
            for (var i = 0; i < columns.Length; i += 2) list.Columns.Add((string)columns[i], (int)columns[i + 1]);
            return list;
        }
    }
}
