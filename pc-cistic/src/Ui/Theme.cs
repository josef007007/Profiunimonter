using System.Drawing;
using System.Windows.Forms;
using UnimonterCistic.Core;

namespace UnimonterCistic.Ui
{
    /// <summary>Barvy převzaté z webu Unimonter.</summary>
    internal static class Theme
    {
        public static readonly Color Brand = ColorTranslator.FromHtml("#0b5fff");
        public static readonly Color BrandDark = ColorTranslator.FromHtml("#0a3ebd");
        public static readonly Color Ink = ColorTranslator.FromHtml("#0f172a");
        public static readonly Color Muted = ColorTranslator.FromHtml("#526077");
        public static readonly Color Line = ColorTranslator.FromHtml("#e2e8f0");
        public static readonly Color Soft = ColorTranslator.FromHtml("#f1f5f9");
        public static readonly Color Good = ColorTranslator.FromHtml("#047857");
        public static readonly Color Caution = ColorTranslator.FromHtml("#b45309");
        public static readonly Color Bad = ColorTranslator.FromHtml("#b91c1c");

        public static Font Text(float size, FontStyle style = FontStyle.Regular) => new Font("Segoe UI", size, style);

        public static Button Primary(string text)
        {
            var button = Secondary(text);
            button.BackColor = Brand;
            button.ForeColor = Color.White;
            button.Font = Text(11.5f, FontStyle.Bold);
            button.Padding = new Padding(18, 6, 18, 6);
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = BrandDark;
            button.FlatAppearance.MouseDownBackColor = BrandDark;
            button.EnabledChanged += (s, e) => button.BackColor = button.Enabled ? Brand : Line;
            return button;
        }

        public static Button Secondary(string text)
        {
            var button = new Button
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat,
                BackColor = Color.White, ForeColor = Ink, Font = Text(10f), Padding = new Padding(10, 5, 10, 5),
                Margin = new Padding(8, 0, 0, 0), Anchor = AnchorStyles.Right, UseVisualStyleBackColor = false,
            };
            button.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#cbd5e1");
            button.FlatAppearance.MouseOverBackColor = Soft;
            return button;
        }

        public static Label Label(string text, float size, Color color, FontStyle style = FontStyle.Regular) => new Label
        {
            Text = text, Font = Text(size, style), ForeColor = color, AutoSize = true, UseMnemonic = false,
        };

        public static Color StateColor(StepState state)
        {
            switch (state)
            {
                case StepState.Done: return Good;
                case StepState.Warning: return Caution;
                case StepState.Failed: return Bad;
                case StepState.Running: return Brand;
                default: return Muted;
            }
        }
    }
}
