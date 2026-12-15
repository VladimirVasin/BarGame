#!/usr/bin/env python3
"""Modular river fronts. X along the bank, Y to water, Z up, in metres."""
import argparse
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Assets/Resources/City"
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
import interior_kit as kit
from bar_parts import signed_volume
from river_bridge_mesh import Part
from world_contact_finishes import PAINTED_STEEL, BARE_METAL, response

# Cells in the two existing bridge atlases. The cut joints keep the stone finish.
STONE, GREY, RUNOFF, WASH, CAP, TREAD, BED, REPAIR = range(8)
PAINT, FLANGE, SPLICE, GRIP, GRANITE, DAMP, CONCRETE, IRON = range(8)


class Module(Part):
    def append(self, shape, finish, top=None):
        assert signed_volume(shape) > 1e-10, self.name
        super().append(shape, finish, top)

    def atlas_uv(self, cell, s, t, point, axis):
        if self.name.startswith('Stone') and cell in (GREY, STONE, REPAIR, BED):
            # Different crops preserve the large blocks without stamping one patch.
            s = .73*s + .26*((self.solids*7) % 17)/16
            t = .78*t + .21*((self.solids*3) % 11)/10
        return super().atlas_uv(cell, s, t, point, axis)

    def bar(self, a, b, width, depth, finish):
        a, b = Vector(a), Vector(b)
        d = (b-a).normalized()
        up = Vector((-d.z, 0, d.x))
        v, f = kit.joint_box((0,0,0), ((b-a).length,depth,width), min(.007,width*.19))
        self.append(([tuple((a+b)/2 + d*x + Vector((0,y,0)) + up*z) for x,y,z in v], f), finish)

    def slab(self, x, z, width, height, depth, finish, floor=False):
        # Only the front rim is exposed. Do not spend three extra rings per
        # concealed mortar face. The buried back overlaps the structural lining.
        a, b = width*.5, height*.5
        r = min(.014, depth*.30, .10*b)
        v = []
        for y, inset in ((0,0),(depth-r,0),(depth,r)):
            for dx,dz in ((-1,-1),(-1,1),(1,1),(1,-1)):
                u, w = x+dx*(a-inset), z+dz*(b-inset)
                v.append((u,-w,y) if floor else (u,y,w))
        f = [(3,2,1,0),(8,9,10,11)]
        for k in (0,4):
            for i in range(4):
                l, h = k+i, k+(i+1)%4
                f.append((l,h,h+4,l+4))
        self.append((v,f),finish)


def wall(style):
    p = Module('Stone'+style)
    for row in range(4):
        cuts = [-2.4]
        width = (1.6,1.2,.96,1.2)[('Works','Town','Garden','Sea').index(style)]
        u = width*(.53 if row%2 else 1)
        while u < 4.8-.28:
            cuts.append(u-2.4)
            u += width
        cuts.append(2.4)
        for j,(a,b) in enumerate(zip(cuts,cuts[1:])):
            face = (GREY,STONE,GREY,REPAIR,STONE,BED)[(row*3+j)%6]
            if style == 'Garden' and row<2: face = WASH if j%3 else BED
            if style == 'Works' and row == 1: face = BED if j==1 else GREY
            if row == 2 and j == 1: face = RUNOFF
            if not row: face = WASH
            p.slab((a+b)/2,(row+.5)*.55,b-a-.012,.539,.056+.004*((j+row)%3),face)
    return p


def path(style):
    p = Module('StonePaving'+style)
    rows = {'Town':4,'Garden':3,'Works':2,'Setts':7}[style]
    count = {'Town':3,'Garden':4,'Works':3,'Setts':9}[style]
    pitch = 4.8/count
    for row in range(rows):
        cuts = [-2.4]+[-2.4+pitch*(i-(.5 if row%2 else 0)) for i in range(1,count+(row%2))]+[2.4]
        for i,(a,b) in enumerate(zip(cuts,cuts[1:])):
            face = [GREY,STONE,GREY,BED,STONE,REPAIR,GREY][(i+3*row)%7]
            if style=='Garden' and row==0 and i%3==0: face=WASH
            p.slab((a+b)/2,(row+.5)*3/rows,b-a-.009,3/rows-.009,.045,face,True)
    return p


def railing(style):
    p = Module('Iron'+style)
    # Equal grip height and foot locations across all families.
    p.box((0,0,.986), (2.8,.088,.058), FLANGE)
    p.box((0,0,1.0675), (2.8,.14,.105), PAINT,.014,top=GRIP)
    if style=='Mill':
        p.box((0,0,.355),(2.8,.079,.09),FLANGE)
        for sign in (-1,1):
            p.bar((sign*1.30,0,.934),(sign*.052,0,.39),.056,.068,PAINT)
        p.box((0,0,.43),(.21,.106,.22),SPLICE)
        for x in (-.065,.065):
            p.box((x,0,.423),(.037,.133,.037),IRON)
    elif style=='Cast':
        p.box((0,0,.235),(2.8,.067,.061),FLANGE)
        for i in (-5,-4,-3,-2,2,3,4,5):
            p.box((i*.246,0,.6),(.032,.042,.73),PAINT)
        for sign in (-1,1):
            for z in (.245,.948):
                p.bar((0,0,z),(.462*sign,0,.59),.036,.049,FLANGE)
        p.box((0,0,.599),(.043,.076,.73),PAINT)
        p.box((0,0,.59),(.11,.104,.11),SPLICE)
    else:
        p.box((0,0,.507),(2.8,.066,.058),PAINT)
        for s in (-1,1):
            p.bar((s*1.32,0,.54),(s*.93,0,.96),.04,.049,FLANGE)
    return p


def furniture():
    p=Module('ConcreteCut')
    for i in range(3):
        p.slab((i-1)*1.65,.745,1.639,1.49,.069,CONCRETE if i!=1 else DAMP)
    yield p
    p=Module('IronRoot')
    p.box((0,0,.014),(.936,.936,.044),DAMP,.009)
    for i in range(4):
        for side in (-1,1):
            d = (.46-.04*i)*side
            p.box((0,d,.044),(.943,.026,.036),FLANGE,.005)
            p.box((d,0,.044),(.026,.636,.036),PAINT,.005)
    yield p
    p=Module('StoneNewel')
    for z,h,w,cell in ((.115,.23,.322,BED),(.542,.636,.257,GREY),(.891,.066,.319,CAP)):
        p.box((0,0,z),(w,w,h),cell,.019)
    yield p
    p=Module('IronShoe')
    p.box((0,0,.21),(.221,.198,.42),SPLICE)
    p.box((0,0,.424),(.246,.224,.072),FLANGE)
    for x in (-.068,.068):
        for z in (.063,.352):
            p.box((x,0,z),(.041,.236,.041),IRON)
    yield p
    p=Module('IronPier')
    p.box((0,0,.49),(.139,.14,.98),PAINT,.012)
    p.box((0,0,.905),(.18,.173,.067),FLANGE)
    yield p
    p=Module('IronDuct')
    p.box((0,0,0),(4.8,.124,.152),FLANGE)
    for x in (-2.32,0,2.32):
        p.box((x,0,0),(.089,.164,.213),SPLICE)
        p.box((x,.088,0),(.028,.037,.052),IRON)
    yield p
    p=Module('IronGrille')
    p.box((0,0,0),(.58,.06,.40),FLANGE)
    for i in range(-3,4):
        p.box((i*.073,.044,0),(.031,.06,.385),IRON,.005)
    for z in (-.20,.20):
        p.box((0,.029,z),(.634,.11,.05),SPLICE)
    yield p
    p=Module('IronHatch')
    p.box((0,0,0),(.76,.56,.039),FLANGE)
    for j in (-1,1):
        for i in range(-3,4):
            p.box((i*.088,j*.114,.021),(.036,.185,.012),IRON,.003)
    yield p
    for style in ('West','East'):
        p=Module('IronLamp'+style)
        if style=='West':
            p.box((0,0,0),(.75,.66,.087),FLANGE,.016)
            for x in (-.32,.32):
                p.bar((x,0,-.047),(0,0,-.49),.055,.074,PAINT)
            p.box((0,0,-.48),(.217,.217,.083),SPLICE)
        else:
            for k,w in enumerate((.62,.486,.356,.22,.112)):
                p.box((0,0,k*.058),(w,w,.068),FLANGE,.012)
            p.box((0,0,.298),(.073,.073,.15),GRIP)
            for z,w in ((-.40,.25),(-.48,.214),(-.66,.186)):
                p.box((0,0,z),(w,w,.059),IRON)
        yield p
    p=Module('StoneButtress')
    for i in range(4):
        p.box((0,0,.27+i*.55),(.62 if i in (0,3) else .502,.23 if i==0 else .174,.541),
              (WASH,GREY,RUNOFF,CAP)[i],.02)
    yield p
    p=Module('IronCorner')
    for x in (-.18,.18):
        p.box((x,0,0),(.063,.148,1.21),FLANGE)
    p.box((0,0,0),(.373,.078,1.18),SPLICE)
    for z in (-.45,-.23,0,.23,.45):
        p.box((0,0,z),(.072,.115,.073),IRON)
    yield p


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = bpy.data.objects.new("RiverQuays", None)
    bpy.context.collection.objects.link(root)
    parts = [wall(s) for s in ('Works','Town','Garden','Sea')]
    parts += [path(s) for s in ('Works','Town','Garden','Setts')]
    parts += [railing(s) for s in ('Mill','Cast','Park')]
    parts.extend(furniture())
    records = [p.emit(root) for p in parts]
    assert len({p.name for p in parts}) == len(parts)
    assert sum(r['triangles'] for r in records)<20000
    return dict(parts=records, grip_response=[float(x) for x in response(BARE_METAL,.89,.03)],
                frame_response=[float(x) for x in response(PAINTED_STEEL,.12,.04)])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--validate-only',action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    data = build()
    assert build()==data
    manifest = OUT/'RiverQuays.json'
    if args.validate_only:
        assert json.loads(manifest.read_text()) == json.loads(json.dumps(data))
    else:
        bpy.ops.export_scene.fbx(filepath=str(OUT/'RiverQuays.fbx'), object_types={'MESH','EMPTY'},
            axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',mesh_smooth_type='FACE',
            add_leaf_bones=False,bake_anim=False)
        manifest.write_text(json.dumps(data,indent=2)+'\n')
    print('RiverQuays verified: closed solids, bevels, atlas UVs and deterministic assembly.')
