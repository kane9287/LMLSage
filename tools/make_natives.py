# Builds rules/asi-natives.json: the game functions ("natives") that two scripts shouldn't both control.
# Source: alloc8or/rdr3-nativedb-data natives.json (https://github.com/alloc8or/rdr3-nativedb-data).
# Usage: python tools/make_natives.py natives.json > rules/asi-natives.json
import json, sys
CATS = [
 ("weather", "Weather", "sets or freezes the weather",
  ["SET_WEATHER_TYPE", "_SET_WEATHER_TYPE_2", "SET_RANDOM_WEATHER_TYPE", "CLEAR_WEATHER_TYPE_PERSIST", "_CLEAR_WEATHER_TYPE_PERSIST_OVERTIME",
   "SET_CURR_WEATHER_STATE", "_SET_WEATHER_TYPE_FROZEN", "_SET_OVERRIDE_WEATHER", "CLEAR_OVERRIDE_WEATHER", "_SET_WEATHER_VARIATION",
   "_SET_SNOW_COVERAGE_TYPE", "_SET_SNOW_LEVEL", "SET_WIND_SPEED", "SET_WIND_DIRECTION", "SET_RAIN"]),
 ("time", "Time of day", "sets, pauses or advances the clock",
  ["SET_CLOCK_TIME", "PAUSE_CLOCK", "_PAUSE_CLOCK_THIS_FRAME", "ADVANCE_CLOCK_TIME_TO", "SET_CLOCK_DATE"]),
 ("screenfx", "Screen effects", "applies timecycle modifiers or post effects",
  ["SET_TIMECYCLE_MODIFIER", "SET_TIMECYCLE_MODIFIER_STRENGTH", "SET_TRANSITION_TIMECYCLE_MODIFIER", "SET_TRANSITION_OUT_OF_TIMECYCLE_MODIFIER",
   "CLEAR_TIMECYCLE_MODIFIER", "ANIMPOSTFX_PLAY", "_ANIMPOSTFX_PLAY_TIMED", "ANIMPOSTFX_STOP", "ANIMPOSTFX_STOP_ALL"]),
 ("population", "Population density", "changes how many people, animals or wagons spawn",
  ["_SET_AMBIENT_PED_DENSITY_MULTIPLIER_THIS_FRAME", "SET_SCENARIO_PED_DENSITY_MULTIPLIER_THIS_FRAME", "_SET_AMBIENT_ANIMAL_DENSITY_MULTIPLIER_THIS_FRAME",
   "_SET_AMBIENT_HUMAN_DENSITY_MULTIPLIER_THIS_FRAME", "_SET_SCENARIO_ANIMAL_DENSITY_MULTIPLIER_THIS_FRAME", "_SET_SCENARIO_HUMAN_DENSITY_MULTIPLIER_THIS_FRAME",
   "_SET_SCENARIO_PED_DENSITY_THIS_FRAME", "SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME", "SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME",
   "SET_PARKED_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME"]),
 ("law", "Wanted level & bounty", "changes the wanted level, bounty or law response",
  ["SET_WANTED_SCORE", "CLEAR_WANTED_SCORE", "SET_PLAYER_WANTED_LEVEL", "CLEAR_PLAYER_WANTED_LEVEL", "SET_MAX_WANTED_LEVEL", "_SET_MAX_WANTED_LEVEL_2",
   "_SET_DISABLE_PLAYER_WANTED_LEVEL", "SET_WANTED_LEVEL_MULTIPLIER", "_SET_WANTED_COOLDOWN", "SET_BOUNTY", "CLEAR_BOUNTY"]),
 ("hud", "HUD & minimap", "shows or hides the HUD or radar",
  ["DISPLAY_HUD", "DISPLAY_RADAR", "SET_RADAR_ZOOM", "_SET_RADAR_CONFIG_TYPE", "SET_MINIMAP_HIDE_FOW"]),
 ("camera", "Camera", "changes the gameplay camera, field of view or camera shake",
  ["SET_CAM_FOV", "_SET_GAMEPLAY_CAM_PARAMS_THIS_UPDATE", "SET_GAMEPLAY_CAM_MAX_MOTION_BLUR_STRENGTH_THIS_UPDATE", "SET_GAMEPLAY_CAM_SHAKE_AMPLITUDE",
   "_SET_GAMEPLAY_CAM_INITIAL_ZOOM"]),
 ("playermodel", "Player model", "swaps the player's character model",
  ["SET_PLAYER_MODEL"]),
 ("cores", "Health/stamina/Dead Eye cores", "sets core or Dead Eye values",
  ["_SET_ATTRIBUTE_CORE_VALUE", "_ENABLE_ATTRIBUTE_CORE_OVERPOWER", "_SET_DEADEYE_ABILITY_LEVEL", "_SET_DEADEYE_ABILITY_DEPLETION_DELAY"]),
 ("timescale", "Slow motion", "changes the game speed",
  ["SET_TIME_SCALE"]),
]
db = json.load(open(sys.argv[1], encoding="utf-8"))
byname = {v["name"]: h for ns in db.values() for h, v in ns.items()}
out = {"format": 1, "source": "https://github.com/alloc8or/rdr3-nativedb-data", "categories": []}
for key, label, verb, names in CATS:
    missing = [n for n in names if n not in byname]
    if missing: sys.stderr.write(key + ": not in the database: " + ", ".join(missing) + "\n")
    out["categories"].append({"key": key, "label": label, "verb": verb,
                              "natives": [{"name": n, "hash": byname[n]} for n in names if n in byname]})
print(json.dumps(out, indent=1))
