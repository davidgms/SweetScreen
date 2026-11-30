// Look and feel: palette, drawing helpers and the owner-painted controls the window is made of.
// Colors and sizes come from the design canvas (charcoal + the orange of the icon).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SweetScreen
{
    public static class Pal
    {
        public static float K = 1; // DPI factor: design px * K = device px
        public static bool Dark = true;
        public static Color Bg, Panel, Raised, Line, Text, Muted, AccentText, Disabled, Off, Ok;
        public static readonly Color Orange = Hex(0xFF6A1A), OrangeHover = Hex(0xFF8240), OnOrange = Hex(0x141416), Frame = Hex(0x2B2B31);
        // Point sizes = design px * 0.75. The process is DPI aware, so GDI scales points to the screen.
        public static readonly Font Body = new Font("Segoe UI", 10.5f), BodyBold = new Font("Segoe UI Semibold", 10.5f),
            Mid = new Font("Segoe UI", 9.75f), MidBold = new Font("Segoe UI Semibold", 9.75f),
            Small = new Font("Segoe UI", 9f), SmallBold = new Font("Segoe UI Semibold", 9f), Caption = new Font("Segoe UI Semibold", 8.25f),
            Title = new Font("Segoe UI Semibold", 11.25f),
            H1 = Head(21f), H2 = Head(16.5f), H3 = Head(13.5f), Badge = Head(8.25f);

        // Headings use Bahnschrift (ships with Windows 10+), the closest built-in match to the canvas heading font.
        static Font Head(float pt)
        {
            var f = new Font("Bahnschrift SemiBold", pt);
            return f.Name == "Bahnschrift SemiBold" ? f : new Font("Segoe UI Semibold", pt);
        }

        public static void Set(bool dark)
        {
            Dark = dark;
            Bg = Hex(dark ? 0x131316 : 0xEEEEF1); Panel = Hex(dark ? 0x1C1C20 : 0xFFFFFF); Raised = Hex(dark ? 0x26262B : 0xF3F3F6);
            Line = Hex(dark ? 0x36363D : 0xD5D5DC); Text = Hex(dark ? 0xF3F3F5 : 0x17171A); Muted = Hex(dark ? 0xA6A6B0 : 0x585862);
            AccentText = Hex(dark ? 0xFF8D4D : 0xB54500); Disabled = Hex(dark ? 0x8A8A94 : 0x6E6E78);
            Off = Hex(dark ? 0x4A4A52 : 0xB8B8C0); Ok = Hex(dark ? 0x3DDC84 : 0x1E8E4E);
        }

        public static Color Hex(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }
        public static int S(float v) { return (int)Math.Round(v * K); }
        public static Rectangle R(float x, float y, float w, float h) { return new Rectangle(S(x), S(y), S(w), S(h)); }
    }

    public static class Ui
    {
        public const TextFormatFlags Line1 = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        public const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        // Rounded rectangle. chamfer > 0 cuts the top-right corner, like the monitor in the icon.
        public static GraphicsPath Shape(RectangleF r, float radius, float chamfer)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, radius * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            if (chamfer > 0) p.AddLine(r.Right - chamfer, r.Y, r.Right, r.Y + chamfer);
            else p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Rectangle r, float radius, Color fill, Color border, float borderW, float chamfer, bool dashed)
        {
            using (var b = new SolidBrush(fill)) Fill(g, r, radius, fill.A > 0 ? b : null, border, borderW, chamfer, dashed);
        }

        public static void Fill(Graphics g, Rectangle r, float radius, Brush fill, Color border, float borderW, float chamfer, bool dashed)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float i = borderW / 2f;
            var rf = new RectangleF(r.X + i, r.Y + i, r.Width - 2 * i - 1, r.Height - 2 * i - 1);
            using (var path = Shape(rf, radius, chamfer))
            {
                if (fill != null) g.FillPath(fill, path);
                if (borderW > 0) using (var pen = new Pen(border, borderW)) { if (dashed) pen.DashStyle = DashStyle.Dash; g.DrawPath(pen, path); }
            }
        }

        public static void Text(Graphics g, string s, Font f, Color c, Rectangle r) { TextRenderer.DrawText(g, s, f, r, c, Line1); }
        public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags) { TextRenderer.DrawText(g, s, f, r, c, flags); }
        public static int Width(string s, Font f) { return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }

        // Orange-to-red screen gradient from the icon.
        public static Brush Glow(Rectangle r)
        {
            var b = new LinearGradientBrush(r, Color.Black, Color.Black, 45f);
            b.InterpolationColors = new ColorBlend { Colors = new[] { Pal.Hex(0xFFC21A), Pal.Hex(0xFF7A12), Pal.Hex(0xF0381A) }, Positions = new[] { 0f, 0.45f, 1f } };
            return b;
        }

        // The color a child control clears its background to.
        public static Color FillOf(Control parent)
        {
            var card = parent as Card;
            return card != null ? card.FillColor : parent.BackColor;
        }

        public static void ClearToParent(Control c, Graphics g)
        {
            using (var b = new SolidBrush(c.Parent != null ? FillOf(c.Parent) : Pal.Bg)) g.FillRectangle(b, c.ClientRectangle);
        }

        // Line icons on a 24 x 24 grid, stroke 2 (same as the canvas).
        public static void Icon(Graphics g, string name, Rectangle r, Color c)
        {
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            using (var pen = new Pen(c, 2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                switch (name)
                {
                    case "grid": Box(g, pen, 3, 3, 7, 7, 1); Box(g, pen, 14, 3, 7, 7, 1); Box(g, pen, 3, 14, 7, 7, 1); Box(g, pen, 14, 14, 7, 7, 1); break;
                    case "monitor": Box(g, pen, 2, 4, 20, 13, 2); g.DrawLine(pen, 8, 21, 16, 21); g.DrawLine(pen, 12, 17, 12, 21); break;
                    case "tv": Box(g, pen, 2, 6, 20, 13, 2); g.DrawLines(pen, new[] { new PointF(8, 2), new PointF(12, 6), new PointF(16, 2) }); break;
                    case "sliders":
                        g.DrawLine(pen, 4, 6, 14, 6); g.DrawLine(pen, 18, 6, 20, 6); g.DrawLine(pen, 4, 12, 8, 12); g.DrawLine(pen, 12, 12, 20, 12); g.DrawLine(pen, 4, 18, 16, 18);
                        g.DrawEllipse(pen, 14, 4, 4, 4); g.DrawEllipse(pen, 8, 10, 4, 4); g.DrawEllipse(pen, 16, 16, 4, 4); break;
                    case "sound": g.DrawArc(pen, 3, 3, 18, 18, 180, 180); g.DrawLine(pen, 3, 12, 3, 16); g.DrawLine(pen, 21, 12, 21, 16); Box(g, pen, 3, 15, 3, 6, 1); Box(g, pen, 18, 15, 3, 6, 1); break;
                    case "check": g.DrawLines(pen, new[] { new PointF(5, 12), new PointF(10, 17), new PointF(20, 7) }); break;
                }
            }
            g.Restore(st);
        }

        static void Box(Graphics g, Pen pen, float x, float y, float w, float h, float rad) { using (var p = Shape(new RectangleF(x, y, w, h), rad, 0)) g.DrawPath(pen, p); }

        // Orange "MAIN" tag with the cut corner. Returns its width.
        public static int MainBadge(Graphics g, int x, int centerY)
        {
            int w = Width("MAIN", Pal.Badge) + Pal.S(14), h = Pal.S(18);
            var r = new Rectangle(x, centerY - h / 2, w, h);
            Fill(g, r, 1, Pal.Orange, Color.Empty, 0, Pal.S(6), false);
            TextRenderer.DrawText(g, "MAIN", Pal.Badge, r, Pal.OnOrange, Line1 | TextFormatFlags.HorizontalCenter);
            return w;
        }

        // Rounded label like "Showing Netflix". Returns its width.
        public static int Pill(Graphics g, string s, int x, int y, Font f, Color fg, Color fill, Color border)
        {
            int w = Width(s, f) + Pal.S(20), h = Pal.S(24);
            var r = new Rectangle(x, y, w, h);
            Fill(g, r, h / 2f, fill, border, Pal.S(1), 0, false);
            TextRenderer.DrawText(g, s, f, r, fg, Line1 | TextFormatFlags.HorizontalCenter);
            return w;
        }
    }

    // A control that only draws. Painter gets the control's Graphics; use Pal.R for design coordinates.
    public class Painted : Control
    {
        public Action<Graphics> Painter;

        public Painted()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { Ui.ClearToParent(this, e.Graphics); }
        protected override void OnPaint(PaintEventArgs e) { if (Painter != null) Painter(e.Graphics); }
    }

    // Rounded surface that holds other controls.
    public class Card : Panel
    {
        public bool RaisedFill, NoBorder;
        public float Radius = 12;
        public Color FillColor { get { return RaisedFill ? Pal.Raised : Pal.Panel; } }

        public Card() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Ui.ClearToParent(this, e.Graphics);
            Ui.Fill(e.Graphics, ClientRectangle, Pal.S(Radius), FillColor, Pal.Line, NoBorder ? 0 : Pal.S(1), 0, false);
        }
    }

    // On/off switch (44 x 24 in the design).
    public class Toggle : Control
    {
        bool on;
        public event EventHandler Changed;
        public bool Checked { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        void Flip()
        {
            if (!Enabled) return;
            on = !on;
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Flip(); base.OnMouseDown(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Flip(); e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.ClearToParent(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int h = Height, pad = Pal.S(2), d = h - 2 * pad;
            Ui.Fill(g, ClientRectangle, h / 2f, !Enabled ? Pal.Line : on ? Pal.Orange : Pal.Off, Pal.Text, Focused ? Pal.S(2) : 0, 0, false);
            using (var b = new SolidBrush(Enabled ? Color.White : Pal.Disabled)) g.FillEllipse(b, on ? Width - pad - d - 1 : pad, pad, d, d);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly Toggle t;
            public Acc(Toggle t) : base(t) { this.t = t; }
            public override AccessibleStates State { get { return base.State | (t.on ? AccessibleStates.Checked : 0); } }
        }
    }

    // Row of choices with one picked (HDMI 1-4, scale, theme).
    public class Segmented : Control
    {
        string[] items = new string[0];
        int sel = -1;
        public event EventHandler Changed;
        public string[] Items { get { return items; } set { items = value; Invalidate(); } }
        public int Selected { get { return sel; } set { sel = value; AccessibleDescription = sel >= 0 && sel < items.Length ? items[sel] : ""; Invalidate(); } }

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Grouping;
        }

        Rectangle Seg(int i)
        {
            int pad = Pal.S(3), gap = Pal.S(4), n = Math.Max(1, items.Length);
            float w = (Width - 2 * pad - gap * (n - 1)) / (float)n;
            return new Rectangle((int)(pad + i * (w + gap)), pad, (int)w, Height - 2 * pad);
        }

        void Pick(int i)
        {
            if (!Enabled || i < 0 || i >= items.Length || i == sel) return;
            Selected = i;
            AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            for (int i = 0; i < items.Length; i++) if (Seg(i).Contains(e.Location)) Pick(i);
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) Pick(sel - 1);
            if (e.KeyCode == Keys.Right) Pick(sel + 1);
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.ClearToParent(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.Fill(g, ClientRectangle, Pal.S(8), Pal.Raised, Focused ? Pal.AccentText : Pal.Line, Pal.S(Focused ? 2 : 1), 0, false);
            for (int i = 0; i < items.Length; i++)
            {
                var r = Seg(i);
                bool on = i == sel;
                if (on) Ui.Fill(g, r, Pal.S(6), Enabled ? Pal.Orange : Pal.Off, Color.Empty, 0, 0, false);
                Ui.Text(g, items[i], on ? Pal.MidBold : Pal.Mid, on ? Pal.OnOrange : Enabled ? Pal.Text : Pal.Disabled, r, Ui.Line1 | TextFormatFlags.HorizontalCenter);
            }
        }
    }

    public enum BtnKind { Primary, Outline, Quiet, Nav }

    // Button drawn in the canvas style. Disabled = dashed border and gray text, easy to tell apart in dark mode.
    public class Btn : Button
    {
        public BtnKind Kind;
        public string IconName;
        public bool Current; // Nav: the page that is open
        protected bool hover;

        public Btn()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            Ui.ClearToParent(this, g);
            Color fg;
            Font f = Pal.BodyBold;
            int s1 = Pal.S(1);
            if (!Enabled) { Ui.Fill(g, r, Pal.S(6), Color.Transparent, Pal.Line, s1, 0, true); fg = Pal.Disabled; f = Pal.Body; }
            else if (Kind == BtnKind.Primary) { Ui.Fill(g, r, Pal.S(6), hover ? Pal.OrangeHover : Pal.Orange, Color.Empty, 0, Pal.S(12), false); fg = Pal.OnOrange; }
            else if (Kind == BtnKind.Outline) { Ui.Fill(g, r, Pal.S(6), hover ? Pal.Raised : Color.Transparent, Pal.Orange, s1, 0, false); fg = Pal.AccentText; }
            else if (Kind == BtnKind.Quiet) { Ui.Fill(g, r, Pal.S(6), hover ? Pal.Line : Pal.Raised, Color.Empty, 0, 0, false); fg = Pal.Text; f = Pal.Body; }
            else
            {
                if (Current || hover) Ui.Fill(g, r, Pal.S(8), Pal.Raised, Color.Empty, 0, 0, false);
                if (Current) using (var b = new SolidBrush(Pal.Orange)) g.FillRectangle(b, r.X, r.Y + Pal.S(10), Pal.S(3), r.Height - Pal.S(20));
                fg = Current ? Pal.Text : Pal.Muted;
                f = Current ? Pal.BodyBold : Pal.Body;
            }
            if (Focused && ShowFocusCues) Ui.Fill(g, Rectangle.Inflate(r, -Pal.S(2), -Pal.S(2)), Pal.S(5), Color.Transparent, Kind == BtnKind.Primary ? Pal.OnOrange : Pal.AccentText, s1, 0, true);

            if (IconName != null)
            {
                int x = Pal.S(Kind == BtnKind.Nav ? 12 : 14), sz = Pal.S(18);
                Ui.Icon(g, IconName, new Rectangle(x, (Height - sz) / 2, sz, sz), Kind == BtnKind.Nav && Current ? Pal.AccentText : fg);
                Ui.Text(g, Text, f, fg, new Rectangle(x + sz + Pal.S(12), 0, Width - x - sz - Pal.S(16), Height));
            }
            else Ui.Text(g, Text, f, fg, r, Ui.Line1 | TextFormatFlags.HorizontalCenter);
        }
    }

    // One screen in the Screens list: name, MAIN tag, details.
    public class ScreenBtn : Btn
    {
        public string Meta;
        public bool Main;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ClearToParent(this, g);
            Ui.Fill(g, ClientRectangle, Pal.S(10), Current ? Pal.Raised : hover ? Pal.Panel : Color.Transparent, Current ? Pal.Orange : Pal.Line, Pal.S(Current ? 2 : 1), 0, false);
            if (Focused && ShowFocusCues) Ui.Fill(g, Rectangle.Inflate(ClientRectangle, -Pal.S(4), -Pal.S(4)), Pal.S(7), Color.Transparent, Pal.AccentText, Pal.S(1), 0, true);
            int x = Pal.S(12), tw = Math.Min(Ui.Width(Text, Pal.BodyBold), Width - Pal.S(80));
            Ui.Text(g, Text, Pal.BodyBold, Pal.Text, new Rectangle(x, Pal.S(10), tw + Pal.S(4), Pal.S(22)));
            if (Main) Ui.MainBadge(g, x + tw + Pal.S(10), Pal.S(21));
            Ui.Text(g, Meta ?? "", Pal.Small, Pal.Muted, new Rectangle(x, Pal.S(34), Width - 2 * x, Pal.S(18)));
        }
    }

    // A screen drawn like the icon: TV on legs or monitor with the cut corner. Orange screen = main.
    public class DeviceTile : Painted
    {
        public bool Tv, Main, Off;
        public string Title = "", Line1 = "", Line2 = "", Pill = "";

        public DeviceTile() { Painter = PaintTile; }

        void PaintTile(Graphics g)
        {
            Ui.Fill(g, ClientRectangle, Pal.S(12), Pal.Panel, Main ? Pal.Orange : Pal.Line, Pal.S(Main ? 2 : 1), 0, false);
            int ax = Pal.S(16), ay = (Height - Pal.S(92)) / 2;
            Func<float, float, float, float, Rectangle> A = (px, py, pw, ph) => new Rectangle(ax + Pal.S(px), ay + Pal.S(py), Pal.S(pw), Pal.S(ph));
            Rectangle screen;
            if (Tv)
            {
                using (var pen = new Pen(Pal.Frame, Pal.S(5)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, ax + Pal.S(30), ay + Pal.S(76), ax + Pal.S(24), ay + Pal.S(89));
                    g.DrawLine(pen, ax + Pal.S(94), ay + Pal.S(76), ax + Pal.S(100), ay + Pal.S(89));
                }
                Ui.Fill(g, A(0, 4, 124, 72), Pal.S(8), Pal.Frame, Pal.Hex(0x0B0B0D), Pal.S(2), 0, false);
                screen = A(7, 11, 110, 58);
                ScreenFill(g, screen, Pal.S(3), 0);
            }
            else
            {
                Ui.Fill(g, A(0, 0, 124, 72), Pal.S(6), Pal.Frame, Color.Empty, 0, Pal.S(14), false);
                screen = A(6, 6, 112, 60);
                ScreenFill(g, screen, Pal.S(3), Pal.S(10));
                using (var b = new SolidBrush(Pal.Frame)) g.FillRectangle(b, A(57, 72, 10, 12));
                Ui.Fill(g, A(34, 83, 56, 7), Pal.S(3), Pal.Frame, Color.Empty, 0, 0, false);
                if (Main) using (var b = new SolidBrush(Pal.Orange)) g.FillRectangle(b, A(38, 88, 48, 2));
            }
            if (Off) Ui.Text(g, "OFF", Pal.Badge, Pal.Hex(0x6C6C76), screen, Ui.Line1 | TextFormatFlags.HorizontalCenter);

            int tx = ax + Pal.S(124 + 16), tw = Width - tx - Pal.S(12);
            int h = Pal.S(22) + Pal.S(22) + (Line2 != "" ? Pal.S(20) : 0) + (Pill != "" ? Pal.S(34) : 0);
            int y = (Height - h) / 2;
            int nameW = Math.Min(Ui.Width(Title, Pal.Title), tw - (Main ? Pal.S(60) : 0));
            Ui.Text(g, Title, Pal.Title, Pal.Text, new Rectangle(tx, y, nameW + Pal.S(4), Pal.S(22)));
            if (Main) Ui.MainBadge(g, tx + nameW + Pal.S(10), y + Pal.S(11));
            y += Pal.S(26);
            Ui.Text(g, Line1, Pal.Small, Pal.Muted, new Rectangle(tx, y, tw, Pal.S(18)));
            y += Pal.S(20);
            if (Line2 != "") { Ui.Text(g, Line2, Pal.Small, Pal.Muted, new Rectangle(tx, y, tw, Pal.S(18))); y += Pal.S(20); }
            if (Pill != "") Ui.Pill(g, Pill, tx, y + Pal.S(8), Pal.Small, Pal.Text, Pal.Raised, Pal.Line);
        }

        void ScreenFill(Graphics g, Rectangle r, float radius, float chamfer)
        {
            if (Main && !Off) using (var b = Ui.Glow(r)) Ui.Fill(g, r, radius, b, Color.Empty, 0, chamfer, false);
            else Ui.Fill(g, r, radius, Off ? Pal.Hex(0x0D0D10) : Pal.Hex(0x3A3A44), Color.Empty, 0, chamfer, false);
        }
    }

    // Drop-down list drawn in the theme colors.
    public class Combo : ComboBox
    {
        public Combo()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            Font = Pal.Body;
            ItemHeight = Pal.S(28);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var r = e.Bounds;
            bool hot = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var b = new SolidBrush(hot ? Pal.Orange : Pal.Raised)) e.Graphics.FillRectangle(b, r);
            if (e.Index < 0) return;
            r.X += Pal.S(8); r.Width -= Pal.S(8);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, r, !Enabled ? Pal.Disabled : hot ? Pal.OnOrange : Pal.Text, Ui.Line1);
        }

        // WinForms draws a white border and arrow box on a flat combo. Paint over them in the theme colors.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F) return; // WM_PAINT
            using (var g = Graphics.FromHwnd(Handle))
            {
                var r = ClientRectangle;
                int bw = SystemInformation.VerticalScrollBarWidth;
                var btn = new Rectangle(r.Right - bw - 1, r.Y + 1, bw, r.Height - 2);
                using (var b = new SolidBrush(Pal.Raised)) g.FillRectangle(b, btn);
                using (var pen = new Pen(Focused ? Pal.AccentText : Pal.Line)) g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
                int cx = btn.X + btn.Width / 2, cy = btn.Y + btn.Height / 2, s = Pal.S(4);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var pen = new Pen(Enabled ? Pal.Muted : Pal.Disabled, Pal.S(1.5f)))
                    g.DrawLines(pen, new[] { new Point(cx - s, cy - s / 2), new Point(cx, cy + s / 2), new Point(cx + s, cy - s / 2) });
            }
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnDropDown(EventArgs e)
        {
            int w = Width;
            foreach (var it in Items) w = Math.Max(w, Ui.Width(GetItemText(it), Font) + Pal.S(24));
            DropDownWidth = w;
            base.OnDropDown(e);
        }
    }
}
