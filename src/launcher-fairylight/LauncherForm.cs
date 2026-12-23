// The launcher window: one drawing surface of 1040 x 680 units, scaled to the screen. Four pages, artwork on the left
// out of the installed game, settings on the right along a thin line of light, status and play button at the bottom.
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
    sealed class LauncherForm : Form
    {
        const int W = 1040, H = 680, FootY = 604;
        readonly Settings s; readonly bool test; readonly Art art; readonly Bitmap logo;
        float scale = 1;
        Bitmap back, ground; int groundPage = -1;

        readonly List<List<Item>> pages = new List<List<Item>>();
        readonly List<Item> tabs = new List<Item>(), foot = new List<Item>(), corner = new List<Item>();
        int page; Item focus, hover, held; bool keyboard, help;

        string status = ""; bool statusBad; DateTime statusUntil;
        string question; readonly List<Item> answers = new List<Item>();       // open question inside the window
        UpdateInfo update; string updateText; bool updateBusy, closing;
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 33 };
        readonly Stopwatch time = Stopwatch.StartNew();

        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref bool v, int c);

        public LauncherForm(Settings settings, bool test)
        {
            s = settings; this.test = test;
            art = new Art(s.Game, "prelude0", "mno000t", "mno001t", "mnu001t");
            try { using (var r = typeof(LauncherForm).Assembly.GetManifestResourceStream("labs.png")) logo = new Bitmap(r); } catch (Exception) { }
            Build();
            Text = "ZanZarah HD"; FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual; BackColor = Color.Black; KeyPreview = true;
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
            if (s.UpdateCheck) LookForUpdate(false);
        }

        void Fit(int dpi, bool center)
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

        // ---- pages -----------------------------------------------------------------------------------------------

        static string S(string de, string en) { return T.S(de, en); }

        void Build()
        {
            int keep = focus == null ? -1 : All().IndexOf(focus);
            pages.Clear(); tabs.Clear(); foot.Clear(); corner.Clear();
            pages.Add(StartPage()); pages.Add(PicturePage()); pages.Add(GamePage()); pages.Add(InfoPage());

            foot.Add(new Button { Area = new RectangleF(636, 628, 142, 34), Text = () => S("Übernehmen", "Apply"), Click = () => Save(true), Can = () => s.Changed && s.Installed,
                Help = S("Speichert alle Änderungen. Beim Spielstart geschieht das von selbst.", "Saves all changes. Starting the game does this by itself.") });
            foot.Add(new Button { Area = new RectangleF(802, 622, 204, 44), Main = true, Text = () => S("Spielen", "Play"), Click = Play,
                Help = S("Speichert die Änderungen und startet ZanZarah über Steam.", "Saves the changes and starts ZanZarah through Steam.") });

            string[] names = { "Start", S("Grafik", "Graphics"), S("Ton und Steuerung", "Sound and controls"), "Info" };
            float x = 908;
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                g.PageUnit = GraphicsUnit.Pixel;
                for (int i = names.Length - 1; i >= 0; i--)
                {
                    int n = i; float w = Look.Width(g, names[i], Look.Tab) + 34; x -= w;
                    tabs.Insert(0, new Button { Area = new RectangleF(x, 8, w, 40), Text = () => names[n], Click = () => Show(n) });
                }
            }
            corner.Add(new Button { Area = new RectangleF(926, 15, 27, 27), Text = () => "?", Click = () => { help = !help; Invalidate(); } });
            corner.Add(new Button { Area = new RectangleF(963, 15, 27, 27), Text = () => "–", Click = () => WindowState = FormWindowState.Minimized });
            corner.Add(new Button { Area = new RectangleF(1000, 15, 27, 27), Text = () => "×", Click = Close });
            hover = held = null;
            var all = All(); focus = keep >= 0 && keep < all.Count ? all[keep] : null;
        }

        List<Item> All() { var l = new List<Item>(); if (pages.Count > page) l.AddRange(pages[page]); l.AddRange(foot); return l; }

        static T1 At<T1>(T1 i, float y, float h = 38) where T1 : Item { i.Area = new RectangleF(Item.PlateX, y, Item.ValueX + Item.ValueW - Item.PlateX, h); return i; }

        // ---- values used on more than one page ----

        Choice Sound(bool stacked)
        {
            string[] v = { "Headphones", "Speakers", "Windows" };
            return new Choice { Stacked = stacked, Label = S("Tonausgabe", "Sound output"), Count = () => 3, Get = () => Array.IndexOf(v, s.Sound), Set = i => s.Sound = v[i], Can = () => s.Installed,
                Text = () => s.Sound == "Headphones" ? S("Kopfhörer", "Headphones") : s.Sound == "Speakers" ? S("Lautsprecher", "Speakers") : S("Original", "Original"), Help = SoundHelp };
        }
        string SoundHelp { get { return S("Kopfhörer: räumlicher Klang rundum (HRTF). Lautsprecher: Stereo bis Surround, wie in Windows eingestellt. Original: der alte Ton des Spiels.",
            "Headphones: sound from all around you (HRTF). Speakers: stereo to surround as set in Windows. Original: the old sound of the game."); } }

        string SizeText { get { return s.UiSizes()[SizeIndex] + " %"; } }
        int SizeIndex
        {
            get { var l = s.UiSizes(); double now = s.Scale(s.UiSize); int i = l.FindIndex(p => s.Scale(p) == now); return i < 0 ? 0 : i; }
            set { s.UiSize = s.UiSizes()[value]; }
        }
        string SizeHelp { get { return S("Größe von Menüs, Schrift und Anzeigen im Spiel. 100 % entspricht der Originalgröße.", "Size of menus, text and displays in the game. 100 % is the original size."); } }

        void SetDetails(bool top) { s.Details = top ? (int[])Settings.Top.Clone() : new[] { 2, 1, 1, 1, 0 }; }

        List<Item> StartPage()
        {
            var l = new List<Item>();
            l.Add(new Choice { Area = new RectangleF(55, 524, 290, 60), Stacked = true, Label = S("Grafikdetails", "Graphics details"), Count = () => 2, Get = () => s.AllDetails ? 1 : 0, Set = i => SetDetails(i == 1), Can = () => s.HasCfg && s.Installed,
                Text = () => !s.HasCfg ? "–" : s.AllDetails ? S("Maximum", "Maximum") : s.Details[0] == 2 && s.Details[1] == 1 && s.Details[2] == 1 && s.Details[3] == 1 && s.Details[4] == 0 ? S("Mittel", "Medium") : S("Eigene Auswahl", "Custom"),
                Help = S("Stellt Partikel, Welt, Schatten und Effekte gemeinsam ein. Einzeln geht es unter „Grafik“.", "Sets particles, world, shadows and effects together. “Graphics” has them one by one.") });
            var sound = Sound(true); sound.Area = new RectangleF(375, 524, 290, 60); l.Add(sound);
            l.Add(new Choice { Area = new RectangleF(695, 524, 290, 60), Stacked = true, Label = S("Größe der Menüs", "Menu size"), Count = () => s.UiSizes().Count, Get = () => SizeIndex, Set = i => SizeIndex = i, Can = () => s.Installed && s.UiSizes().Count > 1, Text = () => SizeText, Help = SizeHelp });
            return l;
        }

        List<Item> PicturePage()
        {
            var l = new List<Item>(); Func<bool> can = () => s.Installed, cfg = () => s.Installed && s.HasCfg;
            var now = Screens.Current();
            var sizes = Screens.Sizes();
            if (s.Width > 0 && !sizes.Exists(m => m.W == s.Width && m.H == s.Height)) sizes.Insert(0, new Mode { W = s.Width, H = s.Height });
            l.Add(At(new Choice { Label = S("Auflösung", "Resolution"), Can = can, Count = () => sizes.Count + 1, Get = () => s.Width == 0 ? 0 : 1 + sizes.FindIndex(m => m.W == s.Width && m.H == s.Height),
                Set = i => { if (i == 0) s.Width = s.Height = 0; else { s.Width = sizes[i - 1].W; s.Height = sizes[i - 1].H; } },
                Text = () => s.Width == 0 ? "Monitor (" + now.W + " × " + now.H + ")" : s.Width + " × " + s.Height,
                Help = S("„Monitor“ nimmt immer die volle Auflösung des Hauptbildschirms. Das ist die beste Wahl.", "“Monitor” always uses the full resolution of the main screen. This is the best choice.") }, 84));
            l.Add(At(new Slider { Label = S("Sichtfeld", "Field of view"), Can = can, Low = () => s.FovLow, High = () => s.FovHigh, Get = () => s.Fov == 0 ? s.FovAuto : s.Fov, Set = v => s.Fov = v == s.FovAuto ? 0 : v, Mark = () => s.FovAuto,
                Text = () => (s.Fov == 0 ? s.FovAuto : s.Fov) + "°" + (s.Fov == 0 ? S("  Standard", "  default") : ""),
                Help = S("Wie viel du links und rechts siehst. Der Standard ist aus deiner Auflösung berechnet. Im Spiel verstellst du es mit F9 und siehst die Wirkung sofort.", "How much you see to the left and right. The default is calculated from your resolution. In the game, F9 changes it while you watch.") }, 122));
            l.Add(new Note { Area = new RectangleF(Item.ValueX, 157, Item.ValueW, 20), Text = () => S("Im Spiel mit F9 live einstellbar", "Adjust it live in the game with F9") });
            l.Add(At(new Choice { Label = S("Größe der Menüs", "Menu size"), Can = () => s.Installed && s.UiSizes().Count > 1, Count = () => s.UiSizes().Count, Get = () => SizeIndex, Set = i => SizeIndex = i, Text = () => SizeText + (s.UiSizes()[SizeIndex] == 100 ? S("  (Original)", "  (original)") : ""), Help = SizeHelp }, 180));
            var fps = new List<string> { "Monitor" };
            foreach (int f in new[] { 30, 60, 75, 100, 120, 144, 165, 240 }) if (f < now.Hz || f == 60) fps.Add(f.ToString());
            if (!fps.Contains(s.Fps) && s.Fps != "0") fps.Add(s.Fps);
            fps.Add("0");
            l.Add(At(new Choice { Label = S("Bildrate", "Frame rate"), Can = can, Count = () => fps.Count, Get = () => fps.IndexOf(s.Fps), Set = i => s.Fps = fps[i],
                Text = () => s.Fps == "Monitor" ? S("Monitortakt (", "Monitor (") + now.Hz + ")" : s.Fps == "0" ? S("Ohne Grenze", "No limit") : s.Fps,
                Help = S("„Monitortakt“ zeigt so viele Bilder pro Sekunde, wie dein Bildschirm darstellen kann.", "“Monitor” shows as many frames per second as your screen can display.") }, 218));

            string[] names = { S("Partikeldichte", "Particle density"), S("Weltdetails", "World details"), S("Schattendetails", "Shadow details"), S("Effektdetails", "Effect details"), S("Extra-Geometrie", "Extra geometry") };
            string[] helps = { S("Menge von Funken, Rauch und Zauberstaub.", "Amount of sparks, smoke and magic dust."), S("Wie viele Einzelheiten die Umgebung zeigt.", "How much detail the surroundings show."), S("Wie genau Schatten gezeichnet werden.", "How precisely shadows are drawn."),
                S("Aufwand bei Zaubern und Lichteffekten.", "Quality of spells and light effects."), S("Zusätzliche Objekte in der Landschaft.", "Additional objects in the landscape.") };
            for (int i = 0; i < 5; i++)
            {
                int n = i;
                l.Add(At(new Boxes { Label = names[i], Count = i == 4 ? 1 : Settings.Top[i] + 1, Can = cfg, Get = () => s.HasCfg ? s.Details[n] : -1, Set = v => s.Details[n] = v, Help = helps[i] }, 280 + i * 38));
            }
            l.Add(new Button { Area = new RectangleF(Item.ValueX, 486, 214, 32), Text = () => S("Alles auf Maximum", "Everything to maximum"), Can = () => cfg() && !s.AllDetails, Click = () => SetDetails(true),
                Help = S("Stellt alle fünf Details auf die höchste Stufe.", "Sets all five details to the highest level.") });
            if (s.Installed && !s.HasCfg) l.Add(new Note { Area = new RectangleF(Item.ValueX, 526, Item.ValueW, 66), Wrap = true, Text = () => S("Die Einstellungsdatei des Spiels ließ sich nicht lesen. Details bitte im Spiel unter „Optionen“ einstellen.", "The settings file of the game could not be read. Please set the details in the game under “Options”.") });
            return l;
        }

        List<Item> GamePage()
        {
            var l = new List<Item>(); Func<bool> can = () => s.Installed;
            string[] v = { "Headphones", "Speakers", "Windows" }, name = { S("Kopfhörer", "Headphones"), S("Lautsprecher", "Speakers"), S("Original", "Original") },
                note = { S("Raumklang (HRTF)", "surround (HRTF)"), S("Stereo bis Surround", "stereo to surround"), S("alter Ton des Spiels", "old sound of the game") };
            for (int i = 0; i < 3; i++) { int n = i; l.Add(At(new Radio { Label = i == 0 ? S("Tonausgabe", "Sound output") : "", Name = name[i], Note = note[i], Can = can, On = () => s.Sound == v[n], Pick = () => s.Sound = v[n], Help = SoundHelp }, 100 + i * 38)); }

            if (!s.HasCfg || s.Fresh)
            {
                // the patch sets keys and mouse together, and only as long as nothing is stored
                string h = S("Gilt für den ersten Spielstart. Danach änderst du Tasten und Maus hier oder im Spiel einzeln.", "Applies to the first start of the game. After that you change keys and mouse one by one, here or in the game.");
                l.Add(At(new Radio { Label = S("Steuerung", "Controls"), Name = "Modern", Note = S("WASD, Maus normal", "WASD, normal mouse"), Can = can, On = () => s.Modern, Pick = () => s.Modern = true, Help = h }, 262));
                l.Add(At(new Radio { Name = "Original", Note = S("Pfeiltasten, Maus umgekehrt", "arrow keys, inverted mouse"), Can = can, On = () => !s.Modern, Pick = () => s.Modern = false, Help = h }, 300));
            }
            else
            {
                bool own = s.Walk == Keys4.Own;
                l.Add(At(new Choice { Label = S("Laufen mit", "Walk with"), Can = () => s.Installed && !own, Count = () => 2, Get = () => s.Walk == Keys4.Arrows ? 1 : 0, Set = i => s.Walk = i == 1 ? Keys4.Arrows : Keys4.Wasd,
                    Text = () => own ? S("Eigene Tasten", "Your own keys") : s.Walk == Keys4.Wasd ? "W A S D" : S("Pfeiltasten", "Arrow keys"), Help = S("Alle übrigen Tasten bleiben, wie sie sind. Du änderst sie im Spiel unter Optionen.", "All other keys stay as they are. You change them in the game under Options.") }, 262));
                l.Add(At(new Choice { Label = S("Maus nach oben", "Mouse up"), Can = can, Count = () => 2, Get = () => s.MouseUp ? 0 : 1, Set = i => s.MouseUp = i == 0,
                    Text = () => s.MouseUp ? S("Blick nach oben", "Looks up") : S("Blick nach unten", "Looks down"), Help = S("Im Spiel heißt der Schalter „Maus umkehren“ und ist verdreht beschriftet: Haken an bedeutet Blick nach oben.", "The game calls this “Invert mouse” and labels it the wrong way round: ticked means looking up.") }, 300));
            }
            return l;
        }

        List<Item> InfoPage()
        {
            var l = new List<Item>();
            l.Add(At(new Choice { Label = S("Sprache", "Language"), Count = () => 2, Get = () => T.German ? 0 : 1, Text = () => T.German ? "Deutsch" : "English", Set = i => { T.German = i == 0; s.Language = i == 0 ? "de" : "en"; SaveLauncher(); Build(); },
                Help = S("Sprache des Launchers und des Zusatzmenüs F9. Die Sprache des Spiels bleibt.", "Language of the launcher and of the extra menu F9. The language of the game stays.") }, 84));
            l.Add(At(new Boxes { Label = S("Updates", "Updates"), Count = 1, Note = S("beim Start suchen", "look for them at start"), Get = () => s.UpdateCheck ? 1 : 0, Set = v => { s.UpdateCheck = v != 0; SaveLauncher(); },
                Help = S("Fragt bei jedem Start des Launchers auf GitHub nach einer neuen Version.", "Asks GitHub for a new version whenever the launcher starts.") }, 122));
            l.Add(new Button { Area = new RectangleF(Item.ValueX, 164, 214, 30), Can = () => !updateBusy, Click = UpdateClick,
                Text = () => update == null ? S("Jetzt suchen", "Look now") : Updater.CanInstall(s) ? update.Tag + S(" installieren", ": install") : update.Tag + S(" ansehen", ": show"),
                Help = S("Lädt eine neue Version, prüft sie und installiert sie. Deine Einstellungen bleiben.", "Downloads a new version, checks and installs it. Your settings stay.") });
            l.Add(new Note { Area = new RectangleF(Item.ValueX, 197, Item.ValueW, 22), Text = () => updateText ?? "" });
            l.Add(At(new Note { Label = S("Spielordner", "Game folder"), Text = () => Shorten(s.Game, 38) }, 234));
            l.Add(new Button { Area = new RectangleF(Item.ValueX, 276, 214, 30), Text = () => S("Ordner öffnen", "Open folder"), Click = () => Open(s.Game), Help = s.Game });
            string pv = s.PatchVersion;
            l.Add(At(new Note { Label = S("Version", "Version"), Text = () => "Launcher " + Program.Version + ",  HD-Patch " + (s.Installed ? pv ?? "?" : "–") }, 326));
            if (File.Exists(Updater.SetupCopy(s)))
                l.Add(new Button { Area = new RectangleF(Item.ValueX, 368, 214, 30), Text = () => S("HD-Patch entfernen …", "Remove HD patch …"), Click = Remove, Help = S("Öffnet das Setup. Spielstände bleiben erhalten.", "Opens the setup. Saved games stay.") });
            l.Add(new Note { Area = new RectangleF(Item.ValueX, 462, Item.ValueW, 22), Color = Look.Gold, Text = () => "Made by BockwurstWilly using generative AI" });
            l.Add(new Note { Area = new RectangleF(Item.ValueX, 485, Item.ValueW, 22), Text = () => S("Ton: DSOAL und OpenAL Soft von kcat", "Sound: DSOAL and OpenAL Soft by kcat") });
            l.Add(new Note { Area = new RectangleF(Item.ValueX, 508, Item.ValueW, 22), Text = () => S("ZanZarah © Funatics. Kein offizielles Produkt.", "ZanZarah © Funatics. Not an official product.") });
            string lic = Path.Combine(s.PatchFolder, "Licenses");
            if (Directory.Exists(lic)) l.Add(new Button { Area = new RectangleF(Item.ValueX, 531, 70, 22), Link = true, Text = () => S("Lizenzen", "Licences"), Click = () => Open(lic), Help = S("Öffnet die Lizenztexte der mitgelieferten Tonbibliotheken.", "Opens the licence texts of the sound libraries.") });
            if (logo != null) l.Add(new Button { Area = LogoAt, Link = true, Text = () => "", Click = () => Open("https://github.com/BockwurstWilly"), Help = S("Öffnet die Seite von BockwurstWilly auf GitHub.", "Opens BockwurstWilly's page on GitHub.") });
            return l;
        }

        static string Shorten(string p, int n) { return p.Length <= n ? p : p.Substring(0, n / 2 - 2) + " … " + p.Substring(p.Length - n / 2 + 1); }

        // ---- actions ---------------------------------------------------------------------------------------------

        public void Say(string text, bool bad) { status = text; statusBad = bad; statusUntil = DateTime.Now.AddSeconds(6); Invalidate(); }

        void SaveLauncher() { try { if (s.Installed) s.SaveLauncher(); } catch (Exception e) { Say(e.Message, true); } }

        bool Save(bool tell)
        {
            if (!s.Installed || !s.Changed) return true;
            if (s.Running) { Say(S("ZanZarah läuft gerade. Bitte erst das Spiel beenden, dann speichern.", "ZanZarah is running. Please quit the game before saving."), true); return false; }
            try { s.Save(); if (s.Language == "") { s.Language = T.German ? "de" : "en"; s.SaveLauncher(); } }
            catch (Exception e) { Say(S("Nicht gespeichert: ", "Not saved: ") + e.Message, true); return false; }
            if (tell) Say(S("Gespeichert.", "Saved."), false);
            return true;
        }

        void Play()
        {
            if (s.Running) { Say(S("ZanZarah läuft bereits.", "ZanZarah is already running."), true); return; }
            if (!Save(false)) return;
            // Steam always starts its own installation; anywhere else the button would start another copy
            if (!s.FromSteam) { Say(S("Dieser Ordner gehört nicht zur Steam-Installation. Bitte ZanZarah von dort starten.", "This folder is not the Steam installation. Please start ZanZarah from there."), true); return; }
            Say(S("ZanZarah startet …", "Starting ZanZarah …"), false);
            if (test) return;
            try { Process.Start(new ProcessStartInfo("steam://rungameid/" + Settings.SteamId) { UseShellExecute = true }); }
            catch (Exception) { Say(S("Steam ließ sich nicht starten.", "Steam could not be started."), true); return; }
            closing = true;
            var t = new System.Windows.Forms.Timer { Interval = 2500 }; t.Tick += delegate { t.Stop(); Close(); }; t.Start();
        }

        void Open(string target) { if (test) return; try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception e) { Say(e.Message, true); } }

        void Remove()
        {
            if (s.Running) { Say(S("Bitte erst ZanZarah beenden.", "Please quit ZanZarah first."), true); return; }
            if (test) return;
            try { Process.Start(new ProcessStartInfo(Updater.SetupCopy(s), "/uninstall /dir=\"" + s.Game + "\"") { UseShellExecute = true }); closing = true; Close(); } catch (Exception e) { Say(e.Message, true); }
        }

        void LookForUpdate(bool asked)
        {
            if (updateBusy || test) return;
            updateBusy = true; updateText = S("Suche …", "Looking …"); Invalidate();
            Background(delegate
            {
                UpdateInfo u = null; string text;
                try { u = Updater.Check(); text = u == null ? S("Du hast die neueste Version.", "You have the latest version.") : S("Neue Version verfügbar", "New version available"); }
                catch (Exception) { text = asked ? S("Keine Antwort von GitHub.", "No answer from GitHub.") : ""; }
                Later(delegate { updateBusy = false; update = u; updateText = text; if (u != null) Say(S("Neue Version ", "New version ") + u.Tag + S(" unter „Info“", " under “Info”"), false); Invalidate(); });
            });
        }

        void UpdateClick()
        {
            if (update == null) { LookForUpdate(true); return; }
            if (!Updater.CanInstall(s)) { Open(update.PageUrl); return; }
            if (s.Running) { Say(S("Bitte erst ZanZarah beenden.", "Please quit ZanZarah first."), true); return; }
            Ask(S("Version ", "Install version ") + update.Tag + S(" jetzt installieren? Der Launcher schließt sich kurz und öffnet sich danach wieder.", " now? The launcher closes and opens again afterwards."), S("Installieren", "Install"), delegate
            {
                if (!Save(false)) return;
                updateBusy = true; var u = update;
                Background(delegate
                {
                    try
                    {
                        string setup = Updater.Download(u, p => Later(delegate { updateText = S("Lade … ", "Loading … ") + p + " %"; Invalidate(); }));
                        Later(delegate { try { Updater.StartSetup(setup, s, T.German ? "de" : "en"); closing = true; Close(); } catch (Exception e) { updateBusy = false; Say(e.Message, true); } });
                    }
                    catch (Exception e) { Later(delegate { updateBusy = false; updateText = ""; Say(S("Update nicht installiert: ", "Update not installed: ") + e.Message, true); }); }
                });
            }, S("Später", "Later"), null, null, null);
        }

        static void Background(ThreadStart work) { new Thread(work) { IsBackground = true }.Start(); }
        void Later(MethodInvoker what) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(what); } catch (InvalidOperationException) { } }

        void Ask(string text, string a, Action onA, string b, Action onB, string c, Action onC)
        {
            question = text; answers.Clear(); hover = null;
            var names = new[] { a, b, c }; var acts = new[] { onA, onB, onC }; int n = c == null ? 2 : 3; float w = 168, x = W / 2f - (n * w + (n - 1) * 14) / 2;
            for (int i = 0; i < n; i++) { int k = i; answers.Add(new Button { Area = new RectangleF(x + i * (w + 14), 376, w, 34), Text = () => names[k], Click = delegate { question = null; focus = null; if (acts[k] != null) acts[k](); Invalidate(); } }); }
            focus = answers[0]; Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closing && e.CloseReason == CloseReason.UserClosing && s.Installed && s.Changed)
            {
                e.Cancel = true;
                if (question == null) Ask(S("Änderungen speichern?", "Save your changes?"), S("Speichern", "Save"), delegate { if (Save(false)) { closing = true; Close(); } }, S("Verwerfen", "Discard"), delegate { closing = true; Close(); }, S("Zurück", "Back"), null);
            }
            base.OnFormClosing(e);
        }

        // values may have been changed in the game with F9 or in its options
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (question == null && held == null && !s.Changed) { s.Load(); Build(); } Invalidate(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); hover = null; Invalidate(); }

        // ---- input -----------------------------------------------------------------------------------------------

        void Show(int n) { page = (n + pages.Count) % pages.Count; focus = hover = null; Invalidate(); }

        void Step(int by)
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
                case Keys.F1: help = !help; return true;
                case Keys.Escape: if (test) OnFormClosing(new FormClosingEventArgs(CloseReason.UserClosing, false)); else Close(); return true;
                case Keys.S: if (ctrl) Save(true); return ctrl;
                case Keys.Left: case Keys.Right: case Keys.Enter: case Keys.Space:
                    if (focus == null) { Step(1); return true; }
                    if (focus.Enabled) focus.Do(key == Keys.Left ? Act.Left : key == Keys.Right ? Act.Right : Act.Enter);
                    if (focus != null && !focus.Stops) Step(1);         // a button that switched itself off
                    return true;
            }
            return false;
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

        static void Quality(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAlias; g.SmoothingMode = SmoothingMode.HighQuality;
        }
        static Bitmap Sheet(Size z) { var b = new Bitmap(z.Width, z.Height, PixelFormat.Format32bppPArgb); b.SetResolution(96, 96); return b; }

        void Picture(Graphics g, string name, RectangleF from, RectangleF to)
        {
            var b = art[name]; if (b == null) return;
            using (var a = new ImageAttributes())
            {
                a.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(b, new[] { new PointF(to.X, to.Y), new PointF(to.Right, to.Y), new PointF(to.X, to.Bottom) }, from, GraphicsUnit.Pixel, a);
            }
        }
        static void Fade(Graphics g, RectangleF r, Color a, Color b, float angle)
        {
            using (var l = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), a, b, angle)) g.FillRectangle(l, r);
        }

        static readonly RectangleF LogoAt = new RectangleF(560, 456, 104, 104);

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

        void DrawGround(Graphics g)
        {
            var none = Color.FromArgb(0, 0, 0, 0);
            g.Clear(Color.Black);
            if (page == 0)
            {
                if (art["prelude0"] == null) { Look.Glow(g, new RectangleF(120, 20, 800, 480), Look.Violet, 90); Look.Text(g, "ZanZarah", new Font("Palatino Linotype", 92, FontStyle.Bold, GraphicsUnit.Pixel), Color.White, new RectangleF(0, 180, W, 120), StringAlignment.Center); }
                Picture(g, "prelude0", new RectangleF(0, 118, 1024, 490), new RectangleF(0, 46, W, 498));
                Fade(g, new RectangleF(0, 496, W, 34), none, Color.FromArgb(225, 0, 0, 0), 90); Fade(g, new RectangleF(0, 530, W, 14), Color.FromArgb(225, 0, 0, 0), Color.Black, 90);
                Fade(g, new RectangleF(0, 45, W, 60), Color.Black, none, 90);
            }
            else
            {
                // night blue behind the labels, as in the options of the game
                Fade(g, new RectangleF(400, 60, Item.Seam - 400, FootY - 60), Color.Black, Color.FromArgb(30, 34, 54), 0);
                Fade(g, new RectangleF(400, 60, Item.Seam - 400, 60), Color.Black, none, 90);
                Fade(g, new RectangleF(400, FootY - 60, Item.Seam - 400, 60), none, Color.Black, 90);
                var to = new RectangleF(3, 58, 404, FootY - 59);
                if (page == 3) Picture(g, "mnu001t", new RectangleF(181, 14, 372, 456), new RectangleF(3, 58, 445, 545));
                else Picture(g, page == 1 ? "mno001t" : "mno000t", new RectangleF(217, 6, 344, 464), to);
                // places for buttons the game draws there itself
                if (page != 3) { g.FillRectangle(Brushes.Black, 348, 58, 62, 30); Look.Glow(g, new RectangleF(320, 40, 120, 76), Color.Black, 255); }
                if (page == 2) foreach (int y in new[] { 375, 434, 492 }) { Look.Glow(g, new RectangleF(160, y - 42, 260, 84), Color.Black, 255); Look.Glow(g, new RectangleF(190, y - 30, 150, 60), Color.Black, 255); }
                Fade(g, new RectangleF(350, 58, 98, FootY - 58), none, Color.FromArgb(120, 0, 0, 0), 0);
                Fade(g, new RectangleF(3, 58, 445, 30), Color.Black, none, 90);
                Fade(g, new RectangleF(3, FootY - 40, 445, 41), none, Color.Black, 90);
                using (var b = new LinearGradientBrush(new RectangleF(0, 70, 10, FootY - 86), Color.Black, Color.Black, 90f))
                {
                    b.InterpolationColors = new ColorBlend { Colors = new[] { none, Color.FromArgb(200, 176, 214, 214), none }, Positions = new[] { 0f, 0.4f, 1f } };
                    g.FillRectangle(b, Item.Seam, 72, 1.2f, FootY - 90);
                }
            }
            // the fine double line around every window of the game, and one above the foot
            using (var p = new Pen(Color.FromArgb(150, 176, 190, 178))) g.DrawRectangle(p, 0.5f, 0.5f, W - 1, H - 1);
            using (var p = new Pen(Color.FromArgb(60, 176, 190, 178))) g.DrawRectangle(p, 3.5f, 3.5f, W - 7, H - 7);
            using (var b = new LinearGradientBrush(new RectangleF(-1, 0, W + 2, 10), Color.Black, Color.Black, 0f))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { none, Color.FromArgb(120, Look.BronzeLight), none }, Positions = new[] { 0f, 0.5f, 1f } };
                g.FillRectangle(b, 20, FootY, W - 40, 1);
            }
            if (page == 3 && logo != null)
                using (var round = new GraphicsPath())
                {
                    round.AddEllipse(LogoAt.X + 9, LogoAt.Y + 9, LogoAt.Width - 18, LogoAt.Height - 18);
                    var old = g.Clip; g.SetClip(round, CombineMode.Intersect); g.DrawImage(logo, LogoAt, new RectangleF(0, 0, logo.Width, logo.Height), GraphicsUnit.Pixel); g.Clip = old;
                }
        }

        // sparks rising from the light between the two fairies
        void Sparks(Graphics g)
        {
            double t = test ? 40 : time.Elapsed.TotalSeconds + 40;
            for (int i = 0; i < 34; i++)
            {
                double speed = 0.05 + i * 37 % 17 / 300.0, life = (t * speed + i * 0.618) % 1, side = Math.Sin(i * 12.9898) * 1.4;
                float x = (float)(580 + side * (40 + 150 * life) + 9 * Math.Sin(t * 0.8 + i)), y = (float)(300 + (i % 3 == 0 ? 1 : -1) * (20 + 150 * life)), r = 1.1f + i % 4 * 0.45f;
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
            for (int i = 0; i < corner.Count; i++) corner[i].Draw(g, hover == corner[i] || i == 0 && help);
            Item shown = question != null ? null : hover ?? (keyboard ? focus : null);
            foreach (var i in All()) i.Draw(g, i == shown && !(i is Note));

            // foot: errors first, then help, then news
            var area = new RectangleF(34, 610, 586, 62);
            string h = help ? (shown != null && shown.Help != "" ? shown.Help : S("Hilfe an: Zeige auf eine Einstellung. F1 schaltet sie wieder aus.", "Help is on: point at a setting. F1 turns it off again.")) : null;
            if (statusBad && status != "") Look.Text(g, status, Look.Small, Look.Bad, area, StringAlignment.Near, true);
            else if (h != null) Look.Text(g, h, Look.Small, Look.Gold, area, StringAlignment.Near, true);
            else if (status != "") Look.Text(g, status, Look.Small, Look.Good, area, StringAlignment.Near, true);
            else if (!s.Installed) Look.Text(g, S("Der HD-Patch ist in diesem Ordner nicht installiert. Bitte das Setup ausführen.", "The HD patch is not installed in this folder. Please run the setup."), Look.Small, Look.Bad, area, StringAlignment.Near, true);
            else if (s.Changed) Look.Text(g, S("Geändert. Wird beim Spielstart gespeichert.", "Changed. Will be saved when the game starts."), Look.Small, Look.Dim, area, StringAlignment.Near, true);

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
        static readonly RectangleF SparkArea = new RectangleF(350, 60, 470, 440);
        bool Sparkling { get { return page == 0 && question == null && art["prelude0"] != null; } }
        new void Invalidate() { stale = true; base.Invalidate(); }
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
            Opacity = 0; ShowInTaskbar = false; s.UpdateCheck = false; quiet = true;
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
        bool quiet;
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
