using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KlimaMonsterCistic.Core;

namespace KlimaMonsterCistic.Ui
{
    /// <summary>Jediná obrazovka, kde se něco vybírá a potvrzuje.</summary>
    internal sealed class StartPage : Panel
    {
        public event Action<Plan> StartRequested;
        public event Action UndoRequested;

        private readonly OptionRow temp = new OptionRow("docasne", "Dočasné soubory", "Zbytky po programech a instalacích starší než 24 hodin.", true);
        private readonly OptionRow browsers = new OptionRow("prohlizec", "Mezipaměť prohlížečů", "Hesla, historie i přihlášení zůstanou. Otevřené prohlížeče se přeskočí.", true);
        private readonly OptionRow bin = new OptionRow("kos", "Koš", "Jen položky, které v něm leží déle než 30 dnů.", true);
        private readonly OptionRow errors = new OptionRow("chyby", "Hlášení o chybách", "Záznamy o pádech programů starší než 7 dnů.", true);
        private readonly OptionRow updates = new OptionRow("aktualizace", "Stažené aktualizace Windows", "Co by Windows ještě potřeboval, stáhne si znovu.", true);
        private readonly OptionRow components = new OptionRow("soucasti", "Staré součásti Windows", "Trvá až 20 minut. Starší aktualizace pak nejde odebrat.", true);
        private readonly OptionRow malware = new OptionRow("malware", "Najít a odstranit malware", "Nástroje Microsoft Defender a MRT s nejnovější databází.", true);
        private readonly OptionRow disks = new OptionRow("disky", "Optimalizovat disky", "TRIM pro SSD. Defragmentace klasického disku trvá i přes hodinu.", true);
        private readonly OptionRow power = new OptionRow("vykon", "Napájení Vysoký výkon", "Počítač nebude šetřit výkonem, spotřebuje trochu víc elektřiny.", true);
        private readonly OptionRow effects = new OptionRow("efekty", "Vypnout animace a průhlednost", "Pomůže hlavně starším a slabším počítačům.", false);
        private readonly OptionRow restore = new OptionRow("obnova", "Nejdřív vytvořit bod obnovení", "Windows pak jde vrátit do stavu před čištěním.", true);
        private readonly OptionRow weekly = new OptionRow("tyden", "Opakovat samo každý týden", "V neděli čištění, malware a disky. Už bez dotazu na oprávnění, nic neodinstaluje.", false);
        private readonly Pill quick = new Pill("Rychlá, asi 10 minut", true) { Checked = true };
        private readonly Pill full = new Pill("Úplná, i několik hodin", true);

        private readonly ListPage programs = new ListPage(
            "Zaškrtněte programy, které už nepoužíváte. Odinstalují se bez dalšího dotazu. Předvybrané jsou jen známé nevyžádané programy.",
            "Žádné programy k odinstalaci.", "Program", 34, "Vydavatel", 24, "Nainstalováno", 14, "Velikost", 12, "Odinstalace", 16);
        private readonly ListPage storeApps = new ListPage(
            "Předinstalované aplikace. Předvybrané jsou reklamní hry a nástroje, které Microsoft ukončil nebo které jen propagují jeho služby.",
            "Žádné zbytečné předinstalované aplikace tu nejsou.", "Aplikace", 50, "Balíček", 50);
        private readonly ListPage startup = new ListPage(
            "Zaškrtnuté programy se přestanou spouštět s Windows. Zůstanou nainstalované a normálně je otevřete, až je budete chtít.",
            "Po startu se nic zbytečného nespouští.", "Program", 38, "Co se spouští", 62);

        private readonly Pill[] tabs = { new Pill("Co se provede"), new Pill("Programy"), new Pill("Aplikace Windows"), new Pill("Po startu") };
        private readonly PillRow tabRow;
        private readonly Control[] pages;
        private readonly Scroller scroller;
        private readonly ActionButton start = new ActionButton("Spustit vše", ButtonLook.Primary, true) { Enabled = false };
        private readonly ActionButton undo = new ActionButton("Vrátit změny nastavení", ButtonLook.Quiet);
        private readonly Footer footer;
        private Snapshot snapshot;

        public StartPage()
        {
            BackColor = Theme.Ground;
            var kinds = new PillRow(52, 2, 8, quick, full) { BackColor = Theme.Panel };
            scroller = new Scroller(new Stack(12,
                new Columns(12,
                    new Card("Čištění", temp, browsers, bin, errors, updates, components),
                    new Stack(12, new Card("Malware", malware, kinds), new Card("Výkon", disks, power, effects))),
                new Card(null, new Columns(12, restore, weekly) { BackColor = Theme.Panel })), 24);
            foreach (var row in new[] { restore, weekly }) row.BackColor = Theme.Panel;
            malware.CheckedChanged += (s, e) => quick.Enabled = full.Enabled = malware.Checked;

            pages = new Control[] { scroller, programs, storeApps, startup };
            tabRow = new PillRow(24, 12, 8, tabs);
            for (var i = 0; i < tabs.Length; i++)
            {
                var page = pages[i];
                var tab = tabs[i];
                page.Visible = false;
                tab.CheckedChanged += (s, e) => page.Visible = tab.Checked;
            }
            footer = new Footer("Kliknutím vše potvrdíte, pak už se aplikace na nic neptá. Předtím si uložte práci a zavřete prohlížeč.", start, undo);
            footer.Show(undo, false);
            Controls.Add(tabRow);
            Controls.AddRange(pages);
            Controls.Add(footer);
            tabs[0].Checked = true;

            foreach (var page in new[] { programs, storeApps, startup }) page.SelectionChanged += UpdateTabs;
            programs.CanCheck = tag => ((InstalledProgram)tag).CanRunUnattended;
            start.Click += (s, e) => StartRequested?.Invoke(BuildPlan());
            undo.Click += (s, e) => UndoRequested?.Invoke();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var top = tabRow.GetPreferredSize(new Size(Width, 0)).Height;
            var bottom = Footer.PreferredHeight;
            tabRow.SetBounds(0, 0, Width, top);
            footer.SetBounds(0, Height - bottom, Width, bottom);
            foreach (var page in pages) page.SetBounds(0, top, Width, Math.Max(1, Height - top - bottom));
        }

        public bool UndoAvailable { set => footer.Show(undo, value); }

        public void ShowTab(int index) => tabs[index].Checked = true;

        public void Fill(Snapshot s)
        {
            snapshot = s;
            SetSize(temp, s.TempBytes);
            SetSize(browsers, s.BrowserBytes);
            SetSize(bin, s.RecycleBytes);
            SetSize(errors, s.ErrorReportBytes);
            SetSize(updates, s.UpdateBytes);
            if (s.RunningBrowsers.Count > 0)
                browsers.Describe("Hesla, historie i přihlášení zůstanou. Zavřete " + string.Join(", ", s.RunningBrowsers.Distinct()) + ", jinak se přeskočí.", true);
            if (!s.DefenderRuns)
                malware.Describe(s.OtherAntiviruses.Count > 0
                    ? "Defender je vypnutý, protože počítač chrání " + string.Join(", ", s.OtherAntiviruses) + ". Proběhne jen kontrola nástrojem MRT."
                    : "Microsoft Defender je vypnutý. Zapněte ho v Zabezpečení Windows, jinak proběhne jen kontrola nástrojem MRT.", true);
            if (s.HasBattery)
            {
                power.Checked = power.Enabled = false;
                power.Describe("Na notebooku se nezapíná, zkracovalo by výdrž baterie.");
            }
            weekly.Checked = s.WeeklyMaintenance;

            programs.Fill(s.Programs, p => p.Recommended, p => new[]
            {
                p.Name, p.Publisher, p.Installed?.ToString("d. M. yyyy") ?? "",
                p.SizeBytes > 0 ? Format.Size(p.SizeBytes) : "", p.CanRunUnattended ? "automaticky" : "jen ručně",
            });
            storeApps.Fill(s.StoreApps, a => a.Recommended, a => new[] { a.Name, a.PackageName });
            startup.Fill(s.Startup, i => i.Recommended, i => new[] { i.Name, i.Command });
            UpdateTabs();
            scroller.Refit();
            start.Enabled = true;
            start.Focus();
        }

        internal Plan BuildPlan()
        {
            var scan = !malware.Checked ? ScanKind.None : full.Checked ? ScanKind.Full : ScanKind.Quick;
            return new Plan
            {
                RestorePoint = restore.Checked,
                Temp = temp.Checked,
                Browsers = browsers.Checked,
                RecycleBin = bin.Checked,
                ErrorReports = errors.Checked,
                UpdateCache = updates.Checked,
                ComponentStore = components.Checked,
                Scan = scan,
                DetectUnwantedApps = scan != ScanKind.None,
                OptimizeDisks = disks.Checked,
                HighPerformance = power.Checked,
                ReduceEffects = effects.Checked,
                Programs = programs.Selected<InstalledProgram>(),
                StoreApps = storeApps.Selected<StoreApp>(),
                Startup = startup.Selected<StartupItem>(),
                WeeklyMaintenance = weekly.Checked == snapshot.WeeklyMaintenance ? (bool?)null : weekly.Checked,
            };
        }

        private void UpdateTabs()
        {
            tabs[1].Text = "Programy (" + programs.SelectedCount + ")";
            tabs[2].Text = "Aplikace Windows (" + storeApps.SelectedCount + ")";
            tabs[3].Text = "Po startu (" + startup.SelectedCount + ")";
            tabRow.PerformLayout();
        }

        private static void SetSize(OptionRow row, long bytes) => row.SizeText = bytes > 0 ? Format.Size(bytes) : "čisto";
    }

    /// <summary>Vysvětlení a seznam se zaškrtávacími políčky.</summary>
    internal sealed class ListPage : Panel
    {
        public event Action SelectionChanged;
        public Func<object, bool> CanCheck = _ => true;

        private readonly TextBlock explanation;
        private readonly ListView list = new ListView
        {
            View = View.Details, CheckBoxes = true, FullRowSelect = true, ShowItemToolTips = true, BorderStyle = BorderStyle.None,
            // Názvy sloupců kreslí stránka, záhlaví seznamu od Windows by zůstalo bílé.
            HeaderStyle = ColumnHeaderStyle.None, Font = Theme.Text(10), ForeColor = Theme.Ink, BackColor = Theme.Panel,
            // Průhledný obrázek určuje výšku řádku, jinak by byly řádky namačkané.
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(28)) },
        };
        private readonly string empty;
        private readonly int[] shares;
        // Zaškrtnutí si pamatuje stránka: ListView hlásí změny i ve chvíli, kdy ještě nemá naplněné řádky.
        private readonly HashSet<object> selected = new HashSet<object>();

        public ListPage(string text, string empty, params object[] columns)
        {
            this.empty = empty;
            BackColor = Theme.Ground;
            DoubleBuffered = true;
            ResizeRedraw = true;
            explanation = new TextBlock(text, 9.5f, Theme.Muted);
            shares = columns.OfType<int>().ToArray();
            foreach (var name in columns.OfType<string>()) list.Columns.Add(name);
            Controls.Add(explanation);
            Controls.Add(list);
            list.ItemCheck += (s, e) =>
            {
                var item = list.Items[e.Index];
                if (item?.Tag != null && !CanCheck(item.Tag)) e.NewValue = CheckState.Unchecked;
            };
            list.ItemChecked += (s, e) =>
            {
                if (e.Item?.Tag == null) return;
                if (e.Item.Checked ? selected.Add(e.Item.Tag) : selected.Remove(e.Item.Tag)) SelectionChanged?.Invoke();
            };
            Theme.DarkScrollbars(list);
        }

        public int SelectedCount => selected.Count;

        public List<T> Selected<T>() => list.Items.Cast<ListViewItem>().Select(i => i.Tag).Where(selected.Contains).Cast<T>().ToList();

        public void Fill<T>(IEnumerable<T> data, Func<T, bool> check, Func<T, string[]> columns)
        {
            list.BeginUpdate();
            list.Items.Clear();
            selected.Clear();
            foreach (var entry in data)
            {
                var item = new ListViewItem(columns(entry)) { Tag = entry, Checked = check(entry) };
                if (!CanCheck(entry)) item.ForeColor = Theme.Muted;
                if (item.Checked) selected.Add(entry);
                list.Items.Add(item);
            }
            list.EndUpdate();
            list.Visible = list.Items.Count > 0;
            Invalidate();
        }

        private static int HeaderHeight => Theme.Px(30);

        private Rectangle Box => new Rectangle(Theme.Px(24), explanation.Bottom + Theme.Px(10), Math.Max(1, Width - Theme.Px(48)),
            Math.Max(1, Height - explanation.Bottom - Theme.Px(26)));

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var width = Math.Max(1, Width - Theme.Px(52));
            explanation.SetBounds(Theme.Px(26), Theme.Px(6), width, explanation.HeightFor(width));
            var inside = Box;
            inside.Inflate(-Theme.Px(10), -Theme.Px(10));
            inside.Y += HeaderHeight;
            inside.Height = Math.Max(1, inside.Height - HeaderHeight);
            list.Bounds = inside;
            var room = inside.Width - SystemInformation.VerticalScrollBarWidth - 4;
            for (var i = 0; i < shares.Length; i++) list.Columns[i].Width = Math.Max(Theme.Px(40), room * shares[i] / 100);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Smooth(e.Graphics);
            Theme.Fill(e.Graphics, Box, Theme.Px(14), Theme.Panel, Theme.Line);
            if (list.Items.Count == 0)
            {
                Theme.DrawLine(e.Graphics, empty, Theme.Text(11), Box, Theme.Muted, TextFormatFlags.HorizontalCenter);
                return;
            }
            var x = list.Left;
            foreach (ColumnHeader column in list.Columns)
            {
                Theme.DrawLine(e.Graphics, column.Text, Theme.Text(9.5f, FontStyle.Bold),
                    new Rectangle(x + Theme.Px(6), list.Top - HeaderHeight, column.Width - Theme.Px(8), HeaderHeight - Theme.Px(4)), Theme.Ice);
                x += column.Width;
            }
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, list.Left, list.Top - Theme.Px(3), list.Right, list.Top - Theme.Px(3));
        }
    }
}
