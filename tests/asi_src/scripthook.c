/* Stand-in for ScriptHookRDR2.dll: only the export table matters to Sage. */
#define X __declspec(dllexport)
X void scriptRegister(void *m, void (*f)(void)) {}
X void scriptUnregister(void *m) {}
X void nativeInit(unsigned long long h) {}
X void nativePush64(unsigned long long v) {}
X unsigned long long *nativeCall(void) { return 0; }
X void keyboardHandlerRegister(void *f) {}
X void keyboardHandlerUnregister(void *f) {}
X int getGameVersion(void) { return 0; }
