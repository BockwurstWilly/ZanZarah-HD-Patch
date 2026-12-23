// The controls of the launcher, modelled on the options screen of the game: label plates that end at a thin line of
// light, values to the right of it, small boxes with a diamond, a slim slider. Drawn, not real Windows controls.
// All sizes are for 96 dpi; the window scales the drawing surface.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ZanZarahHD
{
    static class Look
    {
        public static readonly Color Gold = Color.FromArgb(236, 222, 186), GoldDark = Color.FromArgb(184, 160, 112), Dim = Color.FromArgb(158, 148, 128), Bronze = Color.FromArgb(124, 104, 72),
            BronzeLight = Color.FromArgb(206, 184, 138), Teal = Color.FromArgb(64, 226, 208), Violet = Color.FromArgb(186, 122, 236), Bad = Color.FromArgb(255, 140, 120), Good = Color.FromArgb(126, 232, 170);

        const string Face = "Palatino Linotype";
        public static readonly Font Label = F(16, FontStyle.Bold), Value = F(16.5f, FontStyle.Regular), Tab = F(18.5f, FontStyle.Bold), Small = F(14.5f, FontStyle.Regular), Big = F(23, FontStyle.Bold), Head = F(21, FontStyle.Bold);
        static Font F(float px, FontStyle s) { return new Font(Face, px, s, GraphicsUnit.Pixel); }

        public static StringFormat Format(StringAlignment h, bool wrap)
        {
            var f = new StringFormat(StringFormat.GenericTypographic) { Alignment = h, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            f.FormatFlags = wrap ? 0 : StringFormatFlags.NoWrap;
            return f;
        }

        public static Action<string, Font, RectangleF, bool> Measured;         // tests: every text with its box

        public static void Text(Graphics g, string s, Font font, Color c, RectangleF r, StringAlignment h, bool wrap = false)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (Measured != null) Measured(s, font, r, wrap);
            using (var f = Format(h, wrap)) using (var b = new SolidBrush(c)) g.DrawString(s, font, b, r, f);
        }

        public static float Width(Graphics g, string s, Font font) { using (var f = Format(StringAlignment.Near, false)) return g.MeasureString(s, font, 5000, f).Width; }

        // soft light behind something
        public static void Glow(Graphics g, RectangleF r, Color c, int strength)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(r);
                using (var b = new PathGradientBrush(p) { CenterColor = Color.FromArgb(strength, c), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(b, p);
            }
        }

        public static void Box(Graphics g, RectangleF r, bool lit, bool enabled)
        {
            var edge = lit ? Teal : enabled ? BronzeLight : Bronze;
            if (lit) for (int i = 4; i > 0; i--) using (var p = new Pen(Color.FromArgb(26, Teal), i * 2)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            using (var b = new LinearGradientBrush(Rectangle.Ceiling(r), Color.FromArgb(34, 28, 18), Color.FromArgb(6, 5, 4), 90f)) g.FillRectangle(b, r);
            using (var p = new Pen(Color.FromArgb(enabled ? 255 : 120, edge))) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            using (var p = new Pen(Color.FromArgb(enabled ? 150 : 60, lit ? Teal : Bronze))) g.DrawRectangle(p, r.X + 2.5f, r.Y + 2.5f, r.Width - 5, r.Height - 5);
        }

        public static void Diamond(Graphics g, float x, float y, float s, Color c)
        {
            var o = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = new[] { new PointF(x, y - s), new PointF(x + s, y), new PointF(x, y + s), new PointF(x - s, y) };
            using (var b = new LinearGradientBrush(new RectangleF(x - s - 1, y - s - 1, 2 * s + 2, 2 * s + 2), Color.White, c, 60f)) g.FillPolygon(b, p);
            g.SmoothingMode = o;
        }

        public static void Arrow(Graphics g, float x, float y, int dir, Color c)
        {
            var o = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(c)) g.FillPolygon(b, new[] { new PointF(x + 4 * dir, y), new PointF(x - 4 * dir, y - 6), new PointF(x - 4 * dir, y + 6) });
            g.SmoothingMode = o;
        }
    }

    enum Act { Left, Right, Enter }

    abstract class Item
    {
        public const float Seam = 676, ValueX = 694, ValueW = 312, PlateX = 420;
        public RectangleF Area;             // everything that reacts to the mouse
        public string Label = "", Help = "";
        public Func<bool> Can;
        public bool Enabled { get { return Can == null || Can(); } }
        public virtual bool Stops { get { return Enabled; } }          // reachable with the keyboard
        public abstract void Draw(Graphics g, bool lit);
        public virtual bool Do(Act a) { return false; }
        public virtual void Down(PointF p) { }
        public virtual void Drag(PointF p) { }

        protected void Plate(Graphics g, bool lit)
        {
            if (Label == "") return;
            var r = new RectangleF(PlateX, Area.Y + Area.Height / 2 - 13, Seam - PlateX, 26);
            using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.FromArgb(0, 0, 0, 0), lit ? Color.FromArgb(120, 16, 84, 82) : Color.FromArgb(190, 26, 28, 40), 0f)) g.FillRectangle(b, r);
            using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(150, lit ? Look.Teal : Look.Bronze), 0f))
            using (var p = new Pen(b)) { g.DrawLine(p, r.X, r.Y, r.Right, r.Y); g.DrawLine(p, r.X, r.Bottom, r.Right, r.Bottom); }
            Look.Text(g, Label, Look.Label, Enabled ? Look.Gold : Look.Dim, new RectangleF(r.X, r.Y, r.Width - 14, r.Height + 1), StringAlignment.Far);
        }
        protected float Middle { get { return Area.Y + Area.Height / 2; } }
    }

    // one value out of a list, ◄ value ►
    sealed class Choice : Item
    {
        public Func<string> Text; public Func<int> Get, Count; public Action<int> Set;
        public bool Stacked;                // start page: label above the value
        RectangleF Field { get { return Stacked ? new RectangleF(Area.X, Area.Y + 26, Area.Width, 32) : new RectangleF(ValueX, Middle - 14, ValueW, 28); } }

        public override void Draw(Graphics g, bool lit)
        {
            var f = Field;
            if (Stacked) Look.Text(g, Label, Look.Label, Look.Gold, new RectangleF(Area.X, Area.Y, Area.Width, 22), StringAlignment.Center); else Plate(g, lit);
            Look.Box(g, f, lit, Enabled);
            Look.Text(g, Text(), Look.Value, Enabled ? Look.Gold : Look.Dim, new RectangleF(f.X + 26, f.Y, f.Width - 52, f.Height + 1), StringAlignment.Center);
            if (!Enabled) return;
            int i = Get();
            Look.Arrow(g, f.X + 15, f.Y + f.Height / 2, -1, i > 0 ? Look.BronzeLight : Color.FromArgb(60, Look.Bronze));
            Look.Arrow(g, f.Right - 15, f.Y + f.Height / 2, 1, i < Count() - 1 ? Look.BronzeLight : Color.FromArgb(60, Look.Bronze));
        }
        public override bool Do(Act a)
        {
            int i = Get(), n = Count();
            int to = a == Act.Enter ? (i + 1) % n : Math.Max(0, Math.Min(n - 1, i + (a == Act.Right ? 1 : -1)));
            if (to == i) return false;
            Set(to); return true;
        }
        // left arrow back, everything else on
        public override void Down(PointF p) { if (p.X < Field.X || p.Y < Field.Y) return; Do(p.X < Field.X + 34 ? Act.Left : p.X > Field.Right - 34 ? Act.Right : Act.Enter); }
    }

    // levels as in the game: a row of boxes, the diamond marks the level. Boxes == 1 is a switch.
    sealed class Boxes : Item
    {
        public int Count; public Func<int> Get; public Action<int> Set; public string Note = "";
        const float Size = 21, Step = 34;
        RectangleF Cell(int i) { return new RectangleF(ValueX + i * Step, Middle - Size / 2, Size, Size); }
        public override void Draw(Graphics g, bool lit)
        {
            Plate(g, lit);
            int v = Get();
            for (int i = 0; i < Count; i++)
            {
                var c = Cell(i); Look.Box(g, c, lit, Enabled);
                if (Count == 1 ? v > 0 : v == i) { Look.Glow(g, new RectangleF(c.X - 10, c.Y - 10, Size + 20, Size + 20), Look.Teal, 70); Look.Diamond(g, c.X + Size / 2, c.Y + Size / 2, 7, Enabled ? Look.GoldDark : Look.Bronze); }
            }
            Look.Text(g, Note, Look.Small, Look.Dim, new RectangleF(ValueX + Count * Step + 2, Middle - 13, ValueW - Count * Step, 27), StringAlignment.Near);
        }
        public override bool Do(Act a)
        {
            int v = Get(), to = Count == 1 ? (a == Act.Enter ? 1 - v : a == Act.Right ? 1 : 0) : a == Act.Enter ? (v + 1) % Count : Math.Max(0, Math.Min(Count - 1, v + (a == Act.Right ? 1 : -1)));
            if (to == v) return false;
            Set(to); return true;
        }
        public override void Down(PointF p)
        {
            if (Count == 1) { Do(Act.Enter); return; }
            for (int i = 0; i < Count; i++) { var c = Cell(i); c.Inflate((Step - Size) / 2, 8); if (c.Contains(p)) Set(i); }
        }
    }

    // one of several lines
    sealed class Radio : Item
    {
        public Func<bool> On; public Action Pick; public string Name, Note;
        public override void Draw(Graphics g, bool lit)
        {
            Plate(g, lit);
            var c = new RectangleF(ValueX, Middle - 10.5f, 21, 21); Look.Box(g, c, lit, Enabled);
            if (On()) { Look.Glow(g, new RectangleF(c.X - 10, c.Y - 10, 41, 41), Look.Teal, 70); Look.Diamond(g, c.X + 10.5f, c.Y + 10.5f, 7, Look.GoldDark); }
            float w = Look.Width(g, Name, Look.Value);
            Look.Text(g, Name, Look.Value, On() ? Look.Gold : Look.Dim, new RectangleF(ValueX + 34, Middle - 14, w + 4, 28), StringAlignment.Near);
            Look.Text(g, Note, Look.Small, Look.Dim, new RectangleF(ValueX + 44 + w, Middle - 13, ValueW - 44 - w, 28), StringAlignment.Near);
        }
        public override bool Do(Act a) { if (a != Act.Enter || On()) return false; Pick(); return true; }
        public override void Down(PointF p) { Do(Act.Enter); }
    }

    sealed class Slider : Item
    {
        public Func<int> Get, Low, High; public Action<int> Set; public Func<string> Text; public Func<int> Mark;       // Mark: tick at the default
        const float W = 178;
        float X(int v) { int lo = Low(), hi = High(); return ValueX + 9 + (hi > lo ? (Math.Max(lo, Math.Min(hi, v)) - lo) * (W - 18) / (hi - lo) : 0); }
        public override void Draw(Graphics g, bool lit)
        {
            Plate(g, lit);
            var r = new RectangleF(ValueX, Middle - 9, W, 18); Look.Box(g, r, lit, Enabled);
            if (Mark != null) using (var p = new Pen(Look.BronzeLight)) g.DrawLine(p, X(Mark()), r.Bottom + 3, X(Mark()), r.Bottom + 7);
            Look.Diamond(g, X(Get()), Middle, 7.5f, Enabled ? Look.GoldDark : Look.Bronze);
            Look.Text(g, Text(), Look.Value, Enabled ? Look.Gold : Look.Dim, new RectangleF(ValueX + W + 14, Middle - 14, ValueW - W - 14, 28), StringAlignment.Near);
        }
        public override bool Do(Act a)
        {
            if (a == Act.Enter) return false;
            int v = Math.Max(Low(), Math.Min(High(), Get())), to = Math.Max(Low(), Math.Min(High(), v + (a == Act.Right ? 1 : -1)));
            if (to == v) return false;
            Set(to); return true;
        }
        public override void Down(PointF p) { if (p.X >= ValueX - 6 && p.X <= ValueX + W + 6) Drag(p); }
        public override void Drag(PointF p)
        {
            int lo = Low(), hi = High(), v = (int)Math.Round(lo + (p.X - ValueX - 9) * (hi - lo) / (W - 18));
            if (Mark != null && Math.Abs(p.X - X(Mark())) < 4) v = Mark();
            v = Math.Max(lo, Math.Min(hi, v));
            if (v != Get()) Set(v);
        }
    }

    sealed class Button : Item
    {
        public Func<string> Text; public Action Click; public bool Main, Link;
        public override void Draw(Graphics g, bool lit)
        {
            if (Link)
            {
                Look.Text(g, Text(), Look.Small, lit ? Look.Teal : Look.GoldDark, Area, StringAlignment.Near);
                if (lit && Text() == "") using (var p = new Pen(Look.Teal, 2)) g.DrawEllipse(p, Area.X + 9, Area.Y + 9, Area.Width - 18, Area.Height - 18);
                return;
            }
            if (Main) { Look.Glow(g, new RectangleF(Area.X - 40, Area.Y - 34, Area.Width + 80, Area.Height + 68), Look.Teal, lit ? 130 : 74); }
            Look.Box(g, Area, lit || Main, Enabled);
            Look.Text(g, Text(), Main ? Look.Big : Look.Label, Enabled ? lit ? Color.White : Look.Gold : Color.FromArgb(110, Look.Dim), new RectangleF(Area.X + 6, Area.Y, Area.Width - 12, Area.Height + 1), StringAlignment.Center);
        }
        public override bool Do(Act a) { if (a != Act.Enter) return false; Click(); return true; }
        public override void Down(PointF p) { Click(); }
    }

    // plain text
    sealed class Note : Item
    {
        public Func<string> Text; public Font Font = Look.Small; public Color Color = Look.Dim; public bool Wrap; public StringAlignment Side = StringAlignment.Near;
        public override bool Stops { get { return false; } }
        public override void Draw(Graphics g, bool lit) { Plate(g, false); Look.Text(g, Text(), Font, Color, Label != "" ? new RectangleF(ValueX, Area.Y, ValueW, Area.Height + 1) : Area, Side, Wrap); }
    }
}
