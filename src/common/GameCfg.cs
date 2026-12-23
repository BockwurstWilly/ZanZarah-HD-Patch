// Reads and changes the few settings of ZanZarah's own Configs\game.cfg the launcher offers: detail levels, vertical mouse
// direction and the four walking keys. Everything else, including the stamp at the end, stays byte for byte.
// C# 5, no dependencies. Never write while the game is running: it writes the whole file itself.
using System;
using System.IO;
using System.Text;

namespace ZanZarahHD
{
    public sealed class GameCfg
    {
        // file offsets of the detail block; the block in front of it has a fixed size
        const int Particles_ = 0x25, World_ = 0x2D, Shadows_ = 0x31, Effects_ = 0x35, Extra_ = 0x39, Mark1 = 0x3A;
        const int Bindings = 29, BindingSize = 12;
        static readonly int[] ParticleSteps = { 2, 5, 10, 15, 20 };
        static readonly int[] Wasd = { 0x11, 0x1F, 0x20, 0x1E }, Arrows = { 0xC8, 0xD0, 0xCD, 0xCB };   // forward, back, right, left

        readonly byte[] d;
        readonly int options, bindings;      // offsets of the mouse options and of the first binding

        public GameCfg(byte[] file)
        {
            d = (byte[])file.Clone();
            if (d.Length < Mark1 || BitConverter.ToInt32(d, 0) != 0x24) throw new InvalidDataException("not a game.cfg of ZanZarah 1.010");
            int p = Mark(Mark1, "[ConfigInput]");
            options = Mark(p, "[ConfigInputOptions]");
            bindings = Mark(options + 12, "[ConfigInputBindings]");
            if (bindings + 4 > d.Length || Int(bindings) != Bindings) throw new InvalidDataException("unexpected number of key bindings");
            bindings += 4;
            p = Mark(bindings + Bindings * BindingSize, "[ConfigInputEnd]");      // followed by the stamp: length and text
            if (p + 4 > d.Length || Int(p) < 0 || Int(p) > d.Length - p - 4) throw new InvalidDataException("game.cfg is cut off");
            if (Array.IndexOf(ParticleSteps, Int(Particles_)) < 0 || Bad(World_, 2) || Bad(Shadows_, 3) || Bad(Effects_, 2) || d[Extra_] > 1)
                throw new InvalidDataException("unexpected detail levels");
        }

        public static GameCfg Load(string path) { return new GameCfg(File.ReadAllBytes(path)); }

        // Replaces the file in one step; keeps the first version as backup if a path is given.
        public void Save(string path, string backup)
        {
            if (backup != null && !File.Exists(backup)) File.Copy(path, backup);
            string tmp = path + ".new";
            File.WriteAllBytes(tmp, d);
            File.Replace(tmp, path, null);
        }

        public byte[] ToArray() { return (byte[])d.Clone(); }

        // True until the game has been started once (it then stores its bindings). The patch sets its defaults on that start.
        public bool Fresh
        {
            get { for (int i = 0; i < Bindings * BindingSize; i++) if (d[bindings + i] != 0xFF) return false; return true; }
        }

        // Levels as in the options menu, counted from 0.
        public int Particles { get { return Array.IndexOf(ParticleSteps, Int(Particles_)); } set { Put(Particles_, ParticleSteps[Check(value, 4)]); } }
        public int World { get { return Int(World_); } set { Put(World_, Check(value, 2)); } }
        public int Shadows { get { return Int(Shadows_); } set { Put(Shadows_, Check(value, 3)); } }
        public int Effects { get { return Int(Effects_); } set { Put(Effects_, Check(value, 2)); } }
        public bool ExtraGeometry { get { return d[Extra_] != 0; } set { d[Extra_] = (byte)(value ? 1 : 0); } }

        public bool MaxDetails { get { return Particles == 4 && World == 2 && Shadows == 3 && Effects == 2 && ExtraGeometry; } }
        public void SetMaxDetails() { Particles = 4; World = 2; Shadows = 3; Effects = 2; ExtraGeometry = true; }

        // True: mouse up looks up. The game shows this as a ticked "Maus umkehren" (its label is the wrong way round).
        public bool MouseUpLooksUp
        {
            get { return BitConverter.ToSingle(d, options + 8) < 0; }
            set { BitConverter.GetBytes(value ? -1f : 1f).CopyTo(d, options + 8); }
        }

        public bool WalksWithWasd { get { return Walks(Wasd); } }
        public bool WalksWithArrows { get { return Walks(Arrows); } }

        // Switches between the arrow keys and WASD. False, and nothing changed, if the player uses other keys or needs one of the four elsewhere.
        public bool SetWasd() { return Switch(Arrows, Wasd); }
        public bool SetArrows() { return Switch(Wasd, Arrows); }

        bool Switch(int[] from, int[] to)
        {
            if (Walks(to)) return true;
            if (!Walks(from)) return false;
            for (int n = 4; n < Bindings; n++) foreach (int k in to) if (IsKey(n, k)) return false;
            for (int n = 0; n < 4; n++) Put(bindings + n * BindingSize + 8, to[n]);
            return true;
        }

        bool Walks(int[] keys) { for (int n = 0; n < 4; n++) if (!IsKey(n, keys[n])) return false; return true; }
        // a binding is device (0 keyboard, 1 mouse), type (0 button), code (DirectInput)
        bool IsKey(int n, int code) { int p = bindings + n * BindingSize; return Int(p) == 0 && Int(p + 4) == 0 && Int(p + 8) == code; }
        int Int(int p) { return BitConverter.ToInt32(d, p); }
        void Put(int p, int v) { BitConverter.GetBytes(v).CopyTo(d, p); }
        bool Bad(int p, int max) { return Int(p) < 0 || Int(p) > max; }
        static int Check(int v, int max) { if (v < 0 || v > max) throw new ArgumentOutOfRangeException("value"); return v; }

        int Mark(int p, string text)
        {
            if (p + 4 + text.Length > d.Length || Int(p) != text.Length || Encoding.ASCII.GetString(d, p + 4, text.Length) != text)
                throw new InvalidDataException(text + " not found");
            return p + 4 + text.Length;
        }
    }
}
