using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Twui
{
    // Painting helpers shared by the
    // app-drawn check / radio controls.
    internal static class PaintHelp
    {
        // The first opaque ancestor color:
        // these controls sit on transparent
        // stacks, and under the composited
        // preferences window any unpainted
        // pixel keeps whatever was there
        // before (ghosting).
        public static Color EffectiveBack(
            Control control)
        {
            Control p = control.Parent;
            while (p != null)
            {
                if (p.BackColor !=
                    Color.Transparent)
                {
                    return p.BackColor;
                }
                p = p.Parent;
            }
            return Color.FromArgb(21, 21, 27);
        }

        public static bool IsLight(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G +
                0.114 * c.B) / 255.0 > 0.65;
        }
    }

    // A checkbox painted by the app instead of
    // the OS: the standard control always
    // renders its check in the system blue,
    // while here the box fills with twui's
    // accent color when checked.
    internal class AccentCheckBox : CheckBox
    {
        private bool _hover;

        public AccentCheckBox()
        {
            SetStyle(ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
        }

        protected override void OnCheckedChanged(
            EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(
            EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(
            EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // NOTE: no base.OnPaint — the stock
            // renderer still draws its own text
            // and glyph under UserPaint on
            // .NET Framework, doubling every
            // label. Everything is drawn here,
            // starting with an opaque fill so
            // no stale pixels survive.
            var g = e.Graphics;
            using (var bg = new SolidBrush(
                PaintHelp.EffectiveBack(this)))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int box = 16;
            int by = (Height - box) / 2;
            var rect = new Rectangle(0, by, box, box);
            Color border = !Enabled
                ? Color.FromArgb(90, 90, 100)
                : _hover
                    ? Color.FromArgb(200, 200, 210)
                    : Color.FromArgb(140, 140, 150);
            using (var path = RoundedRect(rect, 3))
            {
                if (Checked)
                {
                    using (var fill = new SolidBrush(
                        Theme.Accent))
                    {
                        g.FillPath(fill, path);
                    }
                }
                else
                {
                    using (var fill = new SolidBrush(
                        Color.FromArgb(45, 45, 52)))
                    {
                        g.FillPath(fill, path);
                    }
                    using (var pen = new Pen(border, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
            if (Checked)
            {
                using (var pen = new Pen(
                    PaintHelp.IsLight(Theme.Accent)
                        ? Color.FromArgb(35, 35, 35)
                        : Color.White, 2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new[]
                    {
                        new PointF(3.5f, by + 8.5f),
                        new PointF(6.8f, by + 11.5f),
                        new PointF(12.5f, by + 4.5f),
                    });
                }
            }
            Color textColor = Enabled
                ? ForeColor
                : Color.FromArgb(120, 120, 130);
            var textRect = new Rectangle(
                box + 6, 0,
                Width - (box + 6), Height);
            TextRenderer.DrawText(g, Text, Font,
                textRect, textColor,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }

        public override Size GetPreferredSize(
            Size proposedSize)
        {
            var text = TextRenderer.MeasureText(
                Text, Font);
            return new Size(
                16 + 6 + text.Width + 2,
                Math.Max(18, text.Height + 4));
        }

        internal static GraphicsPath RoundedRect(
            Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d,
                270, 90);
            path.AddArc(r.Right - d, r.Bottom - d,
                d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d,
                90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // The matching radio button: an accent
    // ring and dot when selected.
    internal class AccentRadioButton : RadioButton
    {
        private bool _hover;

        public AccentRadioButton()
        {
            SetStyle(ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
        }

        protected override void OnCheckedChanged(
            EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(
            EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(
            EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // See AccentCheckBox.OnPaint: no
            // base call, opaque fill first.
            var g = e.Graphics;
            using (var bg = new SolidBrush(
                PaintHelp.EffectiveBack(this)))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int box = 16;
            int by = (Height - box) / 2;
            var rect = new Rectangle(0, by, box, box);
            Color ring = !Enabled
                ? Color.FromArgb(90, 90, 100)
                : Checked
                    ? Theme.Accent
                    : _hover
                        ? Color.FromArgb(200, 200, 210)
                        : Color.FromArgb(140, 140, 150);
            using (var pen = new Pen(ring, 1.6f))
            {
                g.DrawEllipse(pen, rect);
            }
            if (Checked)
            {
                var dot = new Rectangle(
                    4, by + 4, box - 8, box - 8);
                using (var fill = new SolidBrush(
                    Theme.Accent))
                {
                    g.FillEllipse(fill, dot);
                }
            }
            Color textColor = Enabled
                ? ForeColor
                : Color.FromArgb(120, 120, 130);
            var textRect = new Rectangle(
                box + 6, 0,
                Width - (box + 6), Height);
            TextRenderer.DrawText(g, Text, Font,
                textRect, textColor,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }

        public override Size GetPreferredSize(
            Size proposedSize)
        {
            var text = TextRenderer.MeasureText(
                Text, Font);
            return new Size(
                16 + 6 + text.Width + 2,
                Math.Max(18, text.Height + 4));
        }
    }
}
