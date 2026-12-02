# Tests

`run.sh` (Mono) or `Tests.csproj` (Windows) builds `Runner.cs` with the app sources and runs it against `fixtures/basic`, a synthetic game made by `make_fixture.py`. The runner works on a temporary copy, so the fixture never changes. Exit code 0 means every check passed.

## Developer harnesses (`dev/`)

Small console harnesses used while developing Sage. Each file has its own `Main`, so build one at a time with the app sources, for example:

```
mcs -langversion:6 -nostdlib -main:LmlSage.RoundTrip -out:roundtrip.exe <same -r: references as build.sh> ../src/*.cs dev/RoundTrip.cs
mono roundtrip.exe "<path to a game folder with LML>"
```

| Test | Checks |
|---|---|
| RoundTrip | mods.xml loads and saves byte-identical |
| BackupTest | pinned original, verification, tamper refusal, safety snapshot on restore |
| FolderTest | finding the game and lml folders from any starting folder |
| MinerTest / MinerTest2 | Advisor sentence mining (expects specific mods to be installed; adapt the sample text to your setup) |
| CommunityTest | forum post splitting and consensus merging |
