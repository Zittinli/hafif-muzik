using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HafifMuzik
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(22, 21, 26);
        public static readonly Color Panel = Color.FromArgb(31, 30, 37);
        public static readonly Color Raised = Color.FromArgb(46, 44, 54);
        public static readonly Color Ink = Color.FromArgb(240, 238, 243);
        public static readonly Color Muted = Color.FromArgb(163, 159, 173);
        public static readonly Color Accent = Color.FromArgb(255, 122, 89);

        public static float Scale = 1f;
        public static int S(float value) { return (int)Math.Round(value * Scale); }

        public static readonly Font Body = new Font("Segoe UI", 10f);
        public static readonly Font Strong = new Font("Segoe UI Semibold", 10f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 15f);
        public static readonly Font Small = new Font("Segoe UI", 8.5f);

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr handle, string app, string idList);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

        public static void DarkScrollbars(Control c)
        {
            SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
        }

        public static void DarkTitleBar(Form f)
        {
            const int UseImmersiveDarkMode = 20;
            int on = 1;
            try { DwmSetWindowAttribute(f.Handle, UseImmersiveDarkMode, ref on, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
    }

    enum Glyph { None, Play, Pause, Previous, Next, Heart, HeartFull, Shuffle, Search, Menu, Volume }

    static class Icons
    {
        /// <summary>Simgeler 24x24'lük bir alana göre çizilir; yazı tipi ya da resim dosyası gerekmez.</summary>
        public static void Draw(Graphics g, Glyph icon, RectangleF box, Color color)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 24f, box.Height / 24f);
            using (SolidBrush fill = new SolidBrush(color))
            using (Pen pen = new Pen(color, 2f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (icon)
                {
                    case Glyph.Play:
                        g.FillPolygon(fill, new[] { P(7, 4), P(20, 12), P(7, 20) });
                        break;
                    case Glyph.Pause:
                        g.FillRectangle(fill, 6, 5, 4, 14);
                        g.FillRectangle(fill, 14, 5, 4, 14);
                        break;
                    case Glyph.Previous:
                        g.FillRectangle(fill, 5, 6, 2, 12);
                        g.FillPolygon(fill, new[] { P(19, 6), P(9, 12), P(19, 18) });
                        break;
                    case Glyph.Next:
                        g.FillRectangle(fill, 17, 6, 2, 12);
                        g.FillPolygon(fill, new[] { P(5, 6), P(15, 12), P(5, 18) });
                        break;
                    case Glyph.Heart:
                    case Glyph.HeartFull:
                        using (GraphicsPath heart = new GraphicsPath())
                        {
                            heart.AddBezier(12, 20, 1, 12, 3, 4, 8, 4.5f);
                            heart.AddBezier(8, 4.5f, 10, 4.5f, 11.5f, 6, 12, 7.5f);
                            heart.AddBezier(12, 7.5f, 12.5f, 6, 14, 4.5f, 16, 4.5f);
                            heart.AddBezier(16, 4.5f, 21, 4, 23, 12, 12, 20);
                            heart.CloseFigure();
                            if (icon == Glyph.HeartFull) g.FillPath(fill, heart);
                            g.DrawPath(pen, heart);
                        }
                        break;
                    case Glyph.Shuffle:
                        g.DrawBezier(pen, 3, 7, 11, 7, 11, 17, 19, 17);
                        g.DrawBezier(pen, 3, 17, 11, 17, 11, 7, 19, 7);
                        g.DrawLines(pen, new[] { P(17, 4), P(20, 7), P(17, 10) });
                        g.DrawLines(pen, new[] { P(17, 14), P(20, 17), P(17, 20) });
                        break;
                    case Glyph.Search:
                        g.DrawEllipse(pen, 4, 4, 12, 12);
                        g.DrawLine(pen, 15, 15, 20, 20);
                        break;
                    case Glyph.Menu:
                        g.FillEllipse(fill, 4, 10.3f, 3.4f, 3.4f);
                        g.FillEllipse(fill, 10.3f, 10.3f, 3.4f, 3.4f);
                        g.FillEllipse(fill, 16.6f, 10.3f, 3.4f, 3.4f);
                        break;
                    case Glyph.Volume:
                        g.FillPolygon(fill, new[] { P(3, 9), P(7, 9), P(12, 5), P(12, 19), P(7, 15), P(3, 15) });
                        g.DrawArc(pen, 11, 8, 6, 8, -60, 120);
                        break;
                }
            }
            g.Restore(state);
        }

        static PointF P(float x, float y) { return new PointF(x, y); }
    }

    /// <summary>Button'dan türediği için Tab, Boşluk ve ekran okuyucu desteği hazır gelir.</summary>
    sealed class FlatButton : Button
    {
        bool hover;
        public Glyph Glyph;
        public bool Filled;
        public bool Selected;

        public FlatButton(string name, Glyph glyph)
        {
            Glyph = glyph;
            AccessibleName = name;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(1, 1, Width - 3, Height - 3);
            using (GraphicsPath path = Theme.Round(r, Text.Length > 0 ? Theme.S(8) : Height / 2f))
            {
                Color back = Filled && Enabled ? (hover ? ControlPaint.Light(Theme.Accent, 0.3f) : Theme.Accent)
                    : hover || (Filled && !Enabled) ? Theme.Raised : Parent.BackColor;
                using (SolidBrush b = new SolidBrush(back)) g.FillPath(b, path);
                if (Focused && ShowFocusCues)
                    using (Pen p = new Pen(Theme.Ink, Theme.S(1.5f))) g.DrawPath(p, path);
            }
            Color ink = !Enabled ? Color.FromArgb(105, 101, 114)
                : Filled ? Theme.Back
                : Selected ? Theme.Accent
                : hover ? Theme.Ink : Theme.Muted;
            if (Text.Length > 0)
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            else
            {
                float size = Math.Min(Width, Height) * (Filled ? 0.48f : 0.58f);
                Icons.Draw(g, Glyph, new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size), ink);
            }
        }
    }

    sealed class Slider : Control
    {
        double value;
        bool dragging;
        public bool ReadOnly;
        public event Action<double> Dragged;
        public event Action<double> Committed;

        public Slider(string name)
        {
            AccessibleName = name;
            AccessibleRole = AccessibleRole.Slider;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public bool Dragging { get { return dragging; } }

        public double Value
        {
            get { return value; }
            set
            {
                double v = double.IsNaN(value) ? 0 : Math.Max(0, Math.Min(1, value));
                if (Math.Abs(v - this.value) < 0.0005) return;
                this.value = v;
                Invalidate();
            }
        }

        int Knob { get { return Theme.S(12); } }

        void MoveTo(int x)
        {
            Value = (x - Knob / 2.0) / Math.Max(1, Width - Knob);
            if (Dragged != null) Dragged(value);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !ReadOnly) { dragging = true; MoveTo(e.X); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) MoveTo(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                dragging = false;
                if (Committed != null) Committed(value);
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Theme.S(4), y = (Height - h) / 2f, x = Knob / 2f, w = Width - Knob;
            float at = (float)(w * value);
            using (SolidBrush b = new SolidBrush(Theme.Raised))
            using (GraphicsPath p = Theme.Round(new RectangleF(x, y, w, h), h / 2)) g.FillPath(b, p);
            if (!Enabled) return;
            using (SolidBrush b = new SolidBrush(Theme.Accent))
            {
                if (at > h)
                    using (GraphicsPath p = Theme.Round(new RectangleF(x, y, at, h), h / 2)) g.FillPath(b, p);
                if (!ReadOnly) g.FillEllipse(b, at, (Height - Knob) / 2f, Knob, Knob);
            }
        }
    }

    /// <summary>Yalnızca görünen satırları çizer; uzun listeler fazladan bellek tutmaz.</summary>
    sealed class TrackList : ListBox
    {
        int hoverIndex = -1;
        Bitmap row;
        public string PlayingId;
        public Func<Track, bool> IsFavorite;
        public event Action<Track> HeartClicked;
        public event Action<int> Activated;

        public TrackList()
        {
            AccessibleName = "Şarkılar";
            DrawMode = DrawMode.OwnerDrawFixed;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            ItemHeight = Theme.S(54);
            BackColor = Theme.Back;
            ForeColor = Theme.Ink;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkScrollbars(this);
        }

        int HeartWidth { get { return Theme.S(44); } }

        void Repaint(int index)
        {
            if (index >= 0 && index < Items.Count) Invalidate(GetItemRectangle(index));
        }

        int RowAt(Point p)
        {
            int i = Items.Count == 0 ? -1 : IndexFromPoint(p);
            return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            if (i != hoverIndex)
            {
                int old = hoverIndex;
                hoverIndex = i;
                Repaint(old);
                Repaint(i);
            }
            Cursor = i >= 0 && e.X > ClientSize.Width - HeartWidth ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            int old = hoverIndex;
            hoverIndex = -1;
            Repaint(old);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0 && e.X > ClientSize.Width - HeartWidth && HeartClicked != null)
                HeartClicked((Track)Items[i]);
            base.OnMouseClick(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            if (i >= 0 && e.X <= ClientSize.Width - HeartWidth && Activated != null) Activated(i);
            base.OnMouseDoubleClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && SelectedIndex >= 0 && Activated != null)
            {
                Activated(SelectedIndex);
                e.Handled = e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count || e.Bounds.Width <= 0) return;
            Track t = (Track)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool playing = t.Id == PlayingId;

            if (row == null || row.Size != e.Bounds.Size)
            {
                if (row != null) row.Dispose();
                row = new Bitmap(e.Bounds.Width, e.Bounds.Height, PixelFormat.Format32bppRgb);
            }
            using (Graphics g = Graphics.FromImage(row))
            {
                Rectangle b = new Rectangle(Point.Empty, row.Size);
                using (SolidBrush back = new SolidBrush(selected ? Theme.Raised : e.Index == hoverIndex ? Theme.Panel : Theme.Back))
                    g.FillRectangle(back, b);

                int left = b.X + Theme.S(16);
                if (playing)
                {
                    int s = Theme.S(14);
                    Icons.Draw(g, Glyph.Play, new RectangleF(left - Theme.S(2), b.Y + (b.Height - s) / 2f, s, s), Theme.Accent);
                    left += Theme.S(20);
                }

                bool favorite = IsFavorite != null && IsFavorite(t);
                int heart = Theme.S(18);
                bool showHeart = HeartClicked != null && (favorite || selected || e.Index == hoverIndex);
                if (showHeart)
                    Icons.Draw(g, favorite ? Glyph.HeartFull : Glyph.Heart,
                        new RectangleF(b.Right - HeartWidth + (HeartWidth - heart) / 2f, b.Y + (b.Height - heart) / 2f, heart, heart),
                        favorite ? Theme.Accent : Theme.Muted);

                int side = HeartClicked != null ? HeartWidth : Theme.S(8);
                int durationWidth = Theme.S(54);
                int textWidth = b.Right - side - durationWidth - left;
                const TextFormatFlags Flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                TextRenderer.DrawText(g, t.Title, Theme.Strong, new Rectangle(left, b.Y + Theme.S(7), textWidth, Theme.S(21)),
                    playing ? Theme.Accent : Theme.Ink, Flags);
                TextRenderer.DrawText(g, t.Channel, Theme.Small, new Rectangle(left, b.Y + Theme.S(28), textWidth, Theme.S(18)), Theme.Muted, Flags);
                if (t.Seconds > 0)
                    TextRenderer.DrawText(g, TextUtil.Duration(t.Seconds), Theme.Small,
                        new Rectangle(b.Right - side - durationWidth, b.Y, durationWidth, b.Height), Theme.Muted, Flags | TextFormatFlags.Right);
            }
            e.Graphics.DrawImageUnscaled(row, e.Bounds.Location);
        }
    }

    sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color MenuItemSelected { get { return Theme.Raised; } }
        public override Color MenuItemBorder { get { return Theme.Raised; } }
        public override Color MenuBorder { get { return Theme.Raised; } }
    }
}
