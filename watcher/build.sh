#!/bin/sh
# Builds SageWatcher.asi (64-bit, no CRT, no Windows SDK): clang + lld-link + llvm-lib.
# Sage embeds prebuilt/SageWatcher.asi and installs it only when the user turns the Watcher on.
set -e
cd "$(dirname "$0")"
VER=${1:-0.31}; BUILD=${2:-2026.12.08}
mkdir -p prebuilt obj
llvm-lib /def:kernel32.def /machine:x64 /out:obj/kernel32.lib >/dev/null
llvm-lib /def:scripthook.def /machine:x64 /out:obj/scripthook.lib >/dev/null
clang --target=x86_64-pc-windows-msvc -O2 -ffreestanding -fno-builtin -fno-stack-protector -mno-stack-arg-probe \
  -DSAGE_VERSION="\"$VER\"" -DSAGE_BUILD="\"$BUILD\"" -c SageWatcher.c -o obj/SageWatcher.obj
lld-link /dll /entry:DllMain /nodefaultlib /machine:x64 /subsystem:windows /out:prebuilt/SageWatcher.asi obj/SageWatcher.obj obj/kernel32.lib obj/scripthook.lib >/dev/null
rm -rf obj prebuilt/SageWatcher.lib prebuilt/SageWatcher.exp
ls -l prebuilt/SageWatcher.asi
