"""Offline weathering for the four shared district shells, in building UV0."""
import json
from functools import lru_cache
from pathlib import Path

import numpy as np
import surface_masks as masks
from PIL import Image

MODELS = Path(__file__).resolve().parents[1] / "Assets/City/Models/CityBuildings3D.json"
SIDES = ("Front", "Rear", "Left", "Right")
GUTTER = .004  # build-city-buildings-3d-model.py, side_atlas_uv0_values


def applies(row):
    return row["family"].startswith("Building") and row["layout"] in ("building_side_atlas", "full_face")


@lru_cache(maxsize=1)
def _owners():
    return json.loads(MODELS.read_text(encoding="utf8"))["prototypes"]


def _runs(mask):
    edges = np.flatnonzero(np.diff(np.r_[False, mask, False]))
    return edges.reshape(-1, 2)


def _runoff(district, side, x, y, width, height, streak):
    # A shared stain can start only where every owner has an opening. Project
    # each prototype separately: floors differ in number and vertical phase.
    common = np.ones(streak.shape, bool)
    for owner in _owners():
        if owner["district"] != district:
            continue
        panes = np.zeros_like(common)
        for slot in owner["window_slots"]:
            if slot["side"] != side:
                continue
            a, b, z = slot["center_source"]
            axis = {"Front": a, "Rear": -a, "Left": b, "Right": -b}[side]
            span = owner["frontage_width_m" if side in ("Front", "Rear") else "depth_m"]
            w, h = slot["size_m"]
            columns = np.flatnonzero(abs((x[0]-.5)*span-axis) < w*.5)
            rows = np.flatnonzero(abs(y[:, 0]*owner["height_m"]-z) < h*.5)
            panes[np.ix_(rows, columns)] = True
        common &= panes
    water = np.zeros_like(streak)
    for low, high in _runs(common.any(axis=1)):
        for left, right in _runs(common[low:high].any(axis=0)):
            if right-left < 2:
                continue
            half = (x[0, right-1] - x[0, left]) * width * .5
            dx = (x - x[0, left])*width - half
            drop = (y[(low+high)//2, 0]-y)*height
            # Water spills from the sill ends with a softer wash between.
            ends = np.exp(-((abs(dx)-half)/.087)**2)
            apron = np.exp(-(dx/(half+.10))**4)
            length = .65 + .22 * np.cos(35*x)
            trail = np.clip(drop/.07, 0, 1) * np.exp(-np.maximum(drop, 0)/length)
            water = np.maximum(water, (.86*ends + .52*apron)*trail)
    return np.clip(water * (1.1 + .36*streak), 0, 1)


@lru_cache(maxsize=5)
def _mask(name):
    return Image.fromarray(masks.grey(name, (1024, 1024)).astype(np.float32))


def _read(name, x, y):
    # A wall column is much coarser across than vertically. Filter both
    # directions to their respective footprints before periodic interpolation.
    def axis(t):
        size = min(1024, round(1 / float(np.max(abs(np.diff(t.ravel()))))))
        s = t*size - .5
        i = np.floor(s).astype(int)
        return size, i % size, (i+1) % size, (s-i).astype(np.float32)

    w, i, k, a = axis(x)
    h, j, l, b = axis(-y)
    field = masks.normalized(np.asarray(_mask(name).resize((w, h), Image.Resampling.BOX)))
    top = field[j, i]*(1-a) + field[j, k]*a
    bottom = field[l, i]*(1-a) + field[l, k]*a
    return np.clip(top*(1-b) + bottom*b, -2.6, 2.6)


def _sheet(row, index):
    district = row["source"].split("/")[-2]
    material = row["material_family"]
    plinth = row["layout"] == "full_face"
    w, d, height = row["reference_dimensions_m"]
    width = w if index < 2 else d
    size = row["size"]
    cols = size if plinth else size//4
    u = (np.arange(cols, dtype=np.float32)[None, :]+.5)/cols
    v = (np.arange(size, dtype=np.float32)[:, None]+.5)/size
    if not plinth:
        u = np.clip((u-4*GUTTER)/(1-8*GUTTER), 0, 1)
        v = np.clip((v-GUTTER)/(1-2*GUTTER), 0, 1)
    seed = ("OldTown", "Residential", "Industrial", "Nightlife").index(district)*.37 + index*.23
    x, y = u*width, v*height
    # Stretch only the film left by flowing water, not the fractured render.
    streak = _read(masks.SMEARS, x/5.8+seed, y/17.3-seed)
    stain = _read(masks.CONCRETE, x/5.1-seed, y/4.7+seed)
    grain = _read(masks.CONCRETE_ROUGH, x/3.3+seed, y/3.9-seed)
    fade = _read(masks.PLASTER, u*.86+seed, v*.92-seed)
    if plinth:
        # Capillary rise follows the soil. Keep the top edge dry and break
        # the tide line at porous spots. No fake cast shadows in the colour.
        limit = .235 + .045*stain + .036*grain + .051*fade
        damp = np.clip((limit-y)/.15+.45, 0, 1)
        salts = np.exp(-((limit+.024-y)/.026)**2) * np.clip(.5-.44*grain, 0, 1)
        tone = 1 + .094*stain + .076*grain + .33*salts - .55*damp
        loss = np.clip(-grain-1.08, 0, 1)*(.38+.33*damp)
    else:
        runoff = _runoff(district, SIDES[index], u, v, width, height, streak)
        splash = np.clip((1.31+.14*grain+.21*fade-y)/.73, 0, 1)
        drips = np.clip(-streak-.44, 0, 1) * np.clip(.55+.33*fade, 0, 1)
        damp = np.clip(.64*splash + .76*runoff + .32*drips, 0, 1)
        tone = 1 + .10*fade + .073*stain + .043*streak + .095*v - .69*damp
        if material == "Plaster":
            # Vary phase across the side and keep only isolated flaking in
            # vulnerable patches, so a full wall cannot show a grid of chips.
            a = x/3.55 + seed + .093*np.sin(1.12*x + seed)
            b = y/3.55 - seed + .11*np.sin(.92*y - seed)
            pits = _read(masks.PLASTER_DEPTH, a, b)
            loss = np.clip((-pits-1.04)*2.3, 0, 1) * np.clip(.20-.58*fade+.48*splash-.27*stain, 0, 1)
            tone += .11*_read(masks.PLASTER, a, b) + .20*loss*(1-loss)
        elif material == "PaintedMetal":
            loss = np.clip(-_read(masks.OXIDE, x/3.2, y/6.3)-.83, 0, 1)*(.28+.75*damp)
        else:
            loss = np.clip(-grain-1.24, 0, 1)*(.23+.5*damp)
    # Film smooths the surface. The mineral exposed below a flake stays matte.
    colour = np.clip(tone-.42*loss, .21, 1.61)[..., None] * np.array([1., 1., 1.], np.float32)
    colour[..., 0] *= 1-.068*damp
    colour[..., 2] *= 1-.094*damp
    if material == "PaintedMetal":
        colour[..., 1] *= 1-.28*loss
        colour[..., 2] *= 1-.41*loss
    return colour, damp, loss, width, height


def apply(row, data, *, physical):
    # Build both channels from the same full-resolution coverage. Filter before
    # taking metric slopes. Compute separately so a corner never reads its neighbour.
    for index, dest in enumerate(np.hsplit(data, 1 if row["layout"] == "full_face" else 4)):
        colour, damp, loss, width, height = _sheet(row, index)
        if not physical:
            dest *= colour
            continue

        output = dest.shape[1], dest.shape[0]
        wet = np.asarray(Image.fromarray(damp).resize(output, Image.Resampling.BOX))
        chipped = np.asarray(Image.fromarray(loss).resize(output, Image.Resampling.BOX))
        depth = -.0028 * chipped if row["material_family"] == "Plaster" else -.00085 * chipped
        dy, dx = np.gradient(depth, height/dest.shape[0], width/dest.shape[1])
        dest[..., 0] += .5*dx
        dest[..., 1] += .5*dy
        dest[..., 2] += .10*chipped - .23*wet
        dest[..., 3] -= .15*chipped
        np.clip(dest, 0, 1, out=dest)
