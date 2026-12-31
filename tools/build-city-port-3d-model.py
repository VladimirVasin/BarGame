#!/usr/bin/env python3
"""Deterministic fixed-metre working fishing port kit, Unity +Z bow / +Y up.

The pack keeps separate load-bearing and animated parts; runtime only places
these authored meshes. Semantic surfaces use physical metre UVs and shared
textures; small hardware retains the palette in the shared project Lit shader.
"""
import argparse
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import random
import struct
import sys
import zlib

sys.dont_write_bytecode = True

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[1]
ACCESS_LAYOUT_PATH = ROOT / "Assets/Resources/City/Port/PortAccessLayout.json"
sys.path.insert(0, str(ROOT / "tools"))
import interior_kit as kit
import trawler_finishes

spec = importlib.util.spec_from_file_location("offshore_art", ROOT / "tools/build-city-offshore-boats-3d-model.py")
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
empty, source = base.empty, base.source


class Geometry(base.Geometry):
    def __init__(self):
        super().__init__()
        self.role=None
        self.face_roles=[]

    def add(self,vertices,faces,color,uvs=None,solid=True):
        super().add(vertices,faces,color,uvs,solid)
        self.face_roles.extend([self.role]*len(faces))

CONCRETE = (.42,.43,.405,1)
EDGE = (.52,.52,.475,1)
DARK = (.095,.12,.125,1)
METAL = (.235,.275,.26,1)
PAINT = (.285,.385,.37,1)
RUST = (.34,.245,.20,1)
CABIN = (.60,.615,.57,1)
WOOD = (.32,.28,.23,1)
ROPE = (.44,.425,.355,1)
GLASS = (.18,.26,.265,1)
FISH = (.59,.65,.62,1)
ICE = (.78,.82,.80,1)
LAMP = (.66,.47,.29,1)
PALETTE = [CONCRETE,EDGE,DARK,METAL,PAINT,RUST,CABIN,WOOD,ROPE,GLASS,FISH,ICE,LAMP]
SURFACE_TILES = {"Concrete":2.0,"ConcreteWall":2.0,"Steel":1.5,"SteelDark":1.5,"SteelLight":1.5,"SteelRust":1.5,"Plaster":2.0,"Timber":1.0,
                 "Roof":2.0,"Deck":1.0,"Tare":.75,"Fish":.5,"Ice":.5,"Rubber":.5,"Fabric":1.0,"Asphalt":12.0,"RoadMarking":2.0}
ASPHALT_WORLD_ORIGIN=(-67.0,202.0)
WAREHOUSE_LIGHTS = {"A":(0,4.58,-13.7),"B":(.8,4.58,-17.45),"C":(-6.6,4.58,-15.25)}
WAREHOUSE_REFRIGERATION = (3.12,4.02,-17.1)
YARD_WEAR_BOUNDS = (-24.0, -36.0, 30.0, 2.0)
YARD_DRAIN_Z = -26.9
QUAY_BOLLARD_Z = -.78
# longitudinal station, lateral distance from centreline, deck height, foredeck grade
SHIP_BOLLARDS = {"Bow": (6.85, 1.62, 1.8275, .15), "Stern": (-8.45, 2.0, 1.6, 0.0)}


def surface_role(name,color,face=None,geom=None,index=0):
    if name.startswith(("COL_","WarehouseLampGlass")) or name in ("CabinGlass","WorkLampGlass","SearchlightGlass"):
        return "Plain"
    if geom is not None and index<len(geom.face_roles) and geom.face_roles[index]:
        return geom.face_roles[index]
    if color in (CONCRETE,EDGE):
        if name.startswith(("Trawler","Hatch")):return "SteelLight"
        if face is not None:
            a,b,c=[Vector(geom.vertices[i]) for i in face[:3]]
            if abs((b-a).cross(c-a).normalized().z)<.65:return "ConcreteWall"
        return "Concrete"
    if color==CABIN:return "Plaster" if name.startswith("Dock") else "SteelLight"
    if color==METAL:return "SteelDark"
    if color==RUST:return "SteelRust"
    if color==PAINT:return "Steel"
    if color==WOOD:return "Timber"
    return "Plain"


def obj(geom, name, parent, mat):
    face_roles=[surface_role(name,c,f,geom,i) for i,(f,c) in enumerate(zip(geom.faces,geom.colors))]
    roles=sorted(set(face_roles))
    if roles==["Plain"]:
        result=geom.object(name,parent,mat)
        for polygon,color in zip(result.data.polygons,geom.colors):
            for loop in polygon.loop_indices:
                result.data.uv_layers.active.data[loop].uv=((PALETTE.index(color)+.5)/len(PALETTE),.5)
        return result
    group=empty(name,parent)
    for role in roles:
        # Separate semantic renderers keep one shared material per real surface;
        # no generated texture is hidden in the deterministic geometry signature.
        subset=Geometry()
        for face,color,face_role in zip(geom.faces,geom.colors,face_roles):
            if face_role!=role:continue
            start=len(subset.vertices)
            subset.vertices.extend(geom.vertices[i] for i in face)
            subset.faces.append(tuple(range(start,start+len(face))))
            subset.colors.append(color)
            subset.uvs.extend(geom.uvs[i] for i in face)
        part=subset.object(name+"__"+role,group,mat)
        for polygon,color in zip(part.data.polygons,subset.colors):
            # Blender Z is Unity up. The dominant face normal chooses a
            # stable metre projection and gives every cap/wall nonzero UV area.
            normal=polygon.normal
            axis=max(range(3),key=lambda i:abs(normal[i]))
            axes=((1,2),(0,2),(0,1))[axis]
            for loop in polygon.loop_indices:
                v=part.data.vertices[part.data.loops[loop].vertex_index].co
                if role in ("ShellPlates","HatchPaint","CabinPaint") or (name=="TrawlerVisible" and role=="Deck"):
                    part.data.uv_layers.active.data[loop].uv=trawler_finishes.vessel_uv(role,v,normal)
                    continue
                part.data.uv_layers.active.data[loop].uv=(((PALETTE.index(color)+.5)/len(PALETTE),.5)
                    if role=="Plain" else (((v.x+ASPHALT_WORLD_ORIGIN[0])/SURFACE_TILES[role],
                    (v.y+ASPHALT_WORLD_ORIGIN[1])/SURFACE_TILES[role]) if role=="Asphalt" and axis==2
                    else (v[axes[0]]/SURFACE_TILES[role],v[axes[1]]/SURFACE_TILES[role])))
    return group


def kit_add(geom, geometry, color):
    verts, faces = geometry
    geom.add([source(v) for v in verts], [tuple(reversed(f)) for f in faces], color)


def chamfer(geom, center, size, color, bevel=.035):
    kit_add(geom, kit.chamfered_box(source(center),source(size),bevel),color)


def ring(geom, center, radius, thickness, color, normal=(0,1,0), steps=16):
    normal = Vector(normal).normalized()
    tangent = normal.cross(Vector((0,0,1)))
    if tangent.length < .1:
        tangent = normal.cross(Vector((1,0,0)))
    tangent.normalize()
    second = normal.cross(tangent)
    points = [Vector(center)+radius*(math.cos(i*math.tau/steps)*tangent+math.sin(i*math.tau/steps)*second) for i in range(steps)]
    for i in range(steps):
        geom.rod(points[i],points[(i+1)%steps],thickness,color,6)


def bollard(geom, x, y, z, grade=0.0):
    start = len(geom.vertices)
    chamfer(geom,(x,y+.05,z),(.62,.1,.56),METAL,.015)
    # Bed the underside against the deck rake while keeping the pin upright.
    if grade:
        for i in range(start, len(geom.vertices)):
            vx, vz, vy = geom.vertices[i]
            geom.vertices[i] = (vx, vz, vy + grade*(vz-z)*(1-(vy-y)/.10))
    geom.rod((x,y+.1,z),(x,y+.52,z),.16,DARK,8)
    geom.rod((x-.35,y+.46,z),(x+.35,y+.46,z),.13,METAL,8)


def crate(geom,x,y,z,fish=False):
    previous_role=geom.role
    geom.role="Tare"
    chamfer(geom,(x,y+.06,z),(.55,.12,.68),PAINT,.015)
    for side in (-1,1):
        for yy in (.17,.30):
            geom.box((x+side*.26,y+yy,z),(.055,.10,.68),PAINT)
            geom.box((x,y+yy,z+side*.315),(.49,.10,.05),PAINT)
    if fish:
        geom.role="Ice"
        geom.box((x,y+.17,z),(.44,.10,.56),ICE)
        geom.role="Fish"
        for i in range(3):
            xx,zz = x-.13+i*.13,z-.16+(i%2)*.2
            geom.rod((xx,y+.24,zz-.15),(xx,y+.24,zz+.15),.043,FISH,6,end_radius=.015)
            geom.add([(xx-.055,y+.24,zz-.22),(xx+.055,y+.24,zz-.22),(xx,y+.25,zz-.10),
                      (xx-.055,y+.255,zz-.22),(xx+.055,y+.255,zz-.22),(xx,y+.265,zz-.10)],
                     [(0,2,1),(3,4,5),(0,1,4,3),(1,2,5,4),(2,0,3,5)],FISH)
    geom.role=previous_role


def canopy_structure(root,mat,collision):
    """Braced, bolted roof support inside the existing shelter envelope."""
    steel=Geometry();steel.role="SteelDark"
    for target in (steel,collision):
        for x in (6,13):
            for z in (-9,-4.6):
                chamfer(target,(x,1.55,z),(.34,.10,.34),METAL,.015)
                # Knee braces end above head height and keep the old post axes.
                inward=1 if x==6 else -1
                target.rod((x,3.65,z),(x+inward*.66,4.12,z),.045,METAL,8)
            for y,width,height in ((4.105,.16,.045),(4.20,.055,.15),(4.295,.16,.04)):
                target.box((x,y,-6.8),(width,height,4.52),METAL)
        for z in (-9,-4.6):
            for y,width,height in ((4.105,.16,.045),(4.20,.055,.15),(4.295,.16,.04)):
                target.box((9.5,y,z),(7.12,height,width),METAL)
    for x in (6,13):
        for z in (-9,-4.6):
            for dx in (-.115,.115):
                for dz in (-.115,.115):
                    steel.rod((x+dx,1.60,z+dz),(x+dx,1.635,z+dz),.022,DARK,6)
            for y in (3.80,4.08):
                chamfer(steel,(x,y,z-.078),(.20,.13,.025),METAL,.008)
                steel.rod((x,y,z-.10),(x,y,z-.12),.025,DARK,6)
    obj(steel,"DockCanopyStructure",root,mat)


def port_floodlight(parent, mat, name, mount, normal, centre, direction, size):
    """A sealed floodlight, its steel mounting yoke, and the optical axis."""
    fixture = empty(name, parent)
    width, height, depth = size
    centre, mount = Vector(centre), Vector(mount)
    forward, normal = Vector(direction).normalized(), Vector(normal).normalized()

    def basis(axis):
        reference = Vector((0, 1, 0)) if abs(axis.y) < .94 else Vector((0, 0, 1))
        right = reference.cross(axis).normalized()
        return right, axis.cross(right)

    right, up = basis(forward)
    plate_right, plate_up = basis(normal)

    def insert(geometry, origin, across, vertical, axis, position, dimensions, colour, bevel):
        first = len(geometry.vertices)
        chamfer(geometry, position, dimensions, colour, bevel)
        for index in range(first, len(geometry.vertices)):
            x, y, z = source(geometry.vertices[index])
            geometry.vertices[index] = source(origin + across*x + vertical*y + axis*z)

    body = Geometry()
    insert(body, mount, plate_right, plate_up, normal, (0, 0, .008),
           (width*.6, height*.73, .036), METAL, .009)
    for side in (-1, 1):
        for end in (-1, 1):
            bolt = mount + plate_right*(side*width*.20) + plate_up*(end*height*.23)
            body.rod(bolt + normal*.017, bolt + normal*.035, width*.041, DARK, 6)
        pin = centre + right*(side*width*.54) - forward*(depth*.1)
        arm = pin - up*(height*.50)
        body.rod(mount + plate_right*(side*width*.21) + normal*.025, arm, width*.045, METAL, 8)
        body.rod(arm, pin, width*.047, METAL, 8)
        body.rod(pin - right*(side*width*.085), pin + right*(side*width*.045), width*.049, DARK, 8)

    def housing(position, dimensions, colour, bevel):
        insert(body, centre, right, up, forward, position, dimensions, colour, bevel)

    housing((0, 0, -depth*.16), (width, height, depth*.68), PAINT, width*.045)
    for side in (-1, 1):
        housing((side*width*.47, 0, depth*.15), (width*.08, height*.93, depth*.30), METAL, width*.018)
        housing((0, side*height*.45, depth*.14), (width*.9, height*.09, depth*.27), METAL, width*.016)
    housing((0, height*.52, depth*.31), (width*1.05, height*.12, depth*.53), PAINT, width*.024)
    for offset in (-.29, -.10, .10, .29):
        housing((offset*width, 0, -depth*.51), (width*.045, height*.70, depth*.12), METAL, width*.013)

    gland = centre - forward*(depth*.49) - up*(height*.31)
    bend = gland - up*(height*.32) - forward*(depth*.15)
    entry = mount - plate_up*(height*.29) + normal*.045
    body.rod(gland, bend, width*.024, DARK, 8)
    body.rod(bend, entry, width*.021, DARK, 8)
    obj(body, name + "Housing", fixture, mat)

    lens = Geometry()
    insert(lens, centre, right, up, forward, (0, 0, depth*.15),
           (width*.85, height*.79, depth*.08), LAMP, width*.022)
    obj(lens, name + "Glass", fixture, mat)
    emitter = centre + forward*(depth*.204)
    empty("ANCHOR_" + name, fixture, emitter)
    empty("ANCHOR_" + name + "Aim", fixture, emitter + forward)


def service_rack(root,mat,collision):
    """One finite rigging bay beside the east posts, outside the crew routes.

    Only reusable rope, shackles and chocks live here. The rack cannot imply
    a second fish buffer; its solid shares the existing shelter collider.
    """
    rack=Geometry();rack.role="SteelDark"
    for x in (12.48,13.15):
        for z in (-8.48,-6.62):
            chamfer(rack,(x,2.20,z),(.055,1.40,.055),METAL,.009)
            chamfer(rack,(x,1.525,z),(.16,.05,.16),METAL,.010)
    for y in (1.70,2.72):
        for x in (12.48,13.15):
            chamfer(rack,(x,y,-7.55),(.06,.07,1.92),METAL,.010)
        for z in (-8.48,-6.62):
            chamfer(rack,(12.815,y,z),(.73,.07,.06),METAL,.010)
    rack.rod((13.15,1.74,-8.43),(13.15,2.72,-6.67),.025,METAL,6)
    rack.rod((13.15,1.74,-6.67),(13.15,2.72,-8.43),.025,METAL,6)
    for z in (-8.13,-7.42,-6.86):
        rack.rod((12.48,2.72,z),(12.37,2.72,z),.025,METAL,6)
        rack.rod((12.37,2.72,z),(12.37,2.79,z),.025,METAL,6)
    rack.role="Timber"
    for i in range(5):
        chamfer(rack,(12.815,1.755,-8.33+i*.39),(.69,.045,.32),WOOD,.010)
    for i in range(3):
        chamfer(rack,(12.81,1.82+i*.075,-8.08),(.50,.065,.30),WOOD,.012)
    # Ropes drape from real projecting hooks; the second coil is shorter.
    rack.role=None
    for z,radius in ((-8.13,.25),(-7.42,.21)):
        for turn in range(3):
            ring(rack,(12.37-turn*.027,2.52,z),radius,.019,ROPE,(1,0,0),16)
    for z in (-6.92,-6.80):
        ring(rack,(12.37,2.64,z),.065,.017,METAL,(1,0,0),10)
        rack.rod((12.37,2.695,z-.055),(12.37,2.695,z+.055),.022,METAL,6)
    obj(rack,"DockServiceRack",root,mat)
    chamfer(collision,(12.76,2.20,-7.55),(1.00,1.40,2.08),METAL,.015)


def warehouse_service_details(root,mat,collision,exterior):
    """Supported outdoor refrigeration and folded roof edges, at old datums."""
    steel=Geometry();steel.role="SteelDark"
    for z in (-16,-17.3):
        # Existing condenser bodies end at x=4.555. Brackets bear directly
        # on the masonry and stop behind the east loading-door aperture.
        for dz in (-.39,.39):
            chamfer(steel,(4.16,2.63,z+dz),(.035,.76,.12),METAL,.008)
            chamfer(steel,(4.37,2.25,z+dz),(.46,.065,.12),METAL,.010)
            steel.rod((4.18,2.28,z+dz),(4.56,2.58,z+dz),.025,METAL,6)
            for y in (2.40,2.89):
                steel.rod((4.18,y,z+dz),(4.20,y,z+dz),.022,DARK,6)
        for y in (2.50,2.64,2.78,2.92,3.06):
            steel.box((4.575,y,z),(.025,.022,.70),METAL)
        # Recessed fan blades under a proud shroud and grille.
        steel.rod((4.549,2.8,z),(4.558,2.8,z),.278,DARK,16)
        ring(steel,(4.595,2.8,z),.323,.017,METAL,(1,0,0),16)
        for i in range(5):
            a = i * math.tau / 5
            points = [(4.568, 2.8 + r * math.cos(a + pitch), z + r * math.sin(a + pitch))
                      for r,pitch in ((.052,0),(.245,.26),(.241,.70),(.08,.55))]
            steel.add(points,[(0,1,2,3),(3,2,1,0)],DARK,solid=False)
        steel.rod((4.554,2.8,z),(4.585,2.8,z),.064,METAL,10)
        steel.rod((4.10,4.04,z),(4.38,4.04,z),.052,DARK,8)
        steel.rod((4.38,4.04,z),(4.38,3.33,z),.052,DARK,8)
        for y in (3.53,3.87):
            chamfer(steel,(4.24,y,z),(.31,.055,.10),METAL,.009)
        steel.rod((4.29,2.27,z+.29),(4.29,1.58,z+.29),.018,METAL,8)
        steel.rod((4.29,1.58,z+.29),(4.51,1.56,z+.29),.018,METAL,8)
        chamfer(collision,(4.37,2.64,z),(.46,.84,.96),METAL,.010)
    # Folded flashings terminate at the existing gutter runs, with small
    # wall plates beneath; they do not grow the building or seal an opening.
    for x in (-8.18,4.18):
        exterior.box((x,4.98,-15.5),(.10,.20,7.26),METAL)
    for x in (-7.6,-4.8,-2,.8,3.6):
        chamfer(exterior,(x,4.87,-11.84),(.16,.25,.08),METAL,.012)
    obj(steel,"DockWarehouseServiceDetails",root,mat)
    wash = Geometry()
    wash.role = "SteelDark"
    chamfer(wash,(4.16,2.53,-18.51),(.10,.43,.31),METAL,.016)
    wash.rod((4.11,2.56,-18.68),(4.37,2.56,-18.68),.045,METAL,8)
    wash.rod((4.37,2.56,-18.68),(4.37,2.56,-18.41),.045,METAL,8)
    wash.role = "Rubber"
    for i in range(3):
        ring(wash,(4.21+i*.044,2.28,-18.51),.27-i*.012,.020,DARK,(1,0,0),18)
    wash.rod((4.306,2.28,-18.28),(4.31,1.96,-18.32),.020,DARK,8)
    wash.role = "SteelDark"
    wash.rod((4.31,1.96,-18.32),(4.31,1.85,-18.36),.029,METAL,8)
    obj(wash,"DockWashHose",root,mat)
    chamfer(collision,(4.23,2.29,-18.51),(.20,.91,.57),METAL,.020)
    # The drain mouth stays below the asphalt wearing course.
    for i in range(5):
        chamfer(exterior,(4.58+i*.065,1.518,-18.51),(.025,.006,.29),DARK,.002)


def rigging_bench(root, mat):
    """One net laid out to dry at the west edge of the working apron."""
    bench = Geometry()
    bench.role = "Timber"
    x = -15.1
    for z in (-9.4,-7.2):
        chamfer(bench,(x,2.43,z),(1.22,.14,.16),WOOD,.025)
        for side in (-1,1):
            bench.rod((x+side*.48,1.53,z),(x+side*.28,2.42,z),.071,WOOD,4)
        chamfer(bench,(x,1.8,z),(.84,.075,.10),WOOD,.014)
    for side in (-.31,.31):
        chamfer(bench,(x+side,2.34,-8.3),(.11,.13,2.38),WOOD,.018)
    bench.role = None
    columns, rows = 19, 12

    def net_point(col, row):
        u, v = col / columns, row / rows
        sag = math.sin(u * math.pi)
        return (x + .34 - .87*v - .045*math.sin(u*15.0)*v,
                2.500 - (.07 + .40*v)*sag - .45*v**3,
                -9.42 + 2.24*u + .13*math.sin(v*math.pi)*math.cos(u*math.pi))

    for col in range(columns+1):
        for row in range(rows+1):
            p = net_point(col,row)
            if col < columns:
                bench.rod(p,net_point(col+1,row),.023 if row in (0,rows) else .010,ROPE,5)
            if row < rows:
                bench.rod(p,net_point(col,row+1),.020 if col in (0,columns) else .010,ROPE,5)
    for col in (1,4,7,10,13,17):
        px,py,pz = net_point(col,rows)
        bench.rod((px,py,pz-.052),(px,py,pz+.052),.044,WOOD,8,.037)
    ring(bench,(x+.31,2.428,-7.37),.16,.024,ROPE,(0,1,0),12)
    obj(bench,"DockNetBench",root,mat)
    solid = Geometry()
    chamfer(solid,(x,1.995,-8.3),(1.28,.99,2.40),WOOD,.025)
    obj(solid,"COL_NetBench",root,mat).hide_render = True


def yard_fittings(root, mat, dock_glass):
    """Returnable gear beside the delivery apron and a flush storm drain."""
    deck = 1.516
    rack = Geometry()
    rack.role = "SteelDark"
    for x in (23.67,25.53,27.38):
        for z in (-21.55,-20.41):
            chamfer(rack,(x,deck+.035,z),(.23,.07,.21),METAL,.012)
            chamfer(rack,(x,2.53,z),(.085,1.93,.085),METAL,.013)
    for y in (1.77,2.53,3.48):
        for z in (-21.55,-20.41):
            chamfer(rack,(25.525,y,z),(3.78,.13,.095),METAL,.014)
        for x in (23.67,25.53,27.38):
            chamfer(rack,(x,y,-20.98),(.10,.13,1.12),METAL,.014)
    for lo,hi in ((23.72,25.48),(25.58,27.34)):
        rack.rod((lo,1.84,-20.42),(hi,3.39,-20.42),.030,METAL)
    # A tall back post carries the existing yard light, clear of the crates.
    chamfer(rack,(26.7,3.84,-20.42),(.14,4.647,.14),METAL,.017)
    rack.rod((26.7,6.08,-20.42),(26.5,6.08,-21.98),.058,METAL,8)
    rack.rod((26.7,5.48,-20.42),(26.53,6.06,-21.78),.035,METAL,8)
    chamfer(rack,(26.5,6.05,-21.98),(.47,.18,.31),METAL,.028)
    dock_glass.box((26.5,5.95,-21.98),(.34,.022,.21),LAMP)
    empty("ANCHOR_WorkLightB",root,(26.5,5.91,-21.98))
    rack.role = "Timber"
    for y in (1.862,2.622):
        for z in (-21.40,-21.12,-20.84,-20.56):
            chamfer(rack,(25.525,y,z),(3.7,.052,.256),WOOD,.012)
    for x,count in ((24.06,2),(24.66,1),(25.22,2),(26.50,1)):
        for tier in range(count):
            crate(rack,x,1.888+tier*.35,-21.12)
    for x in (24.12,24.76,26.68):
        crate(rack,x,2.648,-21.07)
    obj(rack,"DockYardReturnRack",root,mat)

    pallet = Geometry()
    pallet.role = "Timber"
    # A lower stack at the north end gives the doorway a second visible edge.
    for z in (-13.13,-12.27,-11.41):
        chamfer(pallet,(21.76,deck+.067,z),(1.38,.134,.11),WOOD,.012)
    for i in range(7):
        chamfer(pallet,(21.15+i*.203,deck+.16,-12.27),(.178,.052,1.9),WOOD,.012)
    for x,z,count in ((21.45,-12.85,2),(22.06,-12.85,3),(21.45,-12.11,2),
                      (22.06,-12.11,1),(21.96,-11.40,2)):
        for tier in range(count):
            crate(pallet,x,deck+.186+tier*.35,z)
    obj(pallet,"DockYardPallet",root,mat)

    solid = Geometry()
    chamfer(solid,(25.53,2.53,-20.98),(3.92,2.028,1.39),METAL,.030)
    chamfer(solid,(26.70,4.81,-20.42),(.15,2.71,.15),METAL,.015)
    chamfer(solid,(21.76,2.13,-12.27),(1.42,1.24,1.93),WOOD,.030)
    yard_west_fittings(root, mat, dock_glass, solid, deck)
    obj(solid,"COL_YardFittings",root,mat).hide_render = True

    drain = Geometry()
    drain.role = "SteelDark"
    for z in (YARD_DRAIN_Z-.104,YARD_DRAIN_Z+.104):
        chamfer(drain,(14.65,deck+.002,z),(6.5,.006,.044),METAL,.002)
    for i in range(53):
        chamfer(drain,(11.46+i*.122,deck+.003,YARD_DRAIN_Z),(.064,.008,.17),METAL,.002)
    obj(drain,"DockYardDrain",root,mat)


def yard_west_fittings(root, mat, dock_glass, solid, deck):
    """An outdoor repair bench and closed wash drums on the west edge."""
    bench = Geometry()
    bench.role = "SteelDark"
    for x in (4.98,6.08):
        for z in (-29.18,-27.00):
            chamfer(bench, (x,deck+.035,z), (.18,.07,.20), METAL, .012)
            chamfer(bench, (x,1.98,z), (.095,.89,.095), METAL, .012)
    for z in (-29.18,-27.00):
        chamfer(bench, (5.53,1.86,z), (1.16,.11,.10), METAL, .014)
    bench.rod((5.00,1.84,-29.18),(5.00,2.36,-27.00),.030,METAL,6)
    bench.role = "Timber"
    for x in (5.06,5.37,5.68,5.99):
        chamfer(bench, (x,2.467,-28.09), (.30,.112,2.48), WOOD, .023)
        chamfer(bench, (x,1.92,-28.09), (.30,.063,2.18), WOOD, .018)
    bench.role = "Steel"
    # Lidded steel tool chest with a bent lip, two catches and a carry handle.
    chamfer(bench,(5.38,2.71,-28.66),(.55,.37,.81),PAINT,.035)
    chamfer(bench,(5.385,2.918,-28.66),(.58,.085,.84),PAINT,.028)
    bench.role = "SteelDark"
    for z in (-28.92,-28.40):
        chamfer(bench,(5.666,2.863,z),(.045,.11,.074),METAL,.006)
    for z in (-28.77,-28.55):
        bench.rod((5.38,2.95,z),(5.38,3.012,z),.020,METAL,8)
    bench.rod((5.38,3.012,-28.77),(5.38,3.012,-28.55),.020,METAL,8)
    # Bench vise bolted to the edge, with visible open jaws and spindle.
    chamfer(bench,(5.89,2.555,-27.31),(.34,.071,.40),METAL,.015)
    chamfer(bench,(5.94,2.68,-27.31),(.32,.19,.25),METAL,.025)
    for x in (5.83,6.10):
        chamfer(bench,(x,2.81,-27.31),(.126,.12,.29),METAL,.013)
    bench.rod((5.93,2.65,-27.31),(6.18,2.65,-27.31),.035,METAL,8)
    bench.rod((6.18,2.57,-27.31),(6.18,2.73,-27.31),.016,METAL,6)
    obj(bench,"DockYardWestBench",root,mat)
    chamfer(solid,(5.56,2.27,-28.09),(1.32,1.51,2.51),METAL,.035)

    drums = Geometry()
    drums.role = "Timber"
    for x in (4.95,5.97,7.0):
        chamfer(drums,(x,deck+.055,-31.09),(.11,.11,1.36),WOOD,.012)
    for i in range(7):
        chamfer(drums,(5.975,deck+.135,-31.70+i*.20),(2.16,.05,.176),WOOD,.012)
    for x,z in ((5.33,-31.2),(6.43,-30.97)):
        y = deck + .16
        drums.role = "Steel"
        drums.rod((x,y,z),(x,y+.89,z),.375,PAINT,16)
        drums.role = "SteelDark"
        for seam in (.045,.305,.625,.855):
            drums.rod((x,y+seam,z),(x,y+seam+.045,z),.388,METAL,16)
        drums.rod((x+.114,y+.89,z+.144),(x+.114,y+.924,z+.144),.059,METAL,8)
    obj(drums,"DockYardWestDrums",root,mat)
    chamfer(solid,(5.975,2.06,-31.09),(2.17,1.09,1.38),METAL,.032)

    fixtures = Geometry()
    fixtures.role = "SteelDark"
    chamfer(fixtures,(4.59,deck+.08,-30.13),(.40,.16,.40),METAL,.028)
    chamfer(fixtures,(4.59,4.15,-30.13),(.15,5.15,.15),METAL,.018)
    fixtures.rod((4.59,6.67,-30.13),(6.28,6.57,-30.13),.060,METAL,8)
    fixtures.rod((4.59,5.81,-30.13),(6.10,6.54,-30.13),.038,METAL,8)
    chamfer(fixtures,(6.28,6.55,-30.13),(.49,.19,.32),METAL,.029)
    dock_glass.box((6.28,6.444,-30.13),(.35,.024,.22),LAMP)
    empty("ANCHOR_WorkLightC",root,(6.28,6.40,-30.13))
    chamfer(solid,(4.59,4.13,-30.13),(.20,5.23,.20),METAL,.020)
    # The upper bay is lit from the cold-store wall over its service lines.
    chamfer(fixtures,(4.155,4.89,-15.1),(.044,.25,.29),METAL,.015)
    fixtures.rod((4.17,4.94,-15.1),(4.76,4.94,-15.1),.054,METAL,8)
    fixtures.rod((4.17,4.80,-15.1),(4.68,4.92,-15.1),.031,METAL,8)
    chamfer(fixtures,(4.765,4.87,-15.1),(.36,.16,.35),METAL,.027)
    dock_glass.box((4.765,4.778,-15.1),(.25,.022,.24),LAMP)
    empty("ANCHOR_WorkLightD",root,(4.765,4.735,-15.1))
    obj(fixtures,"DockYardWestFixtures",root,mat)


def yard_wear_png():
    """Linear masks for dirt, scuffed aggregate and moisture, with no overlay mesh."""
    width, height = 1024, 768
    left, back, right, front = YARD_WEAR_BOUNDS
    x = left + (np.arange(width)[None,:] + .5) * ((right-left)/width)
    z = front - (np.arange(height)[:,None] + .5) * ((front-back)/height)
    rng = np.random.default_rng(791)
    grain = rng.random((height,width)) * .25 + .75

    def fade(value, low, high):
        t = np.clip((value-low)/(high-low),0,1)
        return t*t*(3-2*t)

    def stain(cx, cz, width, length):
        radius = np.hypot((x-cx)/width,(z-cz)/length)
        return (1-fade(radius + .08*np.sin(x*12+z*3),.22,1)) * grain

    layout = json.loads(ACCESS_LAYOUT_PATH.read_text(encoding="utf-8"))
    turn = layout["turnCenter"]
    park = layout["loadingRearAxle"]
    radius = layout["turnRadius"]
    # Tire pairs follow the plan's rear-axle turn and the straight reverse.
    radial = np.hypot(x-turn["x"],z-turn["z"])
    dirt = np.zeros_like(grain)
    for offset in (-.98,.98):
        track = abs(radial-radius-offset)
        dirt += (1-fade(track,.04,.31)) * fade(turn["x"]-x,.02,1.3) * .48
        track = abs(z-park["z"]-offset)
        dirt += (1-fade(track,.045,.22)) * fade(x-5.4,0,2) * (1-fade(x-turn["x"],4,7)) * .56
    dirt *= grain * (.75 + .25*np.sin(x*1.8+z*.8)**2)
    patch_x = abs(x-16.7 + .32*(z+19.8))
    patch_z = abs(z+19.8 - .17*(x-16.7))
    edge = np.maximum(patch_x-2.56,patch_z-.82) + .044*np.sin(x*18+z*11)
    dirt += .32*(1-fade(edge,-.15,.095)) + .18*(1-fade(abs(edge),.01,.12))
    # City asphalt continues beneath; all stains thin out before the map edge.
    light = .53*stain(4.76,-14.0,.86,1.35) + .35*stain(8.0,-7.65,2.04,1.23)
    damp = .69*stain(4.8,-18.5,1.13,.66)
    damp += .83*stain(14.65,YARD_DRAIN_Z,4.1,.73)
    damp += .56*stain(25.5,-21.05,2.85,1.24) + .48*stain(21.82,-12.15,1.27,1.75)
    damp += .55*stain(5.85,-31.1,1.85,2.05)
    light += .44*stain(6.04,-28.25,1.72,2.32)
    light += .51*stain(20.0,-24.85,2.96,1.83)
    # The iron sits flush in a cut channel. Dark slots between the slats
    # share the road surface's depth and never create a wheel obstruction.
    dirt += .79*(1-fade(abs(z-YARD_DRAIN_Z),.080,.14))*(1-fade(abs(x-14.65),3.15,3.30))
    for drain_x in (-11,-3,5,13):
        damp += .56*stain(drain_x,-8.75,1.1,.57)
    for bollard_x in (-11,11):
        light += .60*stain(bollard_x,QUAY_BOLLARD_Z-.33,.90,.49)
    dirt += .48*stain(-15.15,-8.35,1.27,1.58)
    moisture_edge = fade(z,-.95,-.18) * (1-fade(z,-.12,.24))
    damp += .29*moisture_edge*fade(15.8-abs(x),0,.8)*grain
    # The joint is flush, with abraded shoulders. Water gathers on its low side.
    apron = fade(z,-10.2,-9.7) * (1-fade(z,-.16,0)) * fade(16-abs(x),0,.35)
    grout = np.minimum(abs((x+2)%4-2),abs((z+1.25)%2.5-1.25))
    dirt += .85 * (1-fade(grout,.012,.078)) * grain * apron
    damp += .46 * (1-fade(grout,.01,.18)) * apron * grain
    light += .36 * fade(grout,.03,.09) * (1-fade(grout,.09,.17)) * grain * apron
    for x0 in (-4.28,-3.72):
        trail = abs(x-x0-np.clip((-z-7)/4,0,1)*4)
        light += .57 * (1-fade(trail,.01,.12)) * fade(z,-12,-11) * (1-fade(z,-6,-5.7)) * grain
    for x0 in (-12,-8,-4,0,4,8,12):
        dirt += .60 * stain(x0,-.19,.54,.62)
        damp += .80 * stain(x0,-.07,.86,.8)
    damp += .78 * stain(.25,-11.96,1.55,1.1)
    import local_wear
    # Only break up the existing tyre and abrasion masks. Preserve drainage.
    tone, _ = local_wear.detail("stone", x/1.6, z/1.6, 115)
    dirt *= 1+tone*.85
    light *= 1-tone*.63
    pixels = np.rint(np.clip(np.stack((dirt,light,damp),axis=-1),0,1)*255).astype(np.uint8)
    rows = b"".join(b"\0"+row.tobytes() for row in pixels)

    def chunk(kind, data):
        return struct.pack(">I",len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR",struct.pack(">IIBBBBB",width,height,8,2,0,0,0))
            + chunk(b"IDAT",zlib.compress(rows)) + chunk(b"IEND",b""))


def warehouse_interior(root,mat):
    """Passive cold-store fittings, outside both existing handling sweeps.

    All coordinates remain in the port's Unity metre frame. The west wall is
    the only floor furnishing bay: central turning space and the finite east
    fish buffer belong to the existing docker/driver choreography.
    """
    panels,structure,cooling,storage,bench,tools,wear,collision=[Geometry() for _ in range(8)]
    panels.role="SteelLight"
    # Thin insulated liners stop at the real reveals. Seams and folded lower
    # guards follow the walls; they never invent a second solid room shell.
    for i in range(10):
        x=-7.84+(i+.5)*1.168
        chamfer(panels,(x,3.25,-18.842),(1.14,3.42,.026),CABIN,.008)
    for x in (-7.84,3.84):
        for z in (-18.25,-17.05,-15.85,-14.65,-13.45):
            if x>0 and z>-16:continue
            chamfer(panels,(x,3.25,z),(.026,3.42,1.16),CABIN,.008)
    chamfer(panels,(-7.84,3.25,-12.50),(.026,3.42,.64),CABIN,.008)
    for x,length in ((-4.70,6.26),(2.70,2.26)):
        chamfer(panels,(x,3.25,-12.158),(length,3.42,.026),CABIN,.008)
    panels.role="SteelDark"
    for x in (-7.82,3.82):
        z,run=(-15.5,6.60) if x<0 else (-17.3,2.75)
        chamfer(panels,(x,1.75,z),(.026,.24,run),METAL,.006)
    chamfer(panels,(-2,1.75,-18.82),(11.58,.24,.026),METAL,.006)
    for x,length in ((-4.7,6.26),(2.7,2.26)):
        chamfer(panels,(x,1.75,-12.18),(length,.24,.026),METAL,.006)
    # Baffle keeps its opaque volume and west-side route. Low rubbed strips
    # give that freestanding cold-store return an ordinary protective purpose.
    for z in (-15.9,-16.1):
        chamfer(panels,(1.5,1.82,z),(4.42,.34,.022),METAL,.006)
    obj(panels,"DockWarehousePanels",root,mat)

    # Rolled ceiling joists bear on wall plates; a connected cable tray feeds
    # each pendant through one short conduit rather than floating wires.
    for x in (-7.73,3.73):
        chamfer(structure,(x,4.85,-15.5),(.16,.22,6.67),METAL,.015)
    for z in (-13.1,-15.5,-18.0):
        chamfer(structure,(-2,4.91,z),(11.5,.18,.19),METAL,.013)
        chamfer(structure,(-2,4.81,z),(11.5,.10,.065),METAL,.010)
    for x in (-7.58,-7.40):
        structure.rod((x,4.79,-18.25),(x,4.79,-12.55),.028,METAL)
    for i in range(16):
        z=-18.2+i*.37
        structure.rod((-7.62,4.79,z),(-7.36,4.79,z),.017,METAL)
    chamfer(structure,(-7.72,3.42,-12.73),(.12,.36,.28),METAL,.018)
    structure.rod((-7.70,3.6,-12.73),(-7.70,4.79,-12.73),.025,DARK)
    structure.rod((-7.70,4.79,-12.73),(-7.49,4.79,-12.73),.025,DARK)
    for suffix,(x,y,z) in WAREHOUSE_LIGHTS.items():
        structure.rod((-7.40,4.79,z),(x,4.79,z),.020,DARK)
        housing,lens=Geometry(),Geometry()
        for dx in (-.47,.47):
            housing.rod((x+dx,4.98,z),(x+dx,4.78,z),.018,METAL)
            chamfer(housing,(x+dx,4.98,z),(.16,.035,.14),METAL,.008)
        chamfer(housing,(x,4.74,z),(1.27,.12,.36),METAL,.035)
        for dz in (-.17,.17):
            chamfer(housing,(x,4.66,z+dz),(1.28,.12,.045),DARK,.012)
        for dx in (-.62,.62):
            chamfer(housing,(x+dx,4.65,z),(.065,.13,.35),METAL,.012)
        chamfer(lens,(x,4.635,z),(1.13,.070,.267),LAMP,.025)
        # Sparse retaining hoops read as a guarded industrial diffuser.
        for dx in (-.40,0,.40):
            housing.rod((x+dx,4.625,z-.175),(x+dx,4.59,z-.10),.009,METAL)
            housing.rod((x+dx,4.59,z-.10),(x+dx,4.59,z+.10),.009,METAL)
            housing.rod((x+dx,4.59,z+.10),(x+dx,4.625,z+.175),.009,METAL)
        obj(housing,"WarehouseLampHousing"+suffix,root,mat)
        obj(lens,"WarehouseLampGlass"+suffix,root,mat)
        empty("ANCHOR_WarehouseLight"+suffix,root,(x,y,z))
    obj(structure,"DockWarehouseStructure",root,mat)

    # One ceiling-height evaporator has two guarded fans, a finned coil and a
    # sloped condensate tray. Its lines cross the east wall into the existing
    # two outdoor condenser bodies; the drain ends in the wall-side grate.
    cooling.role="SteelLight"
    chamfer(cooling,(3.49,4.07,-17.1),(.62,.76,2.12),CABIN,.045)
    chamfer(cooling,(3.48,3.69,-17.1),(.69,.085,2.18),METAL,.025)
    cooling.role="SteelDark"
    for z in (-17.60,-16.60):
        cooling.rod((3.173,4.09,z),(3.162,4.09,z),.286,DARK,16)
        for r in (.10,.19,.29):ring(cooling,(3.145,4.09,z),r,.012,METAL,(1,0,0),16)
        for angle in (0,math.pi/3,math.pi*2/3):
            dy,dz=math.cos(angle)*.28,math.sin(angle)*.28
            cooling.rod((3.13,4.09-dy,z-dz),(3.13,4.09+dy,z+dz),.011,METAL)
        cooling.rod((3.15,4.09,z),(3.12,4.09,z),.057,METAL,10)
    for i in range(12):
        z=-18.05+i*.175
        cooling.box((3.165,3.80,z),(.018,.10,.055),DARK)
    for z in (-18.02,-16.20):
        chamfer(cooling,(3.5,4.71,z),(.09,.54,.15),METAL,.012)
        chamfer(cooling,(3.5,4.98,z),(.36,.045,.24),METAL,.012)
    for z,outside_z in ((-17.77,-17.3),(-16.44,-16.0)):
        cooling.role="Rubber"
        cooling.rod((3.77,4.18,z),(4.02,4.18,z),.045,DARK)
        cooling.rod((4.02,4.18,z),(4.36,4.18,z),.045,DARK)
        cooling.rod((4.36,4.18,z),(4.36,3.35,outside_z),.045,DARK)
        cooling.rod((4.36,3.35,outside_z),(4.36,3.23,outside_z),.045,DARK)
    cooling.role="SteelLight"
    cooling.rod((3.72,3.67,-18.06),(3.80,3.60,-18.28),.023,METAL)
    cooling.rod((3.80,3.60,-18.28),(3.80,1.56,-18.28),.023,METAL)
    for y in (2.0,2.8,3.5):
        chamfer(cooling,(3.825,y,-18.28),(.045,.075,.10),METAL,.008)
    obj(cooling,"DockWarehouseRefrigeration",root,mat)
    empty("ANCHOR_WarehouseRefrigeration",root,WAREHOUSE_REFRIGERATION)

    # A shallow bolted rack holds reusable lids, slatted inserts and only two
    # empty crates. The actual finite catch is never duplicated by the art.
    for x in (-7.75,-6.99):
        for z in (-18.32,-15.88):
            chamfer(storage,(x,2.55,z),(.055,2.10,.055),METAL,.010)
            chamfer(storage,(x,1.52,z),(.16,.035,.16),METAL,.008)
            for y in (1.70,2.38,3.08):
                storage.rod((x+.04,y,z),(x+.045,y,z),.015,DARK,6)
    for y in (1.70,2.38,3.08):
        chamfer(storage,(-7.37,y,-17.1),(.82,.045,2.5),METAL,.012)
        for x in (-7.79,-6.95):
            chamfer(storage,(x,y+.035,-17.1),(.035,.075,2.53),METAL,.008)
    storage.rod((-7.78,1.75,-18.28),(-7.78,3.54,-15.92),.018,METAL)
    storage.rod((-7.78,1.75,-15.92),(-7.78,3.54,-18.28),.018,METAL)
    for z in (-17.94,-16.93):crate(storage,-7.34,1.725,z)
    storage.role="Tare"
    for i in range(4):
        chamfer(storage,(-7.34,2.435+i*.054,-17.75),(.57,.035,.72),PAINT,.012)
        for z in (-18.045,-17.455):
            storage.box((-7.34,2.454+i*.054,z),(.49,.014,.021),METAL)
    storage.role="Timber"
    for y in (2.42,2.51):
        for z in (-16.72,-16.18):
            chamfer(storage,(-7.36,y,z),(.64,.055,.055),WOOD,.008)
        for i in range(5):
            chamfer(storage,(-7.60+i*.12,y+.045,-16.45),(.08,.035,.64),WOOD,.008)
    storage.role="Fabric"
    chamfer(storage,(-7.39,3.14,-17.86),(.57,.08,.58),ROPE,.025)
    chamfer(storage,(-7.34,3.20,-17.89),(.53,.045,.49),ROPE,.018)
    obj(storage,"DockWarehouseStorage",root,mat)
    # Conservative solid below the shelves: the shallow storage bay is not a
    # walk-through tunnel. All imported floor furniture stays west of -6.90.
    chamfer(collision,(-7.37,2.55,-17.1),(.90,2.10,2.60),METAL,.012)

    # Maintenance surface beside the entry: rounded timber top, braced frame,
    # real open tool tray, two spanners, rubber gloves and a wall hung squeegee.
    chamfer(bench,(-7.36,2.40,-13.67),(.88,.10,1.42),WOOD,.025)
    for x in (-7.69,-7.04):
        for z in (-14.23,-13.11):
            chamfer(bench,(x,1.94,z),(.07,.88,.07),METAL,.012)
        chamfer(bench,(x,1.75,-13.67),(.06,.06,1.18),METAL,.010)
    chamfer(bench,(-7.36,1.72,-13.67),(.71,.045,1.15),WOOD,.012)
    chamfer(collision,(-7.36,1.98,-13.67),(.88,.96,1.42),METAL,.012)
    obj(bench,"DockWarehouseBench",root,mat)
    chamfer(tools,(-7.29,2.48,-14.02),(.43,.035,.38),METAL,.010)
    for x in (-7.50,-7.08):tools.box((x,2.515,-14.02),(.026,.07,.38),METAL)
    for z in (-14.20,-13.84):tools.box((-7.29,2.515,z),(.43,.07,.026),METAL)
    for i in range(2):
        x,z=-7.40+i*.18,-14.05+i*.025
        tools.rod((x,2.53,z-.10),(x,2.53,z+.08),.013,METAL)
        ring(tools,(x,2.53,z+.105),.029,.009,METAL,(0,1,0),8)
        for dx in (-.022,.022):tools.rod((x+dx,2.53,z-.10),(x+dx,2.53,z-.14),.009,METAL)
    tools.role="Rubber"
    for i in range(2):
        x,z=-7.51+i*.27,-13.33+i*.035
        chamfer(tools,(x,2.475,z),(.15,.035,.16),DARK,.012)
        chamfer(tools,(x,2.475,z+.115),(.18,.04,.085),DARK,.012)
        for j in range(4):
            tools.rod((x-.052+j*.034,2.475,z-.06),
                      (x-.052+j*.034,2.475,z-.15-abs(j-1.5)*-.018),.014,DARK,6)
        tools.rod((x+.065,2.475,z),(x+.105,2.475,z-.05),.020,DARK,6)
    tools.role=None
    chamfer(tools,(-7.73,2.95,-14.93),(.045,.17,.62),WOOD,.012)
    for z in (-15.12,-14.83):
        tools.rod((-7.69,2.95,z),(-7.57,2.95,z),.018,METAL)
        tools.rod((-7.57,2.95,z),(-7.57,3.005,z),.018,METAL)
    tools.rod((-7.54,2.99,-15.12),(-7.37,1.68,-15.12),.022,WOOD,8)
    chamfer(tools,(-7.37,1.67,-15.12),(.11,.08,.60),METAL,.018)
    tools.role="Rubber"
    chamfer(tools,(-7.36,1.63,-15.12),(.12,.022,.62),DARK,.007)
    obj(tools,"DockWarehouseTools",root,mat)
    obj(collision,"COL_WarehouseFurniture",root,mat).hide_render=True

    # Flush drains and discontinuous wheel rubs imply washing and repeated
    # handling without loose rubbish, fresh damage, puddles or floor obstacles.
    wear.role="SteelDark"
    for x,z,width,length in ((3.65,-18.28,.28,.58),(-7.26,-14.72,.40,.32)):
        chamfer(wear,(x,1.505,z),(width,.009,length),METAL,.003)
        for i in range(6):
            wear.box((x-width*.36+i*width*.144,1.511,z),(.017,.002,length*.79),DARK)
    wear.role="ConcreteWall"
    for x in (-.51,.51):
        for i,(z,length) in enumerate(((-12.75,.72),(-13.8,.46),(-14.4,.31))):
            chamfer(wear,(x+i*.035,1.503,z),(.043,.004,length),CONCRETE,.001)
    for i in range(4):
        chamfer(wear,(-2.83+i*.31,1.503,-17.2-i*.14),(.26,.004,.035),CONCRETE,.001)
    obj(wear,"DockWarehouseFloorWear",root,mat)


def dock(mat):
    root = empty("Dock")
    g,cq,cb,cw,cr,rail,glow,awning = [Geometry() for _ in range(8)]
    for target in (g,cq):
        chamfer(target,(0,-.95,-5),(32,4.9,10),CONCRETE,.10)
        chamfer(target,(-3.5,-.95,-16),(45,4.9,12),CONCRETE)
        chamfer(target,(-21,-.95,-5),(10,4.9,10),CONCRETE)
        chamfer(target,(17.5,-.95,-5),(3,4.9,10),CONCRETE)
        # New portions of the L-shaped lorry yard do not overlap the old
        # quay's coplanar top; the asphalt wearing course is authored below.
        chamfer(target,(16,-.95,-28.5),(24,4.9,13),CONCRETE)
        chamfer(target,(23.5,-.95,-21),(9,4.9,2),CONCRETE)
        chamfer(target,(21,-.95,-15),(4,4.9,10),CONCRETE)
    # Bolted joint covers, tide-stained plinth, scuppers and concrete panels.
    # Stay behind the rubber at the berth, and below walking height at the lip.
    for x in range(-14,16,4):
        chamfer(g,(x,.11,.018),(3.96,.53,.075),METAL,.016)
        chamfer(g,(x,1.37,.024),(3.97,.19,.075),EDGE,.017)
        for dx in (-1.77,1.77):
            chamfer(g,(x+dx,1.36,.066),(.14,.14,.029),RUST,.009)
            g.rod((x+dx,1.36,.079),(x+dx,1.36,.105),.032,DARK,6)
        chamfer(g,(x,1.09,.016),(.46,.18,.056),DARK,.012)
        for i in range(-2,3):
            g.rod((x+i*.076,1.01,.047),(x+i*.076,1.17,.047),.013,METAL,6)
    # Wave-facing cladding returns round the dogleg of the mole.
    for i in range(8):
        z=2+i*4
        chamfer(g,(-25.03,.25,z),(.22,2.15,3.96),CONCRETE,.05)
        chamfer(g,(-20.997,.09,z),(.08,.52,3.97),METAL,.022)
    for x in (-23,-19,-15,-11,-8):
        chamfer(g,(x,.08,32.018),(1.97 if x==-8 else 3.96,.54,.085),METAL,.021)
    g.role="Asphalt"
    chamfer(g,(16,1.508,-27.5),(24,.016,15),METAL,.004)
    chamfer(g,(13.5,1.508,-15),(19,.016,10),METAL,.004)
    g.role=None
    for target in (g,cb):
        chamfer(target,(-23,-.95,14),(4,4.9,28),CONCRETE,.13)
        chamfer(target,(-16,-.95,30),(18,4.9,4),CONCRETE,.13)
        # Continuous low parapets explain the walkable edge of the mole.
        # The southern root remains open onto the public west-side walk.
        chamfer(target,(-24.84,1.75,16),(.32,.5,32),CONCRETE,.045)
        chamfer(target,(-21.16,1.75,14),(.32,.5,28),CONCRETE,.045)
        chamfer(target,(-16,1.75,31.84),(17.4,.5,.32),CONCRETE,.045)
        chamfer(target,(-14,1.75,28.16),(13.4,.5,.32),CONCRETE,.045)
        chamfer(target,(-7.16,1.75,30),(.32,.5,3.4),CONCRETE,.045)
    # An inland promenade and broad side ramps preserve continuous access.
    for outer,inner in ((-30,-26),):
        verts=[(outer,.32,-22),(outer,.32,-19),(inner,1.5,-19),(inner,1.5,-22),
               (outer,-.2,-22),(outer,-.2,-19),(inner,-.2,-19),(inner,-.2,-22)]
        faces=[(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)]
        for target in (g,cr): target.add(verts,faces,CONCRETE)
    # Quay courses, coping joints, damp tide band and purposeful drains.
    for x in range(-16,16,2):
        chamfer(g,(x+1,1.47,-.15),(1.95,.14,.55),EDGE,.025)
        for y in (-.6,.15,.85):
            g.box((x+(0.0 if y==.15 else .4),y,.013),(.024,.025,.018),DARK)
        g.box((x,0,.016),(1.4,.20,.026),METAL)
    for x in (-11,-3,5,13):
        g.box((x,1.509,-8.8),(1,.018,.25),DARK)
        for xx in range(9): g.box((x-.43+xx*.105,1.526,-8.8),(.035,.025,.24),METAL)
    rng=random.Random(791)
    for i in range(25):
        x,z=rng.uniform(-15,15),rng.uniform(-9,-1)
        for j in range(3):
            g.rod((x+j*.17,1.504,z+j*.11),(x+(j+1)*.17,1.504,z+(j+1)*.11+(.06 if j%2 else -.04)),.009,METAL,4)
    for x in (-11,11):
        for target in (g, rail):
            bollard(target, x, 1.5, QUAY_BOLLARD_Z)
        for dx in (-.24,.24):
            for dz in (-.20,.20):
                g.rod((x+dx,1.60,QUAY_BOLLARD_Z+dz),(x+dx,1.64,QUAY_BOLLARD_Z+dz),.030,DARK,6)
        empty("ANCHOR_Bollard"+("West" if x<0 else "East"),root,(x,1.96,QUAY_BOLLARD_Z))
        empty("ANCHOR_Moor"+("Bow" if x<0 else "Stern"),root,(x,1.96,QUAY_BOLLARD_Z))
    for x in (-12,-8,-4,0,4,8,12):
        # The existing rubber bears on an inset sacrificial timber pad.
        g.role="Timber"
        chamfer(g,(x,.64,.052),(.92,1.13,.13),WOOD,.045)
        g.role="Rubber"
        ring(g,(x,.65,.28),.39,.12,DARK,(0,0,1),12)
        g.role=None
        for dx in (-.2,.2):
            chamfer(g,(x+dx,1.33,.015),(.16,.25,.055),METAL,.015)
            g.rod((x+dx,1.48,-.12),(x+dx,.92,.25),.025,METAL)
            for y in (1.26,1.40):
                g.rod((x+dx,y,.04),(x+dx,y,.065),.023,DARK,6)
    for x in (-15,15):
        for dx in (-.27,.27): g.rod((x+dx,-1,.26),(x+dx,2,.26),.04,METAL)
        for j in range(9): g.rod((x-.27,-.8+j*.32,.28),(x+.27,-.8+j*.32,.28),.032,METAL)
        for y in (-.45,.65,1.35):
            for dx in (-.27,.27):
                chamfer(g,(x+dx,y,.025),(.14,.18,.05),METAL,.009)
                g.rod((x+dx,y,.05),(x+dx,y,.26),.025,METAL,6)
    # Warehouse: physical reveals and a 2.8 m opening, no painted-on doorway.
    walls=[kit.translated(kit.wall_run(12,3.5,.28,[kit.Opening(2,2.8,2.85)]),(-2,-12,1.5)),
           kit.translated(kit.wall_run(12,3.5,.28),(-2,-19,1.5)),
           kit.translated(kit.rotated_z(kit.wall_run(7,3.5,.28),90),(-8,-15.5,1.5)),
           kit.translated(kit.rotated_z(kit.wall_run(7,3.5,.28,[kit.Opening(1.5,3,3)]),90),(4,-15.5,1.5))]
    for wall in walls:
        for target in (g,cw): kit_add(target,wall,CABIN)
    # The trolley enters, turns left behind this opaque cold-store baffle.
    for target in (g,cw): chamfer(target,(1.5,2.9,-16),(4.5,2.8,.18),CABIN)
    g.role="Roof"
    chamfer(g,(-2,5.12,-15.5),(12.65,.24,7.6),METAL,.07)
    for x in range(-8,5): g.box((x,5.275,-15.5),(.04,.05,7.5),DARK)
    g.role=None
    for side in (-1,1):
        x=-2+side*6.12
        g.rod((x,1.7,-18.8),(x,4.98,-18.8),.06,METAL)
    # Rebated corner strips on the cold store, split at the goods doorway.
    for x in (-7.1,-5.86,-4.62,-3.38,-2.14,1.85,3.09):
        chamfer(g,(x,3.1,-11.849),(.042,3.16,.048),METAL,.009)
        for y in (1.88,3.05,4.42):
            g.rod((x,y,-11.829),(x,y,-11.804),.024,EDGE,6)
    for side in (-1,1):
        chamfer(g,(side*1.54,3,-11.832),(.11,2.99,.145),METAL,.021)
        for y in (1.65,2.09,3.82,4.38):
            chamfer(g,(side*1.54,y,-11.749),(.127,.081,.031),RUST,.007)
    # Rolled insulated door above opening, service cabinet and refrigeration.
    g.rod((-1.5,4.53,-11.76),(1.5,4.53,-11.76),.22,METAL,12)
    for z in (-16,-17.3):
        chamfer(g,(4.33,2.8,z),(.45,1.05,.96),METAL)
        ring(g,(4.57,2.8,z),.32,.035,DARK,(1,0,0),12)
    chamfer(g,(-6,2.45,-11.79),(1,.95,.2),METAL)
    g.box((-6,2.42,-11.65),(.75,.68,.08),PAINT)
    # Insulated east loading leaf, guide rails and dock buffers. The truck's
    # rear bumper stops at x4.4; neither frame nor pipes intrudes into that box.
    east_door=empty("MOVE_EastLoadingDoor",root,(4.06,1.5,-14))
    leaf=Geometry();leaf.role="SteelLight"
    chamfer(leaf,(4.06,2.98,-14),(.08,2.95,2.9),CABIN,.025)
    for y in (1.9,2.4,2.9,3.4,3.9):leaf.box((4.112,y,-14),(.025,.025,2.83),METAL)
    leaf.role="Rubber"
    chamfer(leaf,(4.102,1.537,-14),(.075,.065,2.86),DARK,.014)
    leaf.role="SteelDark"
    chamfer(leaf,(4.113,1.66,-14),(.038,.13,2.82),METAL,.012)
    # Project metre UVs at their previous absolute coordinates, then offset
    # only vertices under the new moving pivot. Closed geometry and albedo
    # phase stay exactly where the static leaf was originally authored.
    leaf_object=obj(leaf,"EastLoadingDoorVisible",east_door,mat)
    for part in [leaf_object]+list(leaf_object.children_recursive):
        if part.type!="MESH":continue
        for vertex in part.data.vertices:vertex.co-=Vector(source((4.06,1.5,-14)))
    for z in (-15.58,-12.42):
        chamfer(g,(4.17,3,-14+(z+14)),(.14,3.05,.12),METAL,.015)
    g.rod((4.12,4.73,-15.65),(4.12,4.73,-12.35),.20,METAL,12)
    # Fixed dock buffers belong to the masonry, outside the clear opening.
    # Inside the aperture they floated unsupported as soon as the leaf rose.
    for z in (-15.72,-12.28):
        chamfer(g,(4.16,1.98,z),(.06,.72,.36),METAL,.012)
        g.role="Rubber";chamfer(g,(4.24,1.98,z),(.16,.63,.28),DARK,.035);g.role=None
    empty("ANCHOR_EastLoadingDoor",root,(4.14,1.5,-14))
    # Utility routes have endpoints: gutter into downpipes, protected water
    # supply to the wash point, ventilation and a continuous warehouse plinth.
    for z in (-11.76,-19.24):
        g.rod((-8.25,5,z),(4.25,5,z),.075,METAL,10)
    for x in (-7.78,3.78):
        g.rod((x,4.98,-19.24),(x,1.65,-19.24),.067,METAL,10)
        g.rod((x,1.65,-19.24),(x,1.54,-19.5),.067,METAL,10)
    chamfer(g,(-2,1.72,-19.16),(12.1,.42,.14),CONCRETE,.025)
    g.rod((-7.4,1.8,-11.75),(-7.4,3.05,-11.75),.035,METAL)
    g.rod((-7.4,3.05,-11.75),(-6.65,3.05,-11.75),.035,METAL)
    ring(g,(-6.72,2.88,-11.65),.13,.023,METAL,(0,0,1),12)
    for i in range(4):ring(g,(-7.0,2.25,-11.6-i*.027),.30,.025,DARK,(0,0,1),18)
    chamfer(g,(-5.55,1.56,-11.1),(1.6,.10,.65),CONCRETE,.04)
    for x in range(10):g.box((-6.21+x*.145,1.616,-11.1),(.035,.018,.53),DARK)
    # Shallow working awning covers the empty tare stack, leaving the lane free.
    for target in (g,awning):
        target.role="Roof"
        chamfer(target,(9.5,4.4,-6.8),(8,.17,4.8),METAL)
        target.role=None
        for x in (6,13):
            for z in (-9,-4.6): target.rod((x,1.5,z),(x,4.35,z),.075,METAL,8)
    for i in range(9): crate(g,6+(i%3)*.72,1.5+(i//3)*.4,-7.6)
    for i in range(4):
        ring(g,(-11+i*.65,1.56,-7),.24,.028,ROPE)
    # Modest warm work fixtures on the building, no street poles on the beach.
    g.rod((-4,4.25,-11.9),(-4,4.25,-11.35),.045,METAL)
    chamfer(g,(-4,4.18,-11.3),(.56,.16,.4),DARK)
    glow.box((-4,4.085,-11.3),(.4,.03,.26),LAMP)
    empty("ANCHOR_WorkLightA",root,(-4,4,-11.3))
    # Public path passes behind the cold store and up the west breakwater;
    # the rail never cuts across the quay-to-warehouse trolley journey.
    for a,b in (((-18,-19.6),(3.5,-19.6)),((-18,-19.6),(-18,0)),
                ((23,-20),(23,-10)),((28,-35),(28,-29.5)),((28,-22.5),(28,-20)),
                ((4,-35),(28,-35)),((4,-35),(4,-22)),((23,-20),(28,-20)),
                ((17,-7.5),(17,0))):
        for target in (g,rail):
            count=math.ceil(math.dist(a,b)/2.5)
            for i in range(count+1):
                x=a[0]+(b[0]-a[0])*i/count;z=a[1]+(b[1]-a[1])*i/count
                target.rod((x,1.5,z),(x,2.55,z),.045,METAL)
            for y in (1.94,2.50):target.rod((a[0],y,a[1]),(b[0],y,b[1]),.045,METAL)
    canopy_structure(root,mat,awning)
    port_floodlight(root, mat, "QuayFloodWest", (-7.0,4.64,-11.96), (0,0,1),
                    (-7.0,4.73,-11.42), (.23,-.34,.91), (.60,.36,.26))
    port_floodlight(root, mat, "QuayFloodEast", (9.55,4.20,-4.525), (0,0,1),
                    (9.55,4.17,-4.16), (-.84,-.50,.18), (.60,.36,.26))
    service_rack(root,mat,awning)
    warehouse_service_details(root,mat,cw,g)
    rigging_bench(root,mat)
    yard_fittings(root,mat,glow)
    obj(g,"DockVisible",root,mat)
    obj(glow,"WorkLampGlass",root,mat)
    for name,geom in (("COL_Quay",cq),("COL_Breakwater",cb),("COL_WarehouseWalls",cw),("COL_Ramps",cr),("COL_Rail",rail),("COL_Awning",awning)):
        obj(geom,name,root,mat).hide_render=True
    for name,p in {"WarehouseDoor":(0,1.5,-12),"WarehouseHandoff":(0,1.5,-17.5),"Visitor":(0,1.5,-20.5),
                   "RestWest":(-12,1.5,-4.8),"RestEast":(-10.5,1.5,-5.7),"RestQuay":(-12.2,1.5,-6.3)}.items():
        empty("ANCHOR_"+name,root,p)
    warehouse_interior(root,mat)
    return root


def ribbon_piece(geom,a_left,a_right,b_left,b_right,depth,color):
    top=[a_left,a_right,b_right,b_left]
    bottom=[(p[0],p[1]-depth,p[2]) for p in top]
    geom.add(top+bottom,[(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],color)


def access_road(mat):
    layout=json.loads(ACCESS_LAYOUT_PATH.read_text(encoding="utf-8"))
    root=empty("AccessRoad");road,shoulder,collision=[Geometry() for _ in range(3)]
    road.role="Asphalt"
    def station(s,lateral):
        p,r=s["center"],s["right"]
        return (p["x"]+r["x"]*lateral,p["y"]+lateral*s["crossfall"],p["z"]+r["z"]*lateral)
    samples=layout["roadSamples"]
    for a,b in zip(samples,samples[1:]):
        al,ar=station(a,-a["halfWidth"]),station(a,a["halfWidth"])
        bl,br=station(b,-b["halfWidth"]),station(b,b["halfWidth"])
        ribbon_piece(road,al,ar,bl,br,.18,METAL)
        ribbon_piece(collision,al,ar,bl,br,.18,CONCRETE)
        # Flush shoulders keep the shared approach and flared street join
        # free of raised curbs or incidental rail posts.
        for sign in (-1,1):
            aa=station(a,sign*a["halfWidth"]);bb=station(b,sign*b["halfWidth"])
            ao=station(a,sign*(a["halfWidth"]+.5));bo=station(b,sign*(b["halfWidth"]+.5))
            ribbon_piece(shoulder,aa,ao,bb,bo,.23,CONCRETE)
            ribbon_piece(collision,aa,ao,bb,bo,.23,CONCRETE)
    obj(road,"AccessCarriageway",root,mat);obj(shoulder,"AccessShoulders",root,mat)
    obj(collision,"COL_AccessRoad",root,mat).hide_render=True
    for name,p in (("Street",samples[0]["center"]),("Gate",layout["gate"])):
        empty("ANCHOR_Access"+name,root,(p["x"],p["y"],p["z"]))
    for name,p in (("RoadStart",samples[0]["center"]),("RoadGate",layout["gate"]),
                   ("LoadingStop",layout["loadingRearAxle"])):
        empty("ANCHOR_"+name,root,(p["x"],p["y"],p["z"]))
    return root


def trawler(mat):
    root=empty("Trawler")
    g=Geometry()
    # Full afterbody and flared bow. At the two cleats the deck sheer still
    # shares the measured bearing plane used by the mooring animation.
    stations=[(-10,1.60,1.60),(-9.65,1.98,1.60),(-9.05,2.28,1.60),
              (-8.1,2.52,1.60),(-6,2.68,1.60),(-4.99,2.70,1.60),
              (-3.01,2.72,1.60),(0,2.72,1.60),(3.01,2.70,1.60),
              (4.99,2.63,1.60),(6,2.51,1.70),(7.3,2.07,1.895),
              (8.25,1.56,2.06),(9,.98,2.22),(9.65,.43,2.40),(10,.085,2.54)]
    verts=[]
    for z,w,top in stations:
        # The stem rakes forward above the water. The lower transom is tucked
        # inwards; the midship deck rim has a rounded shoulder and bilge.
        rake=.57*max(0,(z-6)/4)**1.7-.58*max(0,(-z-7)/3)**1.6
        half=[(w-.025,top),(w,top-.065),(.985*w,.76),(.945*w,.05),
              (.85*w,-.65),(.65*w,-1.13),(.35*w,-1.42),(.095*w,-1.51)]
        for side,section in ((-1,half),(1,reversed(half))):
            verts.extend((side*x,y,z-rake*(top-y)/(top+1.51)) for x,y in section)
    n=16
    faces=[tuple(reversed(range(n)))]
    for row in range(len(stations)-1):
        for k in range(n-1):
            a=row*n+k
            faces.append((a,a+1,a+n+1,a+n))
    faces.append(tuple(range((len(stations)-1)*n,len(stations)*n)))
    g.role="ShellPlates"
    g.add(verts,faces,PAINT)
    g.role="Deck"
    for (za,wa,ya),(zb,wb,yb) in zip(stations,stations[1:]):
        # Two narrow side aisles beside the open holds. Other stations use the
        # whole breadth and meet the shell, including the swept foredeck.
        if abs(abs((za+zb)*.5)-4)<.99:
            strips=[(-wa,-2.2,-wb,-2.2),(2.2,wa,2.2,wb)]
        else:
            strips=[(-wa,wa,-wb,wb)]
        for la,ra,lb,rb in strips:
            top=[(la,ya,za),(ra,ya,za),(rb,yb,zb),(lb,yb,zb)]
            g.add(top+[(x,y-.14,z) for x,y,z in top],
                  [(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],METAL)
    g.role=None
    for i,z in enumerate((-4,4)):
        for x in (-2.27,2.27): chamfer(g,(x,1.64,z),(.12,.28,1.98),EDGE,.02)
        for zz in (-.96,.96): chamfer(g,(0,1.64,z+zz),(4.48,.28,.12),EDGE,.02)
        g.box((0,-.58,z),(4.42,.16,1.8),DARK)
        for x in (-2.25,2.25): g.box((x,.55,z),(.08,2.1,1.8),METAL)
        for zz in (-.94,.94): g.box((0,.55,z+zz),(4.42,2.1,.08),METAL)
        hinge=empty("Hatch"+"AB"[i],root,(2.33,1.82,z))
        leaf=Geometry()
        leaf.role="HatchPaint"
        chamfer(leaf,(-2.33,0,0),(4.66,.13,2.04),PAINT,.04)
        leaf.role=None
        for zz in (-.70,0,.70):
            chamfer(leaf,(-2.30,.107,zz),(4.42,.095,.07),METAL,.018)
        # Split knuckles interleave on the actual fore-aft pivot. Feet on
        # the coaming stay put when the lid and its welded straps swing up.
        for zz in (-.71,.71):
            chamfer(leaf,(-.27,.089,zz),(.58,.05,.14),METAL,.016)
            leaf.rod((0,0,zz-.069),(0,0,zz+.069),.071,METAL,12)
            for offset in (-.112,.112):
                dz=zz+offset
                chamfer(g,(2.39,1.742,z+dz),(.16,.155,.066),METAL,.013)
                g.rod((2.33,1.82,z+dz-.033),(2.33,1.82,z+dz+.033),.066,METAL,12)
            g.rod((2.33,1.82,z+zz-.16),(2.33,1.82,z+zz+.16),.032,DARK,10)
            for dx in (-.46,-.18):
                leaf.rod((dx,.109,zz),(dx,.128,zz),.031,DARK,6)
            for end in (-.14,.14):
                leaf.rod((-4.35,.066,zz+end),(-4.35,.185,zz+end),.029,METAL,8)
            leaf.rod((-4.35,.185,zz-.14),(-4.35,.185,zz+.14),.031,DARK,8)
        obj(leaf,"HatchLeaf"+"AB"[i],hinge,mat)
        empty("ANCHOR_Cargo"+"AB"[i],root,(0,1.6,z))
    # Rolled cap and rubbing strake follow the flared shell. Narrow bases
    # keep the side aisles clear where the deckhand reaches the mooring lines.
    for side in (-1,1):
        for (za,wa,ya),(zb,wb,yb) in zip(stations,stations[1:]):
            g.rod((side*(wa-.065),ya+.49,za),(side*(wb-.065),yb+.49,zb),.048,METAL,8)
            g.rod((side*(wa-.025),ya,za),(side*(wb-.025),yb,zb),.046,PAINT,8)
            g.rod((side*wa*.985,.76,za),(side*wb*.985,.76,zb),.068,DARK,8)
        for z,w,y in stations[:-1]:
            x=side*(w-.11)
            chamfer(g,(x,y+.023,z),(.18,.046,.19),METAL,.012)
            g.rod((x,y+.045,z),(side*(w-.065),y+.49,z),.035,METAL,8)
        g.rod((side*.02,3.03,10),(side*.02,2.54,10),.040,METAL,8)
    g.rod((-1.535,2.09,-10),(1.535,2.09,-10),.048,METAL,8)
    # Wheelhouse has a real glazed front opening so its captain remains visible.
    g.role="CabinPaint"
    cabinfront=kit.translated(kit.wall_run(3,2.55,.13,[kit.Opening(-.72,1.15,2.24,1.1),kit.Opening(.72,1.15,2.24,1.1)]),(0,-6.1,1.6))
    kit_add(g,cabinfront,CABIN)
    for x in (-1.5,1.5):
        wall=kit.translated(kit.rotated_z(kit.wall_run(3,2.55,.13,[kit.Opening(.35,1.65,2.24,1.1)]),90),(x,-7.6,1.6))
        kit_add(g,wall,CABIN)
    chamfer(g,(0,2.875,-9.1),(3,2.55,.13),CABIN)
    g.role=None
    chamfer(g,(0,4.25,-7.6),(3.36,.2,3.46),DARK,.055)
    # Glazing is a separate semantically named renderer for shared glass material.
    glass=Geometry()
    for x in (-.72,.72): glass.box((x,3.27,-6.14),(1.12,1.1,.025),GLASS)
    for x in (-1.53,1.53): glass.box((x,3.27,-7.25),(.025,1.1,1.62),GLASS)
    obj(glass,"CabinGlass",root,mat)
    chamfer(g,(0,2.52,-6.65),(2.1,.24,.5),METAL)
    ring(g,(-.7,2.94,-6.88),.22,.025,DARK,(0,.6,1))
    g.rod((.7,4.35,-8),(.7,5.25,-8.2),.21,METAL,10)
    # The flue collar carries its cap, stay cables join the mast to the wheelhouse.
    g.rod((.7,5.20,-8.19),(.7,5.31,-8.213),.242,RUST,12)
    g.rod((.7,5.31,-8.213),(.7,5.32,-8.215),.172,DARK,12)
    for side in (-1,1):
        g.rod((side*1.48,4.34,-8.9),(0,6.30,-7.52),.017,METAL,6)
        g.rod((side*1.5,4.34,-6.23),(0,5.94,-7.48),.016,METAL,6)
        for z in (-8.51,-6.02):
            chamfer(g,(side*1.56,2.86,z),(.06,2.45,.09),PAINT,.012)
        for y in (2.695,3.84):
            chamfer(g,(side*1.57,y,-7.25),(.075,.055,1.72),DARK,.01)
        for z in (-8.11,-7.25,-6.39):
            chamfer(g,(side*1.57,3.268,z),(.075,1.18,.057),METAL,.01)
        for j in range(6):
            chamfer(g,(side*1.58,2.32+j*.068,-8.57),(.06,.038,.61),METAL,.008)
    g.rod((0,4.35,-7.3),(0,7,-7.6),.08,METAL,8,end_radius=.04)
    g.rod((-.8,6.3,-7.48),(.8,6.3,-7.48),.04,METAL)
    g.box((0,6.4,-7.48),(1.7,.16,.2),CABIN)
    for x in (-1.1,1.1):
        g.rod((x,1.65,-9.3),(x,2.2,-9.3),.23,DARK,10)
        last=None
        for step in range(65):
            angle=math.tau*step/16
            point=(x+.247*math.cos(angle),1.826+.061*step/16,-9.3+.247*math.sin(angle))
            if last is not None: g.rod(last,point,.031,ROPE,6)
            last=point
    # Working nets stay folded outside the crane's hatch-to-quay corridors.
    for z in (-1.1,-.6,0,.6):
        for x in (-2.25,2.25):
            ring(g,(x,1.8,z),.22,.055,METAL,steps=10)
    for z, lateral, y, grade in SHIP_BOLLARDS.values():
        for side in (-1, 1):
            bollard(g, side*lateral, y, z, grade)
    # Paired bearing cheeks, barrel, flanges and the brake wheel make a bow
    # windlass whose chain actually leaves the drum on a tangent.
    chamfer(g,(0,2.12,8.13),(1.38,.24,.88),PAINT,.045)
    for x in (-.52,.52):
        chamfer(g,(x,2.36,8.09),(.16,.48,.51),METAL,.06)
    g.rod((-.69,2.56,8.09),(.69,2.56,8.09),.115,METAL,12)
    g.rod((-.43,2.56,8.09),(.43,2.56,8.09),.205,DARK,16)
    for x in (-.39,-.11,.11,.39):
        g.rod((x-.023,2.56,8.09),(x+.023,2.56,8.09),.285,PAINT,16)
    ring(g,(.74,2.56,8.09),.255,.028,METAL,(1,0,0),16)
    for i in range(4):
        a=math.tau*i/4
        g.rod((.74,2.56,8.09),(.74,2.56+.25*math.cos(a),8.09+.25*math.sin(a)),.018,METAL,6)
    # An inclined chain pipe meets the raised foredeck below the final link.
    chamfer(g,(0,2.39,9.05),(.36,.35,.29),PAINT,.045)
    ring(g,(0,2.55,9.05),.112,.031,DARK,(0,1,0),12)
    for index in range(12):
        t=index/11
        ring(g,(0,2.76-.20*t,8.10+.95*t),.061,.017,METAL,
             (1,0,0) if index%2 else (0,1,0),10)
    # Layered wheelhouse glazing: sill, thin mullions, wiper and an actual
    # rear access leaf separate the cabin from the old generic box silhouette.
    for x in (-1.38,-.08,.08,1.38):
        chamfer(g,(x,3.27,-6.005),(.075,1.24,.12),METAL,.012)
    for y in (2.67,3.88):chamfer(g,(0,y,-6.005),(2.88,.075,.12),METAL,.012)
    for x in (-.73,.73):
        g.rod((x,2.8,-5.92),(x+.24,3.45,-5.92),.018,DARK,6)
        g.rod((x+.08,3.27,-5.905),(x+.40,3.65,-5.905),.022,DARK,6)
    chamfer(g,(.47,2.71,-9.20),(.92,2.1,.13),PAINT,.025)
    chamfer(g,(.47,3.27,-9.285),(.64,.68,.04),DARK,.015)
    g.rod((.16,2.55,-9.30),(.16,2.74,-9.30),.024,METAL)
    for x in (-1.17,1.17):
        g.rod((x,4.35,-7.5),(x,4.73,-7.5),.045,METAL)
        chamfer(g,(x,4.74,-7.4),(.32,.21,.36),DARK,.025)
    # A raked visor over the front lights and sloping roof drips alter the
    # wheelhouse silhouette without obscuring the helm, its glass or the lamp.
    visor=[(-1.68,4.18,-6.16),(1.68,4.18,-6.16),(1.53,4.08,-5.62),(-1.53,4.08,-5.62)]
    g.add(visor+[(x,y+.065,z) for x,y,z in visor],
          [(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],PAINT)
    g.rod((-1.53,4.11,-5.62),(1.53,4.11,-5.62),.035,METAL,8)
    for side in (-1,1):
        x=side*1.575
        for y in (2.67,3.86):
            chamfer(g,(x,y,-7.25),(.085,.075,1.83),PAINT,.018)
        for z in (-8.10,-6.40):
            chamfer(g,(x,3.27,z),(.085,1.20,.074),METAL,.016)
        g.rod((side*1.49,3.91,-6.03),(side*1.48,4.09,-5.66),.027,METAL,8)
        g.rod((side*1.62,4.18,-9.20),(side*1.62,4.18,-6.01),.035,PAINT,8)
    # The raised roof has a shallow crown and folded eaves. Short sloped
    # knees and a coaming stiffen the cabin without covering its side lights.
    for side in (-1,1):
        chamfer(g,(side*1.525,1.79,-7.59),(.12,.22,2.98),PAINT,.023)
        for z in (-8.68,-6.42):
            g.rod((side*1.78,1.61,z),(side*1.55,2.17,z),.045,PAINT,8)
        skin=[(0,4.43,-9.28),(side*1.62,4.35,-9.28),(side*1.62,4.35,-5.96),(0,4.43,-5.96)]
        g.add(skin+[(x,y-.055,z) for x,y,z in skin],
              [(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],PAINT)
    # A substantial old searchlight: raised yoke, deep drum and rolled rim.
    # Its authored short cone makes a working shaft readable in coastal fog;
    # it reaches only the foredeck and nearest water, never the closed beach.
    lamp_center=Vector((.2,4.96,-5.90))
    lamp_target=Vector((.2,0,13))
    lamp_direction=(lamp_target-lamp_center).normalized()
    chamfer(g,(.2,4.39,-6.08),(.65,.10,.50),METAL,.035)
    g.rod((.2,4.42,-6.08),(.2,4.74,-6.08),.082,METAL,8)
    for x in (-.19,.59):
        g.rod((x,4.64,-6.08),(x,4.96,-5.90),.049,PAINT,8)
        g.rod((x-.045,4.96,-5.90),(x+.045,4.96,-5.90),.078,METAL,10)
    rear=lamp_center-lamp_direction*.32
    lip=lamp_center+lamp_direction*.30
    g.rod(rear,lip,.325,PAINT,16)
    ring(g,lip,.326,.033,METAL,lamp_direction,16)
    ring(g,lip-lamp_direction*.10,.326,.015,RUST,lamp_direction,16)
    ring(g,rear,.328,.023,METAL,lamp_direction,16)
    ring(g,rear+lamp_direction*.065,.328,.013,RUST,lamp_direction,16)
    # The glass sits in front of the capped shell so the visible lens cannot
    # be hidden by the housing; the source is just beyond its front face.
    lens=Geometry()
    lens.rod(lip+lamp_direction*.010,lip+lamp_direction*.039,.290,LAMP,16)
    obj(lens,"SearchlightGlass",root,mat)
    lamp_source=lip+lamp_direction*.065
    empty("ANCHOR_Searchlight",root,tuple(lamp_source))
    empty("ANCHOR_SearchlightTarget",root,tuple(lamp_target))
    beam=Geometry();vertices=[];uv=[]
    across=Vector((1,0,0));up=lamp_direction.cross(across).normalized()
    rings=((0,.286),(3,.62),(9,1.40),(15,2.16),(22,3.05));segments=16
    for distance,radius in rings:
        center=lamp_source+lamp_direction*distance
        for i in range(segments):
            angle=i*math.tau/segments
            vertices.append(tuple(center+radius*(math.cos(angle)*across+math.sin(angle)*up)))
            uv.append((distance/22,i/segments))
    faces=[(r*segments+i,r*segments+(i+1)%segments,(r+1)*segments+(i+1)%segments,(r+1)*segments+i)
           for r in range(len(rings)-1) for i in range(segments)]
    beam.add(vertices,faces,LAMP,uv,solid=False)
    # Keep axial UVs: obj() intentionally replaces plain surfaces with palette UVs.
    beam_mesh=beam.object("SearchlightBeam",root,mat)
    for face in beam_mesh.data.polygons: face.use_smooth=True
    # Folded fishing net in its low bin, away from both working holds and
    # the continuous side aisles. Each strand rests on the stack beneath it.
    chamfer(g,(.2,1.7,.1),(1.8,.20,2.1),WOOD)
    for side in (-1,1):
        g.box((.2+side*.88,1.93,.1),(.06,.38,2.1),WOOD)
        g.box((.2,1.93,.1+side*1.03),(1.74,.38,.06),WOOD)
    for j in range(10):
        for k in range(3):
            y=1.83+k*.095
            z=-.8+j*.18
            g.rod((-.6,y,z),(1,y+.06*math.sin(j),z+.09),.018,METAL,5)
    for j in range(10):
        x=-.6+j*.17
        g.rod((x,2.10,-.8),(x+.08,2.1+.06*math.cos(j),.85),.018,ROPE,5)
    for z in (-.75,-.2,.35,.85):
        g.rod((.99,2.12,z),(1.08,2.12,z),.065,ROPE,8)
    # Recessed outlets have formed rims; rust trails in the hull charts
    # start at the two lower corners of each outlet in this same metre frame.
    for side in (-1,1):
        for z in (-5.7,-2.4,2.4,5.7):
            w=float(np.interp(z,[a[0] for a in stations],[a[1] for a in stations]))
            x=side*(w+.004)
            chamfer(g,(x,1.37,z),(.045,.14,.30),DARK,.016)
            for dz in (-.156,.156):
                g.rod((x,1.30,z+dz),(x,1.44,z+dz),.016,METAL,6)
            g.rod((x,1.44,z-.156),(x,1.44,z+.156),.019,PAINT,8)
    # Propeller and rudder explain propulsion when the source is inspected.
    g.rod((0,-.85,-9),(0,-.85,-10.3),.10,METAL,8)
    for i in range(3):
        a=i*math.tau/3
        g.rod((0,-.85,-10.2),(.5*math.cos(a),-.85+.5*math.sin(a),-10.2),.11,METAL,6,end_radius=.035)
    chamfer(g,(0,-.7,-10.55),(.10,1,.42),METAL)
    obj(g,"TrawlerVisible",root,mat)
    anchors={"Captain":(-.7,1.6,-7.18),"HelmLeft":(-.86,2.94,-6.88),"HelmRight":(-.54,2.94,-6.88),
             "Deckhand":(-2.43,1.6,-4),
             "Engine":(0,.1,-8),"Horn":(0,4.4,-6.8)}
    for end, (z, lateral, y, grade) in SHIP_BOLLARDS.items():
        for side, label in ((-1, "Port"), (1, "Starboard")):
            anchors["Mooring"+end+label] = (side*lateral, y+.46, z)
        anchors["Moor"+end] = anchors["Mooring"+end+"Port"]
    for name,p in anchors.items(): empty("ANCHOR_"+name,root,p)
    return root


def crane_base(mat):
    root=empty("CraneBase");g=Geometry()
    chamfer(g,(0,.22,0),(2.7,.44,2.7),CONCRETE,.10)
    g.rod((0,.44,0),(0,.70,0),1.05,METAL,16)
    for x in (-1.10,1.10):
        for z in (-1.10,1.10):
            chamfer(g,(x,.47,z),(.17,.06,.17),METAL,.012)
            g.rod((x,.50,z),(x,.56,z),.045,DARK,6)
    g.rod((0,.7,0),(0,3.85,0),.38,PAINT,12)
    for x in (-.5,.5):
        g.rod((x,1.1,0),(x,3.72,0),.075,METAL)
    # Put both cabs west of their columns. The east ladder faces a clear
    # approach between the trolley lanes, away from the canopy posts.
    g.rod((0,3.8,0),(0,5.65,0),.38,PAINT,12)
    for y in (4.4,5.35):
        g.rod((0,y-.055,0),(0,y+.055,0),.425,METAL,12)
    for z in (-1.24,-.12):
        g.rod((-.22,.85,0),(-2.48,2.59,z),.105,METAL,8)
        g.rod((-.18,2.58,0),(-2.55,2.58,z),.085,PAINT,8)
    chamfer(g,(-1.9,2.63,-.7),(1.72,.14,1.96),METAL,.035)
    chamfer(g,(-1.9,4.88,-.7),(1.84,.16,2.06),PAINT,.04)
    for x in (-2.66,-1.14):
        for z in (-1.55,.15):
            chamfer(g,(x,3.75,z),(.095,2.14,.095),CABIN,.016)
        chamfer(g,(x,3.08,-.7),(.085,.76,1.72),PAINT,.016)
        for y in (3.46,4.69):
            chamfer(g,(x,y,-.7),(.12,.07,1.76),METAL,.012)
        for z in (-1.38,-.82,-.26):
            chamfer(g,(x,3.12,z),(.098,.52,.46),CABIN,.014)
    chamfer(g,(-1.9,3.08,.15),(1.5,.76,.09),PAINT,.018)
    chamfer(g,(-1.9,3.48,.15),(1.56,.09,.12),METAL,.014)
    chamfer(g,(-1.9,4.69,.15),(1.56,.1,.12),METAL,.014)
    for x in (-2.25,-1.55):
        g.rod((x,.025,-1.72),(x,3.75,-1.72),.037,METAL,8)
        g.rod((x,3.75,-1.72),(x,3.75,-1.4),.037,PAINT,8)
        g.rod((x,3.75,-1.4),(x,2.68,-1.4),.037,PAINT,8)
        chamfer(g,(x,.045,-1.72),(.19,.09,.19),METAL,.015)
        g.rod((x,2.68,-1.72),(x,2.68,-1.45),.045,DARK,8)
    for step in range(1,10):
        y=step*.3
        g.rod((-2.25,y,-1.72),(-1.55,y,-1.72),.029,METAL,8)
        g.rod((-2.12,y,-1.72),(-1.68,y,-1.72),.031,EDGE,8)
    g.rod((-1.9,2.7,-.15),(-1.9,3.35,-.15),.06,METAL)
    chamfer(g,(-1.9,3.48,-.15),(.7,.25,.35),PAINT)
    empty("ANCHOR_Ladder",root,(-1.9,0,-2.12))
    empty("ANCHOR_FirstRung",root,(-1.9,.3,-1.72))
    empty("ANCHOR_LastRung",root,(-1.9,2.7,-1.72))
    collision=Geometry()
    chamfer(collision,(0,.22,0),(2.7,.44,2.7),CONCRETE,.10)
    collision.rod((0,.44,0),(0,5.5,0),.51,METAL,12)
    collision.box((-1.9,1.35,-1.72),(.76,2.7,.065),METAL)
    collision.box((-1.9,2.63,-.7),(1.72,.14,1.96),METAL)
    obj(collision,"COL_Crane",root,mat).hide_render=True
    for side,x in (("Left",-2.1),("Right",-1.7)):
        pivot=empty("Lever"+side,root,(x,3.6,-.15))
        lever=Geometry()
        lever.rod((0,0,0),(0,.12,-.05),.025,DARK)
        # Keep the previous hand-contact point exactly, with a readable grip.
        lever.rod((0,.095,-.040),(0,.14,-.058),.033,DARK,8)
        obj(lever,"ControlLever"+side,pivot,mat)
        empty("ANCHOR_Control"+side,pivot,(0,.12,-.05))
        ring(g,(x,3.6,-.15),.045,.012,METAL,steps=10)
    for x in (-.78,.78):
        for z in (-.78,.78):g.rod((x,.65,z),(x,.8,z),.07,DARK,6)
    for y in (.89,2.25,3.58):
        g.rod((0,y-.06,0),(0,y+.06,0),.423,METAL,12)
        for side in (-1,1):
            g.rod((side*.31,y,0),(side*.5,y,0),.05,RUST,8)
    for x in (-.235,0,.235):
        g.rod((-1.9+x,3.48,-.32),(-1.9+x,3.48,-.343),.048,DARK,10)
        g.rod((-1.9+x,3.48,-.343),(-1.9+x,3.48,-.348),.034,EDGE,10)
    for x in (-.46,.46):
        g.rod((x,1.04,-.04),(x,3.6,-.04),.036,DARK,7)
        g.rod((x,1.04,-.04),(x*.5,.61,-.2),.036,DARK,7)
    obj(g,"CraneBaseVisible",root,mat)
    # The complete head slews with the jib: bearing, counterweight, winch and
    # cheeks are one physical assembly rather than a stationary rear block.
    head=empty("CraneHead",root,(0,5.9,0));h=Geometry()
    h.rod((0,-.38,0),(0,-.12,0),.64,METAL,20)
    for i in range(16):
        a=i*math.tau/16
        h.rod((math.cos(a)*.56,-.12,math.sin(a)*.56),(math.cos(a)*.56,-.04,math.sin(a)*.56),.04,DARK,6)
    for x in (-.5,.5):
        chamfer(h,(x,.05,0),(.18,.70,.74),PAINT,.055)
        h.rod((x,-.12,0),(x,-.12,-2),.10,METAL,8)
        h.rod((x,.72,-.4),(x,-.12,-2),.075,METAL,8)
    chamfer(h,(0,-.22,-1.93),(1.95,.80,.8),CONCRETE,.07)
    for x in (-.64,.64):chamfer(h,(x,-.2,-1.93),(.08,.91,.94),METAL,.015)
    h.rod((-.62,.24,-1.07),(.62,.24,-1.07),.29,DARK,16)
    for x in (-.43,-.29,-.15,0,.15,.29,.43):ring(h,(x,.24,-1.07),.295,.026,ROPE,(1,0,0),14)
    for x in (-.62,.62):ring(h,(x,.24,-1.07),.37,.045,METAL,(1,0,0),16)
    h.rod((-.7,0,0),(.7,0,0),.17,DARK,16)
    chamfer(h,(.86,.1,-1.08),(.43,.42,.70),PAINT,.045)
    for z in (-1.3,-1.15,-1,-.85):h.box((1.08,.1,z),(.022,.25,.04),DARK)
    obj(h,"CraneHeadVisible",head,mat)
    port_floodlight(head, mat, "CraneMechanismLamp", (-.594,.22,-.13), (-1,0,0),
                    (-1.06,.52,-.38), (.57,-.15,.81), (.32,.23,.18))
    port_floodlight(root, mat, "CraneControlLamp", (-2.64,4.68,-.66), (1,0,0),
                    (-2.41,4.64,-.48), (.43,-.9,.12), (.26,.18,.15))
    empty("ANCHOR_HoistFeed",head,(0,.48,-.9))
    empty("ANCHOR_BoomPivot",root,(0,5.9,0));empty("ANCHOR_Operator",root,(-1.9,2.7,-.7))
    return root


def crane_boom(mat):
    root=empty("CraneBoom");g=Geometry()
    for sign in (-1,1):
        g.rod((sign*.43,-.22,0),(sign*.17,-.13,8),.075,PAINT,8)
        g.rod((sign*.43,.42,0),(sign*.17,.22,8),.065,PAINT,8)
        for i in range(8):
            w=.43-.26*i/8;wn=.43-.26*(i+1)/8
            g.rod((sign*w,-.22,i),(sign*wn,.42-.2*(i+1)/8,i+1),.038,METAL)
            g.rod((sign*w,.42-.2*i/8,i),(sign*wn,-.22,i+1),.035,METAL)
    for i in range(9):
        w=.43-.26*i/8
        g.rod((-w,-.20,i),(w,-.20,i),.045,METAL)
    g.rod((-.5,0,0),(.5,0,0),.19,DARK,12)
    g.rod((-.2,0,7.92),(.2,0,7.92),.21,DARK,12)
    g.rod((0,.49,.1),(0,.29,7.88),.026,ROPE)
    for x in (-.19,.19):
        g.rod((x-.027,0,7.92),(x+.027,0,7.92),.25,METAL,12)
        g.rod((x-.055,0,7.92),(x+.055,0,7.92),.084,RUST,8)
    for i in range(1,8):
        width=.43-.26*i/8
        g.rod((-width,.42-.2*i/8,i),(width,.42-.2*i/8,i),.033,METAL,6)
    obj(g,"CraneBoomVisible",root,mat)
    port_floodlight(root, mat, "CraneLoadLamp", (.302,-.20,6.1), (1,0,0),
                    (.66,-.32,6.1), (-.065,-.72,-.69), (.48,.31,.24))
    empty("ANCHOR_Tip",root,(0,0,8))
    empty("ANCHOR_Heel",root,(0,.49,.1))
    return root


def small_part(name,mat):
    root=empty(name);g=Geometry()
    if name=="Hook":
        g.rod((-.17,-.12,0),(.17,-.12,0),.16,DARK,12)
        for sign in (-1,1):chamfer(g,(sign*.17,-.18,0),(.06,.36,.30),METAL)
        # Open C-shaped forged hook, attachment at y=-.62.
        pts=[(0,-.26,0),(0,-.40,0),(.07,-.52,0),(.04,-.62,0),(-.09,-.66,0),(-.17,-.57,0),(-.16,-.50,0)]
        for a,b in zip(pts,pts[1:]):g.rod(a,b,.042,METAL,8)
        empty("ANCHOR_Load",root,(0,-.62,0))
    elif name=="Cargo":
        chamfer(g,(0,.07,0),(1.3,.14,1.5),METAL,.025)
        for x in (-.62,.62):
            for z in (-.72,.72):g.rod((x,.1,z),(x,1.03,z),.03,METAL)
        for y in (.35,.68,1):
            for x in (-.62,.62):g.rod((x,y,-.72),(x,y,.72),.025,METAL)
            for z in (-.72,.72):g.rod((-.62,y,z),(.62,y,z),.025,METAL)
        for x in (-.30,.30):
            for z in (-.37,.37):
                for y in (.15,.53):crate(g,x,y,z,True)
        for x in (-.6,.6):
            for z in (-.7,.7):g.rod((x,1,z),(0,1.7,0),.026,ROPE)
        ring(g,(0,1.72,0),.06,.018,METAL,(0,0,1),10)
        empty("ANCHOR_Lift",root,(0,1.7,0))
    elif name=="Trolley":
        chamfer(g,(0,.39,0),(1.55,.12,1.8),METAL)
        for x in (-.6,.6):
            g.role="Rubber"
            for z in (-.6,.6):g.rod((x-.05,.18,z),(x+.05,.18,z),.18,DARK,10)
            g.role=None
            g.rod((x,.42,-.8),(x,1.1,-1.05),.035,METAL)
        g.rod((-.6,1.1,-1.05),(.6,1.1,-1.05),.035,METAL)
        empty("ANCHOR_Load",root,(0,.45,0));empty("ANCHOR_Handle",root,(0,1.1,-1.05))
    elif name=="RopeSegment":
        g.rod((0,0,0),(0,0,1),.015,ROPE,6)
    obj(g,name+"Visible",root,mat)
    return root


def describe(root):
    bpy.context.view_layer.update()
    meshes=[o for o in root.children_recursive if o.type=="MESH"]
    vertices=[source(root.matrix_world.inverted() @ o.matrix_world @ v.co) for o in meshes if not o.name.startswith("COL_") for v in o.data.vertices]
    anchors=[{"name":o.name.split('.')[0],"position":[round(v,5) for v in source(root.matrix_world.inverted()@o.matrix_world.translation)]}
             for o in root.children_recursive if o.type=="EMPTY"]
    geometry=[(o.name.split('.')[0],[[round(v,6) for v in p.co] for p in o.data.vertices],
               [list(p.vertices) for p in o.data.polygons],[[round(v,6) for v in c.color] for c in o.data.color_attributes[0].data],
               [[round(v,6) for v in uv.uv] for uv in o.data.uv_layers.active.data],
               [[round(v,6) for v in row] for row in root.matrix_world.inverted()@o.matrix_world])
              for o in meshes]
    return {"name":root.name.split('.')[0],"bounds_min":[round(min(p[i] for p in vertices),5) for i in range(3)],
            "bounds_max":[round(max(p[i] for p in vertices),5) for i in range(3)],"anchors":anchors,
            "triangles":sum(len(p.vertices)-2 for o in meshes for p in o.data.polygons),
            "geometry_signature":hashlib.sha256(json.dumps(geometry,sort_keys=True).encode()).hexdigest()}


def build(mat):
    return [dock(mat),trawler(mat),crane_base(mat),crane_boom(mat)]+[small_part(n,mat) for n in ("Hook","Cargo","Trolley","RopeSegment")]+[access_road(mat)]


def validate_holds(roots):
    """Prove that all six cages pass through real deck holes, to their floor."""
    bpy.context.view_layer.update()
    ship=next(r for r in roots if r.name.split('.')[0]=="Trawler")
    hull=next(o for o in ship.children_recursive if o.name.split('.')[0]=="TrawlerVisible")
    vertices=[];faces=[]
    for part in [hull]+list(hull.children_recursive):
        if part.type!="MESH":continue
        start=len(vertices)
        vertices.extend(ship.matrix_world.inverted()@part.matrix_world@v.co for v in part.data.vertices)
        faces.extend([start+i for i in p.vertices] for p in part.data.polygons)
    tree=BVHTree.FromPolygons(vertices,faces)
    for z in (-4,4):
        for x in (-1.35,0,1.35):
            for dx,dz in ((-.65,-.75),(-.65,.75),(.65,-.75),(.65,.75),(0,0)):
                hit,_,_,_=tree.ray_cast(Vector(source((x+dx,2,z+dz))),Vector(source((0,-1,0))),3)
                if hit is None or abs(source(hit)[1]+.5)>.005:
                    raise RuntimeError(f"Cargo extraction shaft intersects deck or misses hold floor: {x+dx},{z+dz} -> {hit}")


def validate_mooring_feet(roots):
    """Measure both sides of the contact on the rendered deck and cast-iron foot."""
    bpy.context.view_layer.update()
    for host, visible, deck_role, anchors in (
            ("Dock", "DockVisible", "Concrete", ("BollardWest", "BollardEast")),
            ("Trawler", "TrawlerVisible", "Deck", tuple("Mooring"+e+s for e in SHIP_BOLLARDS
                                                        for s in ("Port", "Starboard")))):
        root = next(r for r in roots if r.name.split('.')[0] == host)
        parts = {o.name.split('.')[0]: o for o in root.children_recursive}

        def surface(role):
            part = parts[visible+"__"+role]
            pose = root.matrix_world.inverted() @ part.matrix_world
            return BVHTree.FromPolygons([pose @ v.co for v in part.data.vertices],
                                        [tuple(f.vertices) for f in part.data.polygons])

        deck, iron = surface(deck_role), surface("SteelDark")
        for anchor in anchors:
            x, pin, z = source(root.matrix_world.inverted() @ parts["ANCHOR_"+anchor].matrix_world.translation)
            for dx in (-.29, .29):
                for dz in (-.26, .26):
                    origin = Vector(source((x+dx, pin-.24, z+dz)))
                    top = deck.ray_cast(origin, Vector((0,0,-1)), .36)[0]
                    if top is None:
                        raise ValueError(anchor+" overhangs the water")
                    sole = iron.ray_cast(top-Vector((0,0,.04)), Vector((0,0,1)), .09)[0]
                    if sole is None or abs(sole.z-top.z) > .002:
                        raise ValueError(anchor+" is not seated on its supporting surface")


def validate_landing(roots):
    """The right-hand cage turns to the cart's real heading before lowering."""
    cargo=next(r for r in roots if r.name.split('.')[0]=="Cargo")
    dock_root=next(r for r in roots if r.name.split('.')[0]=="Dock")
    cover=next(o for o in dock_root.children_recursive if o.name.split('.')[0]=="COL_Awning")
    yaw=math.atan2(-4,-4.5)
    points=[source(v.co) for o in cargo.children_recursive if o.type=="MESH" for v in o.data.vertices]
    rightmost=max(4+math.cos(yaw)*p[0]+math.sin(yaw)*p[2] for p in points)
    roof_start=min(source(v.co)[0] for v in cover.data.vertices)
    if roof_start-rightmost<.3:
        raise RuntimeError(f"Rotated cargo lowering envelope enters awning: {rightmost} versus {roof_start}")


def validate_surfaces(roots):
    for root in roots:
        for part in root.children_recursive:
            if part.type!="MESH" or "__" not in part.name or part.name.split(".")[0].endswith("__Plain"):continue
            uv=part.data.uv_layers.active.data
            for polygon in part.data.polygons:
                points=[uv[i].uv for i in polygon.loop_indices]
                area=abs(sum(a.x*b.y-b.x*a.y for a,b in zip(points,points[1:]+points[:1])))*.5
                if area<1e-10:raise RuntimeError(f"Semantic surface has degenerate texture UVs: {part.name}")


def validate_controls_and_light(roots):
    bpy.context.view_layer.update()
    indexed = {root.name.split('.')[0]: root for root in roots}
    fixtures = ((indexed["Dock"], "QuayFloodWest"), (indexed["Dock"], "QuayFloodEast"),
                (indexed["CraneBoom"], "CraneLoadLamp"), (indexed["CraneBase"], "CraneControlLamp"),
                (indexed["CraneBase"], "CraneMechanismLamp"))
    for host, name in fixtures:
        parts = {part.name.split('.')[0]: part for part in host.children_recursive}
        fixture, lens = parts[name], parts[name + "Glass"]
        lamp, aim = parts["ANCHOR_" + name], parts["ANCHOR_" + name + "Aim"]
        parent = parts["CraneHead"] if name == "CraneMechanismLamp" else host
        if fixture.parent != parent or any(part.parent != fixture for part in (lens, lamp, aim)):
            raise RuntimeError("Port floodlight lost its physical support: " + name)
        origin = lamp.matrix_world.translation
        direction = (aim.matrix_world.translation - origin).normalized()
        vertices, faces = [], []
        for part in parts[name + "Housing"].children_recursive:
            if part.type != "MESH":
                continue
            start = len(vertices)
            vertices.extend(part.matrix_world @ vertex.co for vertex in part.data.vertices)
            faces.extend([start + i for i in face.vertices] for face in part.data.polygons)
        lens_depths = [(lens.matrix_world @ vertex.co - origin).dot(direction) for vertex in lens.data.vertices]
        if max(lens_depths) >= 0 or max(lens_depths) < -.01 or not faces:
            raise RuntimeError("Port emitter must sit just in front of its lens: " + name)
        hit, _, _, _ = BVHTree.FromPolygons(vertices, faces).ray_cast(origin, direction, 1)
        if hit is not None:
            raise RuntimeError("Port floodlight axis crosses its own housing: " + name)
    crane=next(r for r in roots if r.name.split('.')[0]=="CraneBase")
    parts={p.name.split('.')[0]:p for p in crane.children_recursive}
    for side,x in (("Left",-2.1),("Right",-1.7)):
        lever,grip=parts["Lever"+side],parts["ANCHOR_Control"+side]
        point=Vector(source(crane.matrix_world.inverted()@grip.matrix_world.translation))
        if grip.parent!=lever or (point-Vector((x,3.72,-.2))).length>.00001:
            raise RuntimeError("Crane control lost its moving rest-position hand contact: "+side)
        if not any(p.type=="MESH" for p in lever.children_recursive):
            raise RuntimeError("Crane lever pivot has no authored geometry: "+side)
    ship=next(r for r in roots if r.name.split('.')[0]=="Trawler")
    parts={p.name.split('.')[0]:p for p in ship.children_recursive}
    lamp=parts["ANCHOR_Searchlight"].matrix_world.translation
    target=parts["ANCHOR_SearchlightTarget"].matrix_world.translation
    direction=(target-lamp).normalized()
    if source(direction)[1]>=-.1 or source(direction)[2]<.9:
        raise RuntimeError("Searchlight must aim forward and down, outside its own housing")
    vertices=[];faces=[]
    for part in ship.children_recursive:
        if part.type!="MESH" or part.name.split('.')[0]=="SearchlightBeam":continue
        start=len(vertices)
        vertices.extend(part.matrix_world@v.co for v in part.data.vertices)
        faces.extend([start+i for i in p.vertices] for p in part.data.polygons)
    hit,_,_,distance=BVHTree.FromPolygons(vertices,faces).ray_cast(lamp,direction,22)
    if hit is not None and distance<4:
        raise RuntimeError("Searchlight beam is masked by its housing or wheelhouse")
    beam=parts["SearchlightBeam"]
    beam_uv=[loop.uv.x for loop in beam.data.uv_layers.active.data]
    if min(beam_uv)!=0 or max(beam_uv)!=1:
        raise RuntimeError("Searchlight shaft lost its complete axial fade UVs")
    lengths=[(beam.matrix_world@v.co-lamp).dot(direction) for v in beam.data.vertices]
    if abs(min(lengths))>.001 or abs(max(lengths)-22)>.001:
        raise RuntimeError("Searchlight shaft must remain bounded to twenty-two metres")


def validate_warehouse_interior(roots):
    """Measure new art against the unchanged working room, not empty anchors.

    The reserve covers both trolleys' west turns and trailing people well
    beyond their centre lines. Runtime capture separately samples their actual
    imported bodies through the existing finite pickup/handoff states.
    """
    bpy.context.view_layer.update()
    dock_root=next(r for r in roots if r.name.split('.')[0]=="Dock")
    parts={p.name.split('.')[0]:p for p in dock_root.children_recursive}

    def measured(name):
        part=parts[name]
        meshes=([part] if part.type=="MESH" else [])+[
            p for p in part.children_recursive if p.type=="MESH"]
        points=[source(p.matrix_world@v.co) for p in meshes for v in p.data.vertices]
        if not points:raise RuntimeError("Warehouse part has no measured geometry: "+name)
        return points

    def extents(name):
        points=measured(name)
        return tuple(max(p[i] for p in points)-min(p[i] for p in points) for i in range(3))

    detail_envelopes=(
        ("DockCanopyStructure",(5.5,1.5,-9.2),(13.5,4.485,-4.4)),
        ("DockServiceRack",(12.27,1.5,-8.7),(13.3,2.95,-6.4)),
        ("DockWarehouseServiceDetails",(4.08,1.53,-17.9),(4.65,4.11,-15.5)),
        ("DockWashHose",(4.10,1.81,-18.83),(4.43,2.76,-18.19)),
        ("DockNetBench",(-15.75,1.5,-9.55),(-14.46,2.53,-7.05)),
        ("DockYardReturnRack",(23.5,1.515,-22.15),(27.52,6.2,-20.27)),
        ("DockYardPallet",(21.02,1.515,-13.23),(22.51,2.8,-11.05)),
        ("DockYardDrain",(11.39,1.515,-27.04),(17.92,1.525,-26.76)),
        ("DockYardWestBench",(4.88,1.515,-29.34),(6.22,3.05,-26.84)),
        ("DockYardWestDrums",(4.89,1.515,-31.8),(7.06,2.62,-30.4)),
        ("DockYardWestFixtures",(4.12,1.515,-30.34),(6.54,6.74,-14.92)))
    detail_meshes=[]
    for name,low,high in detail_envelopes:
        for point in measured(name):
            if any(value<lo-.001 or value>hi+.001 for value,lo,hi in zip(point,low,high)):
                raise RuntimeError(f"Dock service detail leaves its safe working bay: {name} at {point}")
        detail_meshes.extend(p for p in parts[name].children_recursive if p.type=="MESH")
    if len(detail_meshes)>22:
        raise RuntimeError("Dock detailing exceeded its shared-surface renderer budget")
    canopy=measured("COL_Awning")
    for axis,(low,high) in enumerate(zip((5.5,1.5,-9.2),(13.5,4.485,-4.4))):
        if abs(min(p[axis] for p in canopy)-low)>.0001 or abs(max(p[axis] for p in canopy)-high)>.0001:
            raise RuntimeError("Service details moved the canopy bounds used by the existing crew docks")
    # The whole rack, including the outer coil, fits its solid rather than
    # exposing walk-through ropes. Runtime checks the hero's adjacent path.
    for x,y,z in measured("DockServiceRack"):
        if not (12.26-.001<=x<=13.26+.001 and 1.5-.001<=y<=2.9+.001 and -8.59-.001<=z<=-6.51+.001):
            raise RuntimeError("Service rack geometry protrudes beyond its physical storage bay")

    for name,minimum in (("DockWarehousePanels",(10,3,5)),
                         ("DockWarehouseStorage",(.7,2,2)),
                         ("DockWarehouseBench",(.7,.8,1.2)),
                         ("DockWarehouseRefrigeration",(.8,2,2))):
        if any(actual<expected for actual,expected in zip(extents(name),minimum)):
            raise RuntimeError("Warehouse fitting lost its authored readable volume: "+name)
    if any(x< -7.855 or x>3.855 or z< -18.86 or z> -12.14
           for x,y,z in measured("DockWarehousePanels")):
        raise RuntimeError("Warehouse insulated liners protrude through the existing exterior walls")
    for name in ("DockWarehouseStorage","DockWarehouseBench","DockWarehouseTools","COL_WarehouseFurniture"):
        points=measured(name)
        # Existing driver uses x=-3.2 with a three-metre lower turn; docker
        # uses x=-2.3. Reserve x>=-5.2 for the complete handling envelope.
        # Requiring the entire furnishing bay west of -6.85 leaves extra room
        # for the hero and means even its collider cannot cross those routes.
        if any(x>-6.85 or z< -18.45 or z> -12.85 or y<1.48 for x,y,z in points):
            raise RuntimeError("Warehouse furniture invades a wall or the reserved working floor: "+name)
    if max(p[1] for p in measured("DockWarehouseFloorWear"))>1.515:
        raise RuntimeError("Warehouse wash/wheel marks must remain flush, without floor obstacles")
    for x,y,z in measured("DockWarehouseRefrigeration"):
        if y<3.60 and x<3.72:
            raise RuntimeError("Warehouse refrigeration line leaves its east-wall strip near stored fish")
    actual=source(parts["ANCHOR_WarehouseRefrigeration"].matrix_world.translation)
    if math.dist(actual,WAREHOUSE_REFRIGERATION)>.0001:
        raise RuntimeError("Warehouse refrigeration sound lost its physical fan source")

    vertices=[];faces=[]
    for part in dock_root.children_recursive:
        if part.type!="MESH" or part.name.startswith("COL_"):continue
        start=len(vertices)
        vertices.extend(part.matrix_world@v.co for v in part.data.vertices)
        faces.extend([start+i for i in polygon.vertices] for polygon in part.data.polygons)
    tree=BVHTree.FromPolygons(vertices,faces)
    for suffix,position in WAREHOUSE_LIGHTS.items():
        actual=source(parts["ANCHOR_WarehouseLight"+suffix].matrix_world.translation)
        if math.dist(actual,position)>.0001:
            raise RuntimeError("Warehouse light lost its authored source: "+suffix)
        lens=measured("WarehouseLampGlass"+suffix)
        if min(p[1] for p in lens)<position[1]+.019 or extents("WarehouseLampGlass"+suffix)[0]<1.1:
            raise RuntimeError("Warehouse diffuser must sit above its source and retain a readable length: "+suffix)
        if min(p[1] for p in measured("WarehouseLampHousing"+suffix))<4.575:
            raise RuntimeError("Warehouse lamp hangs into the working headroom: "+suffix)
        hit,_,_,distance=tree.ray_cast(Vector(source(position)),Vector(source((0,-1,0))),1.0)
        if hit is not None:
            raise RuntimeError(f"Warehouse light {suffix} is blocked below its source at {distance:.4f} m")


def source_surface_materials(roots):
    """The editable source/review uses the same semantic images and tints.

    Images are packed only into the Blender source, after FBX export. Their
    generative pixels do not participate in deterministic mesh signatures.
    """
    specs={"Concrete":("Concrete",(.67,.71,.70)),"ConcreteWall":("ConcreteWall",(.68,.75,.72)),
           "Steel":("PaintedSteel",(.44,.61,.59)),"SteelDark":("PaintedSteel",(.38,.46,.43)),
           "SteelLight":("PaintedSteel",(.84,.88,.82)),"SteelRust":("PaintedSteel",(.59,.44,.35)),
           "Plaster":("WarehousePlaster",(.85,.90,.84)),"Timber":("Timber",(.74,.65,.55)),
           "Roof":("RoofMetal",(.57,.66,.64)),"Deck":("Deck",(.60,.68,.66)),
           "Tare":("Tare",(.54,.72,.69)),"Rubber":("Rubber",(.57,.66,.65)),
           "Fabric":("Fabric",(.64,.71,.68)),"Asphalt":("Asphalt",(1,1,1)),"RoadMarking":("RoadMarking",(1,1,1)),
           "Fish":("Fish",(1,1,1)),"Ice":("Ice",(1,1,1))}
    materials={}
    def linear(c):return c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4
    for role,(stem,tint) in specs.items():
        texture=(ROOT/("Assets/Resources/Textures/CityRoad"+("Asphalt" if role=="Asphalt" else "Marking")+"Albedo.png") if role in ("Asphalt","RoadMarking")
                 else ROOT/("Assets/Resources/City/Port/Textures/Port"+stem+"Albedo.png"))
        if not texture.is_file():continue
        mat=bpy.data.materials.new("PortSurface_"+role);mat.use_nodes=True
        nodes=mat.node_tree.nodes;links=mat.node_tree.links;shader=nodes.get("Principled BSDF")
        tex=nodes.new("ShaderNodeTexImage");tex.image=bpy.data.images.load(str(texture),check_existing=True);tex.image.pack()
        tex.extension="REPEAT";tex.interpolation="Linear"
        multiply=nodes.new("ShaderNodeMixRGB");multiply.blend_type="MULTIPLY";multiply.inputs[0].default_value=1
        multiply.inputs[2].default_value=tuple(linear(c) for c in tint)+(1,)
        links.new(tex.outputs["Color"],multiply.inputs[1]);links.new(multiply.outputs[0],shader.inputs["Base Color"])
        shader.inputs["Roughness"].default_value=.87;materials[role]=mat
    vessel_material=bpy.data.materials.new("Trawler formed steel");vessel_material.use_nodes=True
    nodes=vessel_material.node_tree.nodes; links=vessel_material.node_tree.links
    shader=nodes.get("Principled BSDF")
    for filename in ("TrawlerAlbedo","TrawlerResponse"):
        tex=nodes.new("ShaderNodeTexImage")
        tex.image=bpy.data.images.load(str(ROOT/("Assets/Resources/City/Port/"+filename+".png")),check_existing=True)
        tex.extension="EXTEND"
        if filename=="TrawlerAlbedo":
            links.new(tex.outputs["Color"],shader.inputs["Base Color"])
        else:
            tex.image.colorspace_settings.name="Non-Color"
            channels=nodes.new("ShaderNodeSeparateColor");links.new(tex.outputs["Color"],channels.inputs[0])
            rough=nodes.new("ShaderNodeMath");rough.operation="MULTIPLY_ADD"
            rough.inputs[1].default_value=-.32;rough.inputs[2].default_value=1
            links.new(channels.outputs["Red"],rough.inputs[0]);links.new(rough.outputs[0],shader.inputs["Roughness"])
            bump=nodes.new("ShaderNodeBump");bump.inputs["Distance"].default_value=.0015
            links.new(channels.outputs["Green"],bump.inputs["Height"]);links.new(bump.outputs[0],shader.inputs["Normal"])
        tex.image.pack()
    for root in roots:
        for part in root.children_recursive:
            if part.type!="MESH" or "__" not in part.name:continue
            if root.name=="Trawler" and part.name.endswith(("__ShellPlates","__Deck","__HatchPaint","__CabinPaint")):
                part.data.materials[0]=vessel_material
                continue
            role=part.name.rsplit("__",1)[1].split(".")[0]
            if role in materials:part.data.materials[0]=materials[role]


def preview(roots,path):
    indexed={r.name:r for r in roots}
    indexed["Trawler"].location=source((0,0,4.3))
    indexed["Trawler"].rotation_euler.z=math.pi/2
    indexed["CraneBase"].location=source((-5,1.5,-2))
    indexed["CraneBoom"].location=source((-5,7.4,-2))
    indexed["CraneBoom"].rotation_euler.x=.30
    indexed["Hook"].location=source((-5,6,5.6))
    indexed["Cargo"].location=source((-5,3.5,5.6))
    indexed["Trolley"].location=source((5,1.5,-3.3))
    indexed["RopeSegment"].hide_render=True
    for part in indexed["Trawler"].children:
        if part.name in ("HatchA","HatchB"):part.rotation_euler.y=math.radians(95)
    scene=bpy.context.scene
    scene.render.engine="CYCLES";scene.cycles.samples=24
    scene.world.color=(.3,.33,.34)
    target=Vector(source((12,1.3,-7)))
    camdata=bpy.data.cameras.new("PortReviewCamera");cam=bpy.data.objects.new(camdata.name,camdata);bpy.context.collection.objects.link(cam)
    cam.location=source((75,60,65));cam.rotation_euler=(target-cam.location).to_track_quat("-Z","Y").to_euler()
    camdata.type="ORTHO";camdata.ortho_scale=130;scene.camera=cam
    data=bpy.data.lights.new("PortReviewSoftbox","AREA");data.energy=15000;data.size=35
    light=bpy.data.objects.new(data.name,data);bpy.context.collection.objects.link(light);light.location=source((4,35,10))
    light.rotation_euler=(target-light.location).to_track_quat("-Z","Y").to_euler()
    scene.render.resolution_x=1500;scene.render.resolution_y=1100;scene.render.resolution_percentage=100
    scene.render.filepath=str(path);bpy.ops.render.render(write_still=True)


def main():
    p=argparse.ArgumentParser();p.add_argument("--no-preview",action="store_true");p.add_argument("--validate-only",action="store_true")
    p.add_argument("--model-dir",type=Path,default=ROOT/"Assets/Resources/City/Port")
    p.add_argument("--source-dir",type=Path,default=ROOT/"ArtSource/City/Port")
    p.add_argument("--only-part",action="append",choices=("Dock","Trawler","CraneBase","CraneBoom","Hook","Cargo","Trolley","RopeSegment","AccessRoad"))
    args=p.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    base.reset();mat=base.material("PortVertexPaint")
    roots=build(mat);validate_holds(roots);validate_mooring_feet(roots);validate_landing(roots);validate_surfaces(roots);validate_controls_and_light(roots);validate_warehouse_interior(roots);entries=[describe(r) for r in roots]
    manifest={"design_id":"city_working_fishing_port_v1","generator":Path(__file__).name,
              "coordinate_system":"Unity +Y up / +Z bow; fixed metres; waterline origin",
              "parts":entries,"cargo_attachment_height":1.7,"crane_boom_length":8,"crane_pivot_height":5.9,
              "semantic_uv_tiles_metres":SURFACE_TILES,"geometry_signature_includes":["vertices","faces","colors","uv0","transforms"],
              "asphalt_uv_world_origin_xz":list(ASPHALT_WORLD_ORIGIN),"asphalt_texture":"Textures/CityRoadAsphaltAlbedo",
              "access_layout_sha256":hashlib.sha256(ACCESS_LAYOUT_PATH.read_bytes()).hexdigest(),
              "hatch_centres":[[0,1.6,-4],[0,1.6,4]],"hatch_clear_aperture":[4.4,1.8]}
    wear_path = args.model_dir / "PortYardWear.png"
    wear_png = yard_wear_png()
    if args.validate_only:
        saved=json.loads((args.model_dir/"CityPort3D.json").read_text(encoding="utf-8"))
        if saved!=manifest:raise RuntimeError("Port authored contract differs from committed manifest")
        if wear_path.read_bytes()!=wear_png:raise RuntimeError("Port yard wear differs from committed mask")
    else:
        args.model_dir.mkdir(parents=True,exist_ok=True);args.source_dir.mkdir(parents=True,exist_ok=True)
        for r in roots:
            if args.only_part is None or r.name in args.only_part:base.export(r,args.model_dir/(r.name+".fbx"))
        (args.model_dir/"CityPort3D.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
        wear_path.write_bytes(wear_png)
        # Generated byte images save their pixel channels verbatim; use visual
        # swatches here, while mesh color_srgb converts the vertex paint once.
        if args.only_part is None:
            palette=bpy.data.images.new("PortPalette",width=len(PALETTE),height=1,alpha=True)
            palette.pixels=[v for c in PALETTE for v in c]
            palette.filepath_raw=str(args.model_dir/"PortPalette.png");palette.file_format="PNG";palette.save()
        source_surface_materials(roots)
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(args.source_dir/"CityPort3D.blend"),check_existing=False)
        if not args.no_preview:preview(roots,args.source_dir/"CityPort3D.png")
    base.reset();rebuilt=build(mat);validate_holds(rebuilt);validate_mooring_feet(rebuilt);validate_landing(rebuilt);validate_surfaces(rebuilt);validate_controls_and_light(rebuilt);validate_warehouse_interior(rebuilt);repeated=[describe(r) for r in rebuilt]
    if entries!=repeated:raise RuntimeError("Port deterministic rebuild mismatch")
    print("CITY PORT ART CONTRACT OK: fixed metre parts, real holds, semantic UVs, yard wear, moving controls, warehouse fittings/clearances/lamps, forward searchlight and deterministic geometry")
    print(json.dumps([{k:v for k,v in e.items() if k in ("name","triangles","bounds_min","bounds_max")} for e in entries]))


if __name__=="__main__":main()
