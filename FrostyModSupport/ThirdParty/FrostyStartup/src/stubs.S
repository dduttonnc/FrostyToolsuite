.text
.globl GetFileVersionInfoA
GetFileVersionInfoA:
    jmp *fp_GetFileVersionInfoA(%rip)
.globl GetFileVersionInfoByHandle
GetFileVersionInfoByHandle:
    jmp *fp_GetFileVersionInfoByHandle(%rip)
.globl GetFileVersionInfoExA
GetFileVersionInfoExA:
    jmp *fp_GetFileVersionInfoExA(%rip)
.globl GetFileVersionInfoExW
GetFileVersionInfoExW:
    jmp *fp_GetFileVersionInfoExW(%rip)
.globl GetFileVersionInfoSizeA
GetFileVersionInfoSizeA:
    jmp *fp_GetFileVersionInfoSizeA(%rip)
.globl GetFileVersionInfoSizeExA
GetFileVersionInfoSizeExA:
    jmp *fp_GetFileVersionInfoSizeExA(%rip)
.globl GetFileVersionInfoSizeExW
GetFileVersionInfoSizeExW:
    jmp *fp_GetFileVersionInfoSizeExW(%rip)
.globl GetFileVersionInfoSizeW
GetFileVersionInfoSizeW:
    jmp *fp_GetFileVersionInfoSizeW(%rip)
.globl GetFileVersionInfoW
GetFileVersionInfoW:
    jmp *fp_GetFileVersionInfoW(%rip)
.globl VerFindFileA
VerFindFileA:
    jmp *fp_VerFindFileA(%rip)
.globl VerFindFileW
VerFindFileW:
    jmp *fp_VerFindFileW(%rip)
.globl VerInstallFileA
VerInstallFileA:
    jmp *fp_VerInstallFileA(%rip)
.globl VerInstallFileW
VerInstallFileW:
    jmp *fp_VerInstallFileW(%rip)
.globl VerLanguageNameA
VerLanguageNameA:
    jmp *fp_VerLanguageNameA(%rip)
.globl VerLanguageNameW
VerLanguageNameW:
    jmp *fp_VerLanguageNameW(%rip)
.globl VerQueryValueA
VerQueryValueA:
    jmp *fp_VerQueryValueA(%rip)
.globl VerQueryValueW
VerQueryValueW:
    jmp *fp_VerQueryValueW(%rip)
