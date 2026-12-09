#!/bin/sh
# Linux/macOS build with Mono's compiler against the .NET Framework 4.8 *reference* assemblies,
# so only APIs that really exist on Windows' .NET Framework 4.8 compile.
set -e
cd "$(dirname "$0")"
R=/usr/lib/mono/4.8-api
mkdir -p build
RES=""
for f in assets/owl_*.png; do n=$(basename "$f"); RES="$RES -resource:$f,$n"; done
RES="$RES -resource:LICENSE,LICENSE.txt -resource:rules/lml-rules.json,lml-rules.json -resource:rules/asi-natives.json,asi-natives.json -resource:rules/game-controls.json,game-controls.json -resource:assets/sage.ico,sage.ico -resource:watcher/prebuilt/SageWatcher.asi,SageWatcher.asi"
mcs -langversion:6 -nostdlib -target:winexe -platform:anycpu -optimize+ -win32icon:assets/sage.ico $RES -out:build/Sage.exe \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Xml.dll -r:$R/System.Xml.Linq.dll \
  -r:$R/System.Windows.Forms.dll -r:$R/System.Drawing.dll -r:$R/System.Web.Extensions.dll -r:$R/System.Security.dll \
  -r:$R/System.IO.Compression.dll -r:$R/System.IO.Compression.FileSystem.dll src/*.cs
echo "built build/Sage.exe"
