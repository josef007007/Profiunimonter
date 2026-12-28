using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KlimaMonsterCistic.Ui
{
    /// <summary>Skládá prvky pod sebe na celou šířku. Výšku si každý prvek určí podle šířky sám.</summary>
    internal class Stack : Panel
    {
        private readonly int gap;

        public Stack(int gap, params Control[] children)
        {
            this.gap = gap;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.Transparent;
            Controls.AddRange(children);
        }

        protected virtual Padding Inset => Padding.Empty;

        public override Size GetPreferredSize(Size proposed) =>
            new Size(proposed.Width, Arrange(proposed.Width, false));

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Arrange(Width, true);
        }

        protected virtual int Arrange(int width, bool place)
        {
            var inset = Inset;
            var inner = Math.Max(1, width - inset.Horizontal);
            var y = inset.Top;
            var first = true;
            foreach (Control child in Controls)
            {
                if (!first) y += Theme.Px(gap);
                first = false;
                var height = child.GetPreferredSize(new Size(inner, 0)).Height;
                if (place) child.SetBounds(inset.Left, y, inner, height);
                y += height;
            }
            return y + inset.Bottom;
        }
    }

    /// <summary>Stejně široké sloupce vedle sebe.</summary>
    internal sealed class Columns : Stack
    {
        private readonly int gap;

        public Columns(int gap, params Control[] children) : base(gap, children) { this.gap = gap; }

        protected override int Arrange(int width, bool place)
        {
            var space = Theme.Px(gap);
            var column = Math.Max(1, (width - space * (Controls.Count - 1)) / Math.Max(1, Controls.Count));
            var height = Controls.Cast<Control>().Select(c => c.GetPreferredSize(new Size(column, 0)).Height).DefaultIfEmpty(0).Max();
            if (place)
                for (var i = 0; i < Controls.Count; i++) Controls[i].SetBounds(i * (column + space), 0, column, height);
            return height;
        }
    }

    /// <summary>Zaoblená karta s nadpisem.</summary>
    internal sealed class Card : Stack
    {
        private readonly string title;

        public Card(string title, params Control[] children) : base(2, children)
        {
            this.title = title;
            BackColor = Theme.Panel;
            foreach (Control child in children) child.BackColor = Theme.Panel;
        }

        protected override Padding Inset => new Padding(Theme.Px(14), Theme.Px(title == null ? 12 : 42), Theme.Px(14), Theme.Px(10));

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Ground);
            Theme.Smooth(e.Graphics);
            Theme.Fill(e.Graphics, ClientRectangle, Theme.Px(14), Theme.Panel, Theme.Line);
            if (title != null)
                Theme.DrawLine(e.Graphics, title, Theme.Text(12.5f, FontStyle.Bold),
                    new Rectangle(Theme.Px(20), Theme.Px(10), Width - Theme.Px(40), Theme.Px(28)), Theme.Ink);
        }
    }

    /// <summary>Posouvá obsah, když se do okna nevejde.</summary>
    internal sealed class Scroller : Panel
    {
        private readonly Stack content;
        private readonly int margin;

        public Scroller(Stack content, int margin)
        {
            this.content = content;
            this.margin = margin;
            AutoScroll = true;
            BackColor = Theme.Ground;
            Theme.DarkScrollbars(this);
            Controls.Add(content);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            Fit();
            base.OnLayout(e);
            // Posuvník, který se právě objevil, ubral obsahu kus šířky.
            Fit();
        }

        /// <summary>Přepočítá výšku po změně textů.</summary>
        public void Refit()
        {
            Fit();
            content.PerformLayout();
            foreach (Control child in content.Controls) child.PerformLayout();
            PerformLayout();
        }

        private void Fit()
        {
            var side = Theme.Px(margin);
            var width = Math.Max(1, ClientSize.Width - 2 * side);
            var height = content.GetPreferredSize(new Size(width, 0)).Height;
            content.SetBounds(side + AutoScrollPosition.X, Theme.Px(6) + AutoScrollPosition.Y, width, height);
            AutoScrollMinSize = new Size(0, height + Theme.Px(6 + 16));
        }
    }

    /// <summary>Text přes celou šířku, zalomený podle potřeby.</summary>
    internal sealed class TextBlock : Label
    {
        public TextBlock(string text, float size, Color color, FontStyle style = FontStyle.Regular)
        {
            AutoSize = false;
            UseMnemonic = false;
            Text = text;
            Font = Theme.Text(size, style);
            ForeColor = color;
            DoubleBuffered = true;
        }

        public override Size GetPreferredSize(Size proposed) =>
            new Size(proposed.Width, HeightFor(proposed.Width));

        public int HeightFor(int width) => Theme.TextHeight(Text, Font, width - Overhang);

        // Některá písmena o kousek přesahují doleva a bez odsazení by je okraj uřízl.
        private static int Overhang => Theme.Px(2);

        protected override void OnPaint(PaintEventArgs e) =>
            Theme.DrawText(e.Graphics, Text, Font, new Rectangle(Overhang, 0, Width - Overhang, Height), ForeColor);
    }
}
