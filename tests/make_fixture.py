# Generates tests/fixtures/basic: a tiny fake RDR2 + LML install exercising the Doctor, Advisor, merge and plugin code.
import os, sys
root = sys.argv[1]
def w(rel, text="", binary=None):
    p = os.path.join(root, rel); os.makedirs(os.path.dirname(p), exist_ok=True)
    if binary is not None: open(p, "wb").write(binary)
    else: open(p, "w", encoding="utf-8", newline="\n").write(text)
def install(folder, name, author, version, resources, link=""):
    w(f"lml/{folder}/install.xml", f'<?xml version="1.0" encoding="utf-8"?>\n<EasyInstall>\n  <Name>{name}</Name>\n  <Author>{author}</Author>\n  <Version>{version}</Version>\n  <Link>{link}</Link>\n  <Metadata></Metadata>\n  <Resources>\n    <Resource>\n{resources}    </Resource>\n  </Resources>\n</EasyInstall>\n')
def rep(game, file): return f"      <FileReplacement>\n        <GamePath>{game}</GamePath>\n        <FilePath>{file}</FilePath>\n      </FileReplacement>\n"
TC = "update:/common/data/timecycle/"
def gameconfig(pools): 
    items = "".join(f'          <Item>\n            <PoolName>{n}</PoolName>\n            <PoolSize value="{v}"/>\n          </Item>\n' for n, v in pools)
    return f'<?xml version="1.0" encoding="UTF-8"?>\n<fwAllConfigs>\n  <ConfigArray>\n    <Item>\n      <Build>Any</Build>\n      <Platforms>Any</Platforms>\n      <Config type="CGameConfig">\n        <PoolSizes>\n          <Entries>\n{items}          </Entries>\n        </PoolSizes>\n      </Config>\n    </Item>\n  </ConfigArray>\n</fwAllConfigs>\n'
def weapons(items):
    body = "".join(f'    <Item type="CWeaponInfo">\n      <Name>{n}</Name>\n      <Damage value="{d}"/>\n    </Item>\n' for n, d in items)
    return f'<?xml version="1.0" encoding="UTF-8"?>\n<CWeaponInfoBlob>\n  <Infos>\n{body}  </Infos>\n</CWeaponInfoBlob>\n'

# game folder
for f in ["RDR2.exe", "vfs.asi", "dinput8.dll", "ScriptHookRDR2.dll", "ModManager.Core.dll", "ModManager.NativeInterop.dll", "NLog.dll"]: w(f, "")
w("PlayerTweaks.asi", "PlayerTweaks v1"); w("scripts/PlayerTweaks.asi", "PlayerTweaks v2")   # same plugin twice, different versions
w("ReShadeLightingHelper.asi", "graphics helper")

# mods
install("LightingA", "Lighting Pack A", "Ann", "1.0", rep("update:/common/data/visualsettings.dat", "visualsettings.dat") + rep(TC + "timecycle_mods_1.xml", "timecycle_mods_1.xml"))
w("lml/LightingA/visualsettings.dat", "lighting a\n"); w("lml/LightingA/timecycle_mods_1.xml", "<tc/>\n")
wx = ["w_clear", "w_rain", "w_fog", "w_snow", "w_thunder", "w_cloudy"]
install("WeatherB", "Weather Pack B", "Bob", "2.0", "".join(rep(TC + x + ".xml", x + ".xml") for x in wx) + rep("update:/common/data/visualsettings.dat", "visualsettings.dat"))
for x in wx: w(f"lml/WeatherB/{x}.xml", f"<{x}/>\n")
w("lml/WeatherB/visualsettings.dat", "lighting b\n")
install("WeatherBPatch", "Weather Pack B Patch for Lighting Pack A", "Bob", "1.0", rep(TC + "w_rain.xml", "w_rain.xml"))
w("lml/WeatherBPatch/w_rain.xml", "<w_rain patched='1'/>\n")
install("PerfBooster", "Perf Booster", "Cara", "3.0", rep("update:/common/data/gameconfig.xml", "gameconfig.xml"))
w("lml/PerfBooster/gameconfig.xml", gameconfig([("AnimatedBuilding", 50), ("Building", 4000), ("CWeaponComponentInfo", 2000)]))
install("BigContent", "Big Content Mod", "Dan", "1.2", rep("update:/common/data/gameconfig.xml", "gameconfig.xml") + rep("update:/common/data/weapons.meta", "weapons.meta"))
w("lml/BigContent/gameconfig.xml", gameconfig([("AnimatedBuilding", 25), ("Building", 6000), ("ScenarioPoint", 9000)]))
w("lml/BigContent/weapons.meta", weapons([("WEAPON_REVOLVER_CATTLEMAN", 30), ("WEAPON_BOW", 50)]))
install("WeaponTweaks", "Weapon Tweaks", "Eve", "1.0", rep("update:/common/data/weapons.meta", "weapons.meta"))
w("lml/WeaponTweaks/weapons.meta", weapons([("WEAPON_REVOLVER_CATTLEMAN", 45), ("WEAPON_RIFLE_SPRINGFIELD", 90)]))
install("OutfitPack", "Outfit Pack", "Fay", "1.0", "      <StreamingFiles>stream</StreamingFiles>\n      <StreamingFiles>Options/Hats</StreamingFiles>\n      <DataFile type=\"LML_RPF_MANIFEST\">manifest_outfits.ymf</DataFile>\n")
w("lml/OutfitPack/stream/mp_male_hat_001.ytd", binary=b"\0" * 300000); w("lml/OutfitPack/stream/mp_male_hat_001.ydd", binary=b"\0" * 1000)
install("GunslingerImprovements", "Gunslinger Improvements", "Gus", "1.0", rep("update:/common/data/shop_items.meta", "shop_items.meta"), "https://www.nexusmods.com/reddeadredemption2/mods/7242")
w("lml/GunslingerImprovements/shop_items.meta", "<shop gunslinger='1'/>\n")
install("CatalogueImprovements", "Catalogue Improvements", "Cat", "2.0", rep("update:/common/data/shop_items.meta", "shop_items.meta"))
w("lml/CatalogueImprovements/shop_items.meta", "<shop catalogue='1'/>\n")

order = ["CatalogueImprovements", "GunslingerImprovements", "LightingA", "WeatherBPatch", "WeatherB", "PerfBooster", "BigContent", "WeaponTweaks", "OutfitPack"]
# Gunslinger must be BELOW Catalogue (shared rule) -> put it above to break the rule
order = ["GunslingerImprovements", "CatalogueImprovements", "LightingA", "WeatherBPatch", "WeatherB", "PerfBooster", "BigContent", "WeaponTweaks", "OutfitPack"]
names = {"LightingA": "Lighting Pack A", "WeatherB": "Weather Pack B", "WeatherBPatch": "Weather Pack B Patch for Lighting Pack A", "PerfBooster": "Perf Booster", "BigContent": "Big Content Mod", "WeaponTweaks": "Weapon Tweaks", "OutfitPack": "Outfit Pack", "GunslingerImprovements": "Gunslinger Improvements", "CatalogueImprovements": "Catalogue Improvements"}
mods = "".join(f'    <Mod folder="{f}">\n      <Name>{names[f]}</Name>\n      <Enabled>true</Enabled>\n      <Overwrite>false</Overwrite>\n      <DisabledGroups />\n    </Mod>\n' for f in order)
lo = "".join(f"    <Mod>{f}</Mod>\n" for f in order)
w("lml/mods.xml", f'<?xml version="1.0" encoding="utf-8"?>\n<ModsManager>\n  <Mods>\n{mods}  </Mods>\n  <LoadOrder>\n{lo}  </LoadOrder>\n</ModsManager>\n')
print("fixture written to", root)
