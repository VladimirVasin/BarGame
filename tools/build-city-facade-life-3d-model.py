#!/usr/bin/env python3
"""Metric moving fittings for City facades. Mesh origins are runtime pivots."""
from __future__ import annotations
from collections import defaultdict
from pathlib import Path
import hashlib
import json
import math
import runpy
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT/'Assets/Resources/City'
TOOLS = ROOT/'tools'
sys.dont_write_bytecode = True
sys.path.insert(0, str(TOOLS))
from bar_parts import u_box, u_cylinder, u_rotated_about, u_tapered_cylinder

shop = runpy.run_path(str(TOOLS/'build-city-metal-workshop-3d-model.py'))
parts = defaultdict(list)


def box(name, pos, size, rot=(0, 0, 0), pivot=None):
    solid = u_box(pos, size, min(.011, min(size)*.2))
    parts[name].append(u_rotated_about(solid, rot, pivot or pos) if any(rot) else solid)


def drum(name, pos, diameter, height, rot=(0, 0, 0), taper=1):
    solid = u_tapered_cylinder(pos, (diameter, height/2, diameter), taper, 12)
    parts[name].append(u_rotated_about(solid, rot, pos) if any(rot) else solid)


def windows():
    # Inset into the existing profiled sash, as in ResidentialFrontage.AddWindow.
    # Width .5 m / clear height 1.24, depth .22 compressed at the address.
    box('Kitchen', (-.116, .31, .06), (.25, .33, .116))
    for x in (-.176, -.056):
        box('Kitchen', (x, .31, .129), (.114, .318, .024))
        box('Crockery', (x, .22, .146), (.032, .02, .017))
    box('Kitchen', (0, -.42, .116), (.494, .052, .21))
    for x in (-.2, .2):
        box('Kitchen', (x, -.536, .09), (.043, .186, .046))
    for x in (-.13, -.026):
        drum('Crockery', (x, -.34, .094), .074, .106, taper=1.06)
        drum('Kitchen', (x, -.284, .094), .081, .012)
    for y in (-.388, -.37, -.352):
        drum('Crockery', (.122, y, .133), .141, .02, taper=1.16)
    drum('Kitchen', (.125, .464, .085), .012, .32)
    drum('Crockery', (.125, .288, .085), .153, .072, taper=.31)
    drum('Crockery', (.125, .236, .085), .055, .045, taper=1.2)
    # Outward top-hung transom. Origin at hinge.
    for y in (-.014, -.288):
        box('Transom', (0, y, 0), (.502, .027, .017))
    for x in (-.236, .236):
        box('Transom', (x, -.151, 0), (.029, .248, .017))
    box('Transom', (-.036, -.277, .016), (.092, .018, .016))
    box('Pane', (0, -.15, 0), (.446, .246, .009))
    box('FanStand', (0, -.08, 0), (.032, .19, .043))
    box('FanStand', (0, -.174, 0), (.21, .021, .122))
    for i in range(16):
        box('FanStand', (0, .145, .054), (.058, .011, .038), (0, 0, 22.5*i), (0, 0, 0))
    for i in range(4):
        box('Rotor', (0, .071, 0), (.05, .117, .016), (0, 0, i*90), (0, 0, 0))
    drum('Rotor', (0, 0, 0), .055, .034, (90, 0, 0))


def rooftops():
    for x in (-.49, .49):
        box('Outlet', (x, 0, -.035), (.08, 1., .29))
        box('Outlet', (x, -.329, -.05), (.10, .65, .21))
    box('Outlet', (0, -.626, 0), (1.24, .06, .52))
    for y in (-.45, .45):
        box('Outlet', (0, y, -.034), (.93, .083, .29))
    box('Outlet', (0, 0, -.159), (.95, .84, .054))
    for i in range(20):
        box('Outlet', (0, .424, .062), (.135, .04, .141), (0, 0, i*18), (0, 0, 0))
    for i in range(-3, 4):
        box('Outlet', (.114*i, 0, .12), (.012, .84, .014))
    drum('Outlet', (0, .17, -.34), .33, .31)
    drum('Outlet', (0, .296, -.34), .45, .09)
    drum('Outlet', (0, .56, -.34), .48, .061, taper=.86)
    for x in (-.129, .129):
        box('Outlet', (x, .443, -.34), (.022, .22, .022))
    # Broken front gutter fed by a seam at the edge of the flat roof.
    box('Apron', (0, -.052, 0), (1.96, .10, .22))
    for x in (-.514, .514):
        box('Apron', (x, -.049, .163), (.937, .022, .125))
        box('Apron', (x, -.005, .215), (.94, .115, .019))
        box('Apron', (x, -.076, .107), (.054, .055, .208))
    for i in range(5):
        box('Flashing', (-.86 + i*.43, .023, -.20), (.44, .019, .52), (0, 0, 0))
        box('Flashing', (-.78 + i*.43, .046, -.20), (.043, .051, .51))
    # Faded, unlettered projecting tradesman's board with a raised boot motif.
    box('Bracket', (0, .15, .55), (.07, .079, 1.08))
    box('Bracket', (0, .16, .03), (.14, .42, .069))
    box('Bracket', (0, .28, .312), (.044, .046, .555), (24, 0, 0))
    for z in (.315, .878):
        box('Bracket', (0, .078, z), (.033, .155, .033))
    box('Board', (0, -.216, 0), (.059, .432, .85))
    for y in (-.023, -.403):
        box('Board', (0, y, 0), (.078, .03, .849))
    for x in (-.035, .035):
        box('Badge', (x, -.26, 0), (.019, .11, .38))
        box('Badge', (x, -.173, -.092), (.019, .145, .189))
        box('Badge', (x, -.282, .21), (.019, .067, .086), (18, 0, 0))


def balconies():
    # Soft folded terry edge and contrasting stitched border, origin at held hem.
    for i in range(10):
        x = (i-4.5)*.066
        z = .008 if i % 2 else -.008
        box('Linen', (x, -.404, z), (.073, .8, .022), (0, 12*(-1)**i, 0))
        for y in (-.737, -.772):
            box('Border', (x, y, z), (.073, .013, .027), (0, 12*(-1)**i, 0))
    box('Linen', (0, -.013, 0), (.66, .03, .06))
    drum('Pitcher', (0, -.05, .0), .162, .22, taper=.89)
    drum('Pitcher', (0, .057, .0), .154, .014)
    box('Pitcher', (0, -.005, -.133), (.024, .143, .021))
    for y in (-.071, .052):
        box('Pitcher', (0, y, -.091), (.026, .022, .083))
    box('Pitcher', (0, .012, .112), (.036, .039, .18), (-37, 0, 0))
    drum('Pot', (0, .088, 0), .172, .176, taper=1.36)
    drum('Pot', (0, .164, 0), .25, .035)
    box('Pot', (0, -.019, 0), (.323, .041, .291))
    for z in (-.048, .048):
        box('Pot', (0, -.068, z), (.072, .1, .025))
    drum('Leaves', (0, .177, 0), .192, .023)
    for i in range(11):
        box('Leaves', (.043, .212, 0), (.127, .018, .058),
            (0, 137*i, 20+i%4*12), (0, .18, 0))


def workshop():
    # The approved hall joins the moving chain with the stationary vice.
    # Reuse its exact solids on separate pivots, retaining the fixture bolts.
    old = shop['fittings']()
    for role in ('Hoist', 'Chain'):
        for s in old[role]:
            centre = sum((Vector(p) for p in s[0]), Vector()) / len(s[0])
            if centre.y < 1.50:
                parts['Vice'].append(s)
            elif role == 'Chain' and centre.x < -5.946:
                parts['LoadChain'].append(s)
            elif role == 'Hoist' and centre.y < 2.:
                parts['Hook'].append(s)
            else:
                parts['Block'].append(s)
    parts['Profile'] += old['Stock']
    # Two lifting straps cross directly under the steel and meet the hook.
    for z in (.56, 1.46):
        for x in (-6.172, -6.078):
            start, end = Vector((x, 1.201, z)), Vector((-5.98, 1.755, 1.084))
            direction = end-start
            box('Slings', (start+end)*.5, (.026, direction.length, .017),
                (math.degrees(math.atan2(direction.z, direction.y)), 0,
                 -math.degrees(math.atan2(direction.x, direction.y))))
        box('Slings', (-6.125, 1.202, z), (.106, .01, .022))
    for x in (-.49, .49):
        box('Dolly', (x, .224, 0), (.059, .074, .776))
        for z in (-.238, .238):
            drum('Wheels', (x, .091, z), .178, .073, (90, 0, 0))
            box('Dolly', (x, .152, z), (.055, .14, .042))
    box('Dolly', (0, .27, 0), (1.08, .068, .719))
    for z in (-.228, .228):
        box('Dolly', (.486, .608, z), (.037, .824, .041))
    box('Dolly', (.486, 1.02, 0), (.04, .042, .505))
    for i in range(5):
        box('Crate', (0, .024, (i-2)*.103), (.766, .045, .1))
    for i in range(3):
        for z in (-.256, .256):
            box('Crate', (0, .093+i*.091, z), (.778, .069, .02))
        for x in (-.367, .367):
            box('Crate', (x, .093+i*.091, 0), (.029, .069, .5))
    for x in (-.322, .322):
        for z in (-.226, .226):
            box('Crate', (x, .17, z), (.044, .34, .046))


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = bpy.data.objects.new('FacadeLife', None)
    bpy.context.collection.objects.link(root)
    windows()
    rooftops()
    balconies()
    workshop()
    shop['write_parts'](parts, root)
    meshes = sorted((o.name, tuple(tuple(round(v, 6) for v in vertex.co) for vertex in o.data.vertices),
                     tuple(tuple(p.vertices) for p in o.data.polygons)) for o in root.children)
    data = json.dumps(dict(unit='metre', scope='windows-rail-workshop-vent',
                      mesh_sha256=hashlib.sha256(json.dumps(meshes).encode()).hexdigest(),
                      unity_bounds={name: [[round(f(a), 5) for a in (tuple(zip(*verts))[i] for i in (0, 2, 1))] for f in (min, max)]
                              for name, verts, faces in meshes}), indent=2)+'\n'
    if '--validate-only' in sys.argv:
        assert (ASSETS/'FacadeLife.json').read_text() == data
        return
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=str(ASSETS/'FacadeLife.fbx'), use_selection=True,
                             object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False,
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type='FACE')
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/City/Blender/FacadeLife.blend'), compress=True)
    (ASSETS/'FacadeLife.json').write_text(data)


if __name__ == '__main__':
    main()
