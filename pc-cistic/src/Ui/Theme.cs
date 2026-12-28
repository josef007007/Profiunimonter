using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using KlimaMonsterCistic.Core;

namespace KlimaMonsterCistic.Ui
{
    /// <summary>Všechny barvy, písma a obrázky na jednom místě.</summary>
    internal static class Theme
    {
        // Podle polepu vozu KlimaMonster: černá, krvavě červená, stříbrná a ledově modrá.
        public static readonly Color Brand = Hex("#d8261f");
        public static readonly Color BrandDark = Hex("#a81812");
        public static readonly Color Bright = Hex("#ff5a4a");
        public static readonly Color Ice = Hex("#a9d3f2");
        public static readonly Color Night = Hex("#07080b");
        public static readonly Color Ground = Hex("#0e1014");
        public static readonly Color Panel = Hex("#181c22");
        public static readonly Color Tint = Hex("#262d36");
        public static readonly Color Line = Hex("#323b46");
        public static readonly Color Off = Hex("#5a6673");
        public static readonly Color Ink = Hex("#f3f6f9");
        public static readonly Color Muted = Hex("#aeb9c5");
        public static readonly Color Good = Hex("#4fce8b");
        public static readonly Color Caution = Hex("#ffb84d");
        public static readonly Color Bad = Hex("#ff7466");

        /// <summary>Zvětšení písma a prvků nastavené ve Windows (1 = 100 %).</summary>
        public static float Scale = SystemScale();

        private static readonly Dictionary<string, Image> Images = new Dictionary<string, Image>();
        private static readonly Dictionary<Tuple<float, FontStyle, float>, Font> Fonts = new Dictionary<Tuple<float, FontStyle, float>, Font>();

        public static int Px(float value) => (int)Math.Round(value * Scale);

        public static Font Text(float points, FontStyle style = FontStyle.Regular)
        {
            var key = Tuple.Create(points, style, Scale);
            if (!Fonts.TryGetValue(key, out var font))
                Fonts[key] = font = new Font("Segoe UI", points * 96 / 72 * Scale, style, GraphicsUnit.Pixel);
            return font;
        }

        public static Image Picture(string name)
        {
            if (!Images.TryGetValue(name, out var image))
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                    Images[name] = image = new Bitmap(stream);
            return image;
        }

        public static Color StateColor(StepState state)
        {
            switch (state)
            {
                case StepState.Done: return Good;
                case StepState.Warning: return Caution;
                case StepState.Failed: return Bad;
                case StepState.Running: return Ice;
                default: return Muted;
            }
        }

        private static Color Hex(string value) => ColorTranslator.FromHtml(value);

        private static float SystemScale()
        {
            using (var screen = Graphics.FromHwnd(IntPtr.Zero)) return screen.DpiX / 96f;
        }

        /// <summary>Tmavé posuvníky od Windows. Kde je neumí, zůstanou světlé.</summary>
        public static void DarkScrollbars(Control control) => control.HandleCreated += (s, e) =>
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
        };

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window, string app, string ids);

        // ---- Kreslení ----

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Fill(Graphics g, RectangleF r, float radius, Color fill, Color? border = null)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            if (border.HasValue) r.Inflate(-0.5f, -0.5f);
            using (var path = Round(r, radius))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (!border.HasValue) return;
                using (var pen = new Pen(border.Value)) g.DrawPath(pen, path);
            }
        }

        private const TextFormatFlags Plain = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        private const TextFormatFlags Wrapped = Plain | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        public static int TextHeight(string text, Font font, int width) =>
            string.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue), Wrapped).Height;

        public static Size TextSize(string text, Font font) =>
            TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), Plain | TextFormatFlags.SingleLine);

        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color) =>
            TextRenderer.DrawText(g, text, font, r, color, Wrapped);

        public static void DrawLine(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags align = TextFormatFlags.Left) =>
            TextRenderer.DrawText(g, text, font, r, color,
                Plain | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | align);
    }
}
