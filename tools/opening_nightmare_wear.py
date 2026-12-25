"""Offline, periodic Material Maker finishes for the opening nightmare only."""
import argparse
from pathlib import Path

import numpy as np

from atlas_kit import PixelCanvas
from procedural_wear import mask, sat, smooth

OUT = Path(__file__).resolve().parents[1] / "Assets/Resources/Home/Nightmare"
# Metres per tile. The FBX uses the two major coordinates of each polygon.
SHEETS = {
    "Iron": (512, 1.6), "Grip": (256, .30), "Enamel": (256, .72),
    "Wood": (512, 1.8), "Upright": (512, 1.8), "Render": (512, 3.2),
    "Rock": (512, 2.4), "Crust": (512, 5.0), "Wax": (256, .28),
    "Felt": (256, .8),
}


def mix(a, b, t):
    return np.asarray(a) + t[..., None] * (np.asarray(b) - a)


def field(x, y, nx, ny, seed):
    # Seamless, fixed lattice. Never rescale by a per-image min or max.
    a = np.random.default_rng(seed).random((ny, nx))
    x, y = x * nx, y * ny
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    u, v = smooth(x-i), smooth(y-j)
    def row(k):
        return (1-u)*a[k % ny, i % nx] + u*a[k % ny, (i+1) % nx]
    return (1-v)*row(j) + v*row(j+1)


def fractures(u, v, size, cells):
    # Broken, warped cell borders. The tile graph alone leaves square grout
    # seams, especially conspicuous on faces and across the shaft walls.
    x = (u + .049*field(u,v,7,6,31) + .013*field(u,v,23,24,34))*cells
    y = (v + .060*field(u,v,5,7,35) + .012*field(u,v,21,26,33))*cells
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    points = np.random.default_rng(83).uniform(.1,.9,(cells,cells,2))
    closest = second = np.full_like(u,10.)
    for a in range(-1,2):
        for b in range(-1,2):
            pos = points[(j+b)%cells,(i+a)%cells]
            distance = np.hypot(i+a+pos[...,0]-x,j+b+pos[...,1]-y)
            second = np.minimum(second,np.maximum(closest,distance))
            closest = np.minimum(closest,distance)
    return smooth(1.75 - (second-closest)*size/(1.45*cells))


def bake(name):
    size, pitch = SHEETS[name]
    axis = (np.arange(size)+.5)/size
    u, v = np.meshgrid(axis, 1-axis)
    if name == "Upright":
        u, v = v, 1-u
    def graph(key, x=u, y=v):
        # Wrap before indexing so warped UVs also join at negative coordinates.
        data = mask(key)
        return data[(np.floor(-y*len(data)).astype(int) % len(data)),
                    (np.floor(x*len(data)).astype(int) % len(data))] / 255.

    bloom = field(u,v,5,5,71)
    scale = field(u,v,18,16,19)
    speck = field(u,v,69,63,55)
    grain = (graph("cement")-.333)*5
    pits = smooth((.87-graph("height"))*5)
    scar = smooth((.75-graph("paint")[...,2])*4)
    rind = .49*bloom+.27*scale+.14*speck+.10*grain
    # Narrow splits in the ceramic graph, displaced through the larger flakes.
    glaze = graph("glaze",u+.04*scale,v+.05*bloom)
    crack = smooth((.58-glaze)*4)
    if name in ("Wax", "Rock", "Render", "Enamel"):
        lines = fractures(u,v,size,6 if name == "Wax" else 9)
        crack = lines * smooth((.74-scale+.16*crack)*3)
    # The two axes are authoring metres. Fall lines stay vertical even where
    # upright timber has rotated its grain coordinates by a quarter turn.
    s,t = (1-v,u) if name == "Upright" else (u,v)
    ribbon = s + .004*field(s,t,12,6,91) + .0009*grain
    mist = field(s,t,12,3,86)
    wash = field(ribbon,t,45,3,84)
    lines = field(ribbon,t,134,3,82)
    haze = sat(.40*mist+.28*bloom+.18*wash+.14*scale)
    soot = smooth((.67-haze)*1.82)
    # Capillary runoff under chips. Wrap the shift at tile boundaries.
    springs = smooth((.53-rind)*6)*scar
    tail = np.zeros_like(u)
    for step in range(1,size//4,2):
        tail = np.maximum(tail,np.roll(springs,step,axis=0)*(1-3.8*step/size))
    streak = smooth((.63-wash)*1.7)*(.32+.68*mist)
    drip = sat(tail*(.26+.68*wash)+smooth((lines-.68)*3.4)*streak)
    wet = sat(.58*soot+.33*streak+.56*drip)
    if name in ("Iron", "Grip", "Enamel"):
        ceramic = name == "Enamel"
        oxide = smooth(((.23 if ceramic else .31)-rind+.24*scar+.05*pits)*12)
        edge = 4*oxide*(1-oxide)
        # Cold soot on the remaining coat. Orange survives only in narrow seams.
        coat = [195,184,150] if ceramic else [85,102,99]
        rgb = mix(coat,[51,53,45] if ceramic else [28,38,37],sat(.60*soot+.33*streak+.41*drip))
        rgb = mix(rgb, [84,54,36],sat(.45*tail+.22*drip))
        rust = mix([46,33,26],[131,75,41],sat(.14+.54*scale+.53*grain-.36*wet))
        rgb = mix(rgb,rust,oxide)
        rgb += (26*grain+13*edge-13*pits+10*(speck-.5))[...,None]
        if ceramic:
            rgb *= 1-.42*crack[...,None]
        height = .00096*edge-.0028*oxide-.001*pits+.0004*grain-.00042*crack
        rough = .58+.22*oxide-.31*wet+.10*grain
        cavity = 1-.22*oxide-.14*pits-.09*crack
        if name == "Grip":
            # The polished band wraps over the bevels under the palm.
            polish = smooth((.31-abs(u-.5)+.06*grain+.07*(scale-.5))*4.7)
            stria = field(u,v,7,110,23)
            rgb = mix(rgb, np.array([117,109,87])+(46*stria+22*grain)[...,None],polish)
            height = height*(1-polish)+.00012*stria
            rough = rough*(1-polish)+(.24+.14*stria)*polish
            cavity += (1-cavity)*polish
    elif name in ("Wood","Upright"):
        across = v+.022*field(u,v,4,6,4)+.004*scale
        fibre = (graph("fibre", u, across*2)-.65)*3.4
        long = field(u,across,6,110,7)
        split = smooth((.22-long+.05*grain)*10)*smooth((.66-scale)*3)
        abrasion = smooth((.55*long+.22*scale+.23*bloom+.12*fibre-.62)*4)
        rgb = mix([104,80,59],[35,32,26],sat(.76*soot+.26*drip+.26*streak))
        rgb += (fibre*21+grain*14+long*11-9)[...,None]
        rgb = mix(rgb,[25,22,16],.76*split)
        rgb = mix(rgb,[142,119,84],.65*abrasion*(1-.71*wet))
        rgb = mix(rgb,[70,73,59],.38*scar)
        height = .00068*fibre-.0025*split-.0013*abrasion+.0005*long
        rough = .72+.13*abrasion+.09*split-.32*wet
        cavity = 1-.43*split-.16*wet
    elif name in ("Render","Rock"):
        rock = name == "Rock"
        # Damp lime darkens in thin washes. Only local blisters expose stone.
        bare = smooth((.28-rind+.13*pits+.14*scar)*9)
        seep = sat(.60*soot+.55*streak+.53*drip)
        tide = smooth((.085-abs(haze-.48)+.035*grain)*9)
        rgb = mix([129,128,111] if rock else [156,153,127], [43,49,41],seep)
        rgb = mix(rgb,[62,57,46],.65*bare)
        rgb += (grain*42+11*bare*(1-bare)-20*pits+17*tide)[...,None]
        rgb *= 1-(.31 if rock else .48)*crack[...,None]*(.28+.72*soot[...,None])
        height = .0013*grain-.004*bare-.0028*pits-.002*crack+.0007*tide
        rough = .87-.36*seep+.05*grain
        cavity = 1-.18*bare-.19*crack-.16*pits
    elif name == "Crust":
        grit = smooth((.28-rind+.12*pits+.05*scar)*7)
        ice = sat(.73*soot+.20*bloom+.15*pits)
        rgb = mix([179,187,181],[93,111,116],ice*.86)
        rgb = mix(rgb,[76,75,64],.45*grit)
        rgb += (grain*39+11*speck-9*pits)[...,None]
        height = .006*grain+.011*scale-.012*grit-.011*ice
        rough = .94-.58*ice-.14*grit
        cavity = 1-.19*grit-.12*pits
    elif name == "Wax":
        # Old, dull wax. Soot settles into fissures and drains down the face.
        rgb = mix([175,154,115],[85,77,56],sat(.62*soot+.42*drip+.22*streak))
        rgb += (14*grain-8*scar)[...,None]
        fissure = crack*(.28+.45*wet+.17*scale)
        rgb *= 1-.55*fissure[...,None]
        height = .00017*grain-.00046*fissure-.00018*scar
        rough = .62+.14*crack-.21*wet+.08*grain
        cavity = 1-.37*fissure
    elif name == "Felt":
        nap = field(u,v,95,28,121)
        rubbed = smooth((.45-rind+.18*scar+.10*nap)*5)
        rgb = mix([82,76,60],[129,119,91],rubbed)+(21*nap+21*grain-39*wet)[...,None]
        height = .00065*nap+.00062*grain-.001*rubbed
        rough = .94-.15*rubbed-.19*wet
        cavity = 1-.18*wet
    else:
        raise KeyError(name)
    # Aligned slopes in the original UV frame, even on upright planks.
    def slope(axis):
        return (np.roll(height,-1,axis)-np.roll(height,1,axis))*size/(2*pitch)
    response = np.stack((.5+.5*slope(1), .5-.5*slope(0), rough, cavity), axis=-1)
    return np.rint(np.clip(rgb, 9, 247)).astype("uint8"), np.rint(255*sat(response)).astype("uint8")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if not args.check:
        OUT.mkdir(exist_ok=True)
    for name, (size, _) in SHEETS.items():
        for channel, pixels in zip(("Albedo","Response"),bake(name)):
            canvas = PixelCanvas(size,size)
            rgba = np.full((size,size,4),255,np.uint8)
            rgba[...,:pixels.shape[-1]] = pixels
            canvas.pixels[:] = rgba.tobytes()
            path = OUT/(name+channel+".png")
            result = canvas.png_bytes()
            if args.check:
                if path.read_bytes() != result:
                    raise ValueError("Stale nightmare finish: "+str(path))
            else:
                path.write_bytes(result)


if __name__ == "__main__":
    main()
