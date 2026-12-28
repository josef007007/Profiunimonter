using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using UnimonterCistic.Core;

namespace UnimonterCistic.Ui
{
    /// <summary>Záhlaví s příšerkou, stavem počítače a místem na disku.</summary>
    internal sealed class Header : Control
    {
        private string status = "Zjišťuji stav počítače…";
        private string disk = "";
        private double used = -1;

        public Header(string title)
        {
            Text = title;
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = false;
        }

        public static int PreferredHeight => Theme.Px(92);

        public string Status { set { status = value; AccessibleDescription = value; Invalidate(); } }

        public void ShowDisk(string drive, long free, long total)
        {
            disk = "Disk " + drive + " má volno " + Format.Size(free) + " z " + Format.Size(total);
            used = total > 0 ? 1 - (double)free / total : -1;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var brush = new LinearGradientBrush(ClientRectangle, Theme.HeaderFrom, Theme.HeaderTo, 0f)) g.FillRectangle(brush, ClientRectangle);
            Theme.Smooth(g);
            var mascot = Theme.Px(72);
            g.DrawImage(Theme.Picture("priserka"), new Rectangle(Theme.Px(20), (Height - mascot) / 2, mascot, mascot));

            var gauge = used >= 0 ? Theme.Px(230) : 0;
            var left = Theme.Px(106);
            var width = Width - left - gauge - Theme.Px(48);
            // Písmo se na přechod kreslí přes GDI+, protože GDI neumí průhledné pozadí.
            using (var white = new SolidBrush(Color.White))
            using (var pale = new SolidBrush(Theme.Tint))
            using (var oneLine = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(Text, Theme.Text(18, FontStyle.Bold), white, new RectangleF(left, Theme.Px(15), width, Theme.Px(36)), oneLine);
                g.DrawString(status, Theme.Text(10), pale, new RectangleF(left + Theme.Px(1), Theme.Px(51), width, Theme.Px(24)), oneLine);
                if (used < 0) return;
                var x = Width - gauge - Theme.Px(24);
                g.DrawString(disk, Theme.Text(9.5f), pale, new RectangleF(x - Theme.Px(3), Theme.Px(26), gauge + Theme.Px(6), Theme.Px(22)), oneLine);
                var bar = new RectangleF(x, Theme.Px(52), gauge, Theme.Px(10));
                Theme.Fill(g, bar, Theme.Px(5), Color.FromArgb(70, 255, 255, 255));
                bar.Width = Math.Max(bar.Height, (float)(bar.Width * used));
                Theme.Fill(g, bar, Theme.Px(5), used > 0.9 ? Color.FromArgb(255, 180, 90) : Theme.Lime);
            }
        }
    }

    /// <summary>Řádek s volbou: obrázek, název, vysvětlení, velikost a přepínač. Přepíná se kliknutím kamkoli.</summary>
    internal sealed class OptionRow : CheckBox
    {
        private readonly string picture;
        private string description, size = "";
        private bool caution, hover;

        public OptionRow(string picture, string title, string description, bool on)
        {
            this.picture = picture;
            this.description = description;
            Text = title;
            AccessibleDescription = description;
            Checked = on;
            AutoSize = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public string SizeText { set { size = value; Invalidate(); } }

        public void Describe(string text, bool warn = false)
        {
            description = text;
            AccessibleDescription = text;
            caution = warn;
            Invalidate();
        }

        private int TextLeft => Theme.Px(52);
        private int TextWidth(int width) => Math.Max(1, width - TextLeft - Theme.Px(56));
        private static Font TitleFont => Theme.Text(10.5f, FontStyle.Bold);
        private static Font DescriptionFont => Theme.Text(9);

        public override Size GetPreferredSize(Size proposed) => new Size(proposed.Width,
            Math.Max(Theme.Px(48), Theme.Px(28) + Theme.TextHeight(description, DescriptionFont, TextWidth(proposed.Width)) + Theme.Px(7)));

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            Theme.Smooth(g);
            if (hover && Enabled) Theme.Fill(g, ClientRectangle, Theme.Px(10), Color.FromArgb(242, 250, 251));
            if (Focused && ShowFocusCues) Theme.Fill(g, ClientRectangle, Theme.Px(10), Color.FromArgb(242, 250, 251), Theme.Brand);

            var tile = new Rectangle(Theme.Px(6), Theme.Px(7), Theme.Px(34), Theme.Px(34));
            Theme.Fill(g, tile, Theme.Px(9), Theme.Tint);
            var inner = Theme.Px(20);
            g.DrawImage(Theme.Picture(picture), new Rectangle(tile.X + (tile.Width - inner) / 2, tile.Y + (tile.Height - inner) / 2, inner, inner));

            var width = TextWidth(Width);
            var sizeWidth = size.Length > 0 ? Theme.TextSize(size, TitleFont).Width + Theme.Px(4) : 0;
            var line = new Rectangle(TextLeft, Theme.Px(5), width, Theme.Px(22));
            Theme.DrawLine(g, Text, TitleFont, new Rectangle(line.X, line.Y, width - sizeWidth, line.Height), Enabled ? Theme.Ink : Theme.Muted);
            if (sizeWidth > 0) Theme.DrawLine(g, size, TitleFont, line, Theme.Brand, TextFormatFlags.Right);
            Theme.DrawText(g, description, DescriptionFont, new Rectangle(TextLeft, Theme.Px(28), width, Height - Theme.Px(28)), caution ? Theme.Caution : Theme.Muted);

            var track = new RectangleF(Width - Theme.Px(44), Theme.Px(13), Theme.Px(38), Theme.Px(21));
            Theme.Fill(g, track, track.Height / 2, !Enabled ? Theme.Line : Checked ? Theme.Brand : Color.FromArgb(125, 150, 156));
            var knob = track.Height - Theme.Px(5);
            var knobX = Checked ? track.Right - knob - Theme.Px(2.5f) : track.X + Theme.Px(2.5f);
            using (var white = new SolidBrush(Color.White)) g.FillEllipse(white, knobX, track.Y + (track.Height - knob) / 2, knob, knob);
        }
    }

    /// <summary>Volba jedné možnosti z více, použitá pro záložky a druh kontroly.</summary>
    internal sealed class Pill : RadioButton
    {
        private readonly bool small;
        private bool hover;

        public Pill(string text, bool small = false)
        {
            this.small = small;
            Text = text;
            AutoSize = false;
            Font = small ? Theme.Text(9) : Theme.Text(10.5f, FontStyle.Bold);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public Size Fitting => new Size(Theme.TextSize(Text, Font).Width + Theme.Px(small ? 22 : 30), Theme.Px(small ? 27 : 36));

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(small ? Color.White : Theme.Ground);
            Theme.Smooth(g);
            var fill = !Enabled ? Theme.Ground : Checked ? (small ? Theme.Tint : Theme.Brand) : hover ? Theme.Tint : Color.White;
            var border = !Enabled ? Theme.Line : Checked || (Focused && ShowFocusCues) ? Theme.Brand : Theme.Line;
            Theme.Fill(g, ClientRectangle, Height, fill, border);
            if (Focused && ShowFocusCues && !small)
            {
                var ring = ClientRectangle;
                ring.Inflate(-Theme.Px(3), -Theme.Px(3));
                using (var pen = new Pen(Checked ? Color.White : Theme.Brand))
                using (var path = Theme.Round(ring, Height)) g.DrawPath(pen, path);
            }
            Theme.DrawLine(g, Text, Font, ClientRectangle, !Enabled ? Theme.Muted : Checked && !small ? Color.White : Theme.Ink, TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>Řada voleb vedle sebe; když se nevejdou, pokračují na dalším řádku.</summary>
    internal sealed class PillRow : Panel
    {
        private readonly int left, top, bottom;

        public PillRow(int left, int top, int bottom, params Pill[] pills)
        {
            this.left = left;
            this.top = top;
            this.bottom = bottom;
            Controls.AddRange(pills);
        }

        public override Size GetPreferredSize(Size proposed) => new Size(proposed.Width, Arrange(proposed.Width, false));

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Arrange(Width, true);
        }

        private int Arrange(int width, bool place)
        {
            int x = Theme.Px(left), y = Theme.Px(top), row = 0;
            foreach (Pill pill in Controls)
            {
                var size = pill.Fitting;
                if (row > 0 && x + size.Width > width) { x = Theme.Px(left); y += row + Theme.Px(6); }
                if (place) pill.SetBounds(x, y, Math.Min(size.Width, Math.Max(1, width - x)), size.Height);
                x += size.Width + Theme.Px(8);
                row = size.Height;
            }
            return y + row + Theme.Px(bottom);
        }
    }

    internal enum ButtonLook { Primary, Quiet }

    internal sealed class ActionButton : Button
    {
        private readonly ButtonLook look;
        private readonly bool play;
        private bool hover, pressed;

        public ActionButton(string text, ButtonLook look, bool play = false)
        {
            this.look = look;
            this.play = play;
            Text = text;
            Font = look == ButtonLook.Primary ? Theme.Text(12.5f, FontStyle.Bold) : Theme.Text(10, FontStyle.Bold);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        private int GlyphSpace => play ? Theme.Px(24) : 0;

        public Size Fitting => new Size(Theme.TextSize(Text, Font).Width + GlyphSpace + Theme.Px(look == ButtonLook.Primary ? 52 : 32),
            Theme.Px(look == ButtonLook.Primary ? 46 : 38));

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            Theme.Smooth(g);
            var primary = look == ButtonLook.Primary;
            Color fill, text;
            if (!Enabled) { fill = Theme.Ground; text = Theme.Muted; }
            else if (primary) { fill = hover || pressed ? Theme.BrandDark : Theme.Brand; text = Color.White; }
            else { fill = hover || pressed ? Theme.Tint : Color.White; text = Theme.BrandDark; }
            Theme.Fill(g, ClientRectangle, Height, fill, primary && Enabled ? fill : Theme.Line);
            if (Focused && ShowFocusCues)
            {
                var ring = ClientRectangle;
                ring.Inflate(-Theme.Px(4), -Theme.Px(4));
                using (var pen = new Pen(primary ? Color.White : Theme.Brand, Theme.Px(1.5f)))
                using (var path = Theme.Round(ring, Height)) g.DrawPath(pen, path);
            }
            var area = ClientRectangle;
            if (play)
            {
                var textWidth = Theme.TextSize(Text, Font).Width;
                var x = (Width - textWidth - GlyphSpace) / 2f;
                float middle = Height / 2f, half = Theme.Px(8);
                using (var brush = new SolidBrush(Enabled ? Theme.Lime : Theme.Line))
                    g.FillPolygon(brush, new[] { new PointF(x, middle - half), new PointF(x + half * 1.7f, middle), new PointF(x, middle + half) });
                area = new Rectangle((int)x + GlyphSpace, 0, textWidth + Theme.Px(6), Height);
                Theme.DrawLine(g, Text, Font, area, text);
                return;
            }
            Theme.DrawLine(g, Text, Font, area, text, TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>Spodní lišta: text vlevo, tlačítka vpravo.</summary>
    internal sealed class Footer : Panel
    {
        private readonly TextBlock note;
        private readonly ActionButton[] buttons;

        /// <param name="buttons">Zprava doleva.</param>
        public Footer(string text, params ActionButton[] buttons)
        {
            this.buttons = buttons;
            BackColor = Color.White;
            DoubleBuffered = true;
            ResizeRedraw = true;
            note = new TextBlock(text, 9.5f, Theme.Muted);
            Controls.Add(note);
            Controls.AddRange(buttons);
        }

        public static int PreferredHeight => Theme.Px(72);

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var right = Width - Theme.Px(24);
            // Neviditelná tlačítka se přeskočí. Visible je na skryté stránce vždy false, proto vlastní příznak v Tag.
            foreach (var button in buttons.Where(b => b.Tag == null))
            {
                var size = button.Fitting;
                right -= size.Width;
                button.SetBounds(right, (Height - size.Height) / 2, size.Width, size.Height);
                right -= Theme.Px(10);
            }
            var width = Math.Max(1, right - Theme.Px(34));
            var height = Theme.TextHeight(note.Text, note.Font, width);
            note.SetBounds(Theme.Px(24), (Height - height) / 2, width, height);
        }

        public void Show(ActionButton button, bool visible)
        {
            button.Tag = visible ? null : "skryté";
            button.Visible = visible;
            PerformLayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 0, 0, Width, 0);
        }
    }

    /// <summary>Ukazatel průběhu.</summary>
    internal sealed class Bar : Control
    {
        private double value;

        public Bar()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = "Průběh";
        }

        public double Value
        {
            set { this.value = Math.Max(0, Math.Min(1, value)); AccessibleDescription = (int)(this.value * 100) + " %"; Invalidate(); }
        }

        public override Size GetPreferredSize(Size proposed) => new Size(proposed.Width, Theme.Px(12));

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Ground);
            Theme.Smooth(e.Graphics);
            Theme.Fill(e.Graphics, ClientRectangle, Height, Theme.Line);
            var done = new RectangleF(0, 0, Math.Max(Height, (float)(Width * value)), Height);
            if (value <= 0 || done.Height <= 0) return;
            using (var brush = new LinearGradientBrush(new RectangleF(-1, 0, Width + 2, Height), Theme.Brand, Theme.Bright, 0f))
            using (var path = Theme.Round(done, Height)) e.Graphics.FillPath(brush, path);
        }
    }

    /// <summary>Jeden úkon a jeho výsledek.</summary>
    internal sealed class StepRow : Control
    {
        private readonly Step step;
        private StepState state;
        private string result = "";

        public StepRow(Step step)
        {
            this.step = step;
            Text = step.Title;
            TabStop = false;
            BackColor = Color.White;
            AccessibleRole = AccessibleRole.ListItem;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Sync();
        }

        public bool Finished { get; private set; }

        public void Sync()
        {
            state = step.State;
            Finished = step.Result != null;
            result = Finished ? string.Join("\n", new[] { step.Result.Summary }.Concat(step.Result.Details)) : "";
            AccessibleName = Text + ": " + StateText + ". " + result;
            Invalidate();
        }

        private string StateText => state == StepState.Waiting ? "Čeká" : Report.StateName(state);
        private static int TextLeft => Theme.Px(44);
        private static Font ResultFont => Theme.Text(9.5f);

        public override Size GetPreferredSize(Size proposed) => new Size(proposed.Width, result.Length == 0 ? Theme.Px(38)
            : Theme.Px(33) + Theme.TextHeight(result, ResultFont, proposed.Width - TextLeft - Theme.Px(8)) + Theme.Px(9));

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            Theme.Smooth(g);
            var color = Theme.StateColor(state);
            DrawBadge(g, new RectangleF(Theme.Px(6), Theme.Px(7), Theme.Px(24), Theme.Px(24)), color);
            var line = new Rectangle(TextLeft, Theme.Px(7), Width - TextLeft - Theme.Px(8), Theme.Px(24));
            var stateWidth = Theme.TextSize(StateText, ResultFont).Width + Theme.Px(12);
            Theme.DrawLine(g, Text, Theme.Text(10.5f, FontStyle.Bold), new Rectangle(line.X, line.Y, line.Width - stateWidth, line.Height),
                state == StepState.Waiting ? Theme.Muted : Theme.Ink);
            Theme.DrawLine(g, StateText, Theme.Text(9.5f), line, color, TextFormatFlags.Right);
            if (result.Length > 0)
                Theme.DrawText(g, result, ResultFont, new Rectangle(TextLeft, Theme.Px(33), line.Width, Height - Theme.Px(33)), Theme.Muted);
        }

        private void DrawBadge(Graphics g, RectangleF r, Color color)
        {
            if (state == StepState.Waiting || state == StepState.Running)
            {
                var ring = r;
                ring.Inflate(-Theme.Px(2), -Theme.Px(2));
                using (var pen = new Pen(state == StepState.Waiting ? Theme.Line : color, Theme.Px(2.5f))) g.DrawEllipse(pen, ring);
                if (state == StepState.Waiting) return;
                ring.Inflate(-Theme.Px(5), -Theme.Px(5));
                using (var brush = new SolidBrush(color)) g.FillEllipse(brush, ring);
                return;
            }
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, r);
            PointF At(float x, float y) => new PointF(r.X + r.Width * x, r.Y + r.Height * y);
            using (var pen = new Pen(Color.White, Theme.Px(2.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (state)
                {
                    case StepState.Done: g.DrawLines(pen, new[] { At(.28f, .52f), At(.44f, .68f), At(.73f, .35f) }); break;
                    case StepState.Warning: g.DrawLine(pen, At(.5f, .26f), At(.5f, .55f)); g.DrawLine(pen, At(.5f, .74f), At(.5f, .75f)); break;
                    case StepState.Failed: g.DrawLine(pen, At(.34f, .34f), At(.66f, .66f)); g.DrawLine(pen, At(.66f, .34f), At(.34f, .66f)); break;
                    default: g.DrawLine(pen, At(.3f, .5f), At(.7f, .5f)); break;
                }
            }
        }
    }

    /// <summary>Velké číslo s popiskem ve výsledku.</summary>
    internal sealed class Figure : Control
    {
        private string value = "";
        private Color color = Theme.Ink;

        public Figure(string caption)
        {
            Text = caption;
            TabStop = false;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        public void Set(string text, Color textColor)
        {
            value = text;
            color = textColor;
            AccessibleName = Text + ": " + value;
            Invalidate();
        }

        public override Size GetPreferredSize(Size proposed) => new Size(proposed.Width, Theme.Px(84));

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Ground);
            Theme.Smooth(g);
            Theme.Fill(g, ClientRectangle, Theme.Px(14), Color.White, Theme.Line);
            var width = Width - Theme.Px(36);
            Theme.DrawLine(g, value, Theme.Text(20, FontStyle.Bold), new Rectangle(Theme.Px(18), Theme.Px(10), width, Theme.Px(40)), color);
            Theme.DrawLine(g, Text, Theme.Text(9.5f), new Rectangle(Theme.Px(18), Theme.Px(51), width, Theme.Px(22)), Theme.Muted);
        }
    }
}
