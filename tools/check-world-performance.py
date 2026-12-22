"""Check a complete WorldPerformanceProbe batch without launching Unity.

Print the commands for a fresh directory with
  python3.12 tools/check-world-performance.py DIR --commands /path/to/Player
Check the saved results with
  python3.12 tools/check-world-performance.py DIR --csv DIR/phases.csv

Use the executable inside a BuildMacOSPerformance .app. Run each command in a
separate process, in order, with BP_SILENT_PLAY=1. Each process gets
-bp-world-probe <mode> <new absolute .csv> -logFile <absolute .log>.
Keep the 35 route names as file stems. Optional <route>.rss files contain one
RSS sample in KiB per line. Use 2560x1440 except for .720 controls at 1280x720.

menu and menu.warm run mode menu twice. menu.noPSO passes -bp-city-pso-record
without -bp-city-journey to suppress warmup without recording states.
survey, street, crowd and ride use mode journey plus -bp-city-journey <route>.
Copy the four files named by JOURNEY DONE from the Player's
Application.temporaryCachePath/CityJourney to DIR/CityJourney, retaining file
names, or pass --journey-dir. Their labels and counters join by frame number.
All interval durations come from WorldPerformanceProbe.
"""

import argparse
import csv
import math
import re
import shlex
import sys
from collections import Counter, defaultdict
from pathlib import Path

LOCATIONS = {
    "City": "City", "Ridge": "City", "Cannery": "City", "Docks": "City",
    "MountainRoad": "MountainRoad", "AlpineVillage": "AlpineVillage",
    "VillageNight": "AlpineVillage", "SkiLodge": "AlpineVillage",
    "Bar": "BarInterior", "Church": "ChurchInterior", "Home": "HomeInterior",
    "Supermarket": "SupermarketInterior", "MothersHouse": "MothersHouseInterior",
    "Stairwell": "StairwellInterior", "hall": "CityHallInterior", "pawn": "PawnshopInterior",
}
COMBAT = {"standard": "Standard", "endless": "Endless", "story": "Endless",
          "lab": "Laboratory", "crane": "Crane"}
ENEMIES = ["Zombie", "Docker", "Crane", "Room", "Imprint", "LongExposure"]
JOURNEYS = {
    "survey": [f"{site}-{part}" for site in ["arrival", "park", "market", "church", "port"]
               for part in ("cut", "first", "repeat")],
    "street": ["cap", "live", "live", "control", "live", "live", "stop", "stop", "bar", "street", "zoom", "live"],
    "ride": ["approach", "platform", "boarding", "ride"],
    "crowd": ["crowd"],
}
ROUTES = sorted([*LOCATIONS, *COMBAT, *JOURNEYS, "ring", "opening", "sleep", "poppy",
                 "menu", "menu.warm", "menu.noPSO", "MothersHouse.720", "AlpineVillage.720", "City.720"])
SCENES = set(LOCATIONS.values()) | {"MainMenu", "DoorTransition", "AreaLoading", "CityRidge", "CombatTest"}
P95_MS, PEAK_MS, LOAD_PEAK_MS = 16.67, 50, 100
LOAD = {"Boot", "Load", "Activate", "before_route", "after_route", "opening_set",
        "sleep_ready", "combat_start", "maze_exit"}

# Ordered marks reflect WorldPerformanceProbe's coroutines. A mark followed
# immediately by another mark need not own an Update, e.g. lab_switch_Zombie.
def expected_marks(route):
    if route in JOURNEYS:
        return ["Journey"]
    if route == "menu":
        return ["menu_first", "menu_repeat"]
    if route == "ring":
        return [
            "Load", "city_ready", "door_in0", "hall0", "door_out0", "back0", "door_in1", "hall1", "door_out1",
            "back1", "area_MountainRoad_0", "ready_area_MountainRoad_0", "area_AlpineVillage_1",
            "ready_area_AlpineVillage_1", "area_MountainRoad_2", "ready_area_MountainRoad_2", "area_City_3",
            "ready_area_City_3",
        ]
    if route == "opening":
        return ["opening_" + part for part in [
            "load", "set", "cabin", "street", "street_far", "threshold", "fall", "contact", "startle",
            "recover", "seated", "stand", "after",
        ]]
    if route == "sleep":
        return ["sleep_" + part for part in [
            "load", "ready", "before", "lie", "face", "nightmare", "montage", "startle", "recover", "return",
            "seated", "stand", "after",
        ]]
    if route == "poppy":
        return ["poppy_" + part for part in [
            "bar_load", "counter", "city_load", "street_1", "street_2", "field", "wake", "stand", "after",
        ]]
    if route in COMBAT:
        marks = ["combat_start"] if route != "story" else [
            "maze_load", "maze_entry", "maze_room_1", "maze_puzzle_1", "maze_after_1", "maze_room_2",
            "maze_puzzle_2", "maze_awaken", "maze_crowd", "maze_after_2", "maze_room_3", "maze_puzzle_3",
            "maze_after_3", "maze_door", "maze_exit",
        ]
        marks += ["combat_load", "combat_arrival", "combat_pan", "combat_repeat"]
        if route == "lab":
            return marks + [f"lab_{event}_{enemy}" for enemy in ENEMIES for event in ("switch", "ready", "fight")]
        if route == "standard":
            marks.append("warehouse_reveal")
        if route in ("story", "endless"):
            marks.append("warehouse_close")
        marks += ["warehouse_fight", "warehouse_reset_frames"]
        if route == "endless":
            marks.append("warehouse_rebuild")
        if route == "standard":
            marks += ["warehouse_ambush", "warehouse_ambush_replay", "warehouse_after_ambush"]
        return marks
    marks = ["Load"]
    if route in ("hall", "pawn"):
        marks.append("Activate")
    marks += ["first", "idle", "pan1", "pan2", "settle"]
    if route == "Home":
        marks += ["bath_enter", "bath", "balcony_enter", "balcony", "bath_back"]
        marks += [f"home_day_{day}" for day in range(1, 8)]
    else:
        marks += ["walk", "after_walk"]
    if route in ("AlpineVillage", "VillageNight", "MountainRoad", "Bar", "Ridge"):
        marks.append("live")
    if route == "Stairwell":
        marks += ["door_home", "visit_home", "door_stair", "return_stair"]
    if route in ("Home", "Supermarket", "City"):
        marks += ["inventory", "ui_gap", "journal", "ui_gap", "pause", "ui_back"]
    return marks


MIN_FRAMES = {
    "Activate": 0, "opening_set": 0, "sleep_ready": 0, "combat_start": 0, "maze_exit": 0,
    "warehouse_ambush_replay": 0, "menu_first": 240, "menu_repeat": 420, "first": 32,
    "idle": 240, "pan1": 180, "pan2": 180, "settle": 100, "after_walk": 150,
    "bath_enter": 20, "bath": 200, "balcony_enter": 20, "balcony": 200, "bath_back": 40,
    "inventory": 160, "journal": 160, "pause": 160, "ui_gap": 18, "ui_back": 95,
    "visit_home": 210, "return_stair": 240, "city_ready": 80, "hall0": 220, "hall1": 220,
    "back0": 220, "back1": 220, "opening_after": 120, "sleep_after": 120, "poppy_after": 180,
    "opening_seated": 60, "sleep_seated": 60, "sleep_before": 48, "combat_arrival": 48,
    "combat_pan": 180, "combat_repeat": 180, "warehouse_after_ambush": 110,
    "warehouse_reset_frames": 60, "warehouse_rebuild": 90, "warehouse_reveal": 90,
    "warehouse_close": 24, "maze_entry": 90, "maze_awaken": 50, "maze_door": 65,
}


def minimum(phase):
    for prefix, count in (("home_day_", 110), ("ready_area_", 170), ("lab_ready_", 18),
                          ("lab_switch_", 0), ("maze_room_", 65), ("maze_after_", 50)):
        if phase.startswith(prefix):
            return count
    return MIN_FRAMES.get(phase, 1)


WORLD_FIELDS = [
    "phase", "scene", "t", "ms", "f", "n", "focus", "w", "h", "lights", "cams", "gen", "draw", "setpass",
    "tri", "shad", "gc", "mem", "managed", "mt", "up", "gpu", "main", "render",
]
CITY_CPU = ["model", "shadow", "light", "rain", "pedestrian", "cannery", "streaming"]
CITY_FIELDS = [
    "phase", "frame", "ms", "npc", "ambient", "visibleLights", "buildMs", "stage",
] + [key + "Ns" for key in CITY_CPU]
OUTPUT = [
    "route", "phase", "n", "sec", "fps", "med", "p95", "p99", "max", "n33", "n50", "n100", "badfocus", "wh",
    "main", "render", "gpucount", "draw", "setpass", "tri", "shad", "lights", "mem", "end", "managed", "gen",
    "up", "peakframe", "peakup", "share33", "share50", "share100", "gpuRaw", "gpup95Raw", "cameraIntervals",
    "uploadIntervals", "nearIntervals", "medCPULoop", "up50", "near50", "gcnear50", "up100", "near100",
    "gcnear100", "rssMiB", "scene", "device", "api", "unity", "quality", "screen", "steps", "lostMs",
    "lostMsPerMinute", "attacks", "live", "totalMs", "movementMs", "actorsMs", "presentationMs",
    "maxPedestrians", "lightsMedian", "lightsMax", "buildMaxMs", "buildStage", "buildTotalMs",
] + [key + agg + "Ms" for key in CITY_CPU for agg in ("Med", "P95", "Peak")] + [
    "p95LimitMs", "peakLimitMs", "violations"]


def require(condition, message):
    if not condition:
        raise ValueError(message)


def number(value):
    result = float(value)
    require(math.isfinite(result), f"invalid value {value!r}")
    return result


def records(path, fields):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream, strict=True)
        header = reader.fieldnames or []
        require(set(fields) <= set(header) and len(header) == len(set(header)), f"{path.name} invalid header")
        for row in reader:
            require(None not in row and None not in row.values(), f"{path.name} malformed line {reader.line_num}")
            for key in fields:
                if key in ("phase", "stage", "scene"):
                    continue
                row[key] = number(row[key]) if key in ("t", "ms", "gpu", "main", "render", "buildMs") else int(row[key])
            require(row["phase"] and row["ms"] > 0, f"{path.name} invalid interval at line {reader.line_num}")
            yield row


def load_world(path):
    rows = list(records(path, WORLD_FIELDS))
    require(rows, "no Update intervals")
    for i, row in enumerate(rows):
        require(row["focus"] in (0, 1) and min(row["up"], row["gen"], row["cams"]) >= 0,
                f"invalid counters at frame {row['f']}")
        if i:
            prev = rows[i - 1]
            require(row["f"] == prev["f"] + 1 and abs((row["t"] - prev["t"]) * 1000 - row["ms"]) < .002,
                    f"missing/duplicate frame or invalid clock at {row['f']}")
        # The counters may be reported one Update late, even across a mark.
        next_row = rows[min(i + 1, len(rows) - 1)]
        row["near"] = row["up"] > 0 or next_row["up"] > 0
        row["gcnear"] = next_row["gen"] != rows[max(0, i - 1)]["gen"]
    return rows


def mode(values):
    return Counter(values).most_common(1)[0][0]


def check_marks(route, rows, log):
    marks = re.findall(r"WORLD PHASE [\d.,]+ (\S+) (\d+) .*? (\d+x\d+)", log)
    expected = expected_marks(route)
    actual = [phase for phase, _, _ in marks]
    if actual != expected:
        missing = list((Counter(expected) - Counter(actual)).elements())
        raise ValueError(f"incomplete or out-of-order phase log, missing {missing}, got {actual}")
    spans = [("Boot", 0)] + [(phase, int(index)) for phase, index, _ in marks]
    for (phase, start), (_, end) in zip(spans, spans[1:] + [("", len(rows))]):
        require(end <= len(rows) and end - start >= minimum(phase),
                f"{phase} only {end - start} intervals, expected at least {minimum(phase)}")
        require(all(rows[i]["phase"] == phase for i in range(start, end)), f"{phase} differs from log")
    return mode(screen for _, _, screen in marks)


def join_journey(route, rows, log, directories):
    matches = re.findall(r"JOURNEY DONE frames=(\d+) csv=([^\r\n]+)", log)
    require(len(matches) == 1, "missing or duplicate JOURNEY DONE")
    size, filename = matches[0]
    # The original temporary path in a Player log is never a trusted input path.
    filename = Path(filename.strip().replace("\\", "/")).name
    require(re.fullmatch(route + r"-\d+\.csv", filename), f"unexpected journey filename {filename}")
    candidates = {d.resolve() / filename for d in directories if (d / filename).is_file()}
    require(len(candidates) == 1, f"expected one CityJourney/{filename}")
    data = list(records(candidates.pop(), CITY_FIELDS))
    require(len(data) == int(size) and data, "journey sample count differs from log")
    for i, sample in enumerate(data):
        if i:
            require(data[i - 1]["frame"] < sample["frame"], "non-monotonic journey frames")
    require(rows[0]["f"] <= data[0]["frame"] and data[-1]["frame"] <= rows[-1]["f"], "unmatched journey frames")
    begins = re.findall(r"JOURNEY phase=(\S+) frame=(\d+)", log)
    require([p for p, _ in begins] == JOURNEYS[route], "missing or out-of-order journey phases")
    by_frame = {r["frame"]: r for r in data}
    for phase, frame in begins:
        sample = by_frame.get(int(frame) + 1)
        require(sample and sample["phase"] == phase, f"{phase} missing first journey frame")
    counts = Counter(d["phase"] for d in data)
    require(set(counts) == set(JOURNEYS[route]), "inconsistent journey phases")
    if route in ("survey", "street"):
        for phase, repeats in Counter(JOURNEYS[route]).items():
            length = (10 if phase.endswith("-cut") else 180) if route == "survey" else (50 if phase == "zoom" else 100)
            require(counts[phase] == length * repeats, f"{phase} incomplete journey")
    for phase, seconds in (("ride", 90), ("approach", 5), ("crowd", 36)):
        if phase in counts:
            require(sum(d["ms"] for d in data if d["phase"] == phase) >= seconds * 1000 - 1, f"short {phase}")
    for row in rows:
        frame = row["f"]
        if frame in by_frame:
            row["journey"] = by_frame[frame]
            row["phase"] = row["journey"]["phase"]
        elif frame < data[0]["frame"]:
            row["phase"] = "before_route"
        else:
            row["phase"] = "after_route" if frame > data[-1]["frame"] else "between"


def fight_data(route, log):
    if route not in COMBAT:
        return {}
    require(f"WORLD COMBAT mode={COMBAT[route]} story={route == 'story'} " in log, "wrong combat mode")
    if route == "story":
        require(re.search(r"WORLD MAZE awake=True mobile=[1-9]\d*", log), "maze crowd missing")
    if route == "standard":
        require("WORLD AMBUSH restarted interactive" in log, "missing interactive ambush restart")
    result = {}
    for phase, values in re.findall(r"WORLD FIGHT (\S+) ([^\r\n]+)", log):
        require(phase not in result, f"duplicate fight {phase}")
        fields = dict(re.findall(r"(\w+)=([^\s]+)", values))
        stats = {key: int(fields[key]) for key in ("steps", "attacks", "live")}
        stats["lostMs"] = number(fields["lost"]) * 1000
        for key in ("totalMs", "movementMs", "actorsMs", "presentationMs"):
            stats[key] = number(fields[key])
        require(min(stats.values()) >= 0 and stats["steps"] > 0, f"invalid fight counters for {phase}")
        result[phase] = stats
    expected = ["lab_fight_" + name for name in ENEMIES] if route == "lab" else ["warehouse_fight"]
    require(list(result) == expected, "missing or out-of-order fight results")
    return result


def percentile(values, percent=50):
    ordered = sorted(values)
    return ordered[(len(ordered) * percent - 1) // 100] if ordered else None


def aggregate(route, phase, rows, metadata, fight):
    def values(key, minimum=0, scale=1):
        return [r[key] / scale for r in rows if r[key] >= minimum]

    times = values("ms")
    seconds = sum(times) / 1000
    count = len(rows)
    peak = max(rows, key=lambda r: r["ms"])
    gpu = [r["gpu"] for r in rows if r["gpu"] > 0]
    result = dict(metadata, route=route, phase=phase, scene=mode(r["scene"] for r in rows),
                  n=count, sec=seconds, fps=count / seconds, med=percentile(times),
                  p95=percentile(times, 95), p99=percentile(times, 99), max=peak["ms"],
                  peakframe=peak["f"], peakup=peak["up"], badfocus=sum(not r["focus"] for r in rows),
                  wh=mode(f"{r['w']}×{r['h']}" for r in rows), cameraIntervals=sum(r["cams"] > 0 for r in rows),
                  up=sum(r["up"] for r in rows), gen=rows[-1]["gen"] - rows[0]["gen"],
                  uploadIntervals=sum(r["up"] > 0 for r in rows), nearIntervals=sum(r["near"] for r in rows),
                  gpuRaw=percentile(gpu), gpup95Raw=percentile(gpu, 95), gpucount=len(gpu),
                  medCPULoop=percentile(values("mt", scale=1e6)))
    for key in ("main", "render", "lights"):
        result[key] = percentile(r[key] for r in rows if r[key] > 0)
    for key in ("draw", "setpass", "tri", "shad"):
        result[key] = percentile(values(key))
    for key in ("mem", "managed"):
        result[key] = max(values(key, scale=2**20), default=None)
    if rows[-1]["mem"] >= 0:
        result["end"] = rows[-1]["mem"] / 2**20
    for limit in (33, 50, 100):
        slow = [r for r in rows if r["ms"] > limit]
        result[f"n{limit}"] = len(slow)
        result[f"share{limit}"] = 100 * len(slow) / count
        if limit > 33:
            for key in ("up", "near", "gcnear"):
                result[f"{key}{limit}"] = sum(r[key] > 0 for r in slow)
    if fight:
        result.update(fight, lostMsPerMinute=fight["lostMs"] * 60 / seconds)
    if "journey" in rows[0]:
        samples = [r["journey"] for r in rows]
        heaviest = max(samples, key=lambda r: r["buildMs"])
        result.update(maxPedestrians=max(r["npc"] + r["ambient"] for r in samples),
                      lightsMedian=percentile(r["visibleLights"] for r in samples),
                      lightsMax=max(r["visibleLights"] for r in samples),
                      buildStage=heaviest["stage"], buildMaxMs=heaviest["buildMs"],
                      buildTotalMs=sum(r["buildMs"] for r in samples))
        for key in CITY_CPU:
            cpu = [r[key + "Ns"] / 1e6 for r in samples if r[key + "Ns"] >= 0]
            for stat, rank in (("Med", 50), ("P95", 95), ("Peak", 100)):
                result[key + stat + "Ms"] = percentile(cpu, rank)

    loading = phase in LOAD or phase.endswith("_load") or phase.startswith(("door_", "area_"))
    result["p95LimitMs"] = None if loading else P95_MS
    result["peakLimitMs"] = LOAD_PEAK_MS if loading else PEAK_MS
    failures = []
    if not loading and result["p95"] > P95_MS:
        failures.append("p95")
    if result["max"] > result["peakLimitMs"]:
        failures.append("max")
    if result.get("lostMs", 0) > 0:
        failures.append("lostMs")
    result["violations"] = " ".join(failures)
    return {k: round(v, 3) if isinstance(v, float) else v for k, v in result.items()}


def process(root, route, directories):
    base = route.split(".")[0]
    log = (root / (route + ".log")).read_text(encoding="utf-8-sig", errors="replace")
    error = re.search(r"(?m)^.*(?:WORLD FAILED|JOURNEY FAILED|\b\w*Exception:|Shader error in ).*$", log)
    require(not error, error.group()[:300] if error else "")
    rows = load_world(root / (route + ".csv"))
    saved = re.findall(r"WORLD SAVED (\S+) (\d+)", log)
    require(saved == [("journey" if route in JOURNEYS else base, str(len(rows)))], "missing or mismatched WORLD SAVED")
    info = re.findall(r"WORLD INFO (.+?) (\S+) (\d+\.\d+\.\S+) ([^\r\n]+)", log)
    require(len(info) == 1, "missing or ambiguous WORLD INFO")
    metadata = dict(zip(("device", "api", "unity", "quality"), info[0]))
    metadata["screen"] = check_marks(base, rows, log)
    if route.endswith(".720"):
        require(metadata["screen"] == "1280x720", "wrong 720p control resolution")
    rss = root / (route + ".rss")
    if rss.is_file():
        peak = max((int(line) for line in rss.read_text().splitlines() if line.strip()), default=0)
        if peak > 0:
            metadata["rssMiB"] = peak / 1024
    if base == "Stairwell":
        require(re.search(r"WORLD GI resumed contributors=[1-9]\d*", log), "GI did not resume")
    if base in JOURNEYS:
        join_journey(base, rows, log, directories)
    fights = fight_data(base, log)
    groups = defaultdict(list)
    for row in rows:
        groups[row["phase"]].append(row)
    if base in LOCATIONS:
        require(mode(r["scene"] for r in groups["idle"]) == LOCATIONS[base], "wrong destination scene")
    phases = [aggregate(route, phase, samples, metadata, fights.get(phase))
              for phase, samples in groups.items()]
    scenes = set(re.findall(r"WORLD LOAD [\d.,]+ (\S+) (?:Single|Additive)", log))
    scenes.update(row["scene"] for row in rows)
    return phases, scenes


def print_commands(root, player):
    print("# Use a fresh output directory. Run one Player at a time in this order.")
    print("# Keep each JOURNEY DONE CSV under CityJourney with its original filename.")
    menu = ["menu", "menu.warm", "menu.noPSO"]
    for route in menu + [name for name in ROUTES if name not in menu]:
        width, height = ("1280", "720") if route.endswith(".720") else ("2560", "1440")
        mode = "journey" if route in JOURNEYS else route.split(".")[0]
        command = [str(player.resolve()), "-screen-fullscreen", "0", "-screen-width", width,
                   "-screen-height", height, "-bp-world-probe", mode, str(root / (route + ".csv")),
                   "-logFile", str(root / (route + ".log"))]
        if route in JOURNEYS:
            command += ["-bp-city-journey", route]
        if route == "menu.noPSO":
            command.append("-bp-city-pso-record")
        print("BP_SILENT_PLAY=1 " + shlex.join(command))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="Budget: p95 <= 16.67 ms and peak <= 50 ms during play, peak <= 100 ms during loading, "
               "zero dropped combat time. Exit 0 pass, 1 budget violations, 2 incomplete or invalid evidence.")
    parser.add_argument("directory", type=Path, help="WorldPerformanceProbe batch directory")
    parser.add_argument("--commands", metavar="PLAYER", type=Path,
                        help="print shell commands for this Player executable and exit without running them")
    parser.add_argument("--journey-dir", type=Path, help="override the CityJourney sidecar directory")
    parser.add_argument("--csv", type=Path, help="write phase aggregates even on a failing check")
    parser.add_argument("--report-only", action="store_true", help="report budget violations without exit 1")
    args = parser.parse_args()
    root = args.directory.resolve()
    if args.commands:
        print_commands(root, args.commands)
        return 0
    if not root.is_dir():
        parser.error(f"missing directory {root}")
    directories = [args.journey_dir] if args.journey_dir else [root / "CityJourney", root.parent / "CityJourney"]
    if args.csv:
        dest = args.csv.resolve()
        if dest.suffix != ".csv" or dest in {root / (r + ".csv") for r in ROUTES} or any(
                dest.parent == d.resolve() for d in directories):
            parser.error("--csv must name a separate aggregate CSV")
    phases, errors, scenes, environments, screens = [], [], set(), set(), set()
    for route in ROUTES:
        try:
            data, observed = process(root, route, directories)
        except (ValueError, KeyError, OSError, csv.Error) as error:
            errors.append(f"{route} {error}")
            continue
        phases.extend(data)
        scenes.update(observed)
        environments.add(tuple(data[0][key] for key in ("device", "api", "unity", "quality")))
        if not route.endswith(".720"):
            screens.add(data[0]["screen"])
    if len(environments) > 1 or len(screens) > 1:
        errors.append(f"mixed Player environments {sorted(environments)}, screens {sorted(screens)}")
    if SCENES - scenes:
        errors.append("missing scenes " + ", ".join(sorted(SCENES - scenes)))
    if args.csv:
        try:
            with args.csv.open("w", encoding="utf-8-sig", newline="") as stream:
                writer = csv.DictWriter(stream, fieldnames=OUTPUT)
                writer.writeheader()
                writer.writerows(phases)
        except OSError as error:
            parser.error(str(error))
    for error in errors:
        print(f"INVALID {error}", file=sys.stderr)
    violations = [p for p in phases if p["violations"]]
    for row in violations:
        metrics = " ".join(f"{k}={row[k]}" for k in row["violations"].split())
        print(f"OVER {row['route']}/{row['phase']} {metrics} peakFrame={row['peakframe']}")
    print(f"{len({p['route'] for p in phases})}/{len(ROUTES)} runs, {len(SCENES & scenes)}/{len(SCENES)} scenes, "
          f"{len(phases)} phases, {sum(p['badfocus'] for p in phases)} unfocused intervals, "
          f"{len(violations)} phases over budget, {len(errors)} invalid inputs")
    if errors:
        return 2
    return int(bool(violations) and not args.report_only)


if __name__ == "__main__":
    sys.exit(main())
