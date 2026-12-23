// Draws the icon of the launcher: a diamond, as in the option boxes of the game, in violet and teal light.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class IconMaker
{
    static byte[] Draw(int n)
    {
        using (var b = new Bitmap(n, n, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.ScaleTransform(n / 256f, n / 256f);
                using (var p = new GraphicsPath())
                {
                    p.AddArc(6, 6, 60, 60, 180, 90); p.AddArc(190, 6, 60, 60, 270, 90); p.AddArc(190, 190, 60, 60, 0, 90); p.AddArc(6, 190, 60, 60, 90, 90); p.CloseFigure();
                    using (var f = new LinearGradientBrush(new Rectangle(0, 0, 256, 256), Color.FromArgb(40, 26, 66), Color.FromArgb(6, 12, 20), 60f)) g.FillPath(f, p);
                    g.SetClip(p); Glow(g, 128, 120, 150, Color.FromArgb(200, 186, 112, 240)); Glow(g, 150, 150, 110, Color.FromArgb(170, 50, 226, 206)); g.ResetClip();
                    using (var e = new Pen(Color.FromArgb(206, 184, 138), n <= 32 ? 14 : 7)) g.DrawPath(e, p);
                }
                // wings and body of a fairy as four blades around a diamond
                Blade(g, 128, 128, 200, 40, Color.FromArgb(120, 250, 232)); Blade(g, 128, 128, 56, 40, Color.FromArgb(232, 170, 255));
                Blade(g, 128, 128, 190, 200, Color.FromArgb(70, 190, 190)); Blade(g, 128, 128, 66, 200, Color.FromArgb(160, 104, 214));
                var d = new[] { new PointF(128, 72), new PointF(168, 128), new PointF(128, 184), new PointF(88, 128) };
                using (var f = new LinearGradientBrush(new Rectangle(80, 64, 96, 128), Color.White, Color.FromArgb(214, 190, 140), 60f)) g.FillPolygon(f, d);
            }
            using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); }
        }
    }
    static void Glow(Graphics g, float x, float y, float r, Color c)
    {
        using (var p = new GraphicsPath()) { p.AddEllipse(x - r, y - r, 2 * r, 2 * r); using (var b = new PathGradientBrush(p) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(b, p); }
    }
    static void Blade(Graphics g, float x, float y, float tx, float ty, Color c)
    {
        float dx = tx - x, dy = ty - y;
        using (var p = new GraphicsPath())
        {
            p.AddBezier(x, y, x + dx * 0.2f - dy * 0.35f, y + dy * 0.2f + dx * 0.35f, tx - dy * 0.2f, ty + dx * 0.2f, tx, ty);
            p.AddBezier(tx, ty, x + dx * 0.7f + dy * 0.3f, y + dy * 0.7f - dx * 0.3f, x + dx * 0.2f + dy * 0.2f, y + dy * 0.2f - dx * 0.2f, x, y);
            using (var b = new SolidBrush(Color.FromArgb(225, c))) g.FillPath(b, p);
        }
    }
    static int Main(string[] a)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 }; var data = new List<byte[]>();
        foreach (int n in sizes) data.Add(Draw(n));
        using (var w = new BinaryWriter(File.Create(a[0])))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) { w.Write((byte)(sizes[i] % 256)); w.Write((byte)(sizes[i] % 256)); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(data[i].Length); w.Write(at); at += data[i].Length; }
            foreach (var d in data) w.Write(d);
        }
        if (a.Length > 1) File.WriteAllBytes(a[1], data[sizes.Length - 1]);
        return 0;
    }
}
