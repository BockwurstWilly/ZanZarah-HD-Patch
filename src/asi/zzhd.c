/* ZanZarah HD: in-memory patch for "ZanZarah: The Hidden Portal" (System\zanthp.exe), loaded as version.dll.
   No game file is changed. Everything is switched in ZanZarahHD.ini next to this DLL.

   - Borderless:  the exclusive fullscreen path of the game crashes on current Windows (intro video, Esc menu),
                  its windowed path does not. The game is started windowed and the window covers the monitor;
                  picture and mouse are scaled to it with the original aspect ratio.
   - Resolution:  the game knows three sizes up to 1024x768; the largest one is replaced (default: monitor size).
                  The 2048 pixel limit of the Direct3D 7 runtime is raised, the field of view follows the aspect
                  ratio (RenderWare view window) and the interface is laid out for a smaller picture and enlarged.
   - Menu:        F9 opens a small menu over the running game (field of view).
   - SkipStartDialog: the startup dialog of the game stays invisible and is confirmed by itself.
   - FastText:    the game draws every letter with its own DirectDraw blit from system to video memory
                  (about 0.27 ms each). These blits are composed in system memory and uploaded once.
   - KeepRunning: losing the focus made the game restart from the startup menu; it now just pauses.
   - FpsLimit:    frame rate cap (the windowed path has no vertical sync), by default the refresh rate of the screen.
   - Sound:       the game's best sound setting asks DirectSound for HRTF, which current Windows no longer delivers;
                  DSOAL + OpenAL Soft (folder ZanZarahHD) take its place, for headphones (HRTF) or speakers.
   - Controls:    WASD and a mouse that is not inverted as defaults, where the player has not chosen anything yet.
   - MaxDetails:  highest detail levels under the same condition.
   - DepthBuffer: the game takes the coarsest depth buffer on offer (16 bits); it gets the finest one (24 bits), so that
                  surfaces close behind each other do not flicker.
   - CleanVertices: vertices no longer carry leftovers from memory in a texture coordinate the game does not fill in.

   Copyright 2026 BockwurstWilly - PolyForm Noncommercial License 1.0.0 */
#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <stdio.h>
#include <stdarg.h>
#define CINTERFACE
#define DIRECTDRAW_VERSION 0x0700
#include <ddraw.h>
#include <stdlib.h>
#include <intrin.h>
#pragma intrinsic(_ReturnAddress)

#include <math.h>
typedef IDirectDrawSurface7 Surf;

/* ---- settings and log ---------------------------------------------------------------------------------- */
static struct { int borderless, fasttext, keeprunning, fps, log, w, h, uisize, uismooth, fov, menukey, german, motion, mousefix, energyfix, edgefix, clearfix, depthfix, cleanfix, sound, controls, skipdialog, maxdetails; } cfg;
static char g_ini[MAX_PATH]; static int g_saved;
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

/* FpsLimit: "Monitor" (or no entry) = refresh rate of the main screen, a number = that rate, 0 = no limit.
   Windows cuts rates like 59.94 and 143.98 off to 59 and 143. */
static int fps_limit(const char *ini)
{
    char s[16]; DEVMODEA d; int f;
    GetPrivateProfileStringA("Display", "FpsLimit", "Monitor", s, sizeof s, ini);
    if (s[0] >= '0' && s[0] <= '9') { f = atoi(s); return f <= 1000 ? f : 60; }
    ZeroMemory(&d, sizeof d); d.dmSize = sizeof d;
    if (!EnumDisplaySettingsA(NULL, ENUM_CURRENT_SETTINGS, &d)) return 60;
    f = (int)d.dmDisplayFrequency;
    if (f == 59 || f == 74 || f == 119 || f == 143 || f == 164 || f == 239) f++;
    return f >= 30 && f <= 1000 ? f : 60;                      /* 0 and 1 mean "default of the hardware" */
}

static void load_settings(HINSTANCE self)
{
    char ini[MAX_PATH], *p;
    GetModuleFileNameA(self, ini, MAX_PATH);
    p = strrchr(ini, '\\'); if (!p) return;
    strcpy_s(p + 1, MAX_PATH - (p + 1 - ini), "ZanZarahHD.ini");
    cfg.borderless  = GetPrivateProfileIntA("Display", "Borderless", 1, ini);
    cfg.w           = GetPrivateProfileIntA("Display", "Width", 0, ini);
    cfg.h           = GetPrivateProfileIntA("Display", "Height", 0, ini);
    cfg.uisize      = GetPrivateProfileIntA("Display", "UISize", 100, ini);
    cfg.uismooth    = GetPrivateProfileIntA("Display", "UISmooth", 1, ini);
    cfg.fov         = GetPrivateProfileIntA("Display", "Fov", 0, ini); if (cfg.fov) cfg.fov = max(50, min(150, cfg.fov));
    g_saved = cfg.fov;
    cfg.skipdialog  = GetPrivateProfileIntA("Display", "SkipStartDialog", 1, ini);
    cfg.menukey     = GetPrivateProfileIntA("Display", "MenuKey", VK_F9, ini);
    cfg.controls    = GetPrivateProfileIntA("Input", "ModernDefaults", 1, ini);
    cfg.maxdetails  = GetPrivateProfileIntA("Graphics", "MaxDetails", 1, ini);
    cfg.mousefix    = GetPrivateProfileIntA("Fixes", "Mouse", 1, ini);
    cfg.energyfix   = GetPrivateProfileIntA("Fixes", "JumpEnergy", 1, ini);
    cfg.edgefix     = GetPrivateProfileIntA("Fixes", "EdgeModels", 1, ini);
    cfg.clearfix    = GetPrivateProfileIntA("Fixes", "ClearPicture", 1, ini);
    cfg.depthfix    = GetPrivateProfileIntA("Fixes", "DepthBuffer", 1, ini);
    cfg.cleanfix    = GetPrivateProfileIntA("Fixes", "CleanVertices", 1, ini);
    { char l[8]; GetPrivateProfileStringA("Display", "Language", "", l, sizeof l, ini);
      cfg.german = l[0] ? !lstrcmpiA(l, "de") : PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_GERMAN; }
    { char o[16]; GetPrivateProfileStringA("Sound", "Output", "Windows", o, sizeof o, ini);
      cfg.sound = !lstrcmpiA(o, "Headphones") ? 1 : !lstrcmpiA(o, "Speakers") ? 2 : 0; }
    strcpy_s(g_ini, sizeof g_ini, ini);
    cfg.fps         = fps_limit(ini);
    cfg.keeprunning = GetPrivateProfileIntA("Display", "KeepRunning", 1, ini);
    cfg.fasttext    = GetPrivateProfileIntA("Display", "FastText", 1, ini);
    cfg.log         = GetPrivateProfileIntA("Debug", "Log", 0, ini);
    cfg.motion      = GetPrivateProfileIntA("Debug", "Motion", 0, ini);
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

/* Redirects a function whose first n bytes are whole, position independent instructions; returns the original. */
static void *detour(BYTE *at, int n, void *fn)
{
    BYTE *t = (BYTE *)VirtualAlloc(NULL, 64, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE); DWORD o;
    if (!t) return NULL;
    memcpy(t, at, n); t[n] = 0xE9; *(DWORD *)(t + n + 1) = (DWORD)((at + n) - (t + n + 5));
    VirtualProtect(at, n, PAGE_EXECUTE_READWRITE, &o);
    memset(at, 0x90, n); at[0] = 0xE9; *(DWORD *)(at + 1) = (DWORD)((BYTE *)fn - (at + 5));
    VirtualProtect(at, n, o, &o); FlushInstructionCache(GetCurrentProcess(), at, n);
    return t;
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
static int g_vw, g_vh;              /* size the interface is laid out for (picture / UI scale) */

/* The game derives the height of the duel display from the picture WIDTH (y = 0.65 * width ...), which only fits 4:3.
   These factors are replaced by ones that keep the distance to the lower edge. */
static const struct { float v; int refs; } hud_def[7] = { {0.65f,4}, {0.71f,3}, {0.72f,4}, {0.68f,5}, {0.725f,7}, {0.685f,6}, {0.69f,2} };
static float g_hud[7];

static void set_size(int w, int h)
{
    int i;
    /* 100 % = 720 lines: about the size the interface had in the original at 1024x768. Quarter steps. */
    double s = floor(h / 720.0 * cfg.uisize / 100.0 * 4 + 0.5) / 4, most = min(w / 640.0, h / 480.0);   /* its windows are 640x480 */
    if (s > most) s = floor(most * 4) / 4;
    if (s < 1) s = 1;
    g_gw = w; g_gh = h; g_vw = (int)(w / s + 0.5); g_vh = (int)(h / s + 0.5);
    for (i = 0; i < 7; i++) g_hud[i] = hud_def[i].v - (0.75f - (float)g_vh / g_vw);
    lg("picture %dx%d, interface %dx%d (scale %.2f)", w, h, g_vw, g_vh, s);
}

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
    set_size(cx, cy); layout();
    lg("shown at %ld,%ld %ldx%ld", g_view.left, g_view.top, g_view.right - g_view.left, g_view.bottom - g_view.top);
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

/* The game reads the cursor as if its picture started at 0,0, in interface pixels. */
static BOOL (WINAPI *rGetCursorPos)(POINT *);
static BOOL WINAPI hGetCursorPos(POINT *p)
{
    BOOL r = rGetCursorPos(p); int w = g_view.right - g_view.left, h = g_view.bottom - g_view.top;
    if (r && g_gw > 0 && w > 0 && h > 0) {
        p->x = MulDiv(p->x - g_view.left, g_vw, w); p->y = MulDiv(p->y - g_view.top, g_vh, h);
        p->x = max(0, min(p->x, g_vw - 1)); p->y = max(0, min(p->y, g_vh - 1));
    }
    return r;
}
static BOOL (WINAPI *rSetCursorPos)(int, int);
static BOOL WINAPI hSetCursorPos(int x, int y)
{
    if (g_gw > 0) { x = g_view.left + MulDiv(x, g_view.right - g_view.left, g_vw); y = g_view.top + MulDiv(y, g_view.bottom - g_view.top, g_vh); }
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
/* The list offers the sizes of the game's table that Windows reports as display modes. Our size is selected when the
   dialog opens. Without any selection (the shipped 640x480x16 is not offered in a window) "Start" would crash. */
#define ID_RESOLUTION 0x409
static LRESULT (WINAPI *rSendMessage)(HWND, UINT, WPARAM, LPARAM);
static LRESULT select_resolution(HWND h)
{
    int i, n = (int)rSendMessage(h, CB_GETCOUNT, 0, 0), pick = n - 1; char t[128], want[32];
    if (n <= 0) return CB_ERR;
    sprintf_s(want, sizeof want, "%dx%dx32", cfg.w, cfg.h);
    for (i = 0; i < n; i++) {
        if (rSendMessage(h, CB_GETLBTEXTLEN, i, 0) >= (LRESULT)sizeof t || rSendMessage(h, CB_GETLBTEXT, i, (LPARAM)t) == CB_ERR) continue;
        lg("resolution %d: %s", i, t);
        if (!strcmp(t, want)) pick = i;
    }
    lg("using resolution %d", pick);
    return rSendMessage(h, CB_SETCURSEL, pick, 0);
}
static LRESULT WINAPI hSendMessage(HWND h, UINT m, WPARAM w, LPARAM l)
{
    static HWND done;
    LRESULT r = rSendMessage(h, m, w, l);
    if ((m == CB_SETCURSEL || m == CB_GETCURSEL) && GetDlgCtrlID(h) == ID_RESOLUTION && (r == CB_ERR || (m == CB_SETCURSEL && h != done))) { done = h; r = select_resolution(h); }
    return r;
}

/* The dialog also sets up the game's options, so it still opens, but invisible, and its "Start" is pressed at once.
   Only the first time, and only if a resolution is selected; otherwise it shows up as usual. */
#define DIALOG_START 123
#define ID_START 0x4AE
static INT_PTR (WINAPI *rDialogBoxParam)(HINSTANCE, LPCSTR, HWND, DLGPROC, LPARAM);
static DLGPROC g_dialog;
static BOOL CALLBACK find_resolution(HWND h, LPARAM l)
{
    if (GetDlgCtrlID(h) != ID_RESOLUTION) return TRUE;
    *(int *)l = (int)rSendMessage(h, CB_GETCURSEL, 0, 0);
    return FALSE;
}
static INT_PTR CALLBACK skip_dialog(HWND h, UINT m, WPARAM w, LPARAM l)
{
    INT_PTR r = g_dialog(h, m, w, l);
    if (m == WM_INITDIALOG) {
        HWND start = GetDlgItem(h, ID_START); int sel = CB_ERR;
        EnumChildWindows(h, find_resolution, (LPARAM)&sel);
        if (start && sel >= 0) {
            SetWindowLongA(h, GWL_EXSTYLE, (GetWindowLongA(h, GWL_EXSTYLE) & ~WS_EX_APPWINDOW) | WS_EX_LAYERED | WS_EX_TOOLWINDOW);
            SetLayeredWindowAttributes(h, 0, 0, LWA_ALPHA);
            PostMessageA(h, WM_COMMAND, MAKEWPARAM(ID_START, BN_CLICKED), (LPARAM)start);
            lg("startup dialog skipped");
        } else lg("startup dialog left open: start button %p, resolution %d", start, sel);
    }
    return r;
}
static INT_PTR WINAPI hDialogBoxParam(HINSTANCE inst, LPCSTR t, HWND parent, DLGPROC proc, LPARAM l)
{
    if (t != MAKEINTRESOURCEA(DIALOG_START) || g_dialog) return rDialogBoxParam(inst, t, parent, proc, l);
    g_dialog = proc;
    return rDialogBoxParam(inst, t, parent, skip_dialog, l);
}

/* ---- resolution, field of view and interface size (RenderWare 3.10) ------------------------------------ */
/* Replaces 1024x768x32 in the table { width, height, depth } x 6. There are three copies: the first one is compared with
   the display modes of Windows and stays, so any size can be used; the others give the name and the size of the picture. */
static void patch_tables(void)
{
    static const DWORD tab[18] = { 640,480,16, 800,600,16, 1024,768,16, 640,480,32, 800,600,32, 1024,768,32 };
    BYTE *b = (BYTE *)GetModuleHandleA(NULL), *p, *e; DWORD o, v[2]; int i, k, n = 0;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew); IMAGE_SECTION_HEADER *s = IMAGE_FIRST_SECTION(nt);
    v[0] = cfg.w; v[1] = cfg.h;
    for (i = 0; i < nt->FileHeader.NumberOfSections; i++, s++) {
        if (s->Characteristics & IMAGE_SCN_MEM_EXECUTE) continue;
        p = b + s->VirtualAddress; e = p + s->Misc.VirtualSize - sizeof tab;
        for (; p <= e; p += 4) {
            for (k = 0; k < 18 && ((DWORD *)p)[k] == tab[k]; k++) { }
            if (k < 18 || !n++) continue;
            VirtualProtect(p + 60, 8, PAGE_READWRITE, &o); memcpy(p + 60, v, 8); VirtualProtect(p + 60, 8, o, &o);
        }
    }
    lg("resolution tables: %d of 3", n);
}

/* The Direct3D 7 runtime refuses render targets beyond 2048 pixels: "mov eax,800h / cmp [width],eax / ja" (twice). */
static void raise_d3d_limit(void)
{
    static int done; BYTE *b = (BYTE *)GetModuleHandleA("d3dim700.dll"), *p, *e; int n = 0, k; DWORD o; IMAGE_NT_HEADERS *nt;
    if (done || !b) return;
    done = 1; nt = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew);
    p = b + nt->OptionalHeader.BaseOfCode; e = p + nt->OptionalHeader.SizeOfCode - 24;
    for (; p < e; p++) {
        if (p[0] != 0xB8 || *(DWORD *)(p + 1) != 0x800 || p[5] != 0x39) continue;
        k = p[6] == 0x45 ? 8 : p[6] == 0x85 ? 11 : 0;                               /* cmp [ebp+disp8/32],eax */
        if (!k || p[k] != 0x0F || p[k + 1] != 0x87) continue;                         /* ja */
        VirtualProtect(p + 1, 4, PAGE_EXECUTE_READWRITE, &o); *(DWORD *)(p + 1) = 0x4000; VirtualProtect(p + 1, 4, o, &o); n++;
    }
    lg("Direct3D size limit raised at %d places", n);
}

static BYTE **g_rw;                 /* RenderWare engine instance; its first member is the current camera */
static int on_main(const BYTE *cam) /* does this camera draw the game's picture (and not a texture)? */
{
    const BYTE *r = cam ? *(BYTE **)(cam + 0x60) : NULL;
    return r && g_gw > 0 && *(int *)(r + 0x0C) == g_gw && *(int *)(r + 0x10) == g_gh;
}

/* RwCameraSetViewWindow(camera, {x,y}): half the size of the view at distance 1. The game always asks for 1 x 0.75
   (90 degrees across at 4:3). By default the height stays and the width follows the aspect ratio; another angle
   changes both. All angles are horizontal ones for the current picture. */
static BYTE *g_cam; static float g_view_x, g_view_y;
static double fov_auto(void) { return 2 * atan(0.75 * g_gw / g_gh) * 57.29577951; }
static double fov_now(void) { return cfg.fov ? cfg.fov : fov_auto(); }
static void *(__cdecl *rSetViewWindow)(BYTE *, const float *);
static void *__cdecl hSetViewWindow(BYTE *cam, const float *v)
{
    float w[2]; double k;
    if (!on_main(cam)) return rSetViewWindow(cam, v);
    g_cam = cam; g_view_x = v[0]; g_view_y = v[1];
    k = tan(fov_now() / 2 / 57.29577951) / (0.75 * g_gw / g_gh);
    w[0] = (float)(v[0] * k * 0.75 * g_gw / g_gh); w[1] = (float)(v[1] * k);
    return rSetViewWindow(cam, w);
}
static void fov_apply(void) { float v[2]; v[0] = g_view_x; v[1] = g_view_y; if (g_cam && on_main(g_cam)) hSetViewWindow(g_cam, v); }

/* Constructor of the main camera: it keeps the picture size at +13Ch/+140h, where the whole interface reads it. */
static void *(__fastcall *rCamera)(BYTE *, void *, void *, int *);
static void *__fastcall hCamera(BYTE *self, void *edx, void *a, int *p)
{
    void *r;
    if (p[2] != g_gw || p[3] != g_gh) set_size(p[2], p[3]);
    r = rCamera(self, edx, a, p);
    *(int *)(self + 0x13C) = g_vw; *(int *)(self + 0x140) = g_vh;
    return r;
}

/* RwIm2DRender(Indexed)Primitive: 2D vertices (x, y, z, rhw, colour, specular, u, v) come in interface pixels. */
static float *scaled(const float *v, int n)
{
    static float *buf; static int cap; int i; float sx, sy;
    if (n <= 0 || g_vw == g_gw || !g_rw || !on_main(*(BYTE **)*g_rw)) return NULL;
    if (n > cap) { float *t = (float *)realloc(buf, (n + 256) * 32); if (!t) return NULL; buf = t; cap = n + 256; }
    memcpy(buf, v, n * 32); sx = (float)g_gw / g_vw; sy = (float)g_gh / g_vh;
    for (i = 0; i < n; i++) { buf[i * 8] *= sx; buf[i * 8 + 1] *= sy; }
    return buf;
}
static void im2d_log(void *ret, const float *v, int n)
{
    static void *seen[48]; static int cnt; int i; float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
    if (!cfg.log || cnt == 48) return;
    for (i = 0; i < cnt; i++) if (seen[i] == ret) return;
    seen[cnt++] = ret;
    for (i = 0; i < n; i++) { x0 = min(x0, v[i * 8]); x1 = max(x1, v[i * 8]); y0 = min(y0, v[i * 8 + 1]); y1 = max(y1, v[i * 8 + 1]); }
    lg("2D from %p: %d vertices, %.0f,%.0f - %.0f,%.0f, main %d", ret, n, x0, y0, x1, y1, g_rw ? on_main(*(BYTE **)*g_rw) : -1);
}
static int (__cdecl *rIm2D)(int, const float *, int);
static int (__cdecl *rIm2DIndexed)(int, const float *, int, const WORD *, int);
static int __cdecl hIm2D(int p, const float *v, int n) { float *s; im2d_log(_ReturnAddress(), v, n); s = scaled(v, n); return rIm2D(p, s ? s : v, n); }
static int __cdecl hIm2DIndexed(int p, const float *v, int n, const WORD *x, int m) { float *s; im2d_log(_ReturnAddress(), v, n); s = scaled(v, n); return rIm2DIndexed(p, s ? s : v, n, x, m); }

static void patch_hud(void)
{
    BYTE *b = (BYTE *)GetModuleHandleA(NULL), *p, *e, *hit[7][8]; int n[7] = { 0 }, i, k, ok = 0; DWORD o;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew);
    float *f; DWORD size = nt->OptionalHeader.SizeOfImage;
    p = b + nt->OptionalHeader.BaseOfCode; e = p + nt->OptionalHeader.SizeOfCode - 16;
    for (; p < e; p++) {
        if (!((p[0] == 0xD9 && p[1] == 0x05) || (p[0] == 0xD8 && p[1] == 0x0D))) continue;          /* fld / fmul [constant] */
        f = *(float **)(p + 2);
        if ((BYTE *)f < b || (BYTE *)f > b + size - 4) continue;
        if (p[0] == 0xD9 && p[6] == 0x8B && p[7] == 0x40 && p[8] == 0x58) continue;                  /* a 0.71 that is no height */
        for (i = 0; i < 7; i++) if (*f == hud_def[i].v) { if (n[i] < 8) hit[i][n[i]] = p + 2; n[i]++; }
    }
    for (i = 0; i < 7; i++) ok += n[i] == hud_def[i].refs;
    lg("duel display: %d of 7 heights found (%d %d %d %d %d %d %d)", ok, n[0], n[1], n[2], n[3], n[4], n[5], n[6]);
    if (ok < 7) return;
    for (i = 0; i < 7; i++) for (k = 0; k < n[i]; k++) {
        VirtualProtect(hit[i][k], 4, PAGE_EXECUTE_READWRITE, &o); *(float **)hit[i][k] = &g_hud[i]; VirtualProtect(hit[i][k], 4, o, &o);
    }
}

static void patch_picture(void)
{
    static const short view[] = { 0x53, 0x8B,0x5C,0x24,0x08, 0x83,0xEC,0x08, 0x8B,0x44,0x24,0x14, 0x8B,0x10, 0x89,0x53,0x68, 0x8B,0x40,0x04, 0x89,0x43,0x6C };
    static const short cam[] = { 0xB8,-1,-1,-1,-1, 0xE8,-1,-1,-1,-1, 0x83,0xEC,0x14, 0x53, 0x56, 0x57, 0x8B,0xD9, 0x6A,0x02, 0x89,0x5D,0xF0, 0xE8,-1,-1,-1,-1, 0x8B,0x45,0x08, 0x33,0xF6, 0x89,0x43,0x0C };
    static const short prim[] = { 0x83,0xEC,0x10, 0x8B,0x44,0x24,0x1C, 0x8B,0x54,0x24,0x18, 0x8B,0x4C,0x24,0x14, 0x89,0x44,0x24,0x08, 0x89,0x54,0x24,0x04, 0xA1,-1,-1,-1,-1, 0x89,0x0C,0x24, 0xFF,0x50,0x30 };
    static const short idx[] = { 0x83,0xEC,0x20, 0xA1,-1,-1,-1,-1, 0x8B,0x54,0x24,0x24, 0x8B,0x4C,0x24,0x28, 0x89,0x7C,0x24,0x18, 0x8B,0x7C,0x24,0x34, 0x89,0x74,0x24,0x1C, 0x8B,0x74,0x24,0x30, 0x89,0x14,0x24, 0x8B,0x54,0x24,0x2C, 0x8B,0x40,0x34 };
    BYTE *pv = find(view, sizeof view / 2), *pc = find(cam, sizeof cam / 2), *pp = find(prim, sizeof prim / 2), *pi = find(idx, sizeof idx / 2);
    BYTE *b = (BYTE *)GetModuleHandleA(NULL), *p, *e, *call = NULL; int n = 0; DWORD o;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew);
    if (pc) for (p = b + nt->OptionalHeader.BaseOfCode, e = p + nt->OptionalHeader.SizeOfCode - 5; p < e; p++)
        if (*p == 0xE8 && p + 5 + *(int *)(p + 1) == pc) { call = p; n++; }
    lg("view window %p, camera %p (%d calls), 2D %p %p", pv, pc, n, pp, pi);
    if (!pv || n != 1 || !pp || !pi) { cfg.uisize = 0; cfg.menukey = 0; lg("unknown game version: interface and field of view left alone"); return; }
    patch_hud();
    g_rw = *(BYTE ***)(pp + 24);
    *(void **)&rSetViewWindow = detour(pv, 8, hSetViewWindow);
    *(void **)&rIm2D = detour(pp, 7, hIm2D);
    *(void **)&rIm2DIndexed = detour(pi, 8, hIm2DIndexed);
    *(void **)&rCamera = pc;
    VirtualProtect(call + 1, 4, PAGE_EXECUTE_READWRITE, &o); *(DWORD *)(call + 1) = (DWORD)((BYTE *)hCamera - (call + 5)); VirtualProtect(call + 1, 4, o, &o);
}

/* ---- mouse ---------------------------------------------------------------------------------------------- */
/* The game takes the mouse counts of one picture as a turning speed, limits that and multiplies it by the time of the
   picture afterwards. So the turn per count falls with the frame rate (half at 120, a quarter at 240 fps), and while
   walking a fixed amount is taken off every picture, which swallows slow vertical movement. The counts are handed out as
   a real speed instead, in units of "counts per 1/60 s": exactly the original at 60 fps, the same turn at any other rate.
   Every count is spread over 1/60 s, so a burst in one short picture does not run into the limit; nothing gets lost. */
#define UNIT (1.0 / 60)
static struct Spread { void *filter; int n; struct { double left, count; } q[32]; } g_spread[8];
static float *g_clock;                                              /* game clock: +0x0C = seconds of this picture */
static BYTE *g_first[2];                                            /* return addresses of the two calls for the horizontal axis */
static float __cdecl mouse_speed(void *filter, float count, float *clock, BYTE *from)
{
    static int next; struct Spread *m = NULL; int i, k; double dt, sum = 0;
    if (from == g_first[0] || from == g_first[1]) g_clock = clock;  /* the vertical axis comes second and has it overwritten */
    if (!g_clock) return count;
    for (i = 0; i < 8; i++) if (g_spread[i].filter == filter) m = &g_spread[i];
    if (!m) { m = &g_spread[next++ % 8]; m->filter = filter; m->n = 0; }
    if (count) {
        if (m->n == 32) { m->q[31].count += count; m->q[31].left = UNIT; }
        else { m->q[m->n].count = count; m->q[m->n++].left = UNIT; }
    }
    dt = g_clock[3];
    if (dt <= 0) return 0;                                          /* keep them for the next picture */
    for (i = k = 0; i < m->n; i++) {
        double t = min(dt, m->q[i].left);
        sum += m->q[i].count * t / UNIT; m->q[i].left -= t;
        if (m->q[i].left > 1e-6) m->q[k++] = m->q[i];
    }
    m->n = k;
    return (float)(sum * UNIT / dt);
}
static BYTE *g_filter;
__declspec(naked) static void hFilter(void)                         /* thiscall filter(float count); ebp+8 of the caller = clock */
{
    __asm {
        push ecx
        push dword ptr [esp+4]
        push dword ptr [ebp+8]
        push dword ptr [esp+16]
        push ecx
        call mouse_speed
        add esp, 16
        pop ecx
        fstp dword ptr [esp+4]
        jmp g_filter
    }
}
static void patch_mouse(void)
{
    static const short avg[] = { 0x55, 0x8B,0xEC, 0x8B,0x41,0x08, 0xD9,0x45,0x08, 0x8B,0x11, 0xD9,0x1C,0x82, 0xFF,0x41,0x08, 0x8B,0x41,0x04, 0x8B,0x51,0x08, 0x3B,0xD0, 0x89,0x45,0x08, 0x75,0x04 };
    BYTE *b = (BYTE *)GetModuleHandleA(NULL), *p, *e, *call[8]; int n = 0, i; DWORD o;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(b + ((IMAGE_DOS_HEADER *)b)->e_lfanew);
    if (!cfg.mousefix) return;
    g_filter = find(avg, sizeof avg / 2);
    if (g_filter) for (p = b + nt->OptionalHeader.BaseOfCode, e = p + nt->OptionalHeader.SizeOfCode - 5; p < e; p++)
        if (*p == 0xE8 && p + 5 + *(int *)(p + 1) == g_filter && n < 8) call[n++] = p;
    lg("mouse filter %p, %d of 4 places", g_filter, n);
    if (n != 4) return;
    g_first[0] = call[0] + 5; g_first[1] = call[2] + 5;
    for (i = 0; i < n; i++) { VirtualProtect(call[i] + 1, 4, PAGE_EXECUTE_READWRITE, &o); *(DWORD *)(call[i] + 1) = (DWORD)((BYTE *)hFilter - (call[i] + 5)); VirtualProtect(call[i] + 1, 4, o, &o); }
}

/* ---- jump energy ---------------------------------------------------------------------------------------- */
/* While a fairy touches the ground every picture adds (int)(milliseconds * rate). At high frame rates the cut off part is
   large, and the ground is only noticed in some of the pictures (40 % at 545 fps), so the energy comes back at half the
   speed. Here the time since the last picture with ground contact counts, up to 50 ms, and the rest is kept.
   Two places: fairy in edi and clock in ebx, or fairy in eax and clock at ebp+8. */
static int __cdecl keep_rest(BYTE *fairy, const int *clock, double v)
{
    static struct { BYTE *fairy; int last; double rest; } s[16]; static int next; int i, n, t = clock[0], ms = clock[2];
    for (i = 0; i < 16 && s[i].fairy != fairy; i++) ;
    if (i == 16) { i = next++ % 16; s[i].fairy = fairy; s[i].rest = 0; s[i].last = t - ms; }
    if (t - s[i].last > ms && t - s[i].last <= 50) v = (double)(t - s[i].last) * *(float *)(fairy + 0xCC);
    s[i].last = t; v += s[i].rest; n = (int)v; s[i].rest = v - n;
    return n;
}
__declspec(naked) static void hEnergyEdi(void) { __asm { sub esp, 8
 fstp qword ptr [esp]
 push ebx
 push edi
 call keep_rest
 add esp, 16
 ret } }
__declspec(naked) static void hEnergyEax(void) { __asm { sub esp, 8
 fstp qword ptr [esp]
 push dword ptr [ebp+8]
 push eax
 call keep_rest
 add esp, 16
 ret } }
static void patch_energy(void)
{
    static const short a[] = { 0xDF,0x6D,0xF4, 0xD8,0x8F,0xCC,0x00,0x00,0x00, 0xE8,-1,-1,-1,-1, 0x50, 0x8B,0xCF, 0xE8 };
    static const short b[] = { 0xDF,0x6D,0xEC, 0xD8,0x88,0xCC,0x00,0x00,0x00, 0xE8,-1,-1,-1,-1, 0x8B,0x4D,0xF4, 0x50, 0xE8 };
    BYTE *p[2]; int i; DWORD o;
    if (!cfg.energyfix) return;
    p[0] = find(a, sizeof a / 2); p[1] = find(b, sizeof b / 2);
    lg("jump energy %p %p", p[0], p[1]);
    for (i = 0; i < 2; i++) if (p[i]) { BYTE *c = p[i] + 9; VirtualProtect(c + 1, 4, PAGE_EXECUTE_READWRITE, &o); *(DWORD *)(c + 1) = (DWORD)((BYTE *)(i ? hEnergyEax : hEnergyEdi) - (c + 5)); VirtualProtect(c + 1, 4, o, &o); }
}

/* ---- models at the edge of the picture ----------------------------------------------------------------- */
/* Before the game draws a placed model it tests a sphere against the view. The radius of that sphere is half the height
   or half the depth of the model, whichever is larger; the width is forgotten. Wide models vanished while they were still
   in the picture, also at 4:3 (the glass of the kitchen cabinet: 0.56 instead of 1.49). Before a model is left out, the
   spheres which the engine itself keeps for its parts (RpAtomicGetWorldBoundingSphere) are tested as well.
   Model object: clump at +0, sphere at +38h. Clump: list of atomics at +8, linked at +40h of each atomic. */
static int (__fastcall *rSeen)(void *cam, void *edx, const BYTE *sphere);
static int (__cdecl *rInView)(void *cam, const float *sphere);
static const float *(__cdecl *rAtomicSphere)(BYTE *atomic);
static int __fastcall hSeen(BYTE *cam, void *edx, const BYTE *sphere)
{
    static const BYTE *told[400]; static int n; int i; const float *s, *o = (const float *)(sphere + 4);
    BYTE *clump = *(BYTE **)(sphere - 0x38), *end, *l;
    if (rSeen(cam, edx, sphere) & 255) return 1;
    if (!clump) return 0;
    end = clump + 8;
    for (l = *(BYTE **)end; l != end; l = *(BYTE **)l) {
        BYTE *atomic = l - 0x40;
        if (!(atomic[2] & 4) || !(s = rAtomicSphere(atomic)) || !rInView(*(void **)(cam + 0x18), s)) continue;
        for (i = 0; i < n && told[i] != clump; i++) ;
        if (i == n && n < 400) { told[n++] = clump; lg("model kept: tested at %.2f %.2f %.2f r %.2f, really at %.2f %.2f %.2f r %.2f", o[0], o[1], o[2], o[3], s[0], s[1], s[2], s[3]); }
        return 1;
    }
    return 0;
}
static void patch_edge(void)
{
    static const short a[] = { 0x8B,0x43,0x18, 0x8B,0x4B,0x38, 0x83,0xC0,0x38, 0x50, 0xE8,-1,-1,-1,-1, 0x84,0xC0, 0x0F,0x84 };
    static const short b[] = { 0x57, 0x56, 0x55, 0x53, 0x8B,0x5C,0x24,0x14, 0x83,0xEC,0x14, 0x8B,0x43,0x4C, 0x8B,0x6B,0x04, 0xA8,0x02, 0x0F,0x84 }; /* RpAtomicGetWorldBoundingSphere */
    BYTE *p, *q; DWORD o;
    if (!cfg.edgefix) return;
    p = find(a, sizeof a / 2); q = find(b, sizeof b / 2);
    lg("models at the edge %p %p", p, q);
    if (!p || !q) return;
    p += 10; *(BYTE **)&rAtomicSphere = q; q = p + 5 + *(int *)(p + 1); *(BYTE **)&rSeen = q;
    if (q[0x2E] != 0xE8) return;
    *(BYTE **)&rInView = q + 0x33 + *(int *)(q + 0x2F);    /* RwCameraFrustumTestSphere */
    VirtualProtect(p + 1, 4, PAGE_EXECUTE_READWRITE, &o); *(DWORD *)(p + 1) = (DWORD)((BYTE *)hSeen - (p + 5)); VirtualProtect(p + 1, 4, o, &o);
}

/* ---- depth buffer --------------------------------------------------------------------------------------- */
/* Direct3D offers the depth formats one by one to a callback of the game, which keeps the smallest one from 16 bits on.
   Ours keeps the one with the most depth bits up to 24, without a stencil part if there is a choice. */
typedef struct { DWORD found, unused[2]; DDPIXELFORMAT format; } DepthChoice;
static DDPIXELFORMAT g_depth16;      /* for the case that the better one cannot be created */
static int depth_score(const DDPIXELFORMAT *f)
{
    int n = 0; DWORD m;
    for (m = f->dwZBitMask; m; m &= m - 1) n++;
    return !(f->dwFlags & DDPF_ZBUFFER) || n < 16 || n > 24 ? 0 : n * 4 + (f->dwFlags & DDPF_STENCILBUFFER ? 0 : 2) + (f->dwZBufferBitDepth == 32);
}
static HRESULT CALLBACK hDepthFormat(DDPIXELFORMAT *f, void *context)
{
    DepthChoice *c = (DepthChoice *)context;
    lg("depth format on offer: %lu bits, depth %08lX, stencil %08lX", f->dwZBufferBitDepth, f->dwZBitMask, f->dwStencilBitMask);
    if (f->dwZBufferBitDepth == 16 && f->dwZBitMask == 0xFFFF) g_depth16 = *f;
    if (depth_score(f) && (!c->found || depth_score(f) > depth_score(&c->format))) { c->format = *f; c->found = 1; }
    return 1;            /* D3DENUMRET_OK: next one */
}
static void patch_depth(void)
{
    static const short pat[] = { 0x53, 0x8B,0x5C,0x24,0x0C, 0x8B,0x44,0x24,0x08, 0x8B,0x13, 0x85,0xD2, 0x0F,0x84,-1,-1,-1,-1, 0x8B,0x53,0x18, 0x83,0xFA,0x10, 0x73 };
    BYTE *p; DWORD o;
    if (!cfg.depthfix) return;
    p = find(pat, sizeof pat / sizeof *pat); lg("depth format choice %p", p);
    if (!p) return;
    VirtualProtect(p, 5, PAGE_EXECUTE_READWRITE, &o); p[0] = 0xE9; *(DWORD *)(p + 1) = (DWORD)((BYTE *)hDepthFormat - (p + 5)); VirtualProtect(p, 5, o, &o);
}

/* ---- vertex data ---------------------------------------------------------------------------------------- */
/* The game hands Direct3D vertices with two texture coordinates, but fills in the second one only for models that use it.
   The rest is whatever was in that memory before: huge numbers, even NaN. A driver may drop such triangles (suspected cause of
   black holes in walls on some machines; an AMD card and the software renderer draw them all). The memory comes from RwResourcesAllocateResEntry (owner, slot, size, ...), so clear it there. */
static BYTE *(*rResEntry)(void *, void **, DWORD, DWORD, void *);
static BYTE *hResEntry(void *owner, void **slot, DWORD size, DWORD local, void *destroy)
{
    BYTE *e = rResEntry(owner, slot, size, local, destroy);
    if (e) memset(e + 0x18, 0, size);      /* behind the header */
    return e;
}
static void patch_clean(void)
{
    static const short pat[] = { 0x57, 0x56, 0x55, 0x53, 0x8B,0x6C,0x24,0x1C, 0x8B,0x74,0x24,0x18, 0x8B,0x7C,0x24,0x14, 0x83,0xEC,0x1C, 0x8B,0x44,0x24,0x3C, 0x85,0xC0, 0x75,-1, 0x8D,0x45,0x18 };
    BYTE *p, *c; DWORD o;
    if (!cfg.cleanfix) return;
    p = find(pat, sizeof pat / sizeof *pat); lg("vertex memory %p", p);
    if (!p || !(c = (BYTE *)VirtualAlloc(NULL, 32, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE))) return;
    memcpy(c, p, 8); c[8] = 0xE9; *(DWORD *)(c + 9) = (DWORD)(p + 8 - (c + 13)); *(BYTE **)&rResEntry = c;      /* the first five instructions, then on in the game */
    VirtualProtect(p, 8, PAGE_EXECUTE_READWRITE, &o); p[0] = 0xE9; *(DWORD *)(p + 1) = (DWORD)((BYTE *)hResEntry - (p + 5)); VirtualProtect(p, 8, o, &o);
    FlushInstructionCache(GetCurrentProcess(), p, 8);
}

/* ---- text batching ------------------------------------------------------------------------------------- */
#define EMPTY 0x00FE01FDu           /* "nothing drawn here" in the overlay */
static IDirectDraw7 *g_dd;
static Surf *g_primary;
static struct { Surf *s, *target; Surf *tex; int w, h, tw, th, xw, xh, pending; RECT dirty; DDSURFACEDESC2 map; } ov;   /* tw,th: target size; tex (xw,xh): GPU copy */
#define NOTHING (ov.tex ? 0 : EMPTY)

static RECT enlarge(const RECT *r, int w, int h, int tw, int th)
{
    RECT o; o.left = MulDiv(r->left, tw, w); o.right = MulDiv(r->right, tw, w); o.top = MulDiv(r->top, th, h); o.bottom = MulDiv(r->bottom, th, h);
    return o;
}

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
        for (x = r->left; x < r->right; x++) p[x] = NOTHING;
    }
}

static int ov_lock(void)
{
    memset(&ov.map, 0, sizeof ov.map); ov.map.dwSize = sizeof ov.map;
    return rLock(ov.s, NULL, &ov.map, DDLOCK_WAIT, NULL) == DD_OK;
}

/* The enlarged interface is drawn by the graphics card as one textured rectangle. */
static void *g_dev; static void **g_devfn;      /* Direct3D device and its original function table */
static int g_nogpu;
#define DEV(n, ...) ((HRESULT (WINAPI *)(void *, __VA_ARGS__))g_devfn[n])
#define DEV0(n) ((HRESULT (WINAPI *)(void *))g_devfn[n])
static int gpu_rect(Surf *target, int tw, int th, Surf *tex, int xw, int xh, const RECT *r, const float *to, int smooth)
{
    static const DWORD rs[][2] = { {7,0},{8,3},{9,2},{14,0},{15,0},{19,2},{20,6},{22,1},{27,1},{28,0},{29,0},{41,0},{52,0},{136,1},{137,0},{128,0} };
    static const DWORD ts[][2] = { {1,2},{2,2},{4,2},{5,2},{11,0},{13,3},{14,3},{18,1},{24,0} };
    struct { float x, y, z, w, u, v; } q[4]; struct { DWORD x, y, w, h; float n, f; } vp; Surf *rt = NULL; DWORD block = 0; HRESULT hr; int i;
    if (DEV(9, Surf **)(g_dev, &rt) != DD_OK || !rt) return 0;
    rt->lpVtbl->Release(rt); if (rt != target) return 0;
    if (DEV(42, DWORD, DWORD *)(g_dev, 1, &block) != DD_OK) return 0;                               /* all states */
    vp.x = vp.y = 0; vp.w = tw; vp.h = th; vp.n = 0; vp.f = 1; DEV(13, void *)(g_dev, &vp);
    for (i = 0; i < sizeof rs / sizeof *rs; i++) DEV(20, DWORD, DWORD)(g_dev, rs[i][0], rs[i][1]);  /* no depth, fog, light; one / inverse alpha */
    for (i = 0; i < sizeof ts / sizeof *ts; i++) DEV(37, DWORD, DWORD, DWORD)(g_dev, 0, ts[i][0], ts[i][1]);
    DEV(37, DWORD, DWORD, DWORD)(g_dev, 0, 16, smooth ? 2 : 1); DEV(37, DWORD, DWORD, DWORD)(g_dev, 0, 17, smooth ? 2 : 1);
    DEV(37, DWORD, DWORD, DWORD)(g_dev, 1, 1, 1); DEV(37, DWORD, DWORD, DWORD)(g_dev, 1, 4, 1);
    DEV(35, DWORD, Surf *)(g_dev, 0, tex);
    for (i = 0; i < 4; i++) {
        q[i].x = to[i & 1 ? 2 : 0] - 0.5f; q[i].y = to[i > 1 ? 3 : 1] - 0.5f; q[i].z = 0; q[i].w = 1;
        q[i].u = (float)(i & 1 ? r->right : r->left) / xw; q[i].v = (float)(i > 1 ? r->bottom : r->top) / xh;
    }
    hr = DEV(25, DWORD, DWORD, void *, DWORD, DWORD)(g_dev, 5, 0x104, q, 4, 0);
    if (hr != DD_OK && DEV0(5)(g_dev) == DD_OK) {                                                    /* outside of a scene */
        hr = DEV(25, DWORD, DWORD, void *, DWORD, DWORD)(g_dev, 5, 0x104, q, 4, 0); DEV0(6)(g_dev);
    }
    DEV(39, DWORD)(g_dev, block); DEV(41, DWORD)(g_dev, block);
    if (hr != DD_OK) lg("interface drawing failed %08lX", hr);
    return hr == DD_OK;
}
static int gpu_draw(void)
{
    RECT r = ov.dirty, c, all; float to[4];
    SetRect(&all, 0, 0, ov.w, ov.h); InflateRect(&r, 1, 1); IntersectRect(&r, &r, &all);         /* one empty pixel around */
    c = r; InflateRect(&c, 1, 1); IntersectRect(&c, &c, &all);                                 /* smoothing reads one further: must not be an old one */
    if (rBlt(ov.tex, &c, ov.s, &c, DDBLT_WAIT, NULL) != DD_OK) return 0;
    to[0] = (float)r.left * ov.tw / ov.w; to[2] = (float)r.right * ov.tw / ov.w; to[1] = (float)r.top * ov.th / ov.h; to[3] = (float)r.bottom * ov.th / ov.h;
    return gpu_rect(ov.target, ov.tw, ov.th, ov.tex, ov.xw, ov.xh, &r, to, cfg.uismooth);
}
static Surf *gpu_texture(int w, int h, int *xw, int *xh)
{
    DDSURFACEDESC2 d; Surf *t = NULL; HRESULT hr;
    memset(&d, 0, sizeof d); d.dwSize = sizeof d; d.dwFlags = DDSD_CAPS | DDSD_WIDTH | DDSD_HEIGHT | DDSD_PIXELFORMAT;
    for (d.dwWidth = 256; (int)d.dwWidth < w; d.dwWidth *= 2) { }
    for (d.dwHeight = 256; (int)d.dwHeight < h; d.dwHeight *= 2) { }
    d.ddsCaps.dwCaps = DDSCAPS_TEXTURE | DDSCAPS_VIDEOMEMORY; d.ddpfPixelFormat.dwSize = sizeof d.ddpfPixelFormat;
    d.ddpfPixelFormat.dwFlags = DDPF_RGB | DDPF_ALPHAPIXELS; d.ddpfPixelFormat.dwRGBBitCount = 32;
    d.ddpfPixelFormat.dwRBitMask = 0xFF0000; d.ddpfPixelFormat.dwGBitMask = 0xFF00; d.ddpfPixelFormat.dwBBitMask = 0xFF; d.ddpfPixelFormat.dwRGBAlphaBitMask = 0xFF000000;
    hr = rCreateSurface(g_dd, &d, &t, NULL);
    if (hr != DD_OK) { d.ddsCaps.dwCaps = DDSCAPS_TEXTURE; hr = rCreateSurface(g_dd, &d, &t, NULL); }
    if (hr != DD_OK) { lg("interface texture %lux%lu failed %08lX", d.dwWidth, d.dwHeight, hr); return NULL; }
    *xw = d.dwWidth; *xh = d.dwHeight;
    return t;
}

static void ov_drop(void)
{
    if (ov.s) { rUnlock(ov.s, NULL); ov.s->lpVtbl->Release(ov.s); }
    if (ov.tex) ov.tex->lpVtbl->Release(ov.tex);
    memset(&ov, 0, sizeof ov);
}

static int ov_prepare(Surf *target, const DDSURFACEDESC2 *td)
{
    DDSURFACEDESC2 d; DDCOLORKEY k; RECT all;
    int w = td->dwWidth, h = td->dwHeight;
    if (w == g_gw && h == g_gh) { w = g_vw; h = g_vh; }
    ov.tw = td->dwWidth; ov.th = td->dwHeight;
    if (ov.s && ov.w == w && ov.h == h) { ov.target = target; return 1; }
    ov_drop();
    ov.tw = td->dwWidth; ov.th = td->dwHeight;
    memset(&d, 0, sizeof d); d.dwSize = sizeof d;
    d.dwFlags = DDSD_CAPS | DDSD_WIDTH | DDSD_HEIGHT | DDSD_PIXELFORMAT;
    d.dwWidth = w; d.dwHeight = h; d.ddpfPixelFormat = td->ddpfPixelFormat;
    d.ddsCaps.dwCaps = DDSCAPS_OFFSCREENPLAIN | DDSCAPS_SYSTEMMEMORY;
    if (!g_dd) return 0;
    if (ov.tw == g_gw && ov.th == g_gh && w != ov.tw && !g_nogpu && g_dev && td->ddpfPixelFormat.dwRBitMask == 0xFF0000 && (ov.tex = gpu_texture(w, h, &ov.xw, &ov.xh)) != NULL) {
        d.ddpfPixelFormat.dwFlags = DDPF_RGB | DDPF_ALPHAPIXELS; d.ddpfPixelFormat.dwRGBAlphaBitMask = 0xFF000000;
    }
    if (rCreateSurface(g_dd, &d, &ov.s, NULL) != DD_OK) { ov.s = NULL; ov_drop(); return 0; }
    k.dwColorSpaceLowValue = k.dwColorSpaceHighValue = EMPTY;
    ov.s->lpVtbl->SetColorKey(ov.s, DDCKEY_SRCBLT, &k);
    if (!ov_lock()) { ov.s->lpVtbl->Release(ov.s); ov.s = NULL; ov_drop(); return 0; }
    ov.w = w; ov.h = h; ov.tw = td->dwWidth; ov.th = td->dwHeight; ov.target = target;
    SetRect(&all, 0, 0, ov.w, ov.h); ov_fill(&all);
    lg("text overlay %dx%d%s", ov.w, ov.h, ov.tex ? " on the graphics card" : "");
    return 1;
}

/* Upload what has been collected. Called before anything else touches the target. */
static void __cdecl flush(void)
{
    double t; HRESULT hr; RECT to;
    if (!ov.pending) return;
    t = now(); ov.pending = 0;
    rUnlock(ov.s, NULL);
    to = enlarge(&ov.dirty, ov.w, ov.h, ov.tw, ov.th);
    if (ov.tex) {
        if (!gpu_draw()) g_nogpu = 1;
        if (ov_lock()) ov_fill(&ov.dirty); else { ov.s->lpVtbl->Release(ov.s); ov.s = NULL; ov_drop(); }
        if (g_nogpu) { lg("back to DirectDraw for the interface"); ov_drop(); }
        g_flushes++; g_flushms += now() - t;
        return;
    }
    hr = rBlt(ov.target, &to, ov.s, &ov.dirty, DDBLT_WAIT | DDBLT_KEYSRC, NULL);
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
    if (dd.dwWidth == (DWORD)g_gw && dd.dwHeight == (DWORD)g_gh) {
        if (sd.dwWidth == dd.dwWidth && sd.dwHeight == dd.dwHeight && g_gw > 1024) return 0;   /* copy of the whole picture */
        dd.dwWidth = g_vw; dd.dwHeight = g_vh;
        if (d.right > g_vw) { s.right -= d.right - g_vw; d.right = g_vw; }
        if (d.bottom > g_vh) { s.bottom -= d.bottom - g_vh; d.bottom = g_vh; }
        w = d.right - d.left; h = d.bottom - d.top;
        if (w <= 0 || h <= 0) return 1;                                                         /* outside of the interface */
    }
    if (w <= 0 || h <= 0 || w != s.right - s.left || h != s.bottom - s.top) return 0;
    if (d.left < 0 || d.top < 0 || d.right > (LONG)dd.dwWidth || d.bottom > (LONG)dd.dwHeight) return 0;
    if (s.left < 0 || s.top < 0 || s.right > (LONG)sd.dwWidth || s.bottom > (LONG)sd.dwHeight) return 0;
    if (keyed) {
        if (src->lpVtbl->GetColorKey(src, DDCKEY_SRCBLT, &k) != DD_OK || k.dwColorSpaceLowValue != k.dwColorSpaceHighValue) return 0;
        key = k.dwColorSpaceLowValue;
    }
    if (ov.pending && ov.target != dst) flush();
    if (dst->lpVtbl->GetSurfaceDesc(dst, &dd) != DD_OK || !ov_prepare(dst, &dd)) return 0;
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
            b[x] = ov.tex ? c | 0xFF000000 : c == EMPTY ? c ^ 1 : c;
        }
    }
    rUnlock(src, NULL);
    if (ov.pending) UnionRect(&ov.dirty, &ov.dirty, &d); else { ov.dirty = d; ov.pending = 1; }
    g_batched++;
    return 1;
}

/* ---- menu over the running game ------------------------------------------------------------------------ */
/* A list of entries; so far only the field of view. Up/Down selects, Left/Right changes, Backspace resets. */
static struct { int open, sel, dirty; double held; Surf *tex; int w, h, xw, xh; } mn;
typedef struct { const wchar_t *de, *en; void (*step)(int dir); void (*reset)(void); void (*text)(wchar_t *, int); double (*pos)(void); } Entry;

static int fov_lo(void) { return max(60, (int)(fov_auto() + 0.5) - 30); }
static int fov_hi(void) { return min(150, (int)(fov_auto() + 0.5) + 20); }
static void fov_step(int dir) { int a = (int)(fov_auto() + 0.5), v = (cfg.fov ? cfg.fov : a) + dir; v = max(fov_lo(), min(fov_hi(), v)); cfg.fov = v == a ? 0 : v; fov_apply(); }
static void fov_reset(void) { cfg.fov = 0; fov_apply(); }
static void fov_text(wchar_t *t, int n) { swprintf_s(t, n, cfg.fov ? L"%d\u00B0" : cfg.german ? L"%d\u00B0  Standard" : L"%d\u00B0  default", (int)(fov_now() + 0.5)); }
static double fov_pos(void) { return (fov_now() - fov_lo()) / (fov_hi() - fov_lo()); }
static const Entry g_entries[] = { { L"Sichtfeld", L"Field of view", fov_step, fov_reset, fov_text, fov_pos } };
#define ENTRIES (int)(sizeof g_entries / sizeof *g_entries)

static void menu_drop(void) { if (mn.tex) mn.tex->lpVtbl->Release(mn.tex); mn.tex = NULL; mn.dirty = 1; }

static void menu_save(void)
{
    char t[16]; sprintf_s(t, sizeof t, "%d", cfg.fov);
    g_saved = cfg.fov;
    lg("field of view %d saved: %d", cfg.fov, WritePrivateProfileStringA("Display", "Fov", t, g_ini));
}

static void menu_keys(void)
{
    static const int vk[5] = { VK_LEFT, VK_RIGHT, VK_UP, VK_DOWN, VK_BACK }; static int was[6]; int now_[6], i; double t = now();
    if (!cfg.menukey) return;
    if (GetForegroundWindow() != g_wnd) { memset(was, 0, sizeof was); return; }
    for (i = 0; i < 5; i++) now_[i] = (GetAsyncKeyState(vk[i]) & 0x8000) != 0;
    now_[5] = (GetAsyncKeyState(cfg.menukey) & 0x8000) != 0;
    if (now_[5] && !was[5]) { mn.open = !mn.open; mn.dirty = 1; }
    if (mn.open) {
        const Entry *e = &g_entries[mn.sel];
        for (i = 0; i < 2; i++) if (now_[i]) {
            if (!was[i]) { e->step(i ? 1 : -1); mn.held = t + 350; mn.dirty = 1; }
            else if (t >= mn.held) { e->step(i ? 1 : -1); mn.held = t + 45; mn.dirty = 1; }
        }
        if (now_[2] && !was[2]) { mn.sel = (mn.sel + ENTRIES - 1) % ENTRIES; mn.dirty = 1; }
        if (now_[3] && !was[3]) { mn.sel = (mn.sel + 1) % ENTRIES; mn.dirty = 1; }
        if (now_[4] && !was[4]) { e->reset(); mn.dirty = 1; }
    }
    if (cfg.fov != g_saved && !now_[0] && !now_[1]) menu_save();     /* at once, the game may be closed with the menu open */
    memcpy(was, now_, sizeof was);
}

static void menu_box(HDC dc, int l, int t, int r, int b, COLORREF c) { RECT q; HBRUSH h = CreateSolidBrush(c); SetRect(&q, l, t, r, b); FillRect(dc, &q, h); DeleteObject(h); }

/* Paints the menu with GDI and hands it to the graphics card as a texture. */
static int menu_paint(void)
{
    BITMAPINFO bi; HDC dc; HBITMAP bm; DWORD *px; HFONT big, small_; DDSURFACEDESC2 d; Surf *sys = NULL; RECT r; wchar_t t[96]; int i, x, y, ok = 0;
    double u = g_gh / 1080.0; int pad = (int)(22 * u + 0.5), row = (int)(46 * u + 0.5), line = max(1, (int)(2 * u + 0.5)), w = (int)(760 * u), h = pad * 2 + row * ENTRIES + (int)(34 * u);
    memset(&bi, 0, sizeof bi); bi.bmiHeader.biSize = sizeof bi.bmiHeader; bi.bmiHeader.biWidth = w; bi.bmiHeader.biHeight = -h; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
    dc = CreateCompatibleDC(NULL); bm = CreateDIBSection(dc, &bi, DIB_RGB_COLORS, (void **)&px, NULL, 0);
    if (!dc || !bm) { if (dc) DeleteDC(dc); return 0; }
    SelectObject(dc, bm); SetBkMode(dc, TRANSPARENT);
    big = CreateFontW(-(int)(27 * u), 0, 0, 0, FW_BOLD, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, L"Palatino Linotype");
    small_ = CreateFontW(-(int)(18 * u), 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, L"Palatino Linotype");
    menu_box(dc, 0, 0, w, h, RGB(178, 164, 132)); menu_box(dc, line, line, w - line, h - line, RGB(8, 10, 20));
    for (i = 0; i < ENTRIES; i++) {
        int top = pad + row * i, x0 = (int)(250 * u), x1 = (int)(540 * u), mid = top + row / 2, bh = (int)(7 * u), k = x0 + (int)((x1 - x0) * g_entries[i].pos());
        COLORREF c = i == mn.sel ? RGB(238, 226, 196) : RGB(150, 142, 122);
        SelectObject(dc, big); SetTextColor(dc, c);
        SetRect(&r, pad, top, x0, top + row); DrawTextW(dc, cfg.german ? g_entries[i].de : g_entries[i].en, -1, &r, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
        menu_box(dc, x0, mid - bh, x1, mid + bh, RGB(178, 164, 132)); menu_box(dc, x0 + line, mid - bh + line, x1 - line, mid + bh - line, RGB(0, 0, 0));
        menu_box(dc, k - bh, mid - bh * 2, k + bh, mid + bh * 2, RGB(8, 10, 20)); menu_box(dc, k - bh + line, mid - bh * 2 + line, k + bh - line, mid + bh * 2 - line, i == mn.sel ? RGB(46, 214, 206) : RGB(110, 130, 130));
        g_entries[i].text(t, 96); SetRect(&r, x1 + pad, top, w - pad / 2, top + row); DrawTextW(dc, t, -1, &r, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
    }
    { wchar_t key[24] = L""; LONG sc = MapVirtualKeyW(cfg.menukey, 0) << 16; GetKeyNameTextW(sc, key, 24);
      swprintf_s(t, 96, cfg.german ? L"\u2190 \u2192  \u00E4ndern        R\u00FCcktaste  Standard        %s  schlie\u00DFen" : L"\u2190 \u2192  change        Backspace  default        %s  close", key); }
    SelectObject(dc, small_); SetTextColor(dc, RGB(120, 190, 190)); SetRect(&r, pad, h - pad - (int)(24 * u), w - pad, h - pad / 2); DrawTextW(dc, t, -1, &r, DT_CENTER | DT_SINGLELINE);
    GdiFlush();
    if (!mn.tex || mn.w != w || mn.h != h) { menu_drop(); mn.w = w; mn.h = h; mn.tex = gpu_texture(w, h, &mn.xw, &mn.xh); }
    memset(&d, 0, sizeof d); d.dwSize = sizeof d; d.dwFlags = DDSD_CAPS | DDSD_WIDTH | DDSD_HEIGHT | DDSD_PIXELFORMAT; d.dwWidth = w; d.dwHeight = h;
    d.ddsCaps.dwCaps = DDSCAPS_OFFSCREENPLAIN | DDSCAPS_SYSTEMMEMORY; d.ddpfPixelFormat.dwSize = sizeof d.ddpfPixelFormat; d.ddpfPixelFormat.dwFlags = DDPF_RGB | DDPF_ALPHAPIXELS;
    d.ddpfPixelFormat.dwRGBBitCount = 32; d.ddpfPixelFormat.dwRBitMask = 0xFF0000; d.ddpfPixelFormat.dwGBitMask = 0xFF00; d.ddpfPixelFormat.dwBBitMask = 0xFF; d.ddpfPixelFormat.dwRGBAlphaBitMask = 0xFF000000;
    if (mn.tex && rCreateSurface(g_dd, &d, &sys, NULL) == DD_OK) {
        memset(&d, 0, sizeof d); d.dwSize = sizeof d;
        if (rLock(sys, NULL, &d, DDLOCK_WAIT, NULL) == DD_OK) {
            for (y = 0; y < h; y++) for (x = 0; x < w; x++) {      /* 85 % opaque, colours multiplied for the blending in use */
                DWORD c = px[y * w + x]; int e = max((c >> 16) & 255, max((c >> 8) & 255, c & 255)), a = 217 + e * 38 / 255;
                ((DWORD *)((BYTE *)d.lpSurface + y * d.lPitch))[x] = (DWORD)a << 24 | ((c >> 16) & 255) * a / 255 << 16 | ((c >> 8) & 255) * a / 255 << 8 | (c & 255) * a / 255;
            }
            rUnlock(sys, NULL); SetRect(&r, 0, 0, w, h); ok = rBlt(mn.tex, &r, sys, &r, DDBLT_WAIT, NULL) == DD_OK;
        }
        sys->lpVtbl->Release(sys);
    }
    DeleteObject(big); DeleteObject(small_); DeleteDC(dc); DeleteObject(bm);
    return ok;
}

static void menu_draw(Surf *target)
{
    RECT r; float to[4];
    if (!mn.open || !g_dev) return;
    if (mn.dirty) { if (!menu_paint()) { lg("menu could not be painted"); mn.open = 0; return; } mn.dirty = 0; }
    SetRect(&r, 0, 0, mn.w, mn.h); to[0] = (float)((g_gw - mn.w) / 2); to[1] = (float)(g_gh - mn.h - g_gh / 14); to[2] = to[0] + mn.w; to[3] = to[1] + mn.h;
    if (!gpu_rect(target, g_gw, g_gh, mn.tex, mn.xw, mn.xh, &r, to, 0)) { lg("menu could not be drawn"); mn.open = 0; }
}

/* Measuring aid (Debug/Motion=1): one line per picture with the time, the view direction and position of the main camera
   and the mouse counts the game has read since the last line. */
static void *g_mouse; static LONG g_mx, g_my;
static void motion(void)
{
    static FILE *f; static double flushed; static char buf[1 << 16]; double t = now(); const float *m;
    if (!cfg.motion || !g_cam || !*(BYTE **)(g_cam + 4)) return;
    if (!f) { if (fopen_s(&f, "ZanZarahHD_motion.csv", "w")) { cfg.motion = 0; return; } setvbuf(f, buf, _IOFBF, sizeof buf); fprintf(f, "t,yaw,pitch,x,y,z,mx,my\n"); }
    m = (const float *)(*(BYTE **)(g_cam + 4) + 0x48);                       /* world matrix of its frame: right, up, at, position */
    fprintf(f, "%.3f,%.4f,%.4f,%.4f,%.4f,%.4f,%ld,%ld\n", t, atan2(m[8], m[10]) * 57.29577951, asin(max(-1, min(1, m[9]))) * 57.29577951, m[12], m[13], m[14], g_mx, g_my);
    g_mx = g_my = 0;
    if (t > flushed + 500) { fflush(f); flushed = t; }
}

/* While the menu is open the game must not see the keys used by it (the arrow keys are its default for walking). */
static int menu_key(DWORD dik) { return mn.open && (dik == 0xCB || dik == 0xCD || dik == 0xC8 || dik == 0xD0 || dik == 0x0E); }
typedef struct { DWORD ofs, data, time, seq; } KeyEvent;
static void *g_keyboard;
static HRESULT (WINAPI *rGetDeviceState)(void *, DWORD, BYTE *);
static HRESULT WINAPI hGetDeviceState(void *d, DWORD n, BYTE *p)
{
    HRESULT hr = rGetDeviceState(d, n, p); DWORD i;
    if (hr >= 0 && d == g_keyboard && p) for (i = 0; i < n; i++) if (menu_key(i)) p[i] = 0;
    if (hr >= 0 && d == g_mouse && p && n >= 8) { g_mx += ((LONG *)p)[0]; g_my += ((LONG *)p)[1]; }
    return hr;
}
static HRESULT (WINAPI *rGetDeviceData)(void *, DWORD, KeyEvent *, DWORD *, DWORD);
static HRESULT WINAPI hGetDeviceData(void *d, DWORD size, KeyEvent *e, DWORD *n, DWORD f)
{
    HRESULT hr = rGetDeviceData(d, size, e, n, f); DWORD i;
    if (hr >= 0 && d == g_keyboard && e && n && size >= sizeof *e)
        for (i = 0; i < *n; i++) { KeyEvent *k = (KeyEvent *)((BYTE *)e + i * size); if (menu_key(k->ofs)) k->data = 0; }     /* pressed -> released */
    return hr;
}
static HRESULT (WINAPI *rCreateDeviceEx)(void *, const GUID *, const GUID *, void **, void *);
static HRESULT WINAPI hCreateDeviceEx(void *s, const GUID *g, const GUID *i, void **o, void *u)
{
    HRESULT hr = rCreateDeviceEx(s, g, i, o, u);
    if (hr >= 0 && g->Data1 == 0x6F1D2B60 && cfg.motion) { g_mouse = *o; vhook(*o, 9, (void **)&rGetDeviceState, hGetDeviceState, "GetDeviceState"); }
    if (hr >= 0 && g->Data1 == 0x6F1D2B61) {                 /* GUID_SysKeyboard */
        g_keyboard = *o; vhook(*o, 9, (void **)&rGetDeviceState, hGetDeviceState, "GetDeviceState"); vhook(*o, 10, (void **)&rGetDeviceData, hGetDeviceData, "GetDeviceData");
    }
    return hr;
}
static HRESULT (WINAPI *rDirectInputCreateEx)(HINSTANCE, DWORD, const GUID *, void **, void *);
static HRESULT WINAPI hDirectInputCreateEx(HINSTANCE h, DWORD v, const GUID *i, void **o, void *u)
{
    HRESULT hr = rDirectInputCreateEx(h, v, i, o, u);
    if (hr >= 0) vhook(*o, 9, (void **)&rCreateDeviceEx, hCreateDeviceEx, "CreateDeviceEx");
    return hr;
}

/* ---- DirectDraw surface hooks -------------------------------------------------------------------------- */
static HRESULT WINAPI hLock(Surf *s, RECT *r, DDSURFACEDESC2 *d, DWORD f, HANDLE h) { if (s == ov.target) flush(); return rLock(s, r, d, f, h); }
static HRESULT WINAPI hGetDC(Surf *s, HDC *d) { if (s == ov.target) flush(); return rGetDC(s, d); }
static HRESULT WINAPI hBltFast(Surf *s, DWORD x, DWORD y, Surf *q, RECT *r, DWORD f) { flush(); return rBltFast(s, x, y, q, r, f); }

static Surf *g_shown;                              /* picture that has just been shown */
static HRESULT WINAPI hBlt(Surf *s, RECT *d, Surf *q, RECT *r, DWORD f, DDBLTFX *fx)
{
    HRESULT hr;
    if (cfg.fasttext && batch(s, d, q, r, f, fx)) return DD_OK;
    flush();
    if (s == g_primary && q) {
        motion(); menu_keys(); menu_draw(q);
        hr = rBlt(s, cfg.borderless && g_gw > 0 ? &g_view : d, q, r, f, fx);
        frame();
        g_shown = cfg.clearfix ? q : NULL;
        return hr;
    }
    g_direct++;
    if (q && d && g_vw != g_gw) {                       /* interface parts that could not be collected */
        DDSURFACEDESC2 a, b; RECT e;
        memset(&a, 0, sizeof a); a.dwSize = sizeof a; b = a;
        if (s->lpVtbl->GetSurfaceDesc(s, &a) == DD_OK && q->lpVtbl->GetSurfaceDesc(q, &b) == DD_OK && (a.ddsCaps.dwCaps & DDSCAPS_3DDEVICE)
            && a.dwWidth == (DWORD)g_gw && a.dwHeight == (DWORD)g_gh && (b.ddsCaps.dwCaps & DDSCAPS_SYSTEMMEMORY)) {
            /* the copy of the picture behind a menu: its black pixels are no holes */
            if (b.dwWidth == a.dwWidth && b.dwHeight == a.dwHeight) return rBlt(s, d, q, r, g_gw > 1024 ? f & ~(DWORD)DDBLT_KEYSRC : f, fx);
            e = enlarge(d, g_vw, g_vh, g_gw, g_gh);
            return rBlt(s, &e, q, r, f, fx);
        }
    }
    return rBlt(s, d, q, r, f, fx);
}

/* ---- Direct3D device: drawing after text must land on top of it --------------------------------------- */
/* The function table lives inside the device object and the runtime rewrites entries of it while the game runs
   (DrawPrimitive and friends), so replaced entries get lost. The device is given a table of its own instead, whose
   entries jump through the original table: "jmp [original+n*4]", with "call flush" in front where something is drawn.
   The runtime keeps internal functions behind the 49 public ones; they are passed on the same way. */
#define DEV_MAX 200
/* Title and main menu paint a 4:3 area and never clear the picture; beside it the last video frame and a trail of the
   mouse pointer would stay. The picture is cleared once, when the first scene after showing it begins - not right after
   showing it, because menus take their background from the finished picture. */
static void __cdecl begin_scene(void)
{
    DDBLTFX fx;
    if (!g_shown) return;
    memset(&fx, 0, sizeof fx); fx.dwSize = sizeof fx;
    rBlt(g_shown, NULL, NULL, NULL, DDBLT_COLORFILL | DDBLT_WAIT, &fx);
    g_shown = NULL;
}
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
        if (n == 5) { *c++ = 0xE8; *(DWORD *)c = (DWORD)((BYTE *)begin_scene - (c + 4)); c += 4; }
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
    if (hr == DD_OK) { g_dev = *o; g_devfn = *(void ***)*o; menu_drop(); if (cfg.fasttext) wrap_device(*o); }
    return hr;
}

/* ---- DirectDraw object --------------------------------------------------------------------------------- */
static const GUID IID_D3D7 = { 0xf5049e77, 0x4861, 0x11d2, { 0xa4, 0x07, 0x00, 0xa0, 0xc9, 0x06, 0x29, 0xa8 } };
static HRESULT (WINAPI *rQueryInterface)(IDirectDraw7 *, const GUID *, void **);
static HRESULT WINAPI hQueryInterface(IDirectDraw7 *s, const GUID *g, void **o)
{
    HRESULT hr = rQueryInterface(s, g, o);
    if (hr == DD_OK && !memcmp(g, &IID_D3D7, sizeof *g)) { raise_d3d_limit(); vhook(*o, 4, (void **)&rCreateDevice, hCreateDevice, "CreateDevice"); }
    return hr;
}
static HRESULT WINAPI hCreateSurface(IDirectDraw7 *s, DDSURFACEDESC2 *d, Surf **o, IUnknown *u)
{
    HRESULT hr = rCreateSurface(s, d, o, u);
    if (d->ddsCaps.dwCaps & DDSCAPS_ZBUFFER) {
        lg("depth buffer %lux%lu: %lu bits, depth %08lX -> %08lX", d->dwWidth, d->dwHeight, d->ddpfPixelFormat.dwZBufferBitDepth, d->ddpfPixelFormat.dwZBitMask, hr);
        if (hr != DD_OK && g_depth16.dwSize) { DDSURFACEDESC2 e = *d; e.ddpfPixelFormat = g_depth16; hr = rCreateSurface(s, &e, o, u); }
    }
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

/* ---- sound --------------------------------------------------------------------------------------------- */
/* Loads DSOAL from the folder ZanZarahHD before Miles asks for "DSOUND.DLL": Windows then hands out the module that is
   already there. The files are kept out of the game folder so that Output=Windows really means the sound of Windows. */
static void sound_start(void)
{
    static int done; wchar_t dir[MAX_PATH], f[MAX_PATH], *p; HMODULE self, al, ds;
    if (done++) return;
    if (GetModuleHandleW(L"dsound.dll")) { lg("sound: DirectSound is already loaded, left alone"); return; }
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)sound_start, &self);
    if (!GetModuleFileNameW(self, dir, MAX_PATH - 40) || (p = wcsrchr(dir, L'\\')) == NULL) return;
    wcscpy_s(p + 1, MAX_PATH - (p + 1 - dir), L"ZanZarahHD\\");
    swprintf_s(f, MAX_PATH, L"%s%s", dir, cfg.sound == 1 ? L"headphones.ini" : L"speakers.ini");
    SetEnvironmentVariableW(L"ALSOFT_CONF", f);
    swprintf_s(f, MAX_PATH, L"%sdsoal-aldrv.dll", dir); al = LoadLibraryExW(f, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!al) { lg("sound: dsoal-aldrv.dll not loaded (error %lu), sound of Windows", GetLastError()); return; }
    swprintf_s(f, MAX_PATH, L"%sdsound.dll", dir); ds = LoadLibraryExW(f, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!ds) { lg("sound: dsound.dll not loaded (error %lu), sound of Windows", GetLastError()); return; }
    lg("sound: DSOAL at %p for %s", ds, cfg.sound == 1 ? "headphones (HRTF)" : "speakers");
}
static int (WINAPI *rMilesStartup)(void);
static int WINAPI hMilesStartup(void) { sound_start(); return rMilesStartup(); }
static int (WINAPI *rMilesQuick)(int, int, int, int, int);
static int WINAPI hMilesQuick(int a, int b, int c, int d, int e) { sound_start(); return rMilesQuick(a, b, c, d, e); }

/* The game translates its sound setting (unset as shipped = 2D) into a provider name; 1 = "DirectSound3D 7+ Software - Full". */
static void patch_sound(void)
{
    static const short pat[] = { 0x8B,0x45,0x08, 0x83,0xC4,0x0C, 0x48, 0x74,0x11, 0x48, 0x74,0x07, 0x68 };
    static const BYTE one[3] = { 0x6A,0x01, 0x58 };     /* push 1; pop eax */
    BYTE *p = find(pat, sizeof pat / sizeof *pat); DWORD o;
    if (!p) { lg("sound setting not found: sound left alone"); return; }
    if (!iat("mss32.dll", "_AIL_startup@0", hMilesStartup, &rMilesStartup)) return;
    iat("mss32.dll", "_AIL_quick_startup@20", hMilesQuick, &rMilesQuick);
    VirtualProtect(p, 3, PAGE_EXECUTE_READWRITE, &o); memcpy(p, one, 3); VirtualProtect(p, 3, o, &o);
    FlushInstructionCache(GetCurrentProcess(), p, 3);
    lg("3D sound chosen at %p", p);
}

/* ---- default controls ---------------------------------------------------------------------------------- */
/* Detail block of the settings, as in the options menu: +0 particles 2 5 10 15 20, +4 unused, +8 world 0-2, +0x10 shadows 0-3,
   +0x14 effects 0-2, +0x18 (byte) extra geometry. Raised only from the exact values the game is shipped with. */
static void max_details(BYTE *d)
{
    int *v = (int *)d;
    if (v[0] != 10 || v[1] != 10 || v[2] != 1 || v[4] != 1 || v[5] != 1 || d[0x18]) { lg("details already chosen: %d %d %d %d %d", v[0], v[2], v[4], v[5], d[0x18]); return; }
    v[0] = 20; v[2] = 2; v[4] = 3; v[5] = 2; d[0x18] = 1;
    lg("details: fresh game.cfg, highest levels");
}

/* game.cfg comes without any key binding; the game fills the gaps with its defaults (arrow keys) and stores them when it
   saves its options. Only these defaults are changed, so whatever the player picks in the options stays. */
static void (__fastcall *rStoreBinding)(BYTE *, void *, int, const int *);
static void __fastcall hStoreBinding(BYTE *input, void *edx, int n, const int *key)
{
    static int once; const int *b = *(const int **)(input + 16); int i;
    if (!once++) {                                   /* single empty entries also come from a key given away twice: only a file without any binding is fresh */
        for (i = 0; i < 29 * 3 && b[i] == -1; i++) { }
        if (i == 29 * 3) {
            if (cfg.controls) { *(float *)(input + 12) = -1.0f; lg("controls: fresh game.cfg, mouse not inverted"); }
            if (cfg.maxdetails) max_details(input - 0x1C);
        }
    }                                                /* +4 speed, +8 smoothing (length of a buffer, never 0), +C vertical factor: 1 = inverted, -1 = normal */
    rStoreBinding(input, edx, n, key);
}

static void patch_controls(void)
{
    static const short fn[] = { 0x55, 0x8B,0xEC, 0x83,0xEC,0x0C, 0x57, 0x8B,0xF9, 0x83,0x7F,0x0C,0x1D };      /* sets all 29 defaults */
    static const short st[] = { 0x50, 0xFF,0x75,0x14, 0x8D,0x4E,0x70, 0xE8 };                                 /* start: default for an empty entry */
    static const BYTE key[4][2] = { { 0xC8, 0x11 }, { 0xCB, 0x1E }, { 0xD0, 0x1F }, { 0xCD, 0x20 } };         /* arrows -> W A S D (DirectInput codes) */
    BYTE *f = find(fn, sizeof fn / sizeof *fn), *s = find(st, sizeof st / sizeof *st), *at[4]; int i, k; DWORD o;
    if (!f || !s) { lg("default controls not found: left alone"); return; }
    for (k = 0; cfg.controls && k < 4; k++) {
        const BYTE v[8] = { 0xC7,0x45,0xFC, key[k][0],0,0,0, 0xE8 };
        for (i = 0; i < 0x340 && memcmp(f + i, v, 8); i++) { }
        if (i == 0x340) { lg("default key %02X not found: controls left alone", key[k][0]); return; }
        at[k] = f + i + 3;
    }
    VirtualProtect(f, 0x340, PAGE_EXECUTE_READWRITE, &o);
    for (k = 0; cfg.controls && k < 4; k++) *at[k] = key[k][1];
    VirtualProtect(f, 0x340, o, &o);
    *(void **)&rStoreBinding = s + 12 + *(int *)(s + 8);
    VirtualProtect(s + 8, 4, PAGE_EXECUTE_READWRITE, &o); *(DWORD *)(s + 8) = (DWORD)((BYTE *)hStoreBinding - (s + 12)); VirtualProtect(s + 8, 4, o, &o);
    FlushInstructionCache(GetCurrentProcess(), f, 0x340); FlushInstructionCache(GetCurrentProcess(), s, 12);
    if (cfg.controls) lg("default controls: WASD at %p", f);
}

/* ---- crash report (log only) --------------------------------------------------------------------------- */
static LONG CALLBACK on_exception(EXCEPTION_POINTERS *e)
{
    static int n; const CONTEXT *c = e->ContextRecord; const EXCEPTION_RECORD *r = e->ExceptionRecord; int i; DWORD *sp = (DWORD *)c->Esp; char t[400] = "", h[12];
    if (r->ExceptionCode == EXCEPTION_ACCESS_VIOLATION && n++ < 5) {
        HMODULE m = NULL; char name[MAX_PATH] = "";
        GetModuleHandleExA(6, (LPCSTR)r->ExceptionAddress, &m); if (m) GetModuleFileNameA(m, name, sizeof name);
        for (i = 0; i < 400 && strlen(t) < 330 && !IsBadReadPtr(sp + i, 4); i++) if (sp[i] >= 0x401000 && sp[i] < 0x5A5000) { sprintf_s(h, sizeof h, " %06lX", sp[i]); strcat_s(t, sizeof t, h); }
        lg("ACCESS VIOLATION at %p (%s+%lX), address %08lX, eax %08lX ebx %08lX ecx %08lX edx %08lX esi %08lX edi %08lX", r->ExceptionAddress, name, (DWORD)r->ExceptionAddress - (DWORD)m, (DWORD)r->ExceptionInformation[1], c->Eax, c->Ebx, c->Ecx, c->Edx, c->Esi, c->Edi);
        lg("  code addresses on the stack:%s", t);
    }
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
    if (cfg.borderless) SetProcessDPIAware();
    if (cfg.w < 640 || cfg.h < 480 || cfg.w > 16384 || cfg.h > 16384) { cfg.w = GetSystemMetrics(SM_CXSCREEN); cfg.h = GetSystemMetrics(SM_CYSCREEN); }
    lg("ZanZarah HD: %dx%d, borderless %d, fps limit %d, keep running %d, fast text %d", cfg.w, cfg.h, cfg.borderless, cfg.fps, cfg.keeprunning, cfg.fasttext);
    if (cfg.log) AddVectoredExceptionHandler(1, on_exception);
    g_timer = CreateWaitableTimerExW(NULL, NULL, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
    if (!iat("DDRAW.dll", "DirectDrawCreateEx", hDirectDrawCreateEx, &rDirectDrawCreateEx)) return TRUE;
    if (cfg.borderless) {
        iat("KERNEL32.dll", "GetCommandLineA", hGetCommandLine, &rGetCommandLine);
        iat("USER32.dll", "CreateWindowExA", hCreateWindow, &rCreateWindow);
        iat("USER32.dll", "SetWindowPos", hSetWindowPos, &rSetWindowPos);
        iat("USER32.dll", "GetCursorPos", hGetCursorPos, &rGetCursorPos);
        iat("USER32.dll", "SetCursorPos", hSetCursorPos, &rSetCursorPos);
        iat("USER32.dll", "ClipCursor", hClipCursor, &rClipCursor);
    }
    iat("USER32.dll", "SendMessageA", hSendMessage, &rSendMessage);
    if (cfg.skipdialog && rSendMessage) iat("USER32.dll", "DialogBoxParamA", hDialogBoxParam, &rDialogBoxParam);
    patch_tables();
    patch_picture();
    patch_mouse();
    patch_energy();
    patch_edge();
    patch_depth();
    patch_clean();
    if (cfg.menukey) iat("DINPUT.dll", "DirectInputCreateEx", hDirectInputCreateEx, &rDirectInputCreateEx);
    if (cfg.keeprunning) patch_restart();
    if (cfg.sound) patch_sound();
    if (cfg.controls || cfg.maxdetails) patch_controls();
    return TRUE;
}
