#!/bin/sh
# Builds the small Windows plugins used by tests/fixtures/basic (clang + lld-link, no Windows SDK needed).
# Output: prebuilt/ (committed, so the fixture can be made without this toolchain).
set -e
cd "$(dirname "$0")"
mkdir -p prebuilt obj
T64=--target=x86_64-pc-windows-msvc; T32=--target=i686-pc-windows-msvc
CF="-O1 -ffreestanding -fno-builtin -fno-stack-protector -fno-asynchronous-unwind-tables"
llvm-lib /def:scripthook.def /machine:x64 /out:obj/sh.lib >/dev/null
llvm-lib /def:scripthook_new.def /machine:x64 /out:obj/sh_new.lib >/dev/null
llvm-lib /def:fancylib.def /machine:x64 /out:obj/fancy.lib >/dev/null
dll() { lld-link /dll /noimplib /noentry /nodefaultlib /machine:$1 /out:prebuilt/$2 "$3" $4 >/dev/null; }
clang $T64 $CF -c scripthook.c -o obj/scripthook.obj; dll x64 ScriptHookRDR2.dll obj/scripthook.obj
# hashes: SET_WEATHER_TYPE 0x59174F1AFE095B5A, SET_CLOCK_TIME 0x3A52C59FFB2DEED8, PAUSE_CLOCK 0x4D1A590C92BF377E, SET_CAM_FOV 0x27666E5988D9D429
clang $T64 $CF -c script.c -o obj/weather.obj '-DNATIVES=0x59174F1AFE095B5AULL,0x3A52C59FFB2DEED8ULL' '-DTAG="WeatherSync 1.2"'
dll x64 WeatherSync.asi obj/weather.obj obj/sh.lib
clang $T64 $CF -c script.c -o obj/time.obj '-DNATIVES=0x3A52C59FFB2DEED8ULL,0x4D1A590C92BF377EULL' '-DTAG="TimeTweaks 2.0"' -DNEW_SH
dll x64 TimeTweaks.asi obj/time.obj obj/sh_new.lib
clang $T64 $CF -c script.c -o obj/pt1.obj '-DNATIVES=0x27666E5988D9D429ULL' '-DTAG="PlayerTweaks 1.0"'
dll x64 PlayerTweaks_v1.asi obj/pt1.obj obj/sh.lib
clang $T64 $CF -c script.c -o obj/pt2.obj '-DNATIVES=0x27666E5988D9D429ULL' '-DTAG="PlayerTweaks 2.0"'
dll x64 PlayerTweaks_v2.asi obj/pt2.obj obj/sh.lib
clang $T64 $CF -c script.c -o obj/fancy.obj '-DNATIVES=0x0ULL' '-DTAG="NeedsLib 1.0"' -DFANCY
dll x64 NeedsLib.asi obj/fancy.obj "obj/sh.lib obj/fancy.lib"
clang $T64 $CF -c plain.c -o obj/gfx.obj '-DTAG="ReShade lighting helper"'; dll x64 ReShadeLightingHelper.asi obj/gfx.obj
clang $T32 $CF -c plain.c -o obj/old.obj '-DTAG="OldMenu 0.9 (32-bit)"'; dll x86 OldMenu.asi obj/old.obj
rm -rf obj
ls -l prebuilt
# .NET script (ScriptHookRDR2DotNet style)
if command -v mcs >/dev/null; then mcs -nologo -target:library -out:prebuilt/CoolScript.dll CoolScript.cs; fi
