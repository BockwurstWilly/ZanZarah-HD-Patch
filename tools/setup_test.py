# Setup test on a throw-away copy of the game: install, update, remove, refusals; compares every file with the state before.
# Shortcuts go to a test folder (ZANZARAHHD_LINKS). Usage: python tools/setup_test.py [ABCDEFGLW]
# F and G use the real windows on a separate, invisible desktop: neither screen nor mouse nor keyboard is touched.
import hashlib, json, os, shutil, subprocess, sys, time, winreg
P = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(P, "reference", "Steam_original"); FULL = os.path.join(P, "testgame")
G = os.path.join(P, "out", "Prüf Spiel"); L = os.path.join(P, "out", "links"); SETUP = os.path.join(P, "out", "setup", "ZanZarahHD_Setup.exe")
TMP = os.environ["TEMP"]; os.environ["ZANZARAHHD_LINKS"] = L; OWN = os.path.join(G, "System", "ZanZarahHD")
KEY = r"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZanZarahHD_Test"
bad = 0
def ok(what, cond, extra=""):
    global bad
    bad += not cond; print(("ok    " if cond else "FAIL  ") + what, extra if not cond else "", flush=True)
def j(*a): return os.path.join(G, *a)
def state():
    r = {}
    for d, ds, fs in os.walk(G):
        r[os.path.relpath(d, G) + "\\"] = ""
        for f in fs:
            p = os.path.join(d, f)
            r[os.path.relpath(p, G)] = str(os.path.getsize(p)) if os.path.getsize(p) > 5e7 else hashlib.md5(open(p, "rb").read()).hexdigest()
    return r
def diff(a, b): return sorted(k for k in set(a) | set(b) if a.get(k) != b.get(k))
def run(*a, exe=None): return subprocess.run([exe or SETUP, *a], timeout=90).returncode
def log(): return open(os.path.join(TMP, "ZanZarahHD_Setup.log"), encoding="utf-8-sig").read()
def key():
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY) as k: return {n: v for n, v, _ in (winreg.EnumValue(k, i) for i in range(winreg.QueryInfoKey(k)[1]))}
    except OSError: return None
def links(): return sorted(os.path.relpath(os.path.join(d, f), L) for d, _, fs in os.walk(L) for f in fs)
def ini(): return open(j("System", "ZanZarahHD.ini"), encoding="cp1252").read()
def fresh():
    for x in (G, L): shutil.rmtree(x, ignore_errors=True)
    os.makedirs(j("Resources")); os.makedirs(L)
    for d in ("System", "Configs", "Save", "Handbuch"):
        if os.path.isdir(os.path.join(SRC, d)): shutil.copytree(os.path.join(SRC, d), j(d))
    os.makedirs(j("Save"), exist_ok=True)
    os.link(os.path.join(FULL, "Resources", "DATA_0.PAK"), j("Resources", "DATA_0.PAK"))
    open(j("LiesMich.txt"), "w").write("x")
IN = ("/install", "/silent", "/lang=de", "/dir=" + G); OUT = ("/uninstall", "/silent", "/dir=" + G)

assert key() is None, "left over from an interrupted test"
rel = os.path.join(P, "out", "release.json"); url = lambda p: "file:///" + p.replace("\\", "/").replace(" ", "%20")
json.dump({"tag_name": "v9.9.9", "draft": False, "prerelease": False, "html_url": "x", "body": "", "assets": [{"name": "ZanZarahHD_Setup.exe", "browser_download_url": url(SETUP)}, {"name": "ZanZarahHD_Setup.exe.sha256", "browser_download_url": url(SETUP + ".sha256")}]}, open(rel, "w"))
WHICH = (sys.argv[1] if len(sys.argv) > 1 else "ABCDEFGLW").upper(); T0 = time.time()
fresh(); s0 = state(); print(len(s0), "entries in the copy")

if "A" in WHICH:
    print("A  fresh install, remove")
    ok("install exit 0", run(*IN) == 0, log())
    new = diff(s0, state()); print("     added:", len(new)); ok("only additions", all(k not in s0 for k in new), [k for k in new if k in s0])
    ok("shortcuts", links() == [r"desktop\ZanZarah HD.lnk", r"menu\ZanZarah HD.lnk"], links())
    k = key(); ok("Apps entry", k and k["InstallLocation"] == G and k["DisplayVersion"].count(".") == 2, k)
    ok("language stored", "Language=de" in ini()); ok("setup kept", open(SETUP, "rb").read() == open(os.path.join(OWN, "ZanZarahHD_Setup.exe"), "rb").read())
    ok("remove exit 0", run(*OUT) == 0, log()); ok("byte-identical", not diff(s0, state()), diff(s0, state())); ok("no shortcuts, no entry", not links() and key() is None)

if "B" in WHICH:
    print("B  files of the same name were there before")
    open(j("System", "version.dll"), "wb").write(b"other mod"); open(j("ZanZarahHD.exe"), "wb").write(b"something else"); s1 = state()
    ok("install", run(*IN) == 0, log()); ok("replaced", os.path.getsize(j("System", "version.dll")) > 1000)
    ok("again", run(*IN) == 0, log()); ok("remove", run(*OUT) == 0, log()); ok("byte-identical", not diff(s1, state()), diff(s1, state()))
    os.remove(j("System", "version.dll")); os.remove(j("ZanZarahHD.exe"))

if "C" in WHICH:
    print("C  played, update through the launcher")
    ok("install", run(*IN) == 0, log())
    t = ini().replace("UISize=100", "UISize=75").replace("ClearPicture=1\n", "").replace("ClearPicture=1", "").replace("Output=Headphones", "Output=Speakers"); open(j("System", "ZanZarahHD.ini"), "w", encoding="cp1252", newline="").write(t)
    c = bytearray(open(j("Configs", "game.cfg"), "rb").read()); c[0x25] = 20; open(j("Configs", "game.cfg"), "wb").write(c)
    open(j("Save", "_0099.dat"), "wb").write(b"my game"); open(j("System", "ZanZarahHD.log"), "w").write("log")
    open(j("System", "old_part.dll"), "w").write("old"); open(os.path.join(OWN, "files.txt"), "a").write("System\\old_part.dll\n..\\outside.txt\nC:\\Windows\\win.ini\n")
    out = os.path.join(P, "out", "outside.txt"); open(out, "w").write("keep")
    os.remove(os.path.join(L, "desktop", "ZanZarah HD.lnk"))
    ok("update without restart", run(*IN, "/nodesktop") == 0, log())
    t = ini(); ok("settings kept", "UISize=75" in t and "Output=Speakers" in t, t); ok("missing entry added", "ClearPicture=1" in t, t)
    ok("game.cfg of the player kept", open(j("Configs", "game.cfg"), "rb").read() == bytes(c)); ok("old file gone", not os.path.exists(j("System", "old_part.dll")))
    ok("deleted shortcut stays away", links() == [r"menu\ZanZarah HD.lnk"], links())
    s2 = state()
    ok("remove from the kept setup", run("/uninstall", "/silent", exe=os.path.join(OWN, "ZanZarahHD_Setup.exe")) == 0)
    for _ in range(60):
        time.sleep(0.5)
        if not os.path.exists(OWN) and not [f for f in os.listdir(TMP) if f.startswith("ZanZarahHD_Remove")]: break
    ok("only the saved game is new", diff(s0, state()) == ["Save\\_0099.dat"], diff(s0, state())); ok("nothing outside touched", os.path.exists(out) and os.path.exists(r"C:\Windows\win.ini"))
    ok("temporary copy gone", not [f for f in os.listdir(TMP) if f.startswith("ZanZarahHD_Remove")]); os.remove(j("Save", "_0099.dat")); os.remove(out)

if "D" in WHICH:
    print("D  refusals")
    run(*IN); keep = open(j("ZanZarahHD.exe"), "rb").read(); os.replace(j("ZanZarahHD.exe"), j("x.tmp")); shutil.copy(r"C:\Windows\System32\PING.EXE", j("ZanZarahHD.exe"))
    p = subprocess.Popen([j("ZanZarahHD.exe"), "-n", "300", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=0x08000000); time.sleep(1); a = state()
    t0 = time.time(); r = run(*IN); ok("launcher running: refused after 8 s", r == 1 and time.time() - t0 > 7 and "Launcher" in log(), log()); r = run(*OUT); ok("remove refused too", r == 1); ok("nothing changed", not diff(a, state()), diff(a, state()))
    p.kill(); p.wait(); time.sleep(.5); os.remove(j("ZanZarahHD.exe")); os.replace(j("x.tmp"), j("ZanZarahHD.exe"))
    os.replace(j("System", "zanthp.exe"), j("x.tmp")); shutil.copy(r"C:\Windows\System32\PING.EXE", j("System", "zanthp.exe"))
    p = subprocess.Popen([j("System", "zanthp.exe"), "-n", "300", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=0x08000000); time.sleep(1); a = state()
    ok("game running: remove refused", run(*OUT) == 1 and not diff(a, state()), log())
    p.kill(); p.wait(); time.sleep(.5); ok("other version of the game refused", run(*IN) == 1 and "1.010" in log() and not diff(a, state()), log())
    os.remove(j("System", "zanthp.exe")); ok("no game refused", run(*IN) == 1, log()); os.replace(j("x.tmp"), j("System", "zanthp.exe"))
    ok("remove", run(*OUT) == 0, log()); ok("byte-identical", not diff(s0, state()), diff(s0, state())); ok("remove twice: refused", run(*OUT) == 1 and not diff(s0, state()))

if "E" in WHICH:
    print("E  interrupted installation")
    os.makedirs(j("System", "version.dll")); r = run(*IN); ok("fails", r == 1, log()); os.rmdir(j("System", "version.dll"))
    ok("can be removed", run(*OUT) == 0, log()); ok("byte-identical", not diff(s0, state()), diff(s0, state()))

if "W" in WHICH:
    print("W  Wine: load order for the game only")
    WK = r"Software\Wine_ZanZarahHD_Test"; WD = WK + r"\AppDefaults\zanthp.exe\DllOverrides"
    def over():
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, WD) as k: return {n: v for n, v, _ in (winreg.EnumValue(k, i) for i in range(winreg.QueryInfoKey(k)[1]))}
        except OSError: return None
    def drop(p):
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, p, 0, winreg.KEY_ALL_ACCESS) as k: subs = [winreg.EnumKey(k, i) for i in range(winreg.QueryInfoKey(k)[0])]
        except OSError: return
        for x in subs: drop(p + "\\" + x)
        winreg.DeleteKey(winreg.HKEY_CURRENT_USER, p)
    both = {"version": "native,builtin", "dsound": "native,builtin"}; drop(WK)
    ok("install on Windows", run(*IN) == 0, log()); ok("nothing written on Windows", over() is None, over()); os.environ["ZANZARAHHD_WINE"] = "1"
    ok("update on Wine", run(*IN) == 0, log()); ok("both entries", over() == both, over()); ok("again", run(*IN) == 0 and over() == both, over())
    ok("remove", run(*OUT) == 0, log()); ok("entries gone", over() is None and key() is None, over()); ok("byte-identical", not diff(s0, state()), diff(s0, state()))
    with winreg.CreateKey(winreg.HKEY_CURRENT_USER, WD) as k: winreg.SetValueEx(k, "version", 0, winreg.REG_SZ, "native"); winreg.SetValueEx(k, "ddraw", 0, winreg.REG_SZ, "native,builtin")
    ok("install with entries of the player", run(*IN) == 0, log()); ok("left alone", over() == {"version": "native", "ddraw": "native,builtin", "dsound": "native,builtin"}, over())
    ok("remove", run(*OUT) == 0, log()); ok("the player's entries stay", over() == {"version": "native", "ddraw": "native,builtin"}, over())
    os.environ.pop("ZANZARAHHD_WINE"); drop(WK)

if "L" in WHICH:
    print("L  ZIP for Linux: unpack, remove by hand, change to the setup")
    import zipfile
    z = zipfile.ZipFile(os.path.join(P, "out", "setup", "ZanZarahHD_Linux.zip")); names = [n.replace("/", "\\") for n in z.namelist()]
    ok("nothing of the game in it", all(n not in s0 for n in names) and "\\" not in "".join(z.namelist()) and any(k == "System\\" for k in s0), names); z.extractall(G); a = state()
    ok("only additions", all(k not in s0 for k in diff(s0, a)), diff(s0, a))
    ok("install over it", run(*IN) == 0, log()); b = state(); same = [n for n in names if not n.endswith(("ZanZarahHD.ini", "Readme.txt"))]
    ok("same files as in the setup", all(a[n] == b[n] for n in same), diff(a, b)); ok("explained settings survive", "Größe der Menüs" in open(j("System", "ZanZarahHD.ini"), encoding="utf-8").read())
    ok("remove", run(*OUT) == 0, log()); ok("only the instructions are left", diff(s0, state()) == ["ZanZarahHD_Linux.txt"], diff(s0, state())); os.remove(j("ZanZarahHD_Linux.txt"))
    z.extractall(G)
    for f in ("version.dll", "ZanZarahHD.ini"): os.remove(j("System", f))
    shutil.rmtree(OWN); os.remove(j("ZanZarahHD_Linux.txt")); ok("removed by hand: byte-identical", not diff(s0, state()), diff(s0, state()))

if "F" in WHICH or "G" in WHICH:
    import ctypes, threading
    from ctypes import wintypes as w
    from PIL import Image
    U = ctypes.WinDLL("user32", use_last_error=True); K = ctypes.WinDLL("kernel32", use_last_error=True); GD = ctypes.WinDLL("gdi32")
    for f, res, args in ((U.CreateDesktopW, w.HANDLE, [w.LPCWSTR, w.LPVOID, w.LPVOID, w.DWORD, w.DWORD, w.LPVOID]), (U.SetThreadDesktop, w.BOOL, [w.HANDLE]), (U.PostMessageW, w.BOOL, [w.HWND, w.UINT, w.WPARAM, w.LPARAM]),
                         (U.GetDC, w.HDC, [w.HWND]), (GD.CreateCompatibleDC, w.HDC, [w.HDC]), (GD.CreateCompatibleBitmap, w.HBITMAP, [w.HDC, ctypes.c_int, ctypes.c_int]), (GD.SelectObject, w.HGDIOBJ, [w.HDC, w.HGDIOBJ]),
                         (U.PrintWindow, w.BOOL, [w.HWND, w.HDC, w.UINT]), (GD.GetDIBits, ctypes.c_int, [w.HDC, w.HBITMAP, w.UINT, w.UINT, w.LPVOID, w.LPVOID, w.UINT]), (GD.DeleteObject, w.BOOL, [w.HGDIOBJ]), (GD.DeleteDC, w.BOOL, [w.HDC]), (U.ReleaseDC, ctypes.c_int, [w.HWND, w.HDC])): f.restype = res; f.argtypes = args
    U.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4)); NAME = "zzhd_test"
    desk = U.CreateDesktopW(NAME, None, None, 0, 0x10000000, None); assert desk, ctypes.get_last_error()
    class SI(ctypes.Structure): _fields_ = [("cb", w.DWORD), ("r", w.LPWSTR), ("desk", w.LPWSTR), ("title", w.LPWSTR)] + [(n, w.DWORD) for n in "x y xs ys xc yc fill flags".split()] + [("show", w.WORD), ("r2", w.WORD), ("r3", w.LPVOID), ("i", w.HANDLE), ("o", w.HANDLE), ("e", w.HANDLE)]
    class PI(ctypes.Structure): _fields_ = [("hp", w.HANDLE), ("ht", w.HANDLE), ("pid", w.DWORD), ("tid", w.DWORD)]
    mine = []
    def start(exe, *a):
        si = SI(); si.cb = ctypes.sizeof(si); si.desk = NAME; pi = PI(); cmd = ctypes.create_unicode_buffer(subprocess.list2cmdline([exe, *a]))
        assert K.CreateProcessW(None, cmd, None, None, False, 0, None, G, ctypes.byref(si), ctypes.byref(pi)), ctypes.get_last_error()
        mine.append(pi.pid); return pi.pid
    CB = ctypes.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
    def windows():
        r = {}
        def cb(h, _):
            if U.IsWindowVisible(h):
                b = ctypes.create_unicode_buffer(200); U.GetWindowTextW(h, b, 200)
                if b.value.startswith("ZanZarah"): p = w.DWORD(); U.GetWindowThreadProcessId(h, ctypes.byref(p)); r[b.value] = (h, p.value)
            return True
        U.EnumDesktopWindows(desk, CB(cb), 0); return r
    def until(f, s=12):
        t = time.time()
        while time.time() - t < s:
            v = f()
            if v: return v
            time.sleep(.2)
    def click(h, x, y):
        r = w.RECT(); U.GetClientRect(h, ctypes.byref(r)); z = r.right / 1040; q = int(x * z) | int(y * z) << 16
        for m, wp in ((0x200, 0), (0x201, 1), (0x202, 0)): U.PostMessageW(h, m, wp, q)
        time.sleep(.6)
    def shot(h, name):
        r = w.RECT(); U.GetClientRect(h, ctypes.byref(r)); d = U.GetDC(None); m = GD.CreateCompatibleDC(d); b = GD.CreateCompatibleBitmap(d, r.right, r.bottom); GD.SelectObject(m, b); U.PrintWindow(h, m, 2)
        hd = (ctypes.c_int32 * 10)(40, r.right, -r.bottom, 1 | 32 << 16); buf = ctypes.create_string_buffer(r.right * r.bottom * 4); GD.GetDIBits(m, b, 0, r.bottom, buf, hd, 0)
        os.makedirs(os.path.join(P, "out", "shots"), exist_ok=True); Image.frombuffer("RGB", (r.right, r.bottom), buf, "raw", "BGRX", 0, 1).resize((1040, 680), Image.LANCZOS).save(os.path.join(P, "out", "shots", name + ".png")); GD.DeleteDC(m); GD.DeleteObject(b); U.ReleaseDC(None, d)
    def work():
        assert U.SetThreadDesktop(desk), ctypes.get_last_error()
        if "F" in WHICH: section_f()
        if "G" in WHICH: section_g()
    def section_f():
        print("F  update started by the launcher, launcher opens again")
        run(*IN); os.environ["ZANZARAHHD_UPDATE_URL"] = url(rel); lf = os.path.join(TMP, "ZanZarahHD_Setup.log"); os.remove(lf)
        start(j("ZanZarahHD.exe"), "/update", "/dir=" + G); w1 = until(lambda: windows().get("ZanZarah HD")); os.environ.pop("ZANZARAHHD_UPDATE_URL")
        ok("setup ran", os.path.exists(lf) and "100 %" in log()); ok("launcher is open again", bool(w1))
        if w1: time.sleep(1.5); shot(w1[0], "f_launcher"); mine.append(w1[1]); U.PostMessageW(w1[0], 0x10, 0, 0); ok("closes", until(lambda: "ZanZarah HD" not in windows()))
        ok("remove", run(*OUT) == 0, log()); ok("byte-identical", not diff(s0, state()), diff(s0, state()))
    def section_g():
        print("G  clicks in the windows")
        start(SETUP, "/dir=" + G, "/lang=de"); h = until(lambda: windows().get("ZanZarah HD Setup"))
        ok("window opens", bool(h)); h = h[0]; time.sleep(.8); shot(h, "g1_ready")
        click(h, 895, 522); shot(h, "g2_no_menu"); click(h, 904, 644); ok("installed", until(key, 15)); time.sleep(1); shot(h, "g3_done")
        ok("menu entry switched off", links() == [r"desktop\ZanZarah HD.lnk"], links())
        click(h, 904, 644); l = until(lambda: windows().get("ZanZarah HD")); ok("launcher opens, setup closes", bool(l) and until(lambda: "ZanZarah HD Setup" not in windows())); l = l[0]; time.sleep(1.5); shot(l, "g4_launcher")
        click(l, 872, 28)
        shot(l, "g5_info"); click(l, 700, 383); h = until(lambda: windows().get("ZanZarah HD Setup")); ok("remove: setup opens, launcher closes", bool(h) and until(lambda: "ZanZarah HD" not in windows())); h = h[0]; time.sleep(1); shot(h, "g6_ask")
        click(h, 610, 394 - 0); time.sleep(.5); ok("cancel removes nothing", key() is not None); shot(h, "g7_cancelled")
        click(h, 705, 645); click(h, 428, 394); ok("removed", until(lambda: key() is None)); time.sleep(1); shot(h, "g8_removed"); click(h, 904, 644); ok("window closes", until(lambda: not windows()))
        ok("byte-identical", not diff(s0, state()), diff(s0, state())); ok("temporary copy gone", until(lambda: not [f for f in os.listdir(TMP) if f.startswith("ZanZarahHD_Remove")], 10))
    t = threading.Thread(target=work); err = []; threading.excepthook = lambda a: err.append(a) or threading.__excepthook__(a); t.start(); t.join(80); ok("window sections finished", not t.is_alive() and not err)
    left = {v[1] for v in windows().values()}
    for pid in left: subprocess.run(["taskkill", "/F", "/PID", str(pid)], stdout=subprocess.DEVNULL)      # only programs on the test desktop
    if left: time.sleep(1)
    if os.path.exists(os.path.join(OWN, "files.txt")): run(*OUT)
for x in (G, L): shutil.rmtree(x)
os.remove(rel); ok("no entry left", key() is None); print("\n%d problems, %.0f s" % (bad, time.time() - T0)); sys.exit(bad > 0)
