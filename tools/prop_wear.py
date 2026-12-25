"""Fitted Material Maker bakes for small city props. Arrays run top to bottom.

Use the project's pinned CC0 planes through the existing finish generators.
Only the cobbler stores smoothness in alpha. All other targets are colour.
"""
import numpy as np

import hardware_wear
import interior_wear
import procedural_wear as mm
import terrain_wear
import textile_wear


def centred(values, limit):
    return np.clip(values - values.mean(), -limit, limit)


def plank(u, v, seed):
    pigment, gloss, _ = mm.plank(u, v, .82, seed=seed)
    # Preserve the local stain and the old board ends.
    # Stretch the fibre plane lengthwise. Vary the spacing with the local
    # wood signal so the fine grain follows the broad bends in each cut.
    wave = .016*np.sin(5*u + seed) + .008*np.sin(11*u + 6*v)
    depth = mm.sample("fibre", .13*u + .16*(seed % 4), .21 + .32*v + wave)
    phase = 2*np.pi*(14*v + 1.5*wave + .19*np.sin(7*u + 10*v) + .61*depth)
    fibre = 4*np.sin(phase) - 8*np.maximum(0, np.cos(phase*1.91))**5
    fine = centred(depth, .15)*40 + fibre
    return centred(.49*pigment[..., 0] + fine, 21), centred(gloss + .002*fine, .09)


def cobbler(key, u, v, colour, polish):
    """Modify only the chart interior, before the generator extrudes its padding."""
    size = u.shape
    if key in ("wood", "last", "worktop", "handle", "cut", "endgrain"):
        if key == "endgrain":
            # Follow the existing rings instead of laying long fibres over them.
            radius = np.hypot(.82*(u-.16), v-.44)
            u, v = .5 + .41*np.sin(2*np.pi*u), radius/radius.max()
        grain, smooth = plank(u, v, len(key))
        if key == "worktop":
            fade = np.minimum(1., abs(v-.52)*80)
            grain, smooth = grain*fade, smooth*fade
        colour += grain[..., None]
        polish += smooth
    elif key in ("paint", "cream", "faded"):
        painted, gloss, _ = mm.paint(u, v, len(key), .32, colour, polish)
        colour[:] = painted
        polish[:] = gloss
    elif key == "concrete":
        delta, gloss, _ = mm.concrete(u, v, 2, .44, damp=.16)
        colour += centred(delta[..., 1], 18)[..., None]
        polish += centred(gloss, .05)
    elif key in ("cloth", "lining", "straw"):
        grain = textile_wear.threads(151 if key == "straw" else 2080, size[1], size[0])
        colour *= 1 + .073*grain[..., None]
        polish += .024*grain
    elif key in ("lino", "vinyl", "iron", "zinc", "brass", "rubber", "sole", "mat",
                 "boot", "oxblood", "leather"):
        if key in ("boot", "oxblood", "leather"):
            grain = interior_wear.tone("BarWornLeather", size)
            # Compressed leather is smoother across the flex of the toe.
            grain *= 1 - .36*np.exp(-((u-.69)/.18)**2)
        elif key == "lino":
            grain = .48 * interior_wear.tone("SupermarketLinoleum", size)
        else:
            finish = {"iron":"CanneryWorkSteel", "brass":"BarAgedBrass",
                      "zinc":"PawnshopZinc", "vinyl":"CityBusSeat"}.get(key, "CityBusRubber")
            grain = hardware_wear.tone(finish, size)
        colour *= 1 + grain[..., None]
        polish += .45 * grain


def shoe_turn(tone, wear):
    """The existing heel and sole impressions compress the local cement grain."""
    v, u = np.indices(tone.shape, dtype=float) / (np.array(tone.shape)[:, None, None]-1)
    aggregate, _, _ = mm.concrete(u*1.78, v*1.72, 4, .58, damp=.12)
    contact = np.clip(wear / 46., 0, 1)
    path = np.exp(-((v-.16-.84*u)/.19)**2) + .7*np.exp(-((v-.78+.68*u)/.17)**2)
    rim = mm.smooth((.12 - np.minimum.reduce([u, v, 1-u, 1-v]))*10)
    change = centred(aggregate[..., 1], 21)*(1-.56*contact)
    return tone + change + 4*path - 6*rim - 10*contact


def leaf(n):
    """Dry pockets in the lamina, protected midrib and tapered border."""
    v, u = (np.indices((n, n), dtype=float)+.5)/n
    x = u-.5
    edge = np.interp(v, [0, .15, .33, .52, .78, 1], [.01, .16, .36, .44, .31, .02])
    margin = mm.smooth((abs(x)-edge+.13)*9)
    fleck = terrain_wear.tone("CityParkFoliage", n, extent=(.84, 1.38))
    vein = mm.smooth(abs(x-.022*np.sin((1-v)*4))*31)
    dry = mm.smooth(.27 + 8*fleck + .62*margin + .16*np.sin(15*x+8*v))
    # Secondary veins follow the branches drawn by the original leaf.
    phase = ((1-v)-abs(x)*.52)*6
    ribs = np.exp(-((phase - np.rint(phase))/.105)**2)
    return np.rint(vein * (230*fleck - 24*dry + 5 + 12*ribs)).astype(int)


def rifle(atlas):
    """The two original halves use V for the long axis of the stock and steel."""
    pixels = np.frombuffer(atlas.pixels, np.uint8).reshape(256, 256, 4)
    v, u = (np.indices((248, 120), dtype=float)+.5) / np.array([248,120])[:,None,None]
    wood, _ = plank(1-v, u, 1)
    steel = hardware_wear.tone("CanneryWorkSteel", (120,248)).T
    grip = np.exp(-((v-.71)/.10)**2-((u-.60)/.26)**2)
    edge = mm.smooth((.055-np.minimum(u,1-u))*22)
    for x, delta in ((4, 215*steel + edge*14), (132, 1.75*wood + grip*14)):
        patch = pixels[4:252, x:x+120, :3]
        # Keep the individual nicks and unpainted border from the original art.
        change = delta * (patch[..., 0] < 244)
        patch[:] = np.clip(np.rint(patch + change[..., None]), 0, 255)


# x, y, width, height from the top left. The two metals share the upper
# right quadrant, leaving all three wood colours at their original size.
TOY_CHARTS = {
    "Timber": (0, 0, 128, 128), "TimberLight": (128, 128, 128, 128),
    "TimberDark": (0, 128, 128, 128), "Brass": (128, 0, 128, 64),
    "Steel": (128, 64, 128, 64),
}


def toy_atlas(canvas, colours):
    pixels = np.frombuffer(canvas.pixels, np.uint8).reshape(256, 256, 4)
    for role, (x, y, w, h) in TOY_CHARTS.items():
        v, u = (np.indices((h,w), dtype=float)+.5)/np.array([h,w])[:,None,None]
        if role in ("Brass", "Steel"):
            base = colours[1] if role == "Brass" else colours[2]
            grain = hardware_wear.tone("BarAgedBrass" if role == "Brass" else "CanneryWorkSteel", (h,w))
            rgb = np.array(base) * (1 + 1.45*grain[..., None])
        else:
            index = {"Timber":0, "TimberDark":2, "TimberLight":3}[role]
            grain, _ = plank(u, v, index)
            rgb = np.array(colours[index]) + (.91*grain)[..., None]
        pixels[y:y+h, x:x+w, :3] = np.clip(np.rint(rgb), 0, 255)


def toy_uvs(role, solids):
    """Individual boards run lengthwise. Project each face to avoid streaked sides."""
    x, y, w, h = TOY_CHARTS[role]
    for i, (points, faces) in enumerate(solids):
        vertices = np.asarray(points)
        low = vertices.min(axis=0)
        spans = np.maximum(np.ptp(vertices, axis=0), .00001)
        uvw = (vertices - low) / spans
        # Slightly different cuts of the same board avoid repeated knots.
        start = .055*(i % 4)
        for face in faces:
            extent = np.ptp(vertices[list(face)], axis=0)
            a, b = sorted(range(3), key=lambda axis: extent[axis], reverse=True)[:2]
            # bar_parts.to_source reverses winding on Unity-to-Blender conversion.
            for vertex in reversed(face):
                u, v = uvw[vertex, a], uvw[vertex, b]
                u = start + .82 * (1-u if i % 2 else u)
                if i % 3 == 1:
                    v = 1-v
                yield ((x+3+u*(w-6))/256, 1-(y+3+v*(h-6))/256)
