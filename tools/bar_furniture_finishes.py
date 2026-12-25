"""Room-space wear for the fitted timber, upholstery and metalwork in the pub."""
import math
from functools import lru_cache

import numpy as np
import surface_masks
import world_contact_finishes as finishes


@lru_cache(maxsize=2)
def _timber_map(name):
    # Filter for the colour/response footprints (~88/44 texels per metre).
    # Subtract broad stains across the grain, then average along the fibres.
    from PIL import Image
    size = (144, 240) if name == surface_masks.WOOD else (72, 120)
    with Image.open(surface_masks.verified(name)) as source:
        field = np.asarray(source.convert("L").resize(size, Image.Resampling.BOX), dtype=float)
    field = field - sum(np.roll(field, k, axis=1) for k in range(-5, 6)) / 11
    reach = 10 if name == surface_masks.WOOD else 3
    field = sum(np.roll(field, k, axis=0) for k in range(-reach, reach + 1))
    return np.clip((field - field.mean()) / max(field.std(), 1.), -2.5, 2.5)


def _timber(name, along, across):
    return _sample(_timber_map(name), along / 2.8, across / 1.7)


def _sample(field, row, column):
    rows, cols = field.shape
    y = (row % 1.) * rows
    x = (column % 1.) * cols
    i, j = x.astype(int), y.astype(int)
    dx, dy = x - i, y - j
    return sum(field[(j + v) % rows, (i + u) % cols] * wx * wy
               for u, wx in enumerate((1 - dx, dx)) for v, wy in enumerate((1 - dy, dy)))


@lru_cache(maxsize=4)
def _finish_map(name):
    # Colour charts carry ~88 texels/m, physical charts ~44. Remove the
    # photograph's overall tone so the original leather and brass stay distinct.
    size = {surface_masks.LEATHER: 112, surface_masks.HIDE_ROUGHNESS: 56,
            surface_masks.OXIDE: 32, surface_masks.SCRATCHES: 64}[name]
    field = surface_masks.grey(name, (size, size))
    return np.clip(surface_masks.normalized(field), -2.4, 2.4)


def floor_fields(x, z, original):
    """Registered to the five 340 mm pedestal feet and the carpet edge at z=.655."""
    height, rough, cavity, pigment = original
    board = np.floor(x / .1875)
    fibre = _timber(surface_masks.WOOD, z + board * .71, x)
    cut = _timber(surface_masks.LACQUER, z + board * .71, x)
    # The bases stay fixed, shoes sweep arcs around them. Break arcs at clean spots.
    nearest = np.clip(np.rint((x + 1.65) / .90), 0, 4)
    dx = x + 1.65 - nearest * .90
    radius = np.hypot(dx, z - .91)
    dust = np.exp(-((radius - .174) / .024)**2)
    scrape = np.exp(-((radius - .216 - .014 * np.sin(39*x)) / .016)**2)
    scrape *= np.clip(.55 + .30 * cut + .35 * np.cos(23*x + 14*z), 0, 1)
    lane = np.exp(-((z - .91) / .38)**2) * np.exp(-((x - .18) / 2.65)**4)
    service = np.exp(-((z - 2.67) / .38)**2) * np.exp(-((x - 1.45) / 2.68)**4)
    wear = np.clip((lane + service) * (.86 + .16 * cut), 0, 1)
    stain = np.zeros_like(x)
    for cx, cz, width in ((-.46, 1.08, .11), (1.34, .85, .09), (3.48, 2.58, .16)):
        d = np.hypot(x - cx, (z - cz) * 1.28) / width + .09 * cut
        stain += .21 * np.clip((1.3 - d) * 3, 0, 1) + .15 * np.exp(-((d - 1) / .14)**2)
    smooth, _ = finishes.response(finishes.WOOD, wear, scrape)
    return (height + .00035 * cut * (1 - .6 * wear) - .00065 * scrape,
            np.clip(rough - .5 * smooth + .06 * dust - .26 * stain, .35, .98),
            cavity - .09 * dust,
            pigment * (1 + .095 * fibre + .13 * wear + .38 * scrape - .36 * dust - stain))


def applies(name):
    return name.startswith(("Counter ", "Bar Counter", "Bar Stool ", "Bar Drink Service Stool",
        "Beer Tap ", "Tap ", "Backbar Shelf", "Backbar Shelves", "Backbar Mirror Frames",
        "Booth ", "Snug Backing ", "Social Pub Table "))


def fields(u, v, chart, original):
    name, sheet = chart["mesh"], chart["sheet"]
    axes = chart["physical_axes"]
    lo = chart["origin_m"]
    w,h = chart["extent_m"]
    U,V = (u-lo[0])/max(w,.0001),(v-lo[1])/max(h,.0001)
    top = axes == [0,1]
    height,rough,cavity,pigment = original
    grain = np.sin(v*165+2*np.sin(u*5)+np.sin(v*29+u*2))
    if sheet in ("PolishedWood","DarkWood"):
        # The return is a separate board, with its grain running towards the aisle.
        along,across=(v,u) if name=="Counter Return Top" or (axes!=[0,1] and axes[1]==2 and "Panels" in name) else (u,v)
        grain=np.sin(150*across+3*np.sin(along*1.8+across*9)+.8*np.sin(along*8+across*17))
        grain+=.45*np.sin(across*312+1.7*np.sin(along*3+across*14))
        polish=np.zeros_like(u)
        edge=np.minimum.reduce([U*w,(1-U)*w,V*h,(1-V)*h])
        lip=np.exp(-np.square(edge/.014))
        colour_grain = grain
        if name in ("Counter Top","Counter Return Top") and top:
            # Slightly curving fibres continue around the turn in local board axes.
            across = across + .009 * np.sin(3.2 * along + 8 * across) + .004 * np.sin(9 * along - 15 * across)
            colour_grain = .32 * grain + .95 * _timber(surface_masks.WOOD, along, across)
            elbow=np.exp(-((v-1.36)/.105)**2)*(.55+.45*np.cos((u+.75)*math.tau/.90))
            wipe=np.exp(-((u+.18)/.68)**2-((v-2.16)/.21)**2)
            polish=np.maximum(elbow,wipe) if name=="Counter Top" else .4*lip
            grain = .38 * grain + 1.35 * _timber(surface_masks.LACQUER, along, across) * (1. - .65 * polish)
        elif "Stool" in name and top:
            polish=np.exp(-((U-.53)/.39)**2-((V-.52)/.39)**2)
        elif "Table" in name and top:
            polish=np.exp(-((V-.53)/.35)**2-((U-.5)/.42)**2)
            if chart["key"][2] > 0 and "Leg" not in name:
                if name.startswith("Booth"):
                    # Opposed seats face the long edges. Keep the aisle end quiet.
                    near = np.exp(-((V*h-.055)/.070)**2)
                    far = np.exp(-(((1-V)*h-.055)/.070)**2)
                    arms = near*(.78*np.exp(-((U-.28)/.17)**2)+np.exp(-((U-.70)/.20)**2))
                    arms += far*(np.exp(-((U-.35)/.22)**2)+.81*np.exp(-((U-.77)/.14)**2))
                else:
                    radius = np.hypot((U-.5)*w, (V-.5)*h)
                    arms = np.exp(-((radius-.276)/.046)**2)*(.51+.44*np.cos(6*U-3*V)**2)
                touch = finishes.hand_rub(U,V,arms,34)
                polish = np.maximum(polish, touch)
                pigment *= 1 + .087*touch
                height -= .00018*touch
        elif name=="Backbar Shelves" and top:
            polish=np.exp(-((v-3.391)/.074)**2)
        pigment=pigment*(.92+.107*colour_grain+.14*polish+.09*lip)
        chip = np.clip(lip * (.55 + .45*np.sin(along*19)) - .54, 0., 1.)
        smooth, _ = finishes.response(finishes.WOOD, polish + .16*lip, chip)
        rough = np.clip(1. - smooth + .025*grain, .20, .96)
        height+=.00034*grain
    elif sheet=="WornLeather":
        # Work in the physical width of each upholstered panel. Narrow side charts
        # carry the edging, while seating faces gain broader abrasion from the body.
        seat="Cushion" in name
        face=(top and seat) or (axes==[0,2] and not seat)
        rub=np.exp(-((U-.51)/.40)**2-((V-.56)/.34)**2) if face else 0.
        dx=np.minimum(U,1-U)*w
        dy=np.minimum(V,1-V)*h
        edge=np.minimum(dx,dy)
        stitch=np.exp(-((edge-.024)/.004)**2)*(.46+.54*np.cos((u+v)*223))
        folds=np.sin(53*u+34*v+2*np.sin(v*19))*np.exp(-edge/.08)
        # Offset the separate hides, not their adjoining projection charts.
        offset = (.31 if "2 " in name else 0.) + (.47 if "Far" in name else 0.)
        y, x = v / 1.32 + offset, u / 1.32 - offset
        grain = _sample(_finish_map(surface_masks.LEATHER), y, x)
        pores = _sample(_finish_map(surface_masks.HIDE_ROUGHNESS), y, x) * (1. - .60 * rub)
        pigment=pigment*(1.04+.31*rub+.24*np.exp(-edge/.019)+.31*stitch+.052*folds+.14*grain)
        # Preserve panel seams. The centre of the seat is burnished flatter
        # than the back and sides, including the grain in the pigment sheet.
        import mineral_wear
        micro = mineral_wear.chart("BarWornLeather", u, v, .9, chart["texels_per_metre"])
        keep = (1 - .72*rub) * np.clip((edge-.029)/.018, 0, 1)
        pigment *= (1 + micro*keep) / (1 + micro)
        pores += micro * keep * 1.7
        height+=.00040*folds+.00046*pores-.00027*stitch
        rough=np.clip(rough-.17*rub-.065*np.exp(-edge/.018)+.082*pores,.58,.995)
    elif sheet in ("PaintedMetal","AgedBrass","Ceramic"):
        if "Foot Rail" in name:
            along = v if name.startswith("Counter Return") and top else u
            boot=.5+.5*np.cos((along+.73)*math.tau/.90)
            polish=.20+.74*boot**2
        elif "Tap Handle" in name:
            polish=np.exp(-((v-.21)/.075)**2) if 2 in axes else .65
            if 2 in axes:
                touch = finishes.hand_rub(U, V, polish, 77)
                pigment *= 1 + .095*touch
                rough -= .083*touch
        elif "Shelf Brackets" in name or "Drip Pan" in name:
            polish=.12
        elif "Tap" in name:
            polish=.65 if "Grate" in name else .37
        else:
            polish=.35+.18*np.sin(6*u+4*v)
        patina=(.5+.5*np.sin(16*u+1.8*np.sin(11*v))*np.sin(v*23+u*4))*(1-polish)
        brush=np.sin(v*180+np.sin(u*7))*.5+.5*np.sin(133*v+8*u)
        pigment=pigment*(.93+.19*polish-.23*patina+.022*brush)
        if sheet == "Ceramic":
            rough = np.clip(rough-.16*polish+.08*patina,.25,.96)
        else:
            finish = finishes.BARE_METAL if sheet == "AgedBrass" else finishes.PAINTED_STEEL
            # Oxidation stays in the dull areas. Repeated contact leaves fine
            # parallel marks on the stems, foot rail, steel tray and stool legs.
            pits = _sample(_finish_map(surface_masks.OXIDE), v / .76, u / .76) * (1. - polish)
            scuff = _sample(_finish_map(surface_masks.SCRATCHES), v / .76, u / .76) * polish
            pigment *= 1. - .17 * pits + .16 * scuff
            height -= .00033 * pits + .00016 * scuff
            smooth, _ = finishes.response(finish, polish)
            rough = np.clip(1.-smooth+.09*patina+.14*pits-.11*scuff,.20,.94)
            if sheet == "AgedBrass":
                import mineral_wear
                cuts = mineral_wear.chart("BarCounterBrass", u, v, .42, chart["texels_per_metre"])
                rough = np.clip(rough - .63*cuts*(.28+.72*polish), .20, .94)
        cavity=np.clip(cavity-.045*patina,.84,1)
        height+=.00009*brush
    return height,rough,cavity,pigment
