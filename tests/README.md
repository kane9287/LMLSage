# Developer tests

Small console harnesses used while developing Sage. Each file has its own `Main`, so build one at a time with the app sources, for example:

```
mcs -langversion:6 -nostdlib -main:LmlSage.RoundTrip -out:roundtrip.exe <same -r: references as build.sh> ../src/*.cs RoundTrip.cs
mono roundtrip.exe "<path to a game folder with LML>"
```

| Test | Checks |
|---|---|
| RoundTrip | mods.xml loads and saves byte-identical |
| BackupTest | pinned original, verification, tamper refusal, safety snapshot on restore |
| FolderTest | finding the game and lml folders from any starting folder |
| MinerTest / MinerTest2 | Advisor sentence mining (expects specific mods to be installed; adapt the sample text to your setup) |
| CommunityTest | forum post splitting and consensus merging |
