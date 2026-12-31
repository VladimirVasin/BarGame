"""Reverse of the VHS shot, metres in Unity space with the chair at the origin."""

import argparse
import importlib.util
import itertools
import json
import random
import sys
from math import cos, sin, tau
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("film", ROOT / "tools/build-new-year-3d-model.py")
film = importlib.util.module_from_spec(spec)
spec.loader.exec_module(film)
port, theater = film.port, film.theater


def profile(a, key, centre, rows, power=.43, steps=20):
    """Stuffed sections, with enough points on the corners to catch the TV light."""
    def q(v):
        return (1 if v > 0 else -1)*abs(v)**power
    x, z = centre
    angles = [tau*i/steps for i in range(steps)]
    film.sweep(a, key, [[(x+w*q(cos(t)), y, z+dz+d*q(sin(t))) for t in angles]
                        for y, w, d, dz in rows])


def chair(a):
    b = a.box
    for s in (-1, 1):
        for z in (-.32, .27):
            a.rod("Oak", (s*.36, 0, z*1.09), (s*.34, .16, z), .033, 8, .051)
        profile(a, "Velour", (s*.398, -.028),
                [(.136,.058,.29,0),(.21,.076,.373,0),(.52,.078,.408,-.01),
                 (.589,.078,.403,-.018),(.624,.068,.38,-.027),(.63,.04,.34,-.05)])
        b("Braid", s*.398, .39, .38, .07,.31,.007,.002)
        for y in (.263, .35,.437,.524):
            a.rod("Brass",(s*.398, y, .378), (s*.398, y, .388),.01)
    profile(a, "Velour", (0,-.04),[(.1,.37,.33,0),(.14,.421,.379,0),(.32,.418,.385,0)])
    profile(a, "Velour", (0,-.383),
            [(.23,.391,.061,0),(.46,.446,.092,-.009),(.83,.463,.107,-.028),
             (1.004,.43,.102,-.04),(1.045,.389,.083,-.041),(1.061,.348,.049,-.042)])
    profile(a,"Seat",(0,.03),[(.301,.29,.295,0),(.337,.327,.334,0),
                             (.395,.329,.334,0),(.419,.307,.305,0),(.43,.225,.221,0)])
    for side in (-1,1):
        for x in (.105, .29):
            for y in (.63,.861):
                a.rod("Braid",(x*side,y,-.349),(x*side,y,-.296),.018)
    a.rod("Braid",(-.26,.38,.364),(.26,.38,.364),.004)
    # Frayed welt on the near arm, backing showing through a split.
    a.panel("Shadow",[(.356,.57),(.37,.544),(.422,.489),(.408,.544),(.426,.55),(.389,.573)],.385,.007)
    for i in range(5):
        a.rod("Paper",(.365+i*.009,.561,.385),(.382+i*.006,.553-i*.005,.392),.002)


def shell(a):
    b = a.box
    b("Floor",0,-.06,1.065,4.92,.12,5.27)
    b("Ceiling",0,2.68,1.065,4.92,.12,5.27)
    b("Damp",0,1.31,-1.51,4.70,2.62,.12,.005)
    b("ScreenWall",0,1.31,3.64,4.70,2.62,.12,.005)
    b("Side",2.41,1.31,1.065,.12,2.62,5.27,.005)
    for y, z, h, d in ((1.31,-1.26,2.62,.62),(1.31,2.375,2.62,2.65),
                        (.415,.05,.83,2),(2.445,.05,.35,2)):
        b("WindowWall",-2.41,y,z,.12,h,d,.005)
    for z in (-1.432, 3.562):
        b("Oak",0,.064,z,4.7,.128,.036,.007)
    for x in (-2.332,2.332):
        b("Oak",x,.064,1.065,.036,.128,4.96,.007)
    # Damp has lifted the paper along the seams. Loose ends curl away from the plaster.
    for i, (x, y, w, h, z) in enumerate([(-1.24,2.6,.42,1.25,-1.448),(-.89,2.61,.195,.71,-1.448),
                                        (.53,2.615,.27,.91,-1.448), (-1.06,2.61,.36,.94,3.578),
                                        (.61,2.62,.21,.52,3.578),(.87,2.62,.26,.78,3.578)]):
        side = 1 if z<0 else -1
        a.panel("Plaster",[(x+w*u,y-h*v) for u,v in ((0,0),(1,0),(.92,.41),(.78,.45),(.88,.64),
                                   (.73,.58),(.64,.97),(.38,.82),(.41,.74),(.13,.76),(.2,.43),(0,.26))],z,.005)
        for k in range(4):
            a.rod("Leak",(x+(.21+k*.19)*w,y,z+side*.003),(x+(.21+k*.19)*w,
                  y-h*(.65+.18*sin(k*8+i)),z+side*.003),.009+k*.006,5,.001)
        film.sweep(a,"Paper", [[(x+u*w,y-h*v,z+side*(d+dd)) for u,dd in ((.39,0),(.81,0),(.81,.005),(.39,.005))]
                                for v,d in ((.83,0),(.74,.025),(.68,.082),(.65,.089))])
    # Bare radiator branches turn into the ceiling in the cold corner.
    for z in (-1.32, -1.20):
        a.rod("Oxide",(-2.243,0,z),(-2.243,2.62,z),.028)
        for y in (.19, .604, 2.44):
            a.rod("Iron",(-2.243,y-.032,z),(-2.243,y+.032,z),.041)
    for y in (.19,.604):
        a.rod("Oxide",(-2.243,y,-1.32),(-2.243,y,.743),.026)
    for i in range(14):
        b("Iron",-2.23,.397,-.576+i*.096,.14,.523,.063,.016)
    b("Iron",-2.312,.836,.05,.31,.057,2.135)
    b("Night",-2.46,1.55,.05,.022,1.44,2)
    for z in (-.92,-.27,.35,1.02):
        b("Iron",-2.404,1.55,z,.083,1.44,.061,.008)
    for y in (.87,1.87,2.234):
        b("Iron",-2.403,y,.05,.084,.065,2,.008)
    a.rod("Oak",(-2.065,2.36,-1.09),(-2.065,2.36,1.19),.024)
    for s in (-1,1):
        a.rod("Oak",(-2.35,2.36,.05+s*1.05),(-2.065,2.36,.05+s*1.05),.019)
        for i in range(10 if s>0 else 6):
            z=.05+s*(1.0-i*.095)
            a.rod("Braid",(-2.065,2.366,z),(-2.065,2.293,z),.009)
            film.sweep(a,"Linen", [[(-2.065+d+x,y,z+u+dz) for x,u in
                        ((-.03,-.06),(.039,-.015),(.041,.014),(-.03,.059))]
                        for y,d,dz in ((2.31,0,0),(1.22,.026*sin(i),s*.104),
                                       (.103+.04*cos(i),.046,s*.043))])


def storage(a):
    b = a.box
    # TV trolley with a sagging drawer, black lead to an old socket.
    b("Veneer",0,.573,2.98,1.48,.054,.77,.009)
    b("Oak",0,.124,2.98,1.412,.079,.712)
    for s in (-1,1):
        b("Oak",s*.673,.351,2.98,.056,.396,.704)
        for z in (2.7,3.25):
            a.rod("Oak",(s*.622,0,z),(s*.622,.09,z),.04)
    b("Shadow",0,.36,3.27,1.304,.372,.06)
    b("Veneer",0,.324,2.97,1.305,.034,.7)
    b("Veneer",0,.234,2.558,1.297,.149,.036)
    for s in (-1,1):
        b("Oak",s*.615,.226,2.73,.024,.122,.31)
        b("Brass",s*.421,.227,2.52,.12,.021,.045,.006)
    b("Iron",-.999,.462,3.562,.137,.156,.04)
    cable = [(-.999,.462,3.556),(-.999,.462,3.494),(-.99,.34,3.442),(-.92,.25,3.397),
             (-.792,.225,3.383),(-.644,.281,3.381),(-.514,.521,3.407),(-.419,.788,3.424),(-.182,.848,3.19)]
    for start, end in itertools.pairwise(cable):
        a.rod("Shadow",start,end,.008)
    # A warped wall unit, piles of neglected books and a missing door.
    for x in (.691,1.45,2.21):
        b("Oak",x,1.039,-1.071,.054,2.078,.626)
    b("Shadow",1.45,1.058,-1.371,1.558,2.041,.044)
    for y in (.119,.57,1.006,1.44,2.1):
        b("Veneer",1.45,y,-1.061,1.57,.045,.625,.009)
    b("Veneer",1.833,1.11,-.726,.729,1.934,.051)
    b("Brass",1.52,1.064,-.682,.025,.194,.064)
    for i in range(8):
        b(("Oak","Velour","Linen")[i%3],.776+.057*i,.719+.024*sin(i),-.983,.049,.253+.048*sin(i),.32,.005)
    # Side table on the window side within reach of the chair.
    b("Veneer",-.954,.578,.012,.736,.048,.616)
    for x in (-1.236,-.672):
        for z in (-.219,.243):
            a.rod("Oak",(x,0,z),(x,.559,z),.026,7,.041)
    b("Oak",-.954,.192,.012,.609,.033,.519)


def debris(a):
    rng = random.Random(428)
    # Tied bins bulge against one another in the corners.
    for x,z,h in ((-1.44,-1.01,.67),(-1.85,-.82,.485),(-1.09,-.69,.465),
                  (1.44,3.15,.557),(1.851,3.072,.692), (1.742,2.667,.341)):
        angles=[tau*j/11 for j in range(11)]
        film.sweep(a, "Bin", [[(x+h*w*cos(r)*rng.uniform(.87,1.07)+shift*h,
                               h*(v+rng.uniform(-k,k)),z+h*w*sin(r)*rng.uniform(.84,1.12)) for r in angles]
                        for v,w,k,shift in ((0,.31,0,0),(.29,.48,.066,0),(.62,.374,.11,0),
                                            (.858,.067,.014,.114),(.897,.098,.021,.114),(.94,.059,.009,.117),
                                            (1,.139,.04,.15))])
    # Clear, amber and green empties. Several have rolled off the end table.
    def bottle(x,y,z,i,turn=None):
        r = .047 if i%2 else .042
        k = .314 if i%3 else .265
        def ring(height, radius):
            for n in range(12):
                u,v,h=radius*cos(n*tau/12),radius*sin(n*tau/12),height*k
                if turn is None:
                    yield (x+u,y+h,z+v)
                else:
                    yield (x+u*cos(turn)+h*sin(turn),y+r+v,z+h*cos(turn)-u*sin(turn))
        film.sweep(a, ("Green","Amber","Green","Iron")[i%4],
                   [list(ring(v,w*r)) for v,w in ((0,.88),(.021,1),(.649,1),(.714,.886),
                                                  (.783,.4),(.945,.34),(.952,.425),(1,.425),(1,.261),(.924,.232))])
        film.sweep(a, "Paper" if i%3 else "Veneer",
                   [list(ring(v,r+.0013)) for v in (.216,.53)])
    for i,(x,y,z) in enumerate([(-1.223,.602,-.189),(-1.103,.602,-.161),(-.902,.602,-.194),
                                (-1.236,.602,.067),(-.77,.602,-.108),(-1.13,.209,-.048),
                                (.801,1.029,-.902),(.961,1.029,-.967),(1.14,1.029,-.882),
                                (-.623,.60,2.752),(-.535,.60,2.984),(-.621,.60,3.139),
                                (-.725,0,.418),(-.847,0,.381),(-.966,0,.524),(.613,0,.073),
                                (-.979,0,2.918),(-1.107,0,2.901),(.801,0,2.634),(-.658,0,2.05)]):
        bottle(x,y,z,i)
    for i,(x,z,r) in enumerate([(-.824,.659,1.22),(-1.13,.626,-.64),(.505,.528,.361),
                                (.803,.344,-.312),(-.663,1.638,.238),(.083,2.32,1.76)]):
        bottle(x,0,z,i,r)
    # Greasy dishes, an ashtray and a stack of folded smoking papers.
    for i,(x,y,z,r) in enumerate([(-.879,.603,.135,.119),(-1.098,.603,.196,.088),
                                (.603,.60,2.851,.126),(.598,.637,2.844,.117),
                                (.947,.143,-.93,.15),(.955,.18,-.927,.148),(-.782,0,1.102,.13)]):
        film.lathe(a,"Iron",(x,y,z),[(0,r*.54),(.01,r*.61),(.033,r),(.04,r),(.04,r*.93),(.019,r*.58)],16)
        film.lathe(a,"Shadow" if i==0 else "Oxide",(x,y,z),[(.019,r*.54),(.021,r*.57)],12)
    for i in range(12):
        t=i*2.39
        x,z=-.879+.048*cos(t),.135+.039*sin(t)
        a.rod("Paper",(x,.627+i*.001,z),(x+.042*sin(t),.627+i*.001,z-.042*cos(t)),.006,6)
    for x,y,z in ((1.123,1.463,-.931),(.024,.341,2.848),(-.195,.34,2.784),(.827,1.463,-1.035),
                  (-1.44,0,.361),(.931,0,.247),(-1.48,0,2.93)):
        for i in range(rng.randrange(2,6)):
            a.box(("Paper","Velour","Oak")[i%3],x+rng.uniform(-.018,.018),y+.014+i*.028,z+rng.uniform(-.022,.022),
                  .171,.028,.249,.005)
    for x,z in ((-1.321,.951),(-1.397,1.134),(.692,.944),(.877,.807),(.511,.338),
                (-.479,1.164),(-.533,1.294),(-.588,1.11),(-1.08,2.346),(.567,2.547),(.942,2.113)):
        t=rng.random()*tau
        film.sweep(a,"Paper",[[(x+u*cos(t)-v*sin(t),.002+abs(u)*.15+dy,z+v*cos(t)+u*sin(t))
                                for v,dy in ((-.081,0),(.081,0),(.081,.003),(-.081,.003))]
                                for u in (-.085,0,.042,.079)])


def generate():
    port.base.reset()
    a = theater.House("Apartment")
    for layer in (shell, chair, storage, debris):
        layer(a)
    # All of these UVs are in metres. Home owns the repeat interval and damaged finish.
    for g in a.groups.values():
        port.SURFACE_TILES[g.role]=1
    root=a.finish()
    metrics=port.describe(root)
    def span(part):
        return [port.source(v.co) for m in root.children_recursive
                if m.name.startswith(part+"__") for v in m.data.vertices]
    assert abs(max(p[1] for p in span("Seat"))-.43)<.0001
    assert abs(max(p[1] for p in span("Veneer") if p[2]>2.5 and abs(p[0])>.718)-.60)<.0001
    assert 0 < metrics["triangles"] < theater.kit.DETAILED_INTERIOR_TRIANGLES
    return root,metrics


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--model-dir",type=Path,default=ROOT/"Assets/Resources/NewYearSet")
    parser.add_argument("--validate-only",action="store_true")
    args=parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    _,first=generate()
    root,metrics=generate()
    assert first==metrics
    path=args.model_dir/"Apartment.json"
    if args.validate_only:
        assert json.loads(path.read_text())==metrics
    else:
        args.model_dir.mkdir(exist_ok=True,parents=True)
        port.base.export(root, args.model_dir/"Apartment.fbx")
        path.write_text(json.dumps(metrics,indent=2)+"\n")
    print("Apartment",metrics["triangles"],metrics["bounds_min"],metrics["bounds_max"])


if __name__ == "__main__":
    main()
