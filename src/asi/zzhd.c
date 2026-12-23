/* ZanZarah HD: in-memory patch for "ZanZarah: The Hidden Portal" (System\zanthp.exe), loaded as version.dll.
   No game file is changed. Everything is switched in ZanZarahHD.ini next to this DLL.

   - Borderless:  the exclusive fullscreen path of the game crashes on current Windows (intro video, Esc menu),
                  its windowed path does not. The game is started windowed and the window covers the monitor;
                  picture and mouse are scaled to it with the original aspect ratio.
   - FastText:    the game draws every letter with its own DirectDraw blit from system to video memory
                  (about 0.27 ms each). These blits are composed in system memory and uploaded once.
   - KeepRunning: losing the focus made the game restart from the startup menu; it now just pauses.
   - FpsLimit:    frame rate cap (the windowed path has no vertical sync).

   Copyright 2026 BockwurstWilly - PolyForm Noncommercial License 1.0.0 */
#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <stdio.h>
#include <stdarg.h>
#define CINTERFACE
#define DIRECTDRAW_VERSION 0x0700
#include <ddraw.h>

typedef IDirectDrawSurface7 Surf;

/* ---- settings and log ---------------------------------------------------------------------------------- */
static struct { int borderless, fasttext, keeprunning, fps, log; } cfg;
static FILE *g_log;
static LARGE_INTEGER g_freq, g_start;

static double now(void) { LARGE_INTEGER t; QueryPerformanceCounter(&t); return (double)(t.QuadPart - g_start.QuadPart) * 1000.0 / (double)g_freq.QuadPart; }

static void lg(const char *f, ...)
{
    va_list a;
    if (!g_log) return;
    fprintf(g_log, "%9.1f ", now());
    va_start(a, f); vfprintf(g_log, f, a); va_end(a);
    fputc('\n', g_log); fflush(g_log);
}

static void load_settings(HINSTANCE self)
{
    char ini[MAX_PATH], *p;
    GetModuleFileNameA(self, ini, MAX_PATH);
    p = strrchr(ini, '\\'); if (!p) return;
    strcpy_s(p + 1, MAX_PATH - (p + 1 - ini), "ZanZarahHD.ini");
    cfg.borderless  = GetPrivateProfileIntA("Display", "Borderless", 1, ini);
    cfg.fps         = GetPrivateProfileIntA("Display", "FpsLimit", 60, ini);
    cfg.keeprunning = GetPrivateProfileIntA("Display", "KeepRunning", 1, ini);
    cfg.fasttext    = GetPrivateProfileIntA("Display", "FastText", 1, ini);
    cfg.log         = GetPrivateProfileIntA("Debug", "Log", 0, ini);
    if (cfg.fps < 0 || cfg.fps > 1000) cfg.fps = 60;
    if (cfg.log) { strcpy_s(p + 1, MAX_PATH - (p + 1 - ini), "ZanZarahHD.log"); fopen_s(&g_log, ini, "w"); }
}

/* ---- version.dll forwarding ---------------------------------------------------------------------------- */
static FARPROC g_fw[17];
static const char *const g_fn[17] = { "GetFileVersionInfoA", "GetFileVersionInfoByHandle", "GetFileVersionInfoExA",
    "GetFileVersionInfoExW", "GetFileVersionInfoSizeA", "GetFileVersionInfoSizeExA", "GetFileVersionInfoSizeExW",
    "GetFileVersionInfoSizeW", "GetFileVersionInfoW", "VerFindFileA", "VerFindFileW", "VerInstallFileA",
    "VerInstallFileW", "VerLanguageNameA", "VerLanguageNameW", "VerQueryValueA", "VerQueryValueW" };
#define FW(n) __declspec(naked) void fw##n(void) { __asm { jmp dword ptr [g_fw + n*4] } }
FW(0) FW(1) FW(2) FW(3) FW(4) FW(5) FW(6) FW(7) FW(8) FW(9) FW(10) FW(11) FW(12) FW(13) FW(14) FW(15) FW(16)

/* ---- hook helpers -------------------------------------------------------------------------------------- */
static void *swap(void **slot, void *fn)
{
    DWORD o; void *old = *slot;
    if (old == fn) return NULL;
    VirtualProtect(slot, sizeof *slot, PAGE_EXECUTE_READWRITE, &o); *slot = fn; VirtualProtect(slot, sizeof *slot, o, &o);
    return old;
}
/* COM objects of one class share a vtable; a second, different one is reported instead of mixed up. */
static void vhook(void *obj, int i, void **real, void *fn, const char *name)
{
    void **slot = *(void ***)obj + i;
    if (*slot == fn) return;
    if (*real && *real != *slot) { lg("%s: second vtable, left alone", name); return; }
    *real = swap(slot, fn);
}

static int iat(const char *dll, const char *fn, void *hook, void *real)
{
    BYTE *b = (BYTE *)GetModuleHandleA(NULL);
    IMAGE_NT_HEADERS *n = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew);
    IMAGE_IMPORT_DESCRIPTOR *d = (IMAGE_IMPORT_DESCRIPTOR *)(b + n->OptionalHeader.DataDirectory[1].VirtualAddress);
    for (; d->Name; d++) {
        DWORD *o, *t;
        if (lstrcmpiA((char *)b + d->Name, dll)) continue;
        o = (DWORD *)(b + d->OriginalFirstThunk); t = (DWORD *)(b + d->FirstThunk);
        for (; *o; o++, t++)
            if (!(*o & 0x80000000) && !strcmp((char *)((IMAGE_IMPORT_BY_NAME *)(b + *o))->Name, fn)) { *(void **)real = swap((void **)t, hook); return 1; }
    }
    lg("import %s!%s not found", dll, fn);
    return 0;
}

/* Unique match of a byte pattern in the code section (-1 = any byte), or NULL. */
static BYTE *find(const short *pat, int len)
{
    BYTE *b = (BYTE *)GetModuleHandleA(NULL), *hit = NULL;
    IMAGE_NT_HEADERS *n = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew);
    BYTE *p = b + n->OptionalHeader.BaseOfCode, *e = p + n->OptionalHeader.SizeOfCode - len;
    int i;
    for (; p < e; p++) {
        for (i = 0; i < len && (pat[i] < 0 || p[i] == pat[i]); i++) { }
        if (i == len) { if (hit) return NULL; hit = p; }
    }
    return hit;
}

/* ---- frame rate cap and statistics --------------------------------------------------------------------- */
static HANDLE g_timer;
static double g_due, g_last, g_sec, g_max, g_flushms;
static int g_frames, g_batched, g_direct, g_flushes;

static void limit(void)
{
    double t = now(), step;
    if (cfg.fps <= 0) return;
    step = 1000.0 / cfg.fps;
    if (g_due < t - step) g_due = t;            /* fell behind: do not try to catch up */
    if (g_due - t > 1.0 && g_timer) {
        LARGE_INTEGER d; d.QuadPart = -(LONGLONG)((g_due - t - 0.6) * 10000.0);
        if (d.QuadPart < 0 && SetWaitableTimer(g_timer, &d, 0, NULL, NULL, FALSE)) WaitForSingleObject(g_timer, 100);
    }
    while (now() < g_due) YieldProcessor();
    g_due += step;
}

static void frame(void)
{
    double t, d;
    limit();
    if (!cfg.log) return;
    t = now(); d = t - g_last; g_last = t; g_frames++;
    if (d > g_max) g_max = d;
    if (t - g_sec >= 1000.0) {
        lg("FPS %.1f  longest %.1f ms  per frame: %.1f blits batched, %.1f direct, %.1f uploads (%.2f ms)", g_frames * 1000.0 / (t - g_sec), g_max,
           (double)g_batched / g_frames, (double)g_direct / g_frames, (double)g_flushes / g_frames, g_flushms / g_frames);
        g_frames = g_batched = g_direct = g_flushes = 0; g_max = g_flushms = 0; g_sec = t;
    }
}

/* ---- window -------------------------------------------------------------------------------------------- */
static HWND g_wnd;
static RECT g_mon, g_view;          /* monitor, and the picture inside it (screen coordinates) */
static int g_gw, g_gh;              /* size of the game's picture */

static void layout(void)
{
    MONITORINFO mi; int w, h, vw, vh;
    mi.cbSize = sizeof mi;
    GetMonitorInfoA(MonitorFromWindow(g_wnd, MONITOR_DEFAULTTOPRIMARY), &mi);
    g_mon = mi.rcMonitor; w = g_mon.right - g_mon.left; h = g_mon.bottom - g_mon.top;
    if (g_gw <= 0 || g_gh <= 0) { g_view = g_mon; return; }
    vw = w; vh = MulDiv(w, g_gh, g_gw);
    if (vh > h) { vh = h; vw = MulDiv(h, g_gw, g_gh); }
    g_view.left = g_mon.left + (w - vw) / 2; g_view.top = g_mon.top + (h - vh) / 2;
    g_view.right = g_view.left + vw; g_view.bottom = g_view.top + vh;
}

static BOOL (WINAPI *rSetWindowPos)(HWND, HWND, int, int, int, int, UINT);
static BOOL WINAPI hSetWindowPos(HWND h, HWND a, int x, int y, int cx, int cy, UINT f)
{
    if (h != g_wnd || (f & SWP_NOSIZE) || cx <= 0 || cy <= 0) return rSetWindowPos(h, a, x, y, cx, cy, f);
    g_gw = cx; g_gh = cy; layout();
    lg("picture %dx%d -> %ld,%ld %ldx%ld", cx, cy, g_view.left, g_view.top, g_view.right - g_view.left, g_view.bottom - g_view.top);
    SetWindowLongA(h, GWL_STYLE, WS_POPUP | WS_VISIBLE | WS_CLIPCHILDREN);
    SetWindowLongA(h, GWL_EXSTYLE, WS_EX_APPWINDOW);
    return rSetWindowPos(h, HWND_TOP, g_mon.left, g_mon.top, g_mon.right - g_mon.left, g_mon.bottom - g_mon.top, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
}

static HWND (WINAPI *rCreateWindow)(DWORD, LPCSTR, LPCSTR, DWORD, int, int, int, int, HWND, HMENU, HINSTANCE, LPVOID);
static HWND WINAPI hCreateWindow(DWORD ex, LPCSTR c, LPCSTR n, DWORD s, int x, int y, int w, int h, HWND p, HMENU m, HINSTANCE i, LPVOID l)
{
    HWND r = rCreateWindow(ex, c, n, s, x, y, w, h, p, m, i, l);
    if (!p && !g_wnd) g_wnd = r;
    return r;
}

/* The game reads the cursor as if its picture started at 0,0 with one pixel per pixel. */
static BOOL (WINAPI *rGetCursorPos)(POINT *);
static BOOL WINAPI hGetCursorPos(POINT *p)
{
    BOOL r = rGetCursorPos(p); int w = g_view.right - g_view.left, h = g_view.bottom - g_view.top;
    if (r && g_gw > 0 && w > 0 && h > 0) {
        p->x = MulDiv(p->x - g_view.left, g_gw, w); p->y = MulDiv(p->y - g_view.top, g_gh, h);
        p->x = max(0, min(p->x, g_gw - 1)); p->y = max(0, min(p->y, g_gh - 1));
    }
    return r;
}
static BOOL (WINAPI *rSetCursorPos)(int, int);
static BOOL WINAPI hSetCursorPos(int x, int y)
{
    if (g_gw > 0) { x = g_view.left + MulDiv(x, g_view.right - g_view.left, g_gw); y = g_view.top + MulDiv(y, g_view.bottom - g_view.top, g_gh); }
    return rSetCursorPos(x, y);
}
static BOOL (WINAPI *rClipCursor)(const RECT *);
static BOOL WINAPI hClipCursor(const RECT *r) { return rClipCursor(r && g_gw > 0 ? &g_view : r); }

static LPSTR (WINAPI *rGetCommandLine)(void);
static LPSTR WINAPI hGetCommandLine(void)
{
    static char *s; char *c = rGetCommandLine();
    if (strstr(c, "-windowed")) return c;
    if (!s) { size_t n = strlen(c) + 16; s = (char *)HeapAlloc(GetProcessHeap(), 0, n); if (!s) return c; strcpy_s(s, n, c); strcat_s(s, n, " -windowed"); }
    return s;
}

/* ---- startup dialog ------------------------------------------------------------------------------------- */
/* If the resolution of game.cfg is not offered (the shipped 640x480x16 is not, in a window on a 32 bit desktop),
   the list stays without a selection and "Start" crashes the game. Select a usable entry in that case. */
#define ID_RESOLUTION 0x409
static LRESULT (WINAPI *rSendMessage)(HWND, UINT, WPARAM, LPARAM);
static LRESULT select_resolution(HWND h)
{
    int i, n = (int)rSendMessage(h, CB_GETCOUNT, 0, 0), pick = n - 1; char t[128];
    if (n <= 0) return CB_ERR;
    for (i = 0; i < n; i++) {
        if (rSendMessage(h, CB_GETLBTEXTLEN, i, 0) >= (LRESULT)sizeof t || rSendMessage(h, CB_GETLBTEXT, i, (LPARAM)t) == CB_ERR) continue;
        lg("resolution %d: %s", i, t);
        if (strstr(t, "1024") && strstr(t, "768")) pick = i;
    }
    lg("no valid resolution selected, using entry %d", pick);
    return rSendMessage(h, CB_SETCURSEL, pick, 0);
}
static LRESULT WINAPI hSendMessage(HWND h, UINT m, WPARAM w, LPARAM l)
{
    LRESULT r = rSendMessage(h, m, w, l);
    if (r == CB_ERR && (m == CB_SETCURSEL || m == CB_GETCURSEL) && GetDlgCtrlID(h) == ID_RESOLUTION) r = select_resolution(h);
    return r;
}

/* ---- text batching ------------------------------------------------------------------------------------- */
#define EMPTY 0x00FE01FDu           /* "nothing drawn here" in the overlay */
static IDirectDraw7 *g_dd;
static Surf *g_primary;
static struct { Surf *s, *target; int w, h, pending; RECT dirty; DDSURFACEDESC2 map; } ov;

static HRESULT (WINAPI *rLock)(Surf *, RECT *, DDSURFACEDESC2 *, DWORD, HANDLE);
static HRESULT (WINAPI *rUnlock)(Surf *, RECT *);
static HRESULT (WINAPI *rGetDC)(Surf *, HDC *);
static HRESULT (WINAPI *rBlt)(Surf *, RECT *, Surf *, RECT *, DWORD, DDBLTFX *);
static HRESULT (WINAPI *rBltFast)(Surf *, DWORD, DWORD, Surf *, RECT *, DWORD);
static HRESULT (WINAPI *rCreateSurface)(IDirectDraw7 *, DDSURFACEDESC2 *, Surf **, IUnknown *);

static void ov_fill(const RECT *r)
{
    LONG y, x;
    for (y = r->top; y < r->bottom; y++) {
        DWORD *p = (DWORD *)((BYTE *)ov.map.lpSurface + y * ov.map.lPitch);
        for (x = r->left; x < r->right; x++) p[x] = EMPTY;
    }
}

static int ov_lock(void)
{
    memset(&ov.map, 0, sizeof ov.map); ov.map.dwSize = sizeof ov.map;
    return rLock(ov.s, NULL, &ov.map, DDLOCK_WAIT, NULL) == DD_OK;
}

static void ov_drop(void)
{
    if (ov.s) { rUnlock(ov.s, NULL); ov.s->lpVtbl->Release(ov.s); }
    memset(&ov, 0, sizeof ov);
}

static int ov_prepare(Surf *target, const DDSURFACEDESC2 *td)
{
    DDSURFACEDESC2 d; DDCOLORKEY k; RECT all;
    if (ov.s && ov.w == (int)td->dwWidth && ov.h == (int)td->dwHeight) { ov.target = target; return 1; }
    ov_drop();
    memset(&d, 0, sizeof d); d.dwSize = sizeof d;
    d.dwFlags = DDSD_CAPS | DDSD_WIDTH | DDSD_HEIGHT | DDSD_PIXELFORMAT;
    d.dwWidth = td->dwWidth; d.dwHeight = td->dwHeight; d.ddpfPixelFormat = td->ddpfPixelFormat;
    d.ddsCaps.dwCaps = DDSCAPS_OFFSCREENPLAIN | DDSCAPS_SYSTEMMEMORY;
    if (!g_dd || rCreateSurface(g_dd, &d, &ov.s, NULL) != DD_OK) { ov.s = NULL; return 0; }
    k.dwColorSpaceLowValue = k.dwColorSpaceHighValue = EMPTY;
    ov.s->lpVtbl->SetColorKey(ov.s, DDCKEY_SRCBLT, &k);
    if (!ov_lock()) { ov.s->lpVtbl->Release(ov.s); ov.s = NULL; return 0; }
    ov.w = d.dwWidth; ov.h = d.dwHeight; ov.target = target;
    SetRect(&all, 0, 0, ov.w, ov.h); ov_fill(&all);
    lg("text overlay %dx%d", ov.w, ov.h);
    return 1;
}

/* Upload what has been collected. Called before anything else touches the target. */
static void __cdecl flush(void)
{
    double t; HRESULT hr;
    if (!ov.pending) return;
    t = now(); ov.pending = 0;
    rUnlock(ov.s, NULL);
    hr = rBlt(ov.target, &ov.dirty, ov.s, &ov.dirty, DDBLT_WAIT | DDBLT_KEYSRC, NULL);
    if (hr != DD_OK) { static int once; if (!once++) lg("text upload failed %08lX", hr); }
    if (ov_lock()) ov_fill(&ov.dirty); else { ov.s->lpVtbl->Release(ov.s); memset(&ov, 0, sizeof ov); }
    g_flushes++; g_flushms += now() - t;
}

/* 1 = blit collected in the overlay, 0 = has to be done the normal way */
static int batch(Surf *dst, RECT *dr, Surf *src, RECT *sr, DWORD f, DDBLTFX *fx)
{
    DDSURFACEDESC2 dd, sd, m; DDCOLORKEY k; RECT d, s; DWORD key = 0, mask; int keyed = (f & DDBLT_KEYSRC) != 0; LONG x, y, w, h;
    if (!src || fx || src == dst || dst == g_primary) return 0;
    if (f & ~(DWORD)(DDBLT_WAIT | DDBLT_ASYNC | DDBLT_DONOTWAIT | DDBLT_KEYSRC)) return 0;
    memset(&dd, 0, sizeof dd); dd.dwSize = sizeof dd; memset(&sd, 0, sizeof sd); sd.dwSize = sizeof sd;
    if (dst->lpVtbl->GetSurfaceDesc(dst, &dd) != DD_OK || src->lpVtbl->GetSurfaceDesc(src, &sd) != DD_OK) return 0;
    if (!(sd.ddsCaps.dwCaps & DDSCAPS_SYSTEMMEMORY) || !(dd.ddsCaps.dwCaps & DDSCAPS_3DDEVICE)) return 0;
    if (dd.ddpfPixelFormat.dwRGBBitCount != 32 || sd.ddpfPixelFormat.dwRGBBitCount != 32) return 0;
    if (dd.ddpfPixelFormat.dwRBitMask != sd.ddpfPixelFormat.dwRBitMask || dd.ddpfPixelFormat.dwBBitMask != sd.ddpfPixelFormat.dwBBitMask) return 0;
    if (dr) d = *dr; else SetRect(&d, 0, 0, dd.dwWidth, dd.dwHeight);
    if (sr) s = *sr; else SetRect(&s, 0, 0, sd.dwWidth, sd.dwHeight);
    w = d.right - d.left; h = d.bottom - d.top;
    if (w <= 0 || h <= 0 || w != s.right - s.left || h != s.bottom - s.top) return 0;
    if (d.left < 0 || d.top < 0 || d.right > (LONG)dd.dwWidth || d.bottom > (LONG)dd.dwHeight) return 0;
    if (s.left < 0 || s.top < 0 || s.right > (LONG)sd.dwWidth || s.bottom > (LONG)sd.dwHeight) return 0;
    if (keyed) {
        if (src->lpVtbl->GetColorKey(src, DDCKEY_SRCBLT, &k) != DD_OK || k.dwColorSpaceLowValue != k.dwColorSpaceHighValue) return 0;
        key = k.dwColorSpaceLowValue;
    }
    if (ov.pending && ov.target != dst) flush();
    if (!ov_prepare(dst, &dd)) return 0;
    memset(&m, 0, sizeof m); m.dwSize = sizeof m;
    if (rLock(src, NULL, &m, DDLOCK_WAIT | DDLOCK_READONLY, NULL) != DD_OK) return 0;
    mask = sd.ddpfPixelFormat.dwRBitMask | sd.ddpfPixelFormat.dwGBitMask | sd.ddpfPixelFormat.dwBBitMask;
    key &= mask;
    for (y = 0; y < h; y++) {
        const DWORD *a = (const DWORD *)((const BYTE *)m.lpSurface + (s.top + y) * m.lPitch) + s.left;
        DWORD *b = (DWORD *)((BYTE *)ov.map.lpSurface + (d.top + y) * ov.map.lPitch) + d.left;
        for (x = 0; x < w; x++) {
            DWORD c = a[x] & mask;
            if (keyed && c == key) continue;
            b[x] = c == EMPTY ? c ^ 1 : c;
        }
    }
    rUnlock(src, NULL);
    if (ov.pending) UnionRect(&ov.dirty, &ov.dirty, &d); else { ov.dirty = d; ov.pending = 1; }
    g_batched++;
    return 1;
}

/* ---- DirectDraw surface hooks -------------------------------------------------------------------------- */
static HRESULT WINAPI hLock(Surf *s, RECT *r, DDSURFACEDESC2 *d, DWORD f, HANDLE h) { if (s == ov.target) flush(); return rLock(s, r, d, f, h); }
static HRESULT WINAPI hGetDC(Surf *s, HDC *d) { if (s == ov.target) flush(); return rGetDC(s, d); }
static HRESULT WINAPI hBltFast(Surf *s, DWORD x, DWORD y, Surf *q, RECT *r, DWORD f) { flush(); return rBltFast(s, x, y, q, r, f); }

static HRESULT WINAPI hBlt(Surf *s, RECT *d, Surf *q, RECT *r, DWORD f, DDBLTFX *fx)
{
    HRESULT hr;
    if (cfg.fasttext && batch(s, d, q, r, f, fx)) return DD_OK;
    flush();
    if (s == g_primary && q) {
        hr = rBlt(s, cfg.borderless && g_gw > 0 ? &g_view : d, q, r, f, fx);
        frame();
        return hr;
    }
    g_direct++;
    return rBlt(s, d, q, r, f, fx);
}

/* ---- Direct3D device: drawing after text must land on top of it --------------------------------------- */
/* The function table lives inside the device object and the runtime rewrites entries of it while the game runs
   (DrawPrimitive and friends), so replaced entries get lost. The device is given a table of its own instead, whose
   entries jump through the original table: "jmp [original+n*4]", with "call flush" in front where something is drawn.
   The runtime keeps internal functions behind the 49 public ones; they are passed on the same way. */
#define DEV_MAX 200
static int draws(int n)
{
    /* BeginScene, EndScene, SetRenderTarget, Clear, Draw(Indexed)Primitive / Strided / VB, Load */
    return n == 5 || n == 6 || n == 8 || n == 10 || n == 25 || n == 26 || (n >= 29 && n <= 32) || n == 43;
}
static void wrap_device(void *dev)
{
    void **real = *(void ***)dev, **own; HMODULE m, k; BYTE *c; int n; DWORD o;
    if (!GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)real[0], &m)) { cfg.fasttext = 0; return; }
    own = (void **)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!own) { cfg.fasttext = 0; return; }
    c = (BYTE *)(own + DEV_MAX);
    for (n = 0; n < DEV_MAX; n++) {
        if (IsBadReadPtr(real + n, 4) || !GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)real[n], &k) || k != m) break;
        own[n] = c;
        if (draws(n)) { *c++ = 0xE8; *(DWORD *)c = (DWORD)((BYTE *)flush - (c + 4)); c += 4; }
        *c++ = 0xFF; *c++ = 0x25; *(void ***)c = real + n; c += 4;
    }
    lg("device table: %d entries", n);
    if (n < 49) { VirtualFree(own, 0, MEM_RELEASE); cfg.fasttext = 0; return; }
    VirtualProtect(own, 4096, PAGE_EXECUTE_READWRITE, &o);
    *(void ***)dev = own;
}

static HRESULT (WINAPI *rCreateDevice)(void *, const GUID *, Surf *, void **);
static HRESULT WINAPI hCreateDevice(void *s, const GUID *g, Surf *t, void **o)
{
    HRESULT hr = rCreateDevice(s, g, t, o);
    lg("Direct3D device %08lX -> %08lX", g->Data1, hr);
    if (hr == DD_OK && cfg.fasttext) wrap_device(*o);
    return hr;
}

/* ---- DirectDraw object --------------------------------------------------------------------------------- */
static const GUID IID_D3D7 = { 0xf5049e77, 0x4861, 0x11d2, { 0xa4, 0x07, 0x00, 0xa0, 0xc9, 0x06, 0x29, 0xa8 } };
static HRESULT (WINAPI *rQueryInterface)(IDirectDraw7 *, const GUID *, void **);
static HRESULT WINAPI hQueryInterface(IDirectDraw7 *s, const GUID *g, void **o)
{
    HRESULT hr = rQueryInterface(s, g, o);
    if (hr == DD_OK && !memcmp(g, &IID_D3D7, sizeof *g)) vhook(*o, 4, (void **)&rCreateDevice, hCreateDevice, "CreateDevice");
    return hr;
}
static HRESULT WINAPI hCreateSurface(IDirectDraw7 *s, DDSURFACEDESC2 *d, Surf **o, IUnknown *u)
{
    HRESULT hr = rCreateSurface(s, d, o, u);
    if (hr != DD_OK) { lg("CreateSurface caps %08lX failed %08lX", d->ddsCaps.dwCaps, hr); return hr; }
    if (d->ddsCaps.dwCaps & DDSCAPS_PRIMARYSURFACE) { ov_drop(); g_primary = *o; g_dd = s; }
    vhook(*o, 5, (void **)&rBlt, hBlt, "Blt"); vhook(*o, 7, (void **)&rBltFast, hBltFast, "BltFast");
    vhook(*o, 17, (void **)&rGetDC, hGetDC, "GetDC"); vhook(*o, 25, (void **)&rLock, hLock, "Lock");
    if (!rUnlock) rUnlock = (HRESULT (WINAPI *)(Surf *, RECT *))(*(void ***)*o)[32];
    return hr;
}
static HRESULT (WINAPI *rDirectDrawCreateEx)(GUID *, void **, const GUID *, IUnknown *);
static HRESULT WINAPI hDirectDrawCreateEx(GUID *g, void **o, const GUID *i, IUnknown *u)
{
    HRESULT hr = rDirectDrawCreateEx(g, o, i, u);
    if (hr == DD_OK) { vhook(*o, 0, (void **)&rQueryInterface, hQueryInterface, "QueryInterface"); vhook(*o, 6, (void **)&rCreateSurface, hCreateSurface, "CreateSurface"); }
    return hr;
}

/* ---- focus loss ---------------------------------------------------------------------------------------- */
/* WM_ACTIVATE: cmp [wasInactive],bl / pop edi / mov [active],1 / pop esi / jz / mov [restart],1
   The last instruction becomes "mov [wasInactive],0", so the game goes on instead of restarting itself. */
static void patch_restart(void)
{
    static const short pat[] = { 0x38,0x1D,-1,-1,-1,-1, 0x5F, 0xC6,0x05,-1,-1,-1,-1,0x01, 0x5E, 0x74,0x17, 0xC6,0x05,-1,-1,-1,-1,0x01, 0xEB,0x0E };
    BYTE *p = find(pat, sizeof pat / sizeof *pat); DWORD o;
    if (!p) { lg("restart code not found"); return; }
    VirtualProtect(p + 17, 7, PAGE_EXECUTE_READWRITE, &o);
    memcpy(p + 19, p + 2, 4); p[23] = 0;
    VirtualProtect(p + 17, 7, o, &o); FlushInstructionCache(GetCurrentProcess(), p, 26);
    lg("restart on focus loss disabled at %p", p + 17);
}

/* ---- crash report (log only) --------------------------------------------------------------------------- */
static LONG CALLBACK on_exception(EXCEPTION_POINTERS *e)
{
    static int n; CONTEXT *c = e->ContextRecord;
    if (e->ExceptionRecord->ExceptionCode == EXCEPTION_ACCESS_VIOLATION && n++ < 5)
        lg("access violation at %08lX (%s %08lX) eax %08lX ecx %08lX edx %08lX esi %08lX edi %08lX", c->Eip,
           e->ExceptionRecord->ExceptionInformation[0] ? "write" : "read", e->ExceptionRecord->ExceptionInformation[1], c->Eax, c->Ecx, c->Edx, c->Esi, c->Edi);
    return EXCEPTION_CONTINUE_SEARCH;
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID reserved)
{
    char s[MAX_PATH]; HMODULE m; int i;
    (void)reserved;
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    DisableThreadLibraryCalls(self);
    QueryPerformanceFrequency(&g_freq); QueryPerformanceCounter(&g_start);
    GetSystemDirectoryA(s, MAX_PATH); strcat_s(s, MAX_PATH, "\\version.dll");
    m = LoadLibraryA(s); if (!m) return FALSE;
    for (i = 0; i < 17; i++) g_fw[i] = GetProcAddress(m, g_fn[i]);

    /* only the game itself is patched, whatever else may load this DLL */
    GetModuleFileNameA(NULL, s, MAX_PATH);
    { char *n = strrchr(s, '\\'); if (!n || lstrcmpiA(n + 1, "zanthp.exe")) return TRUE; }

    load_settings(self);
    lg("ZanZarah HD: borderless %d, fps limit %d, keep running %d, fast text %d", cfg.borderless, cfg.fps, cfg.keeprunning, cfg.fasttext);
    if (cfg.log) AddVectoredExceptionHandler(1, on_exception);
    g_timer = CreateWaitableTimerExW(NULL, NULL, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
    if (!iat("DDRAW.dll", "DirectDrawCreateEx", hDirectDrawCreateEx, &rDirectDrawCreateEx)) return TRUE;
    if (cfg.borderless) {
        SetProcessDPIAware();
        iat("KERNEL32.dll", "GetCommandLineA", hGetCommandLine, &rGetCommandLine);
        iat("USER32.dll", "CreateWindowExA", hCreateWindow, &rCreateWindow);
        iat("USER32.dll", "SetWindowPos", hSetWindowPos, &rSetWindowPos);
        iat("USER32.dll", "GetCursorPos", hGetCursorPos, &rGetCursorPos);
        iat("USER32.dll", "SetCursorPos", hSetCursorPos, &rSetCursorPos);
        iat("USER32.dll", "ClipCursor", hClipCursor, &rClipCursor);
    }
    iat("USER32.dll", "SendMessageA", hSendMessage, &rSendMessage);
    if (cfg.keeprunning) patch_restart();
    return TRUE;
}
