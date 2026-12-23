// The drawing surface launcher and setup share: 1040 x 680 units scaled to the screen, pages of drawn controls, tabs and
// window buttons at the top, status and main button at the bottom, questions inside the window, rising sparks.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ZanZarahHD
{
    abstract class Surface : Form
    {
        protected const int W = 1040, H = 680, FootY = 604;
        protected readonly bool test; protected Art art;
        protected float scale = 1;
        Bitmap back, ground; int groundPage = -1;

        protected readonly List<List<Item>> pages = new List<List<Item>>();
        protected readonly List<Item> tabs = new List<Item>(), foot = new List<Item>(), corner = new List<Item>();
        protected int page; protected Item focus, hover, held; protected bool keyboard, help, closing;

        protected string status = "", question; bool statusBad; DateTime statusUntil;
        readonly List<Item> answers = new List<Item>();
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 33 };
        readonly Stopwatch time = Stopwatch.StartNew();

        // what a window adds
        protected abstract void DrawGround(Graphics g);                 // picture behind the controls of the current page
        protected virtual void Hint(Graphics g, RectangleF r) { }       // bottom left, when there is nothing else to say
        protected virtual bool Keys2(Keys k) { return false; }
        protected virtual bool Sparkling { get { return page == 0 && question == null && art["prelude0"] != null; } }
        protected virtual RectangleF SparkArea { get { return new RectangleF(350, 60, 470, 440); } }
        protected virtual PointF SparkFrom { get { return new PointF(580, 300); } }

        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref bool v, int c);

        protected Surface(bool test, string title)
        {
            this.test = test;
            Text = title; FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual; BackColor = Color.Black; KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            if (test) return;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            clock.Tick += delegate
            {
                if (status != "" && !statusBad && DateTime.Now > statusUntil) { status = ""; Invalidate(); }
                if (Sparkling && ContainsFocus && WindowState != FormWindowState.Minimized && Animated()) Invalidate(Pixels(SparkArea));
            };
        }

        static bool Animated() { bool on = true; SystemParametersInfo(0x1042, 0, ref on, 0); return on; }      // "show animations in Windows"

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.Style |= 0x20000 | 0x80000; p.ClassStyle |= 0x20000; return p; }      // minimise from the task bar, window menu, shadow
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var a = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = a.Location;                                  // take the scaling of that screen first
            Fit(GetDpiForWindow(Handle), true);
            clock.Start();
        }

        protected void Fit(int dpi, bool center)
        {
            var a = Screen.FromHandle(Handle).WorkingArea;
            scale = Math.Min((dpi > 0 ? dpi : 96) / 96f, Math.Min(a.Width / (float)W, a.Height / (float)H));
            var size = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
            Size = size;
            if (center) Location = new Point(a.X + (a.Width - size.Width) / 2, a.Y + (a.Height - size.Height) / 2);
            groundPage = -1; Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0)            // WM_DPICHANGED
            {
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                Location = new Point(r.L, r.T); Fit((int)m.WParam & 0xFFFF, false);
                m.Result = IntPtr.Zero; return;
            }
            base.WndProc(ref m);
        }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        protected void WindowButtons(bool withHelp)
        {
            corner.Clear();
            if (withHelp) corner.Add(new Button { Area = new RectangleF(926, 15, 27, 27), Text = () => "?", Click = () => { help = !help; Invalidate(); } });
            corner.Add(new Button { Area = new RectangleF(963, 15, 27, 27), Text = () => "–", Click = () => WindowState = FormWindowState.Minimized });
            corner.Add(new Button { Area = new RectangleF(1000, 15, 27, 27), Text = () => "×", Click = Close });
        }

        protected static string Shorten(string p, int n) { return p.Length <= n ? p : p.Substring(0, n / 2 - 2) + " … " + p.Substring(p.Length - n / 2 + 1); }
        protected void Reground() { groundPage = -1; Invalidate(); }
        protected static string S(string de, string en) { return T.S(de, en); }

        // two lines around the window and the one above the foot
        protected static void Edges(Graphics g)
        {
            using (var p = new Pen(Color.FromArgb(150, 176, 190, 178))) g.DrawRectangle(p, 0.5f, 0.5f, W - 1, H - 1);
            using (var p = new Pen(Color.FromArgb(60, 176, 190, 178))) g.DrawRectangle(p, 3.5f, 3.5f, W - 7, H - 7);
            using (var b = new LinearGradientBrush(new RectangleF(-1, 0, W + 2, 10), Color.Black, Color.Black, 0f))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, 0, 0, 0), Color.FromArgb(120, Look.BronzeLight), Color.FromArgb(0, 0, 0, 0) }, Positions = new[] { 0f, 0.5f, 1f } };
                g.FillRectangle(b, 20, FootY, W - 40, 1);
            }
        }

        // start page of both windows when the game has no pictures to offer
        protected static void Plain(Graphics g)
        {
            Look.Glow(g, new RectangleF(120, 20, 800, 480), Look.Violet, 90);
            using (var f = new Font("Palatino Linotype", 92, FontStyle.Bold, GraphicsUnit.Pixel)) Look.Text(g, "ZanZarah", f, Color.White, new RectangleF(0, 180, W, 120), StringAlignment.Center);
        }

        protected List<Item> All() { var l = new List<Item>(); if (pages.Count > page) l.AddRange(pages[page]); l.AddRange(foot); return l; }

        protected static T1 At<T1>(T1 i, float y, float h = 38) where T1 : Item { i.Area = new RectangleF(Item.PlateX, y, Item.ValueX + Item.ValueW - Item.PlateX, h); return i; }

        public void Say(string text, bool bad) { status = text; statusBad = bad; statusUntil = DateTime.Now.AddSeconds(6); Invalidate(); }

        protected static void Background(ThreadStart work) { new Thread(work) { IsBackground = true }.Start(); }
        protected void Later(MethodInvoker what) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(what); } catch (InvalidOperationException) { } }

        protected void Ask(string text, string a, Action onA, string b, Action onB, string c, Action onC)
        {
            question = text; answers.Clear(); hover = null;
            var names = new[] { a, b, c }; var acts = new[] { onA, onB, onC }; int n = c == null ? 2 : 3; float w = 168, x = W / 2f - (n * w + (n - 1) * 14) / 2;
            for (int i = 0; i < n; i++) { int k = i; answers.Add(new Button { Area = new RectangleF(x + i * (w + 14), 376, w, 34), Text = () => names[k], Click = delegate { question = null; focus = null; if (acts[k] != null) acts[k](); Invalidate(); } }); }
            focus = answers[0]; Invalidate();
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); hover = null; Invalidate(); }


        // ---- input -----------------------------------------------------------------------------------------------

        protected void Show(int n) { page = (n + pages.Count) % pages.Count; focus = hover = null; Invalidate(); }

        protected void Step(int by)
        {
            var l = question != null ? new List<Item>(answers) : All(); l.RemoveAll(i => !i.Stops);
            if (l.Count == 0) return;
            int at = l.IndexOf(focus);
            focus = at < 0 ? l[by > 0 ? 0 : l.Count - 1] : l[(at + by + l.Count) % l.Count];
        }

        bool Press(Keys k)
        {
            Keys key = k & Keys.KeyCode; bool shift = (k & Keys.Shift) != 0, ctrl = (k & Keys.Control) != 0;
            hover = null; keyboard = true; Invalidate();
            if (question != null)
            {
                if (key == Keys.Escape) { question = null; focus = null; }
                else if (key == Keys.Left || key == Keys.Up || key == Keys.Tab && shift) Step(-1);
                else if (key == Keys.Right || key == Keys.Down || key == Keys.Tab) Step(1);
                else if (key == Keys.Enter || key == Keys.Space) focus.Do(Act.Enter);
                return true;
            }
            switch (key)
            {
                case Keys.Tab: if (ctrl) Show(page + (shift ? -1 : 1)); else Step(shift ? -1 : 1); return true;
                case Keys.Up: Step(-1); return true;
                case Keys.Down: Step(1); return true;
                case Keys.PageUp: case Keys.Q: Show(page - 1); return true;
                case Keys.PageDown: case Keys.E: Show(page + 1); return true;
                case Keys.F1: if (corner.Count == 3) help = !help; return true;
                case Keys.Escape: if (test) OnFormClosing(new FormClosingEventArgs(CloseReason.UserClosing, false)); else Close(); return true;
                                case Keys.Left: case Keys.Right: case Keys.Enter: case Keys.Space:
                    if (focus == null) { Step(1); return true; }
                    if (focus.Enabled) focus.Do(key == Keys.Left ? Act.Left : key == Keys.Right ? Act.Right : Act.Enter);
                    if (focus != null && !focus.Stops) Step(1);         // a button that switched itself off
                    return true;
            }
            return Keys2(k);
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k) { return Press(k) || base.ProcessCmdKey(ref m, k); }

        Item Hit(PointF p)
        {
            var l = new List<Item>();
            if (question != null) l.AddRange(answers); else { l.AddRange(corner); l.AddRange(tabs); l.AddRange(All()); }
            return l.Find(i => !(i is Note) && i.Enabled && i.Area.Contains(p));
        }
        PointF Unit(MouseEventArgs e) { return new PointF(e.X / scale, e.Y / scale); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (held != null) { held.Drag(Unit(e)); Invalidate(); return; }
            var h = Hit(Unit(e)); if (h == hover) return;
            hover = h; if (h != null) keyboard = false;
            Cursor = h == null ? Cursors.Default : Cursors.Hand; Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) Tap(Unit(e));
        }
        void Tap(PointF p)
        {
            var h = Hit(p); keyboard = false;
            if (h == null) { if (!test) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } return; }      // drag the window anywhere
            if (All().Contains(h)) focus = h;
            if (h is Slider) held = h;
            h.Down(p); Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); held = null; }

        // ---- drawing ---------------------------------------------------------------------------------------------

        protected static void Quality(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAlias; g.SmoothingMode = SmoothingMode.HighQuality;
        }
        static Bitmap Sheet(Size z) { var b = new Bitmap(z.Width, z.Height, PixelFormat.Format32bppPArgb); b.SetResolution(96, 96); return b; }

        protected void Picture(Graphics g, string name, RectangleF from, RectangleF to)
        {
            var b = art[name]; if (b == null) return;
            using (var a = new ImageAttributes())
            {
                a.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(b, new[] { new PointF(to.X, to.Y), new PointF(to.Right, to.Y), new PointF(to.X, to.Bottom) }, from, GraphicsUnit.Pixel, a);
            }
        }
        protected static void Fade(Graphics g, RectangleF r, Color a, Color b, float angle)
        {
            using (var l = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), a, b, angle)) g.FillRectangle(l, r);
        }

        // a little noise hides the steps of dark gradients
        static void Grain(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            var row = new byte[d.Stride]; uint n = 2463534242;
            for (int y = 0; y < b.Height; y++)
            {
                var at = new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride); Marshal.Copy(at, row, 0, row.Length);
                for (int x = 0; x + 3 < row.Length; x += 4)
                {
                    n ^= n << 13; n ^= n >> 17; n ^= n << 5;
                    if (row[x] + row[x + 1] + row[x + 2] < 12) continue;            // black stays black
                    int v = (int)(n % 5) - 2;
                    for (int c = 0; c < 3; c++) row[x + c] = (byte)Math.Max(0, Math.Min(255, row[x + c] + v));
                }
                Marshal.Copy(row, 0, at, row.Length);
            }
            b.UnlockBits(d);
        }

        // sparks rising from the light between the two fairies
        void Sparks(Graphics g)
        {
            double t = test ? 40 : time.Elapsed.TotalSeconds + 40;
            for (int i = 0; i < 34; i++)
            {
                double speed = 0.05 + i * 37 % 17 / 300.0, life = (t * speed + i * 0.618) % 1, side = Math.Sin(i * 12.9898) * 1.4;
                float x = (float)(SparkFrom.X + side * (40 + 150 * life) + 9 * Math.Sin(t * 0.8 + i)), y = (float)(SparkFrom.Y + (i % 3 == 0 ? 1 : -1) * (20 + 150 * life)), r = 1.1f + i % 4 * 0.45f;
                int a = (int)(190 * Math.Sin(life * Math.PI) * (0.65 + 0.35 * Math.Sin(t * 3 + i * 2)));
                if (a < 8 || y < 62) continue;
                var c = side < 0 ? Color.FromArgb(255, 170, 226) : Color.FromArgb(150, 255, 240);
                Look.Glow(g, new RectangleF(x - r * 4, y - r * 4, r * 8, r * 8), c, a / 2);
                using (var b = new SolidBrush(Color.FromArgb(a, Color.White))) g.FillEllipse(b, x - r / 2, y - r / 2, r, r);
            }
        }

        void Draw(Graphics g, Size size, bool sparks)
        {
            if (ground == null || groundPage != page || ground.Size != size)
            {
                if (ground != null) ground.Dispose();
                ground = Sheet(size); groundPage = page;
                using (var b = Graphics.FromImage(ground)) { Quality(b); b.ScaleTransform(scale, scale); DrawGround(b); }
                Grain(ground);
            }
            g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(ground, new Rectangle(Point.Empty, size), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver; Quality(g); g.ScaleTransform(scale, scale);
            if (sparks && Sparkling) Sparks(g);

            for (int i = 0; i < tabs.Count; i++)
            {
                var r = tabs[i].Area; bool on = i == page, lit = hover == tabs[i];
                if (on) { Look.Glow(g, new RectangleF(r.X - 12, r.Y + 2, r.Width + 24, r.Height + 8), Look.Violet, 120); using (var p = new Pen(Look.Violet, 1.4f)) g.DrawLine(p, r.X + 17, r.Bottom - 4, r.Right - 17, r.Bottom - 4); }
                Look.Text(g, ((Button)tabs[i]).Text(), Look.Tab, on ? Color.White : lit ? Look.Teal : Look.Gold, r, StringAlignment.Center);
            }
            for (int i = 0; i < corner.Count; i++) corner[i].Draw(g, hover == corner[i] || help && corner.Count == 3 && i == 0);
            Item shown = question != null ? null : hover ?? (keyboard ? focus : null);
            foreach (var i in All()) i.Draw(g, i == shown && !(i is Note));

            // foot: errors first, then help, then news
            var area = new RectangleF(34, 610, 586, 62);
            string h = help ? (shown != null && shown.Help != "" ? shown.Help : S("Hilfe an: Zeige auf eine Einstellung. F1 schaltet sie wieder aus.", "Help is on: point at a setting. F1 turns it off again.")) : null;
            if (statusBad && status != "") Look.Text(g, status, Look.Small, Look.Bad, area, StringAlignment.Near, true);
            else if (h != null) Look.Text(g, h, Look.Small, Look.Gold, area, StringAlignment.Near, true);
            else if (status != "") Look.Text(g, status, Look.Small, Look.Good, area, StringAlignment.Near, true);
            else Hint(g, area);

            if (question != null)
            {
                using (var b = new SolidBrush(Color.FromArgb(176, 0, 0, 0))) g.FillRectangle(b, 4, 4, W - 8, H - 8);
                var r = new RectangleF(220, 236, 600, 200);
                Look.Glow(g, new RectangleF(120, 160, 800, 350), Look.Violet, 70);
                using (var b = new LinearGradientBrush(r, Color.FromArgb(24, 26, 42), Color.FromArgb(6, 6, 10), 90f)) g.FillRectangle(b, r);
                using (var p = new Pen(Color.FromArgb(200, 176, 190, 178))) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                using (var p = new Pen(Color.FromArgb(80, 176, 190, 178))) g.DrawRectangle(p, r.X + 3, r.Y + 3, r.Width - 6, r.Height - 6);
                Look.Text(g, question, Look.Head, Look.Gold, new RectangleF(250, 254, 540, 106), StringAlignment.Center, true);
                foreach (var i in answers) i.Draw(g, hover != null ? i == hover : i == focus);
            }
        }

        // "still" holds the finished window; the sparks only copy and draw their own part of it, 30 times a second
        Bitmap still; bool stale = true;
        
        protected new void Invalidate() { stale = true; base.Invalidate(); }
        Rectangle Pixels(RectangleF r) { return Rectangle.Ceiling(new RectangleF(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale)); }
        static void Copy(Graphics g, Bitmap b, Rectangle r)
        {
            g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(b, r, r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var z = ClientSize; if (z.Width < 10 || z.Height < 10) return;
            if (still == null || still.Size != z) { if (still != null) { still.Dispose(); back.Dispose(); } still = Sheet(z); back = Sheet(z); stale = true; }
            var r = stale ? new Rectangle(Point.Empty, z) : Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, z));
            if (r.Width <= 0 || r.Height <= 0) return;
            if (stale) { using (var g = Graphics.FromImage(still)) Draw(g, z, false); stale = false; }
            using (var g = Graphics.FromImage(back))
            {
                Copy(g, still, r);
                if (Sparkling) { g.SetClip(Pixels(SparkArea)); Quality(g); g.ScaleTransform(scale, scale); Sparks(g); }
            }
            Copy(e.Graphics, back, r);
        }

        // Opens the real window invisibly and without taking the focus, draws every page and reports the times.
        public void Trial(string file)
        {
            Opacity = 0; ShowInTaskbar = false; quiet = true;
            Shown += delegate
            {
                var l = new List<string> { "window " + Size + " at " + Location + ", scale " + scale };
                for (int i = 0; i < pages.Count; i++)
                {
                    Show(i); Refresh(); var w = Stopwatch.StartNew(); for (int n = 0; n < 20; n++) { Invalidate(); Update(); }
                    l.Add("page " + i + ": " + (w.ElapsedMilliseconds / 20.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms per picture");
                }
                Show(0); Update(); var c = Process.GetCurrentProcess().TotalProcessorTime; var t = Stopwatch.StartNew(); for (int n = 0; n < 60; n++) { Invalidate(Pixels(SparkArea)); Update(); }
                l.Add("sparks: " + (t.ElapsedMilliseconds / 60.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms per picture");
                File.WriteAllLines(file, l.ToArray()); closing = true; Close();
            };
            Application.Run(this);
        }
        protected bool quiet;
        protected override bool ShowWithoutActivation { get { return quiet; } }

        // ---- pictures and tests without a window -----------------------------------------------------------------

        // keys: names of System.Windows.Forms.Keys, Ctrl+S, F1 ..., or Click:x:y in units of the drawing surface
        public int Snapshot(string folder, float factor, bool withHelp, string keys)
        {
            Directory.CreateDirectory(folder); scale = factor; help = withHelp; int problems = 0;
            var size = new Size((int)Math.Round(W * factor), (int)Math.Round(H * factor));
            foreach (var k in keys.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (k.StartsWith("Click:")) { var p = k.Split(':'); Tap(new PointF(float.Parse(p[1]), float.Parse(p[2]))); held = null; }
                else if (k == "Ctrl+S") Press(Keys.S | Keys.Control);
                else Press((Keys)Enum.Parse(typeof(Keys), k));
            }
            for (int i = 0; i < pages.Count; i++)
            {
                if (keys != "" && i != page) continue;
                if (keys == "") { Show(i); if (withHelp) { keyboard = true; Step(1); } }
                using (var b = Sheet(size))
                {
                    var boxes = new List<string>();
                    using (var probe = Graphics.FromImage(new Bitmap(1, 1)))
                    {
                        probe.TextRenderingHint = TextRenderingHint.AntiAlias;
                        Look.Measured = (text, font, r, wrap) =>
                        {
                            using (var f = Look.Format(StringAlignment.Near, wrap))
                            {
                                var m = probe.MeasureString(text, font, wrap ? (int)r.Width : 5000, f);
                                if (m.Width > r.Width + 0.5f || m.Height > r.Height + 6) boxes.Add("too long: \"" + text + "\" " + m.Width + "x" + m.Height + " in " + r.Width + "x" + r.Height);
                            }
                        };
                        using (var g = Graphics.FromImage(b)) Draw(g, size, true);
                        Look.Measured = null;
                    }
                    string name = Path.Combine(folder, "page" + i + (T.German ? "_de" : "_en"));
                    b.Save(name + ".png", ImageFormat.Png);
                    File.WriteAllLines(name + ".txt", boxes.ToArray()); problems += boxes.Count;
                }
            }
            File.WriteAllText(Path.Combine(folder, "status.txt"), status + "|" + question);
            return problems == 0 ? 0 : 3;
        }
    }
}
