/* A minimal ScriptHookRDR2 script. NATIVES is a list of native hashes; FEATURE picks extra imports. */
__declspec(dllimport) void scriptRegister(void *m, void (*f)(void));
__declspec(dllimport) void nativeInit(unsigned long long h);
__declspec(dllimport) void nativePush64(unsigned long long v);
__declspec(dllimport) unsigned long long *nativeCall(void);
#ifdef NEW_SH
__declspec(dllimport) void *createTexture(const char *f);
#endif
#ifdef FANCY
__declspec(dllimport) void fancyInit(void);
#endif
__declspec(dllexport) const unsigned long long natives[] = { NATIVES };
__declspec(dllexport) const char tag[] = TAG;
static void tick(void)
{
    for (unsigned i = 0; i < sizeof natives / sizeof natives[0]; i++) { nativeInit(natives[i]); nativePush64(0); nativeCall(); }
#ifdef NEW_SH
    createTexture("x.png");
#endif
#ifdef FANCY
    fancyInit();
#endif
}
__declspec(dllexport) void start(void) { scriptRegister(0, tick); }
