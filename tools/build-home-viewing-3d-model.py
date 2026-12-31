"""The cassette viewer's furniture fitted to Home's south wall. Unity metres."""
import argparse
import importlib.util
import itertools
import json
import sys
from math import cos, sin, tau
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("flat", ROOT / "tools/build-new-year-apartment-3d-model.py")
flat = importlib.util.module_from_spec(spec)
spec.loader.exec_module(flat)
film, port = flat.film, flat.port


class Room(flat.theater.House):
    day = 1

    def group(self, key):
        g = super().group(f"D{self.day}_{key}")
        g.role = "Timber"  # Uniform metre UVs. Home supplies each real finish and repeat.
        return g

    def finish(self):
        # The receiver normally finishes a standalone prop.
        return self.root

    def box(self, key, *args):
        if key != "LampTube":
            super().box(key, *args)

    def place(self, build, x, y, z):
        # Face the film's +Z chair south, and the receiver north.
        offsets = {k: len(g.vertices) for k, g in self.groups.items()}
        build(self)
        for k, g in self.groups.items():
            for i in range(offsets.get(k, 0), len(g.vertices)):
                u, v, h = g.vertices[i]
                g.vertices[i] = (x-u, z-v, y+h)


def receiver(a):
    film.receiver(a)
    # Rounded smoked face catches a window reflection while switched off.
    rings = []
    for scale, depth in ((1, .012), (1, .001), (.94, -.014), (.68, -.028), (.32, -.036)):
        ring = []
        for i in range(24):
            t = tau*i/24
            def corner(v):
                return (1 if v > 0 else -1)*abs(v)**.34
            ring.append((.311*scale*corner(cos(t)), .233*scale*corner(sin(t)), depth))
        rings.append(ring)
    film.sweep(a, "Glass", rings)


def furniture(a):
    a.place(flat.chair, 3.40, 0, -1.94)
    a.place(receiver, 3.57, 1.02, -3.225)
    b = a.box
    for s in (-1, 1):
        for t in (-1, 1):
            a.rod("Oak", (3.57+s*.58, 0, -3.46+t*.236), (3.57+s*.58, .11, -3.46+t*.236), .041)
            a.rod("Oak", (4.26+s*.225, 0, -1.99+t*.219), (4.26+s*.209, .554, -1.99+t*.216), .029, 8, .041)
        b("Oak", 3.57+s*.639, .341, -3.46, .053, .464, .612)
    b("Veneer", 4.26, .578, -1.99, .61, .048, .59, .009)
    b("Oak", 4.26, .186, -1.99, .465, .032, .464, .006)
    b("Veneer", 3.57, .573, -3.46, 1.42, .054, .68, .009)
    b("Shadow", 3.57, .345, -3.762, 1.255, .437, .03)
    for y in (.125, .307):
        b("Oak", 3.57, y, -3.46, 1.275, .04, .617)
    b("Veneer", 3.57, .213, -3.128, 1.225, .14, .045, .005)
    for s in (-1, 1):
        b("Brass", 3.57+s*.411, .216, -3.095, .119, .022, .032, .006)
    for i in range(6):
        h = .13 + .025*sin(i)
        b(("Oak", "Velour", "Linen")[i%3], 3.067+i*.048, .327+h/2, -3.35, .043, h, .24, .003)
    for i in range(3):
        b(("Linen", "Braid", "Oak")[i], 4.26, .218+i*.032, -2, .21, .032, .276, .005)
    cable = [(3.33, .935, -3.733), (3.28, .82, -3.82), (3.13, .47, -3.841),
             (2.957, .335, -3.825), (2.763, .291, -3.787), (2.621, .349, -3.743),
             (2.577, .47, -3.76), (2.577, .47, -3.83)]
    for start, end in itertools.pairwise(cable):
        a.rod("Shadow", start, end, .008)
    for x, y in ((2.577, .47), (1.45, 1.225), (-2.75, .47)):
        b("Iron", x, y, -3.86, .137, .156, .04, .008)
        if y > 1:
            b("Linen", x, y, -3.833, .091, .105, .016, .005)
        else:
            a.rod("Shadow", (x, y, -3.84), (x, y, -3.817), .044, 12)
            if x > 0:
                a.rod("Bin", (x, y, -3.82), (x, y, -3.772), .035, 12)
            else:
                a.rod("Iron", (x, y, -3.819), (x, y, -3.816), .038, 12)
                for s in (-1, 1):
                    a.rod("Shadow", (x+.014*s, y, -3.816), (x+.014*s, y, -3.814), .005)


def window(a):
    b = a.box
    for z in (-3.45, -3.33):
        a.rod("Oxide", (4.766, 0, z), (4.766, 2.86, z), .026)
        for y in (.21, .746, 2.65):
            a.rod("Iron", (4.766, y-.032, z), (4.766, y+.032, z), .039)
    for y, z in ((.21, -3.45), (.746, -3.33)):
        a.rod("Oxide", (4.766, y, z), (4.766, y, -1.768), .024)
        for anchor in (-2.915, -1.958):
            b("Iron", 4.819, y, anchor, .124, .048, .038, .005)
    for i in range(14):
        z = -3.02+i*.096
        b("Iron", 4.763, .48, z, .142, .668, .068, .018)
        b("Oxide", 4.695, .48, z, .011, .52, .026, .005)
    b("Iron", 4.759, 1.505, -2.35, .245, .05, 1.584, .008)


def clutter(a):
    b = a.box
    film.lathe(a, "Iron", (4.13, .602, -1.872),
               [(0,.064),(.01,.072),(.034,.103),(.04,.103),(.04,.089),(.017,.068)],16)
    a.day = 2
    film.lathe(a, "Shadow", (4.13,.62,-1.872), [(0,.062),(.003,.063)])
    for i in range(9):
        t = i*2.39
        x,z = 4.13+.038*cos(t), -1.872+.038*sin(t)
        a.rod("Paper", (x,.629+i*.001,z), (x+.033*sin(t),.629+i*.001,z-.033*cos(t)), .006, 6)
    for i,(day,x,y,z) in enumerate(((2,4.39,.602,-2.145),(3,4.26,.602,-2.137),
            (4,3.025,.6,-3.34),(5,4.415,.602,-2.017),(6,3.021,.6,-3.546),
            (6,4.136,.602,-2.109),(7,4.159,.6,-3.576),(7,4.14,.6,-3.42),
            (7,4.275,.602,-1.857),(7,4.419,.602,-1.854),
            (5,3.129,.60,-3.35),(6,4.022,.60,-3.653),(7,2.987,0,-3.035),
            (7,3.13,0,-3.013),(6,4.338,0,-2.678),(7,4.261,0,-2.826),
            (7,4.418,0,-2.81),(7,3.806,0,-2.385))):
        a.day = day
        film.lathe(a, ("Green","Amber","Iron")[i%3], (x,y,z),
            [(0,.039),(.01,.045),(.198,.045),(.222,.039),(.247,.017),
             (.28,.014),(.284,.019),(.296,.019),(.296,.011),(.263,.01)])
        film.lathe(a,"Paper",(x,y+.063,z), [(0,.046),(.091,.046)])
    a.day = 4
    for i in range(3):
        film.lathe(a,"Iron",(3.938,.327+i*.035,-3.349),
                   [(0,.065),(.029,.127),(.035,.126),(.035,.117),(.013,.06)],16)
    for day,x,w,h in ((5,2.98,.345,.879),(6,3.34,.143,.53),(7,4.02,.255,1.207),
                      (7,-5.34,.33,.922),(6,-2.15,.165,.65),(7,2.321,.405,1.33)):
        a.day = day
        a.panel("Plaster",[(x+w*u,2.857-h*v) for u,v in ((0,0),(1,0),(.91,.36),
            (.7,.45),(.78,.68),(.49,.56),(.4,.97),(.11,.82),(.17,.64),(.03,.49))],-3.877,.005)
        for j in range(3):
            u=x+(.2+j*.2)*w
            a.rod("Leak",(u,2.85,-3.873),(u,2.84-h*(.43+.13*sin(j+x)),-3.873),.01,5,.001)
        film.sweep(a,"Paper",[[(x+w*u,2.857-h*v,-3.875+d+dz)
            for u,dz in ((.19,0),(.48,0),(.48,.004),(.19,.004))]
            for v,d in ((.798,0),(.72,.041),(.69,.086),(.66,.099))])
    a.day = 7
    for i, (x, z) in enumerate(((3.07,-2.68),(3.662,-2.89),(4.175,-2.49),(3.96,-2.721),
                                 (3.89,-1.787),(3.29,-2.839),(4.338,-3.041))):
        t = 2.39*i
        film.sweep(a, "Paper", [[(x+u*cos(t)-v*sin(t), .002+abs(u)*.16+dy, z+v*cos(t)+u*sin(t))
            for v,dy in ((-.067,0),(.067,0),(.067,.003),(-.067,.003))]
            for u in (-.085,0,.042,.079)])
    # Bag tucked between the trolley and riser. Keep the aisle clean.
    film.sweep(a,"Bin",[[(4.475+r*cos(i*tau/11), y, -3.52+r*sin(i*tau/11)) for i in range(11)]
                         for y,r in ((0,.121),(.145,.179),(.312,.143),(.413,.029),(.434,.049),(.451,.022),(.503,.064))])
    for i in range(4):
        b("Paper", 3.68+i*.018,.329+i*.004,-3.361,.152,.004,.213,.0006)


def generate():
    port.base.reset()
    a = Room("ViewingCorner")
    for layer in (furniture, window, clutter):
        layer(a)
    # Plane off the bottoms of the four splayed armchair feet at floor level.
    oak = a.groups["D1_Oak"]
    oak.vertices = [(x, z, 0 if abs(y) < .012 else y) for x, z, y in oak.vertices]
    root = flat.theater.House.finish(a)
    data = port.describe(root)
    assert data["bounds_min"][1] == 0 and data["bounds_max"][1] <= 2.86
    assert data["bounds_max"][2] < -1.34 and data["bounds_min"][2] >= -3.883
    assert len(a.groups) < 55 and data["triangles"] < flat.theater.kit.DETAILED_INTERIOR_TRIANGLES
    return root, data


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    _, first = generate()
    model, metrics = generate()
    assert first == metrics
    manifest = ROOT / "ArtSource/Home/Interior/viewing-corner.json"
    if args.validate_only:
        assert json.loads(manifest.read_text()) == metrics
    else:
        port.base.export(model, ROOT / "Assets/Resources/Home/ViewingCorner.fbx")
        manifest.write_text(json.dumps(metrics, indent=2)+"\n")
    print(metrics["triangles"], metrics["bounds_min"], metrics["bounds_max"])
