/* A plugin with no ScriptHook dependency (e.g. a graphics helper or an old 32-bit build). */
__declspec(dllexport) const char tag[] = TAG;
__declspec(dllexport) int start(void) { return 1; }
