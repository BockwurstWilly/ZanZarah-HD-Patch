"""Lists or extracts files of the game archive Resources\\DATA_0.PAK (read only).

  python -I tools/pak.py <DATA_0.PAK> list [text]
  python -I tools/pak.py <DATA_0.PAK> get <text> <target folder>

Format, little endian: u32 0, u32 count, then per file u32 name length, name (latin-1), u32 offset, u32 size.
Offsets count from the end of this table. Nothing is compressed. The stored size includes a u32 mark 0x101 before and a
u32 mark 0x202 after the data; both are cut off here.
"""
import os, struct, sys


def table(f):
    f.seek(0)
    _, n = struct.unpack("<2I", f.read(8))
    files = []
    for _ in range(n):
        name = f.read(struct.unpack("<I", f.read(4))[0]).decode("latin-1")
        files.append((name,) + struct.unpack("<2I", f.read(8)))
    return files, f.tell()


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    text = sys.argv[3].lower() if len(sys.argv) > 3 else ""
    with open(sys.argv[1], "rb") as f:
        files, base = table(f)
        for name, off, size in files:
            if text not in name.lower():
                continue
            if sys.argv[2] == "list":
                print(size, name)
            else:
                f.seek(base + off)
                data = f.read(size)
                if data[:4] != b"\1\1\0\0" or data[-4:] != b"\2\2\0\0":
                    sys.exit("unexpected format: " + name)
                data = data[4:-4]
                os.makedirs(sys.argv[4], exist_ok=True)
                print(len(data), name)
                open(os.path.join(sys.argv[4], os.path.basename(name.replace("\\", "/")).lower()), "wb").write(data)
