// version.dll shim: forwards the real version APIs to the system copy and
// loads the signature bypass early so Veilguard accepts mod data on every Windows build.
#include <windows.h>

void *fp_GetFileVersionInfoA;
void *fp_GetFileVersionInfoByHandle;
void *fp_GetFileVersionInfoExA;
void *fp_GetFileVersionInfoExW;
void *fp_GetFileVersionInfoSizeA;
void *fp_GetFileVersionInfoSizeExA;
void *fp_GetFileVersionInfoSizeExW;
void *fp_GetFileVersionInfoSizeW;
void *fp_GetFileVersionInfoW;
void *fp_VerFindFileA;
void *fp_VerFindFileW;
void *fp_VerInstallFileA;
void *fp_VerInstallFileW;
void *fp_VerLanguageNameA;
void *fp_VerLanguageNameW;
void *fp_VerQueryValueA;
void *fp_VerQueryValueW;

// Pull in the bypass as a load-time dependency so it runs before any game code.
__declspec(dllimport) unsigned char __stdcall SystemFunction036(void *buf, unsigned long len);
void *keep_dependency;

static void resolve(void)
{
    wchar_t path[MAX_PATH];
    UINT n = GetSystemDirectoryW(path, MAX_PATH);
    if (n == 0 || n >= MAX_PATH - 12) return;
    lstrcatW(path, L"\\version.dll");
    HMODULE h = LoadLibraryExW(path, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!h) return;
    fp_GetFileVersionInfoA = (void *)GetProcAddress(h, "GetFileVersionInfoA");
    fp_GetFileVersionInfoByHandle = (void *)GetProcAddress(h, "GetFileVersionInfoByHandle");
    fp_GetFileVersionInfoExA = (void *)GetProcAddress(h, "GetFileVersionInfoExA");
    fp_GetFileVersionInfoExW = (void *)GetProcAddress(h, "GetFileVersionInfoExW");
    fp_GetFileVersionInfoSizeA = (void *)GetProcAddress(h, "GetFileVersionInfoSizeA");
    fp_GetFileVersionInfoSizeExA = (void *)GetProcAddress(h, "GetFileVersionInfoSizeExA");
    fp_GetFileVersionInfoSizeExW = (void *)GetProcAddress(h, "GetFileVersionInfoSizeExW");
    fp_GetFileVersionInfoSizeW = (void *)GetProcAddress(h, "GetFileVersionInfoSizeW");
    fp_GetFileVersionInfoW = (void *)GetProcAddress(h, "GetFileVersionInfoW");
    fp_VerFindFileA = (void *)GetProcAddress(h, "VerFindFileA");
    fp_VerFindFileW = (void *)GetProcAddress(h, "VerFindFileW");
    fp_VerInstallFileA = (void *)GetProcAddress(h, "VerInstallFileA");
    fp_VerInstallFileW = (void *)GetProcAddress(h, "VerInstallFileW");
    fp_VerLanguageNameA = (void *)GetProcAddress(h, "VerLanguageNameA");
    fp_VerLanguageNameW = (void *)GetProcAddress(h, "VerLanguageNameW");
    fp_VerQueryValueA = (void *)GetProcAddress(h, "VerQueryValueA");
    fp_VerQueryValueW = (void *)GetProcAddress(h, "VerQueryValueW");
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(inst);
        keep_dependency = (void *)&SystemFunction036;
        resolve();
    }
    return TRUE;
}
