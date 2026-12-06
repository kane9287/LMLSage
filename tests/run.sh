#!/bin/sh
# Builds the test runner (all of src/ + tests/Runner.cs) with Mono and runs it against tests/fixtures/basic.
set -e
cd "$(dirname "$0")/.."
R=/usr/lib/mono/4.8-api
mkdir -p build
[ -d tests/fixtures/basic ] || python3 tests/make_fixture.py tests/fixtures/basic
mcs -langversion:6 -nostdlib -target:exe -main:LmlSage.Tests.Runner -resource:rules/lml-rules.json,lml-rules.json -resource:rules/asi-natives.json,asi-natives.json -resource:rules/game-controls.json,game-controls.json -resource:assets/sage.ico,sage.ico -resource:watcher/prebuilt/SageWatcher.asi,SageWatcher.asi $(for f in assets/owl_*.png; do echo "-resource:$f,$(basename $f)"; done) \
  -out:build/Sage.Tests.exe \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Xml.dll -r:$R/System.Xml.Linq.dll \
  -r:$R/System.Windows.Forms.dll -r:$R/System.Drawing.dll -r:$R/System.Web.Extensions.dll -r:$R/System.Security.dll \
  -r:$R/System.IO.Compression.dll -r:$R/System.IO.Compression.FileSystem.dll src/*.cs tests/Runner.cs
mono build/Sage.Tests.exe tests/fixtures/basic
