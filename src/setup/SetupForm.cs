// The setup window, in the look of the launcher: title picture of the installed game, three settings, one button.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace ZanZarahHD
{
    // label above, text in a box, a click opens something
    sealed class Field : Item
    {
        public Func<string> Text; public Action Click;
        public override void Draw(Graphics g, bool lit)
        {
            Look.Text(g, Label, Look.Label, Look.Gold, new RectangleF(Area.X, Area.Y, Area.Width, 22), StringAlignment.Center);
            var f = new RectangleF(Area.X, Area.Y + 26, Area.Width, 32); Look.Box(g, f, lit, Enabled);
            Look.Text(g, Text(), Look.Small, Enabled ? Look.Gold : Look.Dim, new RectangleF(f.X + 14, f.Y, f.Width - 54, f.Height + 1), StringAlignment.Near);
            Look.Text(g, "…", Look.Label, Enabled ? Look.BronzeLight : Look.Bronze, new RectangleF(f.Right - 36, f.Y - 3, 24, f.Height), StringAlignment.Far);
        }
        public override bool Do(Act a) { if (a != Act.Enter) return false; Click(); return true; }
        public override void Down(PointF p) { if (p.Y > Area.Y + 24) Click(); }
    }

    sealed class SetupForm : Surface
    {
        enum State { Ready, Working, Done, Removed, Failed }
        State state; string game, version, message = "", step = ""; Found found; int percent;
        public bool OnDesktop = true, InMenu = true;

        public SetupForm(string dir, bool test) : base(test, "ZanZarah HD Setup") { Choose(dir); }

        void Choose(string dir)
        {
            // the player may have picked the folder inside the game folder
            if (dir != null && !Settings.IsGame(dir) && Settings.IsGame(Path.GetDirectoryName(dir))) dir = Path.GetDirectoryName(dir);
            game = dir; found = Installer.Look(dir); version = Installer.Installed(dir);
            if (version != null) { OnDesktop = Links.Has(Links.Desktop, dir); InMenu = Links.Has(Links.Menu, dir); }
            art = new Art(dir ?? "", "frm000");
            Reground(); Build();
        }

        void To(State s, string text) { state = s; message = text; focus = null; Build(); Invalidate(); }

        void Build()
        {
            pages.Clear(); foot.Clear(); pages.Add(new System.Collections.Generic.List<Item>()); WindowButtons(false); hover = held = null;
            var l = pages[0]; Func<bool> ready = () => state == State.Ready;
            if (state == State.Ready || state == State.Working)
            {
                l.Add(new Field { Area = new RectangleF(55, 480, 450, 60), Label = S("Spielordner", "Game folder"), Text = () => game == null ? S("Bitte auswählen …", "Please choose …") : Shorten(game, 52), Click = Browse, Can = ready });
                l.Add(YesNo(new RectangleF(545, 480, 200, 60), S("Symbol auf dem Desktop", "Desktop icon"), () => OnDesktop, v => OnDesktop = v));
                l.Add(YesNo(new RectangleF(785, 480, 200, 60), S("Eintrag im Startmenü", "Start menu entry"), () => InMenu, v => InMenu = v));
                if (version != null) foot.Add(new Button { Area = new RectangleF(632, 628, 146, 34), Text = () => S("Entfernen …", "Remove …"), Click = AskRemove, Can = ready });
                foot.Add(new Button { Area = new RectangleF(802, 622, 204, 44), Main = true, Can = () => state == State.Ready && found == Found.Game, Click = Start,
                    Text = () => state == State.Working ? percent + " %" : version == null ? S("Installieren", "Install") : S("Aktualisieren", "Update") });
            }
            else
            {
                string head = state == State.Done ? S("Der HD-Patch ist installiert.", "The HD patch is installed.") : state == State.Removed ? S("Der HD-Patch ist entfernt.", "The HD patch is removed.") : S("Das hat nicht geklappt.", "That did not work.");
                l.Add(new Note { Area = new RectangleF(120, 470, 800, 34), Font = Look.Big, Color = state == State.Failed ? Look.Bad : Look.Gold, Side = StringAlignment.Center, Text = () => head });
                l.Add(new Note { Area = new RectangleF(120, 506, 800, 64), Font = Look.Value, Side = StringAlignment.Center, Wrap = true, Text = () => message });
                if (state == State.Done) foot.Add(new Button { Area = new RectangleF(632, 628, 146, 34), Text = () => S("Schließen", "Close"), Click = Close });
                foot.Add(new Button { Area = new RectangleF(802, 622, 204, 44), Main = true, Text = () => state == State.Done ? S("Launcher öffnen", "Open launcher") : state == State.Failed ? S("Zurück", "Back") : S("Schließen", "Close"),
                    Click = () => { if (state == State.Done) { OpenLauncher(); Close(); } else if (state == State.Failed) { state = State.Ready; Choose(game); } else Close(); } });
            }
        }

        Choice YesNo(RectangleF r, string label, Func<bool> get, Action<bool> set)
        {
            return new Choice { Area = r, Stacked = true, Label = label, Count = () => 2, Get = () => get() ? 0 : 1, Set = i => set(i == 0), Text = () => get() ? S("Ja", "Yes") : S("Nein", "No"), Can = () => state == State.Ready };
        }

        void Browse()
        {
            if (test) return;
            using (var d = new FolderBrowserDialog { Description = S("Ordner von ZanZarah auswählen", "Choose the ZanZarah folder"), ShowNewFolderButton = false, SelectedPath = game ?? "" })
                if (d.ShowDialog(this) == DialogResult.OK) Choose(d.SelectedPath);
        }

        void OpenLauncher() { try { Process.Start(new ProcessStartInfo(Path.Combine(game, Installer.Launcher)) { UseShellExecute = false, WorkingDirectory = game }); } catch (Exception) { } }

        // ---- work ----

        public void Start() { if (found == Found.Game && state == State.Ready) Work(true); }

        public void AskRemove()
        {
            if (version == null) { To(State.Failed, S("Hier ist kein HD-Patch installiert.", "No HD patch is installed here.")); return; }
            Ask(S("HD-Patch entfernen? Spielstände bleiben. Tasten und Optionen sind danach wieder wie vor der Installation.", "Remove the HD patch? Saved games stay. Keys and options will be as they were before the installation."),
                S("Entfernen", "Remove"), delegate { Work(false); }, S("Abbrechen", "Cancel"), null, null, null);
        }

        void Work(bool install)
        {
            if (test) return;
            if (!Installer.CanWrite(game))
            {
                if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) { To(State.Failed, S("In diesen Ordner darf nicht geschrieben werden.", "This folder cannot be written to.")); return; }
                Ask(S("Für diesen Ordner braucht das Setup die Rechte eines Administrators.", "This folder needs administrator rights."), S("Fortfahren", "Continue"), delegate
                {
                    string a = (install ? "/install" : "/uninstall") + " /dir=\"" + game + "\" /lang=" + (T.German ? "de" : "en") + (OnDesktop ? "" : " /nodesktop") + (InMenu ? "" : " /nostartmenu");
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, a) { UseShellExecute = true, Verb = "runas" }); closing = true; Close(); }
                    catch (Win32Exception) { }          // the player said no
                }, S("Abbrechen", "Cancel"), null, null, null);
                return;
            }
            state = State.Working; percent = 0; step = ""; focus = null; Invalidate();
            var t = new Thread(delegate()
            {
                string error = null;
                try
                {
                    var i = new Installer(game, (s, p) => Later(delegate { step = s; percent = p; Invalidate(); }));
                    if (install) i.Install(OnDesktop, InMenu); else i.Remove(false);
                }
                catch (Exception e) { error = e.Message; }
                Later(delegate
                {
                    if (error != null) To(State.Failed, error);
                    else if (install) To(State.Done, Wine.Here ? S("Unter Linux ZanZarah danach wie gewohnt über Steam starten. Der Launcher ist für die Einstellungen da.", "On Linux, start ZanZarah in Steam as usual. The launcher is there for the settings.") : S("Alles ist schon passend eingestellt. Viel Spaß in Zanzarah!", "Everything is set up already. Have fun in Zanzarah!"));
                    else To(State.Removed, S("Das Spiel ist wieder wie vorher.", "The game is as it was before."));
                });
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);            // shortcuts
            t.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e) { if (state == State.Working && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; base.OnFormClosing(e); }

        // ---- picture ----

        protected override bool Sparkling { get { return question == null && art["frm000"] != null; } }
        protected override PointF SparkFrom { get { return new PointF(487, 238); } }
        protected override RectangleF SparkArea { get { return new RectangleF(255, 60, 470, 380); } }

        protected override void DrawGround(Graphics g)
        {
            g.Clear(Color.Black);
            if (art["frm000"] == null) Plain(g); else Picture(g, "frm000", new RectangleF(0, 190, 1024, 392), new RectangleF(0, 50, W, 398));
            Fade(g, new RectangleF(4, 428, W - 8, 22), Color.FromArgb(0, 0, 0, 0), Color.Black, 90);
            Edges(g);
        }

        protected override void Hint(Graphics g, RectangleF r)
        {
            if (state == State.Working)
            {
                using (var b = new SolidBrush(Look.Teal)) g.FillRectangle(b, 20, FootY - 1, (W - 40) * percent / 100f, 3);
                Look.Text(g, step, Look.Small, Look.Gold, r, StringAlignment.Near, true);
            }
            if (state != State.Ready) return;
            string t; bool bad = found != Found.Game;
            if (game == null) t = S("ZanZarah wurde nicht gefunden. Bitte wähle den Spielordner aus.", "ZanZarah was not found. Please choose the game folder.");
            else if (found == Found.Nothing) t = S("In diesem Ordner liegt kein ZanZarah.", "ZanZarah is not in this folder.");
            else if (found == Found.OtherVersion) t = S("Diese Fassung wird nicht unterstützt. Der HD-Patch ist für die Steam-Fassung 1.010.", "This version is not supported. The HD patch is made for the Steam version 1.010.");
            else if (version == null) t = S("ZanZarah gefunden. HD-Patch ", "ZanZarah found. HD patch ") + Program.Version + S(" wird installiert.", " will be installed.");
            else t = version == Program.Version ? S("HD-Patch " + version + " ist schon installiert und wird erneuert. Deine Einstellungen bleiben.", "HD patch " + version + " is already installed and will be renewed. Your settings stay.")
                : S("HD-Patch " + version + " wird auf " + Program.Version + " aktualisiert. Deine Einstellungen bleiben.", "HD patch " + version + " will be updated to " + Program.Version + ". Your settings stay.");
            Look.Text(g, t, Look.Small, bad ? Look.Bad : Look.Good, r, StringAlignment.Near, true);
        }

        public void Snapshots(string folder, float factor)
        {
            Action<string> shot = n => { Snapshot(Path.Combine(folder, n), factor, false, "F1"); };
            shot("ready"); step = S("Dateien werden kopiert …", "Copying files …"); percent = 42; state = State.Working; shot("working");
            To(State.Done, S("Alles ist schon passend eingestellt. Viel Spaß in Zanzarah!", "Everything is set up already. Have fun in Zanzarah!")); shot("done");
            To(State.Removed, S("Das Spiel ist wieder wie vorher.", "The game is as it was before.")); shot("removed");
            To(State.Failed, S("ZanZarah läuft noch. Bitte beende zuerst das Spiel.", "ZanZarah is still running. Please quit the game first.")); shot("failed");
            state = State.Ready; version = version ?? "0.5.0"; Build(); shot("update"); AskRemove(); shot("ask");
        }
    }
}
