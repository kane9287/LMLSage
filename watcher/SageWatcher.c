/*
 * Sage Watcher — a ScriptHookRDR2 plugin that collects debug data while RDR2 runs, for Sage to read afterwards.
 * Off unless the user turns it on in Sage (Sage copies SageWatcher.asi next to RDR2.exe and removes it again).
 *
 * While it runs it shows a small line at the top of the screen ("Sage <version> — Watcher collecting debug data")
 * and appends to SageWatcher.log next to the game:
 *   SESSION   game build, ScriptHook game-version id, start time
 *   MODULE    every DLL/ASI in the process (and any loaded later), with base address and size
 *   STATE     every 30 s: average/worst frame time, process memory, player position, in-game clock, weather,
 *             on foot or mounted, mission flag, loading/pause state
 *   HITCH     a frame that took longer than 250 ms outside loading screens, with where the player was
 *   STALL     the game script thread stopped ticking for 15 s outside a loading screen (a hang)
 *   EXC       a serious first-chance exception (access violation, illegal instruction, stack overflow…): code,
 *             address and the module it happened in (+offset) — the first 40 per session
 *   CRASH     an exception nothing handled: the module and offset that crashed, and the last STATE
 *   EXIT      the game closed normally (a session without EXIT ended in a crash or was killed)
 *
 * The overlay is set in SageWatcher.ini (Sage writes it; re-read every 5 s, so it changes while you play):
 *   [Overlay] Mode=full | minimal | fade | off    FadeSeconds=15    Corner=top-left | top-right
 *   full     the line of text with a little pixel owl beside it, idling (blinks, looks around, bobs)  — the default
 *   minimal  just the owl and "SAGE" in the corner, as a sign that debug data is being collected
 *   fade     full, fading away after FadeSeconds
 *   off      nothing on screen (logging goes on)
 *
 * No CRT, no Windows SDK: built with clang + lld-link (see build.sh). Only kernel32 and ScriptHookRDR2.dll.
 */
typedef unsigned long long u64; typedef long long i64; typedef unsigned int u32; typedef int i32; typedef unsigned short u16;
typedef void *HANDLE; typedef u16 wchar;

#define K __declspec(dllimport)
K HANDLE CreateFileW(const wchar *, u32, u32, void *, u32, u32, HANDLE);
K i32 WriteFile(HANDLE, const void *, u32, u32 *, void *);
K i32 CloseHandle(HANDLE);
K i32 GetFileSizeEx(HANDLE, i64 *);
K void GetLocalTime(u16 *);
K i32 QueryPerformanceCounter(i64 *);
K i32 QueryPerformanceFrequency(i64 *);
K u64 GetTickCount64(void);
K void Sleep(u32);
K HANDLE CreateThread(void *, u64, u32 (*)(void *), void *, u32, u32 *);
K i32 DisableThreadLibraryCalls(void *);
K i32 GetModuleHandleExW(u32, const void *, void **);
K u32 GetModuleFileNameW(void *, wchar *, u32);
K HANDLE GetCurrentProcess(void);
K i32 K32GetProcessMemoryInfo(HANDLE, void *, u32);
K i32 GlobalMemoryStatusEx(void *);
K void *AddVectoredExceptionHandler(u32, i32 (*)(void *));
K void *SetUnhandledExceptionFilter(i32 (*)(void *));
K HANDLE CreateToolhelp32Snapshot(u32, u32);
K i32 Module32FirstW(HANDLE, void *);
K i32 Module32NextW(HANDLE, void *);
K i32 FlushFileBuffers(HANDLE);
K u32 GetPrivateProfileStringW(const wchar *, const wchar *, const wchar *, wchar *, u32, const wchar *);
K u32 GetPrivateProfileIntW(const wchar *, const wchar *, i32, const wchar *);

/* ScriptHookRDR2 (C++ names, as the real DLL exports them) */
K void sh_scriptRegister(void *, void (*)(void)) __asm__("?scriptRegister@@YAXPEAUHINSTANCE__@@P6AXXZ@Z");
K void sh_scriptUnregister(void *) __asm__("?scriptUnregister@@YAXPEAUHINSTANCE__@@@Z");
K void sh_scriptWait(u32) __asm__("?scriptWait@@YAXK@Z");
K void sh_nativeInit(u64) __asm__("?nativeInit@@YAX_K@Z");
K void sh_nativePush64(u64) __asm__("?nativePush64@@YAX_K@Z");
K u64 *sh_nativeCall(void) __asm__("?nativeCall@@YAPEA_KXZ");
K i32 sh_getGameVersion(void) __asm__("?getGameVersion@@YA?AW4eGameVersion@@XZ");

int _fltused = 0;
void *memset(void *d, int c, u64 n) { unsigned char *p = d; while (n--) *p++ = (unsigned char)c; return d; }
void *memcpy(void *d, const void *s, u64 n) { unsigned char *p = d; const unsigned char *q = s; while (n--) *p++ = *q++; return d; }

#ifndef SAGE_VERSION
#define SAGE_VERSION "0.31"
#endif
#ifndef SAGE_BUILD
#define SAGE_BUILD "2026.12.08"
#endif

static void *self;
static HANDLE logf = (HANDLE)-1;
static volatile i32 lock;
static i64 qpf;
static volatile u64 lastTick;           /* GetTickCount64 at the last script frame */
static volatile i32 loading = 1;        /* the last script frame saw a loading screen */
static u64 started;
static char lastState[400];
static volatile i32 excCount;
static volatile i32 ovMode = 0;          /* 0 full, 1 minimal, 2 fade, 3 off */
static volatile i32 ovFade = 15, ovRight = 0;
static wchar iniPath[300];

/* ---------------------------------------------------------------- tiny text builder */
typedef struct { char b[1024]; u32 n; } Buf;
static void s_(Buf *o, const char *s) { while (*s && o->n < sizeof o->b - 2) o->b[o->n++] = *s++; }
static void c_(Buf *o, char c) { if (o->n < sizeof o->b - 2) o->b[o->n++] = c; }
static void u_(Buf *o, u64 v) { char t[24]; int i = 0; do { t[i++] = (char)('0' + v % 10); v /= 10; } while (v); while (i) c_(o, t[--i]); }
static void i_(Buf *o, i64 v) { if (v < 0) { c_(o, '-'); v = -v; } u_(o, (u64)v); }
static void x_(Buf *o, u64 v, int digits) { static const char h[] = "0123456789ABCDEF"; s_(o, "0x"); for (int i = digits - 1; i >= 0; i--) c_(o, h[(v >> (i * 4)) & 15]); }
static void f_(Buf *o, double v, int dec) { if (v != v) { s_(o, "nan"); return; } if (v < 0) { c_(o, '-'); v = -v; } u64 w = (u64)v; u_(o, w); if (dec > 0) { c_(o, '.'); double fr = v - (double)w; for (int i = 0; i < dec; i++) { fr *= 10; int d = (int)fr; c_(o, (char)('0' + d)); fr -= d; } } }
static void w_(Buf *o, const wchar *w) { while (*w) { c_(o, *w < 128 ? (char)*w : '?'); w++; } }
static void two(Buf *o, int v) { c_(o, (char)('0' + v / 10 % 10)); c_(o, (char)('0' + v % 10)); }
static void stamp(Buf *o)
{
    u16 st[8]; GetLocalTime(st);
    c_(o, '['); u_(o, st[0]); c_(o, '-'); two(o, st[1]); c_(o, '-'); two(o, st[3]); c_(o, ' ');
    two(o, st[4]); c_(o, ':'); two(o, st[5]); c_(o, ':'); two(o, st[6]); s_(o, "] ");
}

static void out(Buf *o)
{
    c_(o, '\r'); c_(o, '\n');
    while (__sync_lock_test_and_set(&lock, 1)) { }
    if (logf != (HANDLE)-1) { u32 w; WriteFile(logf, o->b, o->n, &w, 0); }
    __sync_lock_release(&lock);
}

/* the module an address belongs to: "name.asi+0x1234" */
static void where(Buf *o, const void *addr)
{
    void *m = 0; wchar path[260];
    if (GetModuleHandleExW(4 /*FROM_ADDRESS*/ | 2 /*UNCHANGED_REFCOUNT*/, addr, &m) && m && GetModuleFileNameW(m, path, 260))
    {
        const wchar *n = path; for (const wchar *p = path; *p; p++) if (*p == '\\' || *p == '/') n = p + 1;
        w_(o, n); c_(o, '+'); x_(o, (u64)((const char *)addr - (const char *)m), 6);
    }
    else { s_(o, "?"); c_(o, '@'); x_(o, (u64)addr, 12); }
}

/* ---------------------------------------------------------------- natives */
static void ini(u64 h) { sh_nativeInit(h); }
static void pi(i64 v) { sh_nativePush64((u64)v); }
static void pf(float f) { union { float f; u32 u; } x; x.f = f; sh_nativePush64(x.u); }
static void ps(const char *s) { sh_nativePush64((u64)s); }
static u64 *call(void) { return sh_nativeCall(); }
static i32 ci(void) { return (i32)*call(); }

static void drawTextA(const char *s, float x, float y, i32 alpha, float scale)
{
    ini(0xFA925AC00EB830B9ULL); pi(10); ps("LITERAL_STRING"); ps(s); const char *v = (const char *)*call();   /* VAR_STRING */
    ini(0xA1253A3C870B6843ULL); pf(0.0f); pf(scale); call();                                                    /* _BG_SET_TEXT_SCALE */
    ini(0x16FA5CE47F184F1EULL); pi(233); pi(223); pi(200); pi(alpha * 190 / 230); call();                       /* _BG_SET_TEXT_COLOR */
    ini(0x16794E044C9EFB58ULL); ps(v); pf(x); pf(y); call();                                                    /* _BG_DISPLAY_TEXT */
}

/* ---------------------------------------------------------------- the little owl (pixel art drawn with DRAW_RECT) */
/* . clear  B body  D dark  C chest  F face  E eye  P pupil  K beak */
static const char *owlRows[12] = {
    "B.........B",
    "BB.......BB",
    "BBBBBBBBBBB",
    "BFFFBBBFFFB",
    "FEEEFBFEEEF",
    "FEPEFKFEPEF",
    "BFFFBKBFFFB",
    "BBCCCCCCCBB",
    "BCCDCCCDCCB",
    "BCCCCDCCCCB",
    ".BCCCCCCCB.",
    "..DD...DD..",
};
static void colorOf(char c, i32 *r, i32 *g, i32 *b)
{
    switch (c)
    {
        case 'B': *r = 110; *g = 62; *b = 28; break;  case 'D': *r = 44; *g = 26; *b = 12; break;
        case 'C': *r = 200; *g = 156; *b = 100; break; case 'F': *r = 232; *g = 204; *b = 158; break;
        case 'E': *r = 245; *g = 176; *b = 40; break; case 'P': *r = 20; *g = 12; *b = 6; break;
        default: *r = 70; *g = 44; *b = 20; break;
    }
}
static i32 resX = 1920, resY = 1080;
static void rect(float x, float y, float w, float h, i32 r, i32 g, i32 b, i32 a)
{
    ini(0x405224591DF02025ULL); pf(x + w / 2); pf(y + h / 2); pf(w); pf(h); pi(r); pi(g); pi(b); pi(a); pi(1); pi(1); call();   /* DRAW_RECT (centre) */
}
/* the idle loop: looks ahead, left, ahead, right, blinks; bobs a pixel every 0.6 s */
static void drawOwl(float x0, float y0, float px, u64 t, i32 alpha)
{
    float pw = px * (float)resY / (float)(resX > 0 ? resX : 1);
    u64 c = t % 6000; int look = c < 2200 ? 0 : c < 3000 ? -1 : c < 3600 ? 0 : c < 4400 ? 1 : 0;
    int blink = (c >= 5200 && c < 5350) || (c >= 5500 && c < 5620);
    float bob = ((t / 600) % 2) ? px : 0;
    for (int row = 0; row < 12; row++)
    {
        char line[12]; for (int i = 0; i < 11; i++) line[i] = owlRows[row][i]; line[11] = 0;
        if (blink && (row == 4 || row == 5)) for (int i = 0; i < 11; i++) if (line[i] == 'E' || line[i] == 'P') line[i] = row == 5 ? 'D' : 'F';
        if (!blink && row == 5 && look) { for (int i = 0; i < 11; i++) if (line[i] == 'P') line[i] = 'E'; line[look < 0 ? 1 : 3] = 'P'; line[look < 0 ? 7 : 9] = 'P'; }
        int i = 0;
        while (i < 11)
        {
            char ch = line[i]; int j = i; while (j < 11 && line[j] == ch) j++;
            if (ch != '.') { i32 r, g, b; colorOf(ch, &r, &g, &b); rect(x0 + i * pw, y0 + bob + row * px, (j - i) * pw, px, r, g, b, alpha); }
            i = j;
        }
    }
}

static void readIni(void)
{
    if (!iniPath[0]) return;
    static const wchar sec[] = { 'O','v','e','r','l','a','y',0 }, kMode[] = { 'M','o','d','e',0 }, kFade[] = { 'F','a','d','e','S','e','c','o','n','d','s',0 }, kCorner[] = { 'C','o','r','n','e','r',0 }, empty[] = { 0 };
    wchar v[32]; GetPrivateProfileStringW(sec, kMode, empty, v, 32, iniPath);
    ovMode = (v[0] == 'm' || v[0] == 'M') ? 1 : (v[0] == 'f' || v[0] == 'F') && (v[1] == 'a' || v[1] == 'A') ? 2 : (v[0] == 'o' || v[0] == 'O') && (v[1] == 'f' || v[1] == 'F') ? 3 : 0;
    ovFade = (i32)GetPrivateProfileIntW(sec, kFade, 15, iniPath); if (ovFade < 1) ovFade = 1;
    GetPrivateProfileStringW(sec, kCorner, empty, v, 32, iniPath);
    ovRight = 0; for (int i = 0; v[i]; i++) if (v[i] == 'r' && v[i + 1] == 'i') ovRight = 1;
}

/* ---------------------------------------------------------------- memory & modules */
typedef struct { u32 cb, PageFaultCount; u64 PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage; } PMC;
typedef struct { u32 dwLength, dwMemoryLoad; u64 ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; } MSX;
typedef struct { u32 dwSize, th32ModuleID, th32ProcessID, GlblcntUsage, ProccntUsage; unsigned char *modBaseAddr; u32 modBaseSize; HANDLE hModule; wchar szModule[256]; wchar szExePath[260]; } ME32;

static void memory(Buf *o)
{
    PMC p; memset(&p, 0, sizeof p); p.cb = sizeof p;
    if (K32GetProcessMemoryInfo(GetCurrentProcess(), &p, sizeof p)) { s_(o, " ram="); u_(o, p.WorkingSetSize >> 20); s_(o, "MB commit="); u_(o, p.PagefileUsage >> 20); s_(o, "MB"); }
    MSX m; memset(&m, 0, sizeof m); m.dwLength = sizeof m;
    if (GlobalMemoryStatusEx(&m)) { s_(o, " sysfree="); u_(o, m.ullAvailPhys >> 20); s_(o, "MB load="); u_(o, m.dwMemoryLoad); c_(o, '%'); }
}

static u64 seenBases[512]; static int nSeen;
static void modules(int first)
{
    HANDLE snap = CreateToolhelp32Snapshot(0x18 /*MODULE | MODULE32*/, 0);
    if (snap == (HANDLE)-1) return;
    ME32 e; memset(&e, 0, sizeof e); e.dwSize = sizeof e;
    for (int ok = Module32FirstW(snap, &e); ok; ok = Module32NextW(snap, &e))
    {
        u64 b = (u64)e.modBaseAddr; int known = 0;
        for (int i = 0; i < nSeen; i++) if (seenBases[i] == b) { known = 1; break; }
        if (known) continue;
        if (nSeen < 512) seenBases[nSeen++] = b;
        Buf o; o.n = 0; stamp(&o); s_(&o, first ? "MODULE " : "MODULE+ "); w_(&o, e.szModule); s_(&o, " base="); x_(&o, b, 12); s_(&o, " size="); u_(&o, e.modBaseSize >> 10); s_(&o, "KB path="); w_(&o, e.szExePath); out(&o);
    }
    CloseHandle(snap);
}

/* ---------------------------------------------------------------- exceptions */
typedef struct { u32 ExceptionCode, ExceptionFlags; void *ExceptionRecord, *ExceptionAddress; u32 NumberParameters; u64 ExceptionInformation[15]; } EXREC;
typedef struct { EXREC *rec; void *ctx; } EXPTRS;

static const char *codeName(u32 c)
{
    switch (c)
    {
        case 0xC0000005: return "access violation"; case 0xC000001D: return "illegal instruction"; case 0xC00000FD: return "stack overflow";
        case 0xC0000409: return "stack buffer overrun"; case 0xC0000094: return "integer divide by zero"; case 0xC0000096: return "privileged instruction";
        case 0xC0000374: return "heap corruption"; case 0xC0000420: return "assertion failure"; default: return "exception";
    }
}

static int serious(u32 c) { return c == 0xC0000005 || c == 0xC000001D || c == 0xC00000FD || c == 0xC0000409 || c == 0xC0000094 || c == 0xC0000096 || c == 0xC0000374; }

static void excLine(Buf *o, EXREC *r)
{
    x_(o, r->ExceptionCode, 8); c_(o, ' '); s_(o, codeName(r->ExceptionCode)); s_(o, " at "); where(o, r->ExceptionAddress);
    if (r->ExceptionCode == 0xC0000005 && r->NumberParameters >= 2) { s_(o, r->ExceptionInformation[0] == 0 ? " reading " : r->ExceptionInformation[0] == 8 ? " executing " : " writing "); x_(o, r->ExceptionInformation[1], 12); }
}

static i32 veh(void *p)
{
    EXREC *r = ((EXPTRS *)p)->rec;
    if (!serious(r->ExceptionCode)) return 0;
    i32 n = __sync_add_and_fetch(&excCount, 1);
    if (n > 40) return 0;
    Buf o; o.n = 0; stamp(&o); s_(&o, "EXC "); excLine(&o, r); s_(&o, " (first chance — the game may handle it)"); out(&o);
    return 0;   /* EXCEPTION_CONTINUE_SEARCH: never changes what happens */
}

static i32 (*prevFilter)(void *);
static i32 crash(void *p)
{
    EXREC *r = ((EXPTRS *)p)->rec;
    Buf o; o.n = 0; stamp(&o); s_(&o, "CRASH "); excLine(&o, r); out(&o);
    if (lastState[0]) { Buf s; s.n = 0; stamp(&s); s_(&s, "LASTSTATE "); s_(&s, lastState); out(&s); }
    if (logf != (HANDLE)-1) FlushFileBuffers(logf);
    return prevFilter ? prevFilter(p) : 0;
}

/* ---------------------------------------------------------------- the game script (one frame per tick) */
static void scriptMain(void)
{
    {
        Buf o; o.n = 0; stamp(&o); s_(&o, "GAME scripthook-version-id="); i_(&o, sh_getGameVersion()); out(&o);
    }
    i64 prev = 0, now = 0; double sum = 0, worst = 0; u32 frames = 0; u64 nextState = GetTickCount64() + 30000; u64 hitchQuiet = 0;
    char line[160]; { Buf t; t.n = 0; s_(&t, "Sage " SAGE_VERSION " (build " SAGE_BUILD ") - Watcher collecting debug data"); t.b[t.n] = 0; memcpy(line, t.b, t.n + 1); }
    { static i32 rx, ry; ini(0x66773C92835D0909ULL); sh_nativePush64((u64)&rx); sh_nativePush64((u64)&ry); call(); if (rx > 0 && ry > 0) { resX = rx; resY = ry; } }   /* GET_SCREEN_RESOLUTION */
    u64 shownFrom = GetTickCount64(); i32 lastMode = ovMode;
    for (;;)
    {
        QueryPerformanceCounter(&now);
        u64 tick = GetTickCount64(); lastTick = tick;
        ini(0xB54ADBE65D528FCBULL); i32 load = ci();                 /* IS_LOADING_SCREEN_VISIBLE */
        loading = load;
        if (prev)
        {
            double ms = (double)(now - prev) * 1000.0 / (double)qpf;
            if (!load)
            {
                sum += ms; frames++; if (ms > worst) worst = ms;
                if (ms > 250 && tick > hitchQuiet)
                {
                    Buf o; o.n = 0; stamp(&o); s_(&o, "HITCH "); f_(&o, ms, 0); s_(&o, "ms");
                    ini(0x096275889B8E0EE0ULL); i32 ped = ci();
                    ini(0xA86D5F069399F44DULL); pi(ped); pi(1); pi(1); float *v = (float *)call();
                    s_(&o, " pos="); f_(&o, v[0], 0); c_(&o, ','); f_(&o, v[2], 0); c_(&o, ','); f_(&o, v[4], 0); memory(&o); out(&o);
                    hitchQuiet = tick + 2000;
                }
            }
        }
        prev = now;
        if (tick >= nextState)
        {
            Buf o; o.n = 0;
            s_(&o, "fps="); f_(&o, frames ? 1000.0 * frames / (sum > 0 ? sum : 1) : 0, 1); s_(&o, " worst="); f_(&o, worst, 0); s_(&o, "ms frames="); u_(&o, frames);
            ini(0x096275889B8E0EE0ULL); i32 ped = ci();
            ini(0xA86D5F069399F44DULL); pi(ped); pi(1); pi(1); float *v = (float *)call();
            float x = v[0], y = v[2], z = v[4];
            s_(&o, " pos="); f_(&o, x, 1); c_(&o, ','); f_(&o, y, 1); c_(&o, ','); f_(&o, z, 1);
            ini(0xC82CF208C2B19199ULL); i32 hh = ci(); ini(0x4E162231B823DBBFULL); i32 mm = ci();
            s_(&o, " clock="); two(&o, hh); c_(&o, ':'); two(&o, mm);
            ini(0x4BEB42AEBCA732E9ULL); s_(&o, " weather="); x_(&o, (u32)ci(), 8);
            ini(0x460BC76A0E10655EULL); pi(ped); s_(&o, ci() ? " mounted" : " onfoot");
            ini(0x7D5B1F88E7504BBAULL); pi(ped); if (ci()) s_(&o, " dead");
            ini(0x82368787EA73C0F7ULL); pi(ped); s_(&o, " health="); i_(&o, ci());
            ini(0xB15CD1CF58771DE1ULL); if (ci()) s_(&o, " mission");
            ini(0x535384D6067BA42EULL); if (ci()) s_(&o, " paused");
            if (load) s_(&o, " loading");
            memory(&o);
            o.b[o.n] = 0; memcpy(lastState, o.b, o.n + 1 < sizeof lastState ? o.n + 1 : sizeof lastState - 1); lastState[sizeof lastState - 1] = 0;
            Buf l; l.n = 0; stamp(&l); s_(&l, "STATE "); s_(&l, lastState); out(&l);
            sum = 0; worst = 0; frames = 0; nextState = tick + 30000;
        }
        /* the overlay */
        if (ovMode != lastMode) { lastMode = ovMode; shownFrom = tick; }
        i32 alpha = 230;
        if (ovMode == 2) { u64 el = tick - shownFrom, f = (u64)ovFade * 1000; alpha = el < f ? 230 : el < f + 2000 ? (i32)(230 - 230 * (i64)(el - f) / 2000) : 0; }
        if (ovMode != 3 && alpha > 0 && !load)
        {
            float px = 0.0042f, pw = px * (float)resY / (float)resX, owlW = 11 * pw;
            float x = ovRight ? 1.0f - 0.006f - owlW : 0.006f, y = 0.008f;
            drawOwl(x, y, px, tick, alpha);
            if (ovMode == 1) { float tx = ovRight ? x - 0.032f : x + owlW + 0.004f; drawTextA("SAGE", tx, y + 0.012f, alpha, 0.24f); }
            else { float tx = ovRight ? x - 0.30f : x + owlW + 0.006f; drawTextA(line, tx, y + 0.014f, alpha, 0.28f); }
        }
        sh_scriptWait(0);
    }
}

/* ---------------------------------------------------------------- a watchdog thread: memory, new modules, hangs */
static u32 monitor(void *unused)
{
    int stalled = 0, n = 0;
    readIni();
    modules(1);
    for (;;)
    {
        Sleep(5000); readIni();
        if (++n % 2) continue;
        modules(0);
        u64 t = GetTickCount64();
        if (lastTick && !loading && t - lastTick > 15000)
        {
            if (!stalled) { Buf o; o.n = 0; stamp(&o); s_(&o, "STALL the game's script thread hasn't run for "); u_(&o, (t - lastTick) / 1000); s_(&o, " s"); memory(&o); out(&o); stalled = 1; }
        }
        else if (stalled) { Buf o; o.n = 0; stamp(&o); s_(&o, "RESUMED after "); u_(&o, (t - lastTick) / 1000); s_(&o, " s"); out(&o); stalled = 0; }
        if (logf != (HANDLE)-1) FlushFileBuffers(logf);
    }
    return 0;
}

static void openLog(void)
{
    wchar path[300]; u32 n = GetModuleFileNameW(self, path, 260); if (!n) return;
    while (n && path[n - 1] != '\\' && path[n - 1] != '/') n--;
    { const char *iname = "SageWatcher.ini"; u32 k = 0; for (; k < n; k++) iniPath[k] = path[k]; for (int i = 0; iname[i]; i++) iniPath[k++] = (wchar)iname[i]; iniPath[k] = 0; }
    const char *name = "SageWatcher.log"; for (int i = 0; name[i]; i++) path[n++] = (wchar)name[i]; path[n] = 0;
    /* keep the log under ~4 MB: start over when it's bigger */
    HANDLE h = CreateFileW(path, 0x80000000 /*GENERIC_READ*/, 3, 0, 3 /*OPEN_EXISTING*/, 0x80, 0); i64 size = 0;
    if (h != (HANDLE)-1) { GetFileSizeEx(h, &size); CloseHandle(h); }
    logf = CreateFileW(path, 4 /*FILE_APPEND_DATA*/ | 0x40000000 /*GENERIC_WRITE*/, 3 /*share read+write*/, 0, size > 4 * 1024 * 1024 ? 2 /*CREATE_ALWAYS*/ : 4 /*OPEN_ALWAYS*/, 0x80, 0);
}

__declspec(dllexport) const char SageWatcherVersion[] = "Sage Watcher " SAGE_VERSION " build " SAGE_BUILD;

i32 DllMain(void *inst, u32 reason, void *reserved)
{
    if (reason == 1)
    {
        self = inst; DisableThreadLibraryCalls(inst);
        QueryPerformanceFrequency(&qpf); if (!qpf) qpf = 1;
        started = GetTickCount64();
        openLog();   /* SageWatcher.ini is read by the watchdog thread (no file reads under the loader lock) */
        Buf o; o.n = 0; stamp(&o); s_(&o, "SESSION start sage=" SAGE_VERSION " build=" SAGE_BUILD " watcher=1"); memory(&o); out(&o);
        AddVectoredExceptionHandler(0, veh);
        prevFilter = SetUnhandledExceptionFilter(crash);
        CreateThread(0, 0, monitor, 0, 0, 0);
        sh_scriptRegister(inst, scriptMain);
    }
    else if (reason == 0)
    {
        Buf o; o.n = 0; stamp(&o); s_(&o, "EXIT after "); u_(&o, (GetTickCount64() - started) / 1000); s_(&o, " s"); out(&o);
        if (logf != (HANDLE)-1) { FlushFileBuffers(logf); CloseHandle(logf); logf = (HANDLE)-1; }
        if (!reserved) sh_scriptUnregister(inst);   /* unloaded by hand; at process exit ScriptHook may already be gone */
    }
    return 1;
}
