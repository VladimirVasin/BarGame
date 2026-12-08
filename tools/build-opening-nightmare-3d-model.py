"""Build the opening dream in Unity metres. The mother's threshold is the origin."""
import hashlib
import json
import math
import runpy
import sys
from collections import defaultdict
from pathlib import Path

import bpy

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bar_parts as bp
import interior_kit as kit
from opening_nightmare_shaft import SHAFT, build_shaft
from opening_nightmare_cableway import LINE, build_line, build_back_fence, write_laugh
from opening_nightmare_ambience import write_valley_hum


def build_gable_clock(add, box):
    # Front is -Z. The pressed case sits against the timber infill over the lintel.
    # Pull the five-o'clock edge of every nested rim towards the reader. Keeping
    # the same deformation on the minute track and hand tips preserves the time.
    hour, minute = 4, 59

    def face_point(x, y, depth):
        sag = math.exp(-((x-.57)/.26)**2) * max(0, -y)**2
        return (.49*x+.055*y, 2.865+.313*y+.038*x-.17*sag,
                -.258-depth-.078*sag*min(1, depth/.055))

    def pressing(finish, profile):
        vertices, faces = kit.lathe(profile, 60)
        add("GableClock_"+finish, ([face_point(*v) for v in vertices], faces))

    # Rolled iron lip, a narrow exposed edge and a dished enamel face. The small
    # central caps let the curved sheet carry highlights into the folded edge.
    pressing("Steel", ((1,0),(1.035,.013),(1.04,.059),(1.014,.082),(.96,.088),(.06,.08)))
    pressing("Bare", ((.91,.082),(.965,.090),(.957,.104),(.915,.107),(.065,.096)))
    pressing("Enamel", ((.86,.100),(.919,.108),(.888,.115),(.71,.105),(.47,.102),(.06,.102)))

    def relief(finish, outline, angle, depth, thickness):
        # Across and radial coordinates of a raised index or a stamped hand.
        sin, cos = math.sin(angle), math.cos(angle)
        vertices, faces = kit.prism(outline, thickness)
        points = [face_point(x*cos+r*sin, r*cos-x*sin, depth+z) for x,z,r in vertices]
        add("GableClock_"+finish, (points, faces))

    for tick in range(60):
        major = tick % 5 == 0
        half = .024 if major else .009
        start = .724 if major else .825
        relief("ClockIron", ((-half,start),(half,start),(half*.8,.891),(-half*.8,.891)),
               math.tau*tick/60, .12, .006)

    # The minute blade buckles sideways between its hub and its true tip.
    relief("Oxide", ((-.032,-.17),(.036,-.17),(.033,.29),(.093,.49),(.017,.72),
                     (0,.872),(-.027,.72),(.019,.49),(-.036,.32)),
           math.tau*minute/60, .154, .013)
    relief("ClockIron", ((-.044,-.105),(.044,-.105),(.045,.18),(.082,.32),
                         (0,.68),(-.060,.37),(-.035,.20)),
           math.tau*(hour+minute/60)/12, .177, .015)
    pressing("Bare", ((.063,.18),(.075,.193),(.054,.204)))

    # A separate glazed register below the hands makes the impossible minute
    # readable in passing, including from an oblique approach across the yard.
    box("GableClock_Steel", (0,2.474,-.307),(.647,.181,.116))
    box("GableClock_Bare", (0,2.474,-.371),(.625,.165,.025))
    box("GableClock_ClockIron", (0,2.474,-.388),(.605,.146,.022))
    digits = {"0":"abcdef", "4":"bcfg", "5":"acdfg", "9":"abcdfg"}
    positions = ((0,.052,'a'),(.035,.026,'b'),(.035,-.026,'c'),(0,-.052,'d'),
                 (-.035,-.026,'e'),(-.035,.026,'f'),(0,0,'g'))
    for digit, x in zip(f"{hour:02d}{minute:02d}",(-.218,-.100,.100,.218)):
        for dx,dy,segment in positions:
            if segment in digits[digit]:
                width,height = (.061,.012) if segment in 'adg' else (.012,.042)
                box("GableClock_Glass", (x+dx,2.474+dy,-.403),(width,height,.008))
    for y in (-.025,.025):
        box("GableClock_Glass", (0,2.474+y,-.403),(.014,.014,.008),(0,0,45))


def geometry():
    groups = defaultdict(list)
    cable_kit = runpy.run_path(str(HERE / "build-cableway-crafted-parts-3d-model.py"))
    cable = cable_kit["make_geometry"]()

    def add(name, solid):
        vertices, faces = solid
        if bp.signed_volume(solid) < 0:
            faces = [tuple(reversed(f)) for f in faces]
        groups[name].append((vertices, faces))

    def box(name, pos, size, rotation=(0, 0, 0)):
        body = bp.u_box((0, 0, 0), size, min(.032, min(size) * .20))
        add(name, kit.translated(bp.u_rotated(body, rotation), pos))

    def fitting(role, name, pos, size):
        add(name, kit.translated(kit.scaled(cable[role], size), pos))

    # The incoming car is drawn from the working mountain line's crafted profiles.
    fitting("Roof", "Cabin_Steel", (0, 2.2, 0), (2.05, .15, 2.3))
    fitting("Deck", "Cabin_Steel", (0, -.08, 0), (2, .16, 2.2))
    fitting("Bench", "Cabin_Wood", (0, .48, -.76), (1.8, .12, .43))
    for x in (-.96, .96):
        fitting("Skirt", "WindowSkirt_Steel" if x<0 else "Cabin_Steel", (x, .39, 0), (.07, .78, 2.2))
        for z in (-1.02, 1.02):
            fitting("PostY", "Cabin_Steel", (x, 1.44, z), (.065, 1.45, .065))
    box("Cabin_Steel", (0, .43, -1.05), (1.88, .86, .065))
    build_line(add, box, fitting, cable)
    box("Rail_Steel", (.94, 0, 0), (1.88, .055, .055))
    box("Rail_Bare", (1.14, .003, 0), (.23, .057, .057))
    for x in (-.68, -.22, .24, .68):
        box("Cabin_Worn", (x, .542, -.76), (.39, .008, .31))
    for x in (-.81, .81):
        box("Cabin_Steel", (x, .24, -.75), (.06, .46, .29))

    # Leave a true aperture when the falling player looks back towards the house.
    # The approaching cars span a cut below the retaining sill. Pylon feet land
    # on the bed; the two blind branches enter the far rock rather than open sky.
    box("Yard_Stone", (0,-12.67,-168), (35,.56,128))
    box("Yard_Stone", (0,-6.23,-103.85), (35,12.4,.40))
    for side in (-1,1):
        box("Yard_Stone",(side*13,-6.55,-168),(15.7,.72,128),(0,0,side*48))
        box("Street_Snow",(side*17.8,-.47,-168),(6.8,.9,128))
    add("Yard_Stone", bp.u_tapered_cylinder((-1.4,-1.2,-232),(19,16,14),.34,9))
    for x in (-11.68, 11.68):
        box("Street_Snow", (x, -.62, -45), (20.64, 1.1, 118))
    box("Street_Snow", (0, -.62, -52.055), (2.72, 1.1, 103.89))
    box("Street_Snow", (0, -.62, 8.68), (2.72, 1.1, 10.64))
    for i in range(18):
        box("Street_Wood", (0, -.012, -89.72 + i*.235), (3.6, .13, .228))
    for side in (-1, 1):
        for i in range(35):
            z = -88 + i * 2.55
            if any(abs(z-gap)<2.4 for gap in (-84,-62,-48,-41,-24,-12)):
                continue
            height = .50 + .20 * math.sin(i * 1.8 + side)
            box("Street_Snow", (side * (2.28 + .15 * math.cos(i)), height * .22, z),
                (1.15, height, 3.0), (2 * math.cos(i), 4 * math.sin(i), side * 14))
    # A cradle of wind-loaded banks and irregular tree crowns closes the stage at eye level.
    for side in (-1, 1):
        for i in range(37):
            z = -124 + i * 3.85
            x = side * (17 + 2.6 * math.sin(i * 2.18 + side))
            height = 6.8 + 2.4 * math.sin(i * 1.53 + side)
            add("Street_Snow", bp.u_tapered_cylinder((x, .0, z), (9, 1.7, 7.5), .37, 7))
            for row in range(3):
                h = height * (.35 + .21 * row)
                width = height * (.40 - .085 * row)
                crown = bp.u_tapered_cylinder((0,0,0),(width,height*.23,width*.91),.055,9)
                verts,faces=crown
                phase=i*2.37+row*1.31
                verts=[(x+vx*math.cos(phase)-vz*math.sin(phase),
                        h+vy+(.31*math.sin(j*3.4+phase) if vy<0 else 0),
                        z+vx*math.sin(phase)+vz*math.cos(phase)) for j,(vx,vy,vz) in enumerate(verts)]
                # Triangulate the wind-bent lower ring in its original radial order.
                ring = faces[0]
                center = len(verts)
                verts.append(tuple(sum(verts[j][k] for j in ring)/len(ring) for k in range(3)))
                fans = [(center,ring[j],ring[(j+1)%len(ring)]) for j in range(len(ring))]
                add("Street_Needles",(verts,fans+faces[1:]))
    for i in range(7):
        x = -76 + i*24
        add("Street_Stone", bp.u_tapered_cylinder((x, 1, 31 + 7*math.cos(i)),
            (52, 23 + 11*math.sin(i*1.8), 25), .10, 7))
    # The outer service lanes loop back to the street. Timber fences and piled
    # snow close the playable yard on all sides, including behind the station.
    for side in (-1,1):
        for i in range(26):
            z=-99+i*4
            for y in (.47,1.01):
                box("Fence_Wood",(side*15.0,y,z),(.12,.19,4.02))
            box("Fence_Worn",(side*15.0,.71,z-2),(.18,1.54,.19))
    build_back_fence(box)
    for z in (3.8,):
        for i in range(8):
            x=-13.1+i*3.75
            for y in (.47,1.01):
                box("Fence_Wood",(x,y,z),(3.77,.19,.12))
            box("Fence_Worn",(x-1.8,.71,z),(.18,1.54,.19))
    # Three separated workshop roof edges project onto the mended chair back
    # from the notch in the snowbank. They separate in parallax across the yard.
    view=(-1.42,1.61,-51.15)
    for k,(z,fraction) in enumerate(((-40.1,-.34),(-34.0,0),(-26.4,.34))):
        scale=(z-view[2])/(-46.35-view[2])
        x=view[0]+fraction*.51*scale
        y=view[1]+(.89-view[1])*scale
        # The roofs cross above eye level via their reflection across the horizon.
        y=2*view[1]-y
        box("Yard_Worn",(x,y,z),(.20*scale,.055*scale,.30),(0,0,7))
        box("Yard_Steel",(x,y+.06,z+.22),(.23*scale,.075,.62),(7,0,7))
        # The trick edges belong to narrow timber lean-tos reaching back to
        # different facades. Their snow caps separate as the player circles them.
        facade = 5.3 if k == 1 else -5.3
        span = abs(facade-x)
        mid = (facade+x)*.5
        box("Yard_Wood",(mid,y+.13,z+.61),(span,.16,1.04),(-7,0,0))
        box("Yard_Snow",(mid,y+.24,z+.62),(span+.08,.10,1.12),(-7,0,0))
        for post in (facade,x+.075*scale):
            box("Yard_Wood",(post,y*.5,z+.87),(.11,y,.15))
    box("Yard_Worn",(-1.42,2.33,-46.35),(.54,.075,.085),(0,0,7))
    for x in (-1.69,-1.15):
        box("Yard_Wood",(x,1.19,-46.40),(.068,2.37,.095))
    # A left/right pair of tread stamps is instanced in a bounded track pool.
    for z,w in ((-.095,.074),(-.036,.086),(.018,.093),(.078,.089),(.117,.070)):
        for side in (-1,1):
            box("Print_Track",(side*w*.27,0,z),(w*.44,.006,.031),(0,side*14,0))
    # A maintained block house, with an actual open shaft behind its hinged leaf.
    for x in (-2.16, 2.16):
        box("Street_Stone", (x, .37, .25), (3.12, .74, 1))
        for row in range(10):
            box("Street_Wood", (x, .86 + row * .245, .19), (3.12, .246, .88))
        for pane in (-.28, .28):
            box("Street_Glass" if x > 0 else "Street_Steel",
                (x + pane, 1.8, -.275), (.49, .78, .045))
        box("Street_Wood", (x, 1.35, -.34), (1.33, .12, .23))
        box("Street_Wood", (x, 2.25, -.31), (1.27, .13, .15))
    for side in (-1,1):
        box("Street_Wood",(side*3.62,1.52,1.95),(.16,3.05,3.6))
    box("Street_Wood",(0,1.52,3.62),(7.3,3.05,.18))
    box("Street_Wood", (0, 2.77, .18), (1.24, .95, .88))
    build_gable_clock(add,box)
    for course in range(5):
        width = 7.25 - course * 1.48
        box("Street_Wood", (0, 3.23 + course*.235, .20), (width, .245, .88))
    for side in (-1, 1):
        for z,length in ((-.27,1.06),(3.65,1.90)):
            box("Street_Snow",(side*1.97,3.83,z),(4.31,.24,length),(0,0,-side*16))
        box("Street_Snow",(side*2.43,3.70,1.48),(3.35,.24,2.46),(0,0,-side*16))
    box("Street_Lime", (4.55, 1.48, 2.65), (1.72, 3.08, 4.42))
    box("Street_Stone", (4.55, .24, 2.65), (1.79, .53, 4.50))
    box("Street_Snow", (4.55, 3.13, 2.65), (2.02, .17, 4.80), (0, 0, -8))
    for x in (-.64, .64):
        box("Street_Wood", (x, 1.13, -.31), (.115, 2.26, .21))
    box("Street_Wood", (0, 2.28, -.31), (1.4, .14, .21))
    for i in range(5):
        box("Leaf_Wood", (.113 + i * .222, 1.10, 0), (.221, 2.20, .08))
    for y in (.24, 1.94):
        box("Leaf_Steel", (.21, y, -.05), (.40, .052, .027))
    box("Lever_Bare", (.08, 0, -.052), (.19, .04, .10))
    box("Leaf_Bare", (.86, 1.0, -.055), (.085, .19, .042))
    for y in (.62, 1.53):
        box("Leaf_Worn", (.54, y, -.042), (.82, .07, .021))
    # Rough plaster, repeated architraves and one locked panel in a vertical corridor.
    for x in (-1.34, 1.34):
        box("Shaft_Plaster", (x, -2.37, 1.62), (.17, 9.36, 3.4))
    box("Shaft_Plaster", (0, -2.37, 3.30), (2.85, 9.36, .16))
    box("Shaft_Plaster", (0, -3.66, -.06), (2.85, 7.12, .14))
    # The moving door comes to rest over this opening. Sky remains visible through the roof.
    for x in (-1.01,1.01):
        box("Shaft_Plaster",(x,2.36,1.65),(.86,.15,3.4))
    for z,length in ((.13,.40),(2.98,.74)):
        box("Shaft_Plaster",(0,2.36,z),(1.18,.15,length))
    for y in (.05, -2.85, -5.75, -6.93):
        for x in (-1.23, 1.23):
            box("Shaft_Wood", (x, y, 1.64), (.09, .14, 3.16))
        box("Shaft_Wood", (0, y, 3.17), (2.52, .15, .12))
    box("Shaft_Wood", (1.227, -4.34, 1.52), (.09, 2.12, 1.03))
    box("Shaft_Steel", (1.14, -4.33, 1.91), (.13, .045, .14))
    for z in (1.02, 2.02):
        box("Shaft_Worn", (1.17, -4.34, z), (.08, 2.18, .07))
    for y in (-3.26, -4.32, -5.4):
        box("Shaft_Worn", (1.17, y, 1.52), (.08, .07, 1.07))
    for y in (-3.82, -4.86):
        box("Shaft_Worn", (1.166, y, 1.52), (.07, .93, .055))
    # Chair being glued and an open, empty milk churn beneath a downpipe.
    for x in (-1.62, -1.22):
        for z in (-46.35, -45.94):
            box("Street_Worn", (x, .47 if z < -46 else .22, z), (.065, .94 if z < -46 else .44, .065))
    box("Street_Worn", (-1.42, .46, -46.14), (.52, .08, .51))
    box("Street_Worn", (-1.42, .89, -46.35), (.53, .14, .06), (0, 0, -7))
    for x in (-1.64, -1.21):
        box("Street_Steel", (x, .84, -46.38), (.023, .105, .035))
    box("Street_Steel", (1.69, 1.80, -9.8), (.11, 2.5, .13))
    box("Street_Steel", (2.76, 3.04, -9.8), (2.25, .11, .16), (0, 0, 3))
    churn = cable_kit["turned"]
    # The return contour forms the visible inner rim and bottom.
    body = churn([(-1,.33),(-.92,.40),(.44,.40),(.70,.28),(.92,.26),(1,.30),
                  (1,.24),(.74,.22),(.4,.34),(-.8,.34)], 20, True)
    add("Street_Enamel", kit.translated(kit.scaled(body, (.94, .35, .94)), (1.68, .35, -9.8)))
    box("Street_Bare", (1.66, .693, -10.067), (.068, .018, .023), (0, 0, -8))
    build_shaft(add, box, fitting)
    return {k: kit.merge_all(v) for k, v in groups.items()}


def main():
    out = HERE.parent / "Assets/Resources/Home"
    write_laugh(out / "OpeningCabinLaugh.wav")
    write_valley_hum(out / "OpeningValleyHum.wav")
    data = geometry()
    signature = hashlib.sha256(json.dumps(data, sort_keys=True).encode()).hexdigest()
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    records = {}
    for name, solid in data.items():
        assert bp.signed_volume(solid) > 0
        vertices, faces = bp.to_source(solid)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            major = max(range(3), key=lambda axis: abs(poly.normal[axis]))
            a, b = [i for i in range(3) if i != major]
            for loop in poly.loop_indices:
                v = mesh.vertices[mesh.loops[loop].vertex_index].co
                uv.data[loop].uv = (v[a], v[b])
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        records[name] = {"bounds": kit.bounds(solid), "triangles": kit.triangle_count(solid)}
    bpy.ops.export_scene.fbx(filepath=str(out / "OpeningNightmare3D.fbx"), object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", bake_anim=False,
        add_leaf_bones=False, mesh_smooth_type="FACE")
    (out / "OpeningNightmare3D.json").write_text(json.dumps({"signature": signature, "shaft": SHAFT, "cableway": LINE, "parts": records},
        indent=2) + "\n")


if __name__ == "__main__":
    main()
