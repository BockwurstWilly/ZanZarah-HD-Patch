// Artwork of the installed game, read at run time from Resources\DATA_0.PAK. Nothing of it is part of this program.
// Any problem with the archive only means a launcher without pictures.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace ZanZarahHD
{
    sealed class Art
    {
        readonly Dictionary<string, Bitmap> pictures = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        public Bitmap this[string name] { get { Bitmap b; return pictures.TryGetValue(name, out b) ? b : null; } }

        public Art(string game, params string[] names)
        {
            try
            {
                using (var f = File.OpenRead(Path.Combine(game, @"Resources\DATA_0.PAK")))
                using (var r = new BinaryReader(f, Encoding.GetEncoding(28591)))
                {
                    // u32 0, u32 count, then per file: name length, name, offset, size; offsets count from the end of this table
                    r.ReadUInt32();
                    uint count = r.ReadUInt32();
                    if (count > 200000) return;
                    var found = new Dictionary<string, long[]>();
                    for (uint i = 0; i < count; i++)
                    {
                        int length = r.ReadInt32();
                        if (length < 0 || length > 1000) return;
                        string file = new string(r.ReadChars(length));
                        long offset = r.ReadUInt32(), size = r.ReadUInt32();
                        string name = file.Substring(file.LastIndexOf('\\') + 1);
                        foreach (var n in names)
                            if (string.Equals(name, n + ".bmp", StringComparison.OrdinalIgnoreCase)) found[n] = new[] { offset, size };
                    }
                    long start = f.Position;
                    foreach (var e in found) Load(f, r, e.Key, start + e.Value[0], e.Value[1]);
                }
            }
            catch (Exception) { }
        }

        // the data sits between two marks of four bytes
        void Load(Stream f, BinaryReader r, string name, long at, long size)
        {
            if (size < 60 || size > 20000000 || at + size > f.Length) return;
            f.Position = at + 4;
            try
            {
                using (var m = new MemoryStream(r.ReadBytes((int)size - 8)))
                using (var b = new Bitmap(m))
                {
                    var copy = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppPArgb);
                    copy.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(copy)) g.DrawImage(b, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
                    pictures[name] = copy;
                }
            }
            catch (Exception) { }
        }
    }
}
