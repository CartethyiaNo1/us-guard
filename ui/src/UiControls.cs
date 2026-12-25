using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace USGuard
{
    public static class UiTheme
    {
        public static readonly Color Bg = Color.FromArgb(7, 13, 24);
        public static readonly Color Card = Color.FromArgb(14, 23, 38);
        public static readonly Color Card2 = Color.FromArgb(19, 31, 49);
        public static readonly Color LogBg = Color.FromArgb(9, 17, 30);
        public static readonly Color Border = Color.FromArgb(30, 45, 66);
        public static readonly Color Text = Color.FromArgb(241, 245, 249);
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);
        public static readonly Color Subtle = Color.FromArgb(100, 116, 139);
        public static readonly Color Accent = Color.FromArgb(56, 189, 248);
        public static readonly Color Blue = Color.FromArgb(59, 130, 246);
        public static readonly Color Green = Color.FromArgb(34, 197, 94);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Red = Color.FromArgb(239, 68, 68);
        public static readonly Color Gray = Color.FromArgb(100, 116, 139);
        public static readonly Color Track = Color.FromArgb(39, 55, 77);

        public static Font Font(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        public static Font Mono(float size)
        {
            return new Font("Consolas", size, FontStyle.Regular, GraphicsUnit.Point);
        }
    }

    public class RoundedPanel : Panel
    {
        private int _radius = 16;
        private Color _borderColor = UiTheme.Border;
        private int _borderWidth = 1;

        public RoundedPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
        }

        public int Radius
        {
            get { return _radius; }
            set { _radius = Math.Max(0, value); UpdateRegion(); Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public int BorderWidth
        {
            get { return _borderWidth; }
            set { _borderWidth = Math.Max(0, value); Invalidate(); }
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using (GraphicsPath path = CreatePath(new Rectangle(0, 0, Width, Height), _radius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public static GraphicsPath CreatePath(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0) { path.AddRectangle(bounds); return path; }
            int d = radius * 2;
            int w = bounds.Width;
            int h = bounds.Height;
            if (d > w) d = w;
            if (d > h) d = h;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = CreatePath(rect, _radius))
            using (SolidBrush brush = new SolidBrush(BackColor))
            {
                e.Graphics.FillPath(brush, path);
                if (_borderWidth > 0)
                {
                    using (Pen pen = new Pen(_borderColor, _borderWidth))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }
            }
        }
    }

    public class ToggleSwitch : Control
    {
        private bool _checked;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(52, 28);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public void SetCheckedSilent(bool value)
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled)
            {
                Checked = !Checked;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Width;
            int h = Height;
            int trackH = 26;
            int top = (h - trackH) / 2;
            Rectangle track = new Rectangle(1, top, w - 2, trackH);
            Color trackColor;
            Color knobColor;
            if (!Enabled)
            {
                trackColor = _checked ? Color.FromArgb(30, 96, 76) : Color.FromArgb(24, 38, 58);
                knobColor = Color.FromArgb(100, 116, 139);
            }
            else
            {
                trackColor = _checked ? UiTheme.Green : UiTheme.Track;
                knobColor = Color.White;
            }
            using (GraphicsPath path = RoundedPanel.CreatePath(track, trackH / 2))
            using (SolidBrush brush = new SolidBrush(trackColor))
            {
                e.Graphics.FillPath(brush, path);
            }
            int knob = trackH - 6;
            int knobX = _checked ? w - knob - 4 : 4;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(50, 0, 0, 0)))
            {
                e.Graphics.FillEllipse(shadow, knobX, top + 4, knob, knob);
            }
            using (SolidBrush brush = new SolidBrush(knobColor))
            {
                e.Graphics.FillEllipse(brush, knobX, top + 3, knob, knob);
            }
        }
    }

    public static class AppIcon
    {
        public static Bitmap CreateBitmap(int size)
        {
            return CreateBitmap(size, Color.FromArgb(14, 165, 233));
        }

        public static Bitmap CreateBitmap(int size, Color accent)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Rectangle rect = new Rectangle(0, 0, size - 1, size - 1);
                using (GraphicsPath path = RoundedPanel.CreatePath(rect, Math.Max(4, size / 4)))
                using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(0, 0, size, size),
                    ControlPaint.Light(accent, 0.25f), ControlPaint.Dark(accent, 0.10f), 55f))
                {
                    g.FillPath(brush, path);
                }
                using (SolidBrush edge = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                {
                    g.FillEllipse(edge, size * 0.12f, size * 0.12f, size * 0.22f, size * 0.22f);
                }
                string text = size >= 24 ? "US" : "U";
                using (Font font = new Font("Segoe UI", size * (text.Length == 2 ? 0.34f : 0.44f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush white = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, white, new RectangleF(0, size * 0.04f, size, size), sf);
                }
            }
            return bmp;
        }

        public static Icon CreateIcon(int size)
        {
            using (Bitmap bmp = CreateBitmap(size))
            {
                IntPtr h = bmp.GetHicon();
                return Icon.FromHandle(h);
            }
        }

        public static Icon CreateStatusIcon(int size, Color accent)
        {
            using (Bitmap bmp = CreateBitmap(size, accent))
            {
                IntPtr h = bmp.GetHicon();
                return Icon.FromHandle(h);
            }
        }
    }
}
