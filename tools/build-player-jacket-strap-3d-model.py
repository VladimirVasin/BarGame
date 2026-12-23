"""Hero V2 M-65 internal waist tape. Coordinates relative to the spine's waist station."""

import argparse
import importlib.util
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Assets/Resources/Player"
sys.path.insert(0, str(ROOT / "tools"))
sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location("strap_kit", ROOT / "tools/build-city-fair-3d-model.py")
kit = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = kit
spec.loader.exec_module(kit)
import player_detailed_model as hero

kit.SURFACES = {"Tape": (.22, .24, .17)}
WAIST = 1.105


def strap():
    item = kit.Item("JacketWaistTape")
    # Follow the inner 25-column canvas, from facing to facing. Return the
    # ends just inside the opening. Neither end bridges the visible knit.
    path = []
    z, rx, ry, cy = next(p for p in hero.JACKET_PROFILES if p[0] == 1.115)
    for i in range(25):
        a = -math.pi / 2 + .24 + (math.tau - .48) * i / 24
        x = (rx - .004) * math.cos(a)
        y = hero._jacket_y(x, z, rx - .004, ry - .004, cy, math.sin(a) > 0)
        path.append((-x * .92, -y * (.925 if y > 0 else .956)))
    path = [(-.032, path[0][1] - .002)] + path + [(.033, path[-1][1] - .003)]
    vertices, faces = [], []
    # Rolled, softened long edges of the webbing, one closed solid.
    profile = ((-.010, 0), (-.011, .001), (-.011, .003), (-.010, .004),
               (.010, .004), (.011, .003), (.011, .001), (.010, 0))
    n = len(profile)
    for i, (x, depth) in enumerate(path):
        radius = math.hypot(x, depth)
        for h, inset in profile:
            scale = 1 - inset / radius
            vertices.append((x * scale, h, depth * scale))
        if i:
            for j in range(n):
                l, r = (i-1)*n + j, (i-1)*n + (j+1) % n
                faces.append((l, r, r+n, l+n))
    faces.extend((tuple(reversed(range(n))), tuple(range(len(vertices)-n, len(vertices)))))
    if kit.bp.signed_volume((vertices, faces)) < 0:
        faces = [tuple(reversed(f)) for f in faces]
    item.add("Tape", (vertices, faces))
    for x, depth in (path[0], path[-1]):
        item.box("Tape", (x * 1.08, 0, depth - .002), (.007, .024, .006), chamfer=.001)
    return item


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    tape = strap()
    signature = kit.signature([tape])
    if signature != kit.signature([strap()]):
        raise ValueError("Non-deterministic jacket tape")
    data = kit.manifest([tape], signature)
    data.update(generator="tools/build-player-jacket-strap-3d-model.py", generator_version="1.0.0",
                waist_m=WAIST, bone="spine", width_m=.022)
    path = OUT / "JacketWaistTape.json"
    if not args.validate_only:
        kit.export(kit.build_objects([tape])[0], OUT / "JacketWaistTape.fbx")
    kit.verify_fbx(OUT, data)
    if args.validate_only:
        if json.loads(path.read_text()) != json.loads(json.dumps(data)):
            raise ValueError("Jacket tape manifest out of date")
    else:
        path.write_text(json.dumps(data, indent=2) + "\n")
    print("Jacket waist tape dimensions, closed solids and FBX round trip OK")


if __name__ == "__main__":
    main()
