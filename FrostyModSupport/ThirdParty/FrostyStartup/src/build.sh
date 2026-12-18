#!/bin/sh
# Builds version.dll with mingw-w64. Run from this folder; output goes one level up.
set -e
TC=x86_64-w64-mingw32
$TC-dlltool -d cryptbase.def -l libcryptbase.a
$TC-gcc -O2 -c proxy.c -o proxy.o
$TC-gcc -c stubs.S -o stubs.o
$TC-gcc -shared -o ../version.dll proxy.o stubs.o version.def -L. -lcryptbase -nostartfiles -Wl,--enable-stdcall-fixup -lkernel32 -e DllMain
rm -f proxy.o stubs.o libcryptbase.a
