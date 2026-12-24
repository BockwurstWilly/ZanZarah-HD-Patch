// The launcher window with its four pages: artwork on the left out of the installed game, settings on the right along a thin line of light, status and play button at the bottom.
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
    sealed class LauncherForm : Surface
    {
        readonly Settings s; readonly Bitmap logo;
        UpdateInfo update; string updateText; bool updateBusy;

        public LauncherForm(Settings settings, bool test) : base(test, "ZanZarah HD")
        {
            s = settings;
            art = new Art(s.Game, "prelude0", "mno000t", "mno001t", "mnu001t");
            try { using (var r = typeof(LauncherForm).Assembly.GetManifestResourceStream("labs.png")) logo = new Bitmap(r); } catch (Exception) { }
            Build();
        }

        protected override void OnLoad(EventArgs e) { base.OnLoad(e); if (s.UpdateCheck && !quiet) LookForUpdate(false); }
        protected override bool Keys2(Keys k) { if (k != (Keys.S | Keys.Control)) return false; Save(true); return true; }

        protected override void Hint(Graphics g, RectangleF r)
        {
            if (!s.Installed) Look.Text(g, S("Der HD-Patch ist in diesem Ordner nicht installiert. Bitte das Setup ausführen.", "The HD patch is not installed in this folder. Please run the setup."), Look.Small, Look.Bad, r, StringAlignment.Near, true);
            else if (s.Changed) Look.Text(g, S("Geändert. Wird beim Spielstart gespeichert.", "Changed. Will be saved when the game starts."), Look.Small, Look.Dim, r, StringAlignment.Near, true);
        }

        // ---- pages -----------------------------------------------------------------------------------------------

        void Build()
        {
            int keep = focus == null ? -1 : All().IndexOf(focus);
            pages.Clear(); tabs.Clear(); foot.Clear();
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
            WindowButtons(true);
            hover = held = null;
            var all = All(); focus = keep >= 0 && keep < all.Count ? all[keep] : null;
        }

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


        // ---- actions ---------------------------------------------------------------------------------------------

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
            // Proton does not always pass the call on to Steam, so the window stays open and says what to do
            if (Wine.Here) { Say(S("Startet nichts? Dann ZanZarah in Steam starten.", "Nothing happens? Then start ZanZarah in Steam."), false); return; }
            closing = true;
            var t = new System.Windows.Forms.Timer { Interval = 2500 }; t.Tick += delegate { t.Stop(); Close(); }; t.Start();
        }

        void Open(string target) { if (test) return; try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception e) { Say(e.Message, true); } }

        void Remove()
        {
            if (s.Running) { Say(S("Bitte erst ZanZarah beenden.", "Please quit ZanZarah first."), true); return; }
            if (test) return;
            try { Process.Start(new ProcessStartInfo(Updater.SetupCopy(s), "/uninstall /dir=\"" + s.Game + "\"") { UseShellExecute = false }); closing = true; Close(); } catch (Exception e) { Say(e.Message, true); }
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

        // ---- pictures behind the pages ----

        static readonly RectangleF LogoAt = new RectangleF(560, 456, 104, 104);

        protected override void DrawGround(Graphics g)
        {
            var none = Color.FromArgb(0, 0, 0, 0);
            g.Clear(Color.Black);
            if (page == 0)
            {
                if (art["prelude0"] == null) Plain(g);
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
            Edges(g);
            if (page == 3 && logo != null)
                using (var round = new GraphicsPath())
                {
                    round.AddEllipse(LogoAt.X + 9, LogoAt.Y + 9, LogoAt.Width - 18, LogoAt.Height - 18);
                    var old = g.Clip; g.SetClip(round, CombineMode.Intersect); g.DrawImage(logo, LogoAt, new RectangleF(0, 0, logo.Width, logo.Height), GraphicsUnit.Pixel); g.Clip = old;
                }
        }
    }
}
