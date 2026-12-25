"""Local Material Maker finishes in registered UV charts. Colours use PNG units."""
from zlib import crc32
import numpy as np
import local_wear


def packed(values, part, key, x, y, extent, physical):
    """Update one chart (ascending V) including its clamped gutters."""
    name = key[0]
    role = part.get("role", "")
    if role in ("floor", "glass", "label", "menu", "coffee", "paper"):
        return
    family = part["family"]
    treatment = local_wear.chart(family, name, x, y, *extent, .82)
    if treatment is None:
        return
    tone, rough = treatment
    if physical:
        values[..., 2] = np.clip(values[..., 2] + rough, 0, 1)
    else:
        values[..., :3] = np.clip(values[..., :3]*(1+tone[..., None]), 0, 1)


def cafe(kind, pixels):
    """Original detail sheets in top-down order. Preserve ceramic bands, rings and glass."""
    y, x = np.indices(pixels.shape[:2], dtype=np.float32)
    u, v = (x+.5)/512, 1-(y+.5)/512
    rim = np.minimum.reduce([x%128,127-x%128,y%128,127-y%128])
    if kind == "CafeCounterDetail":
        keep = (abs(np.hypot(x-120,y-182)-28)>2) & (abs(np.hypot(x-360,y-332)-22)>2)
        mask = keep * (.18+.82*np.cos(np.pi*v)**8)
        finish = "wood"
    elif kind == "CafeExteriorDetail":
        rivet = np.hypot((x-24)%128,(y-24)%96)
        mask = (rivet > 3)*(.7*(1-v)**4 + .55*np.exp(-rivet/14))
        finish = "enamel"
    elif kind == "CafeInteriorDetail":
        mask = .44*np.exp(-rim/12)
        finish = "stone"
    elif kind == "CafeMetalDetail":
        mask = (rim<6)*.62
        finish = "enamel"
    elif kind == "CafePropsDetail":
        mask = (v<.27)*np.exp(-np.abs(v-.09)/.075)
        finish = "polish"
    else:
        return
    tone, _ = local_wear.detail(finish, u, v, crc32(kind.encode()), True)
    adjust(pixels, tone*mask, 0, "rgb")


def adjust(pixels, tone, rough, mode):
    """Preserve all unused channels and alpha cutouts, including the material ID lanes."""
    if mode in ("rgb", "gloss"):
        rgb = pixels[..., :3]
        rgb[:] = np.clip(np.rint(rgb.astype(np.float32)*(1+tone[..., None])), 0, 255)
    if mode in ("smooth", "gloss", "physical"):
        index = 2 if mode == "physical" else 3
        change = rough if mode == "physical" else -rough
        pixels[..., index] = np.clip(np.rint(pixels[..., index] + 255*change), 0, 255)


# PNG cell indices, counted from the top left. Leave the other islands byte exact.
# Contact maps have separate channel contracts and use the same placement for both passes.
GRIDS = {
    "furniture": (4, 4, {4:"wood", 5:"polish", 8:"enamel", 11:"wood", 12:"wood",
                           13:"enamel", 14:"enamel", 15:"stone"}),
    "laundry": (4, 4, {4:"wood", 6:"enamel", 7:"enamel", 8:"enamel", 15:"wood"}),
    "mailbox": (4, 2, {0:"enamel", 1:"enamel"}),
    "crate": (2, 1, {0:"wood"}),
    "loft": (4, 4, {0:"paintwood", 1:"paintwood", 2:"paintwood", 3:"wood", 8:"rust"}),
    "frontage": (8, 4, {24:"paintwood", 25:"paintwood", 26:"paintwood",
                        16:"wood", 17:"wood", 11:"wood", 2:"polish", 3:"enamel"}),
    "workshop": (8, 8, {2:"wood", 3:"wood", 4:"enamel", 14:"rust"}),
    "finds": (4, 2, {0:"enamel", 3:"enamel", 7:"polish"}),
    "park": (4, 4, {11:"enamel", 12:"wood", 13:"wood"}),
    "shop": (4, 2, {0:"enamel", 3:"enamel", 4:"polish", 5:"polish"}),
    "utility": (4, 2, {0:"enamel", 1:"rust", 3:"enamel", 5:"stone"}),
}


def grid(owner, pixels, mode):
    cols, rows, selection = GRIDS[owner]
    h, w = pixels.shape[:2]
    assert h % rows == 0 and w % cols == 0
    h, w = h//rows, w//cols
    for i, finish in selection.items():
        row, col = divmod(i, cols)
        cell = pixels[row*h:(row+1)*h, col*w:(col+1)*w]
        if owner == "crate":
            cell = cell[:192]  # Neither the iron strip nor the fish.
        hh = len(cell)
        x = (np.arange(w, dtype=np.float32)[None, :] + .5) / w
        y = (np.arange(hh, dtype=np.float32)[:, None] + .5) / hh
        edge = np.minimum(np.minimum(x, 1-x), np.minimum(y, 1-y))
        tone, rough = local_wear.detail(finish, x, 1-y, crc32(owner.encode())+i,
                                       horizontal=owner in ("shop","park","workshop") or
                                       (owner=="furniture" and i in (5,12)))
        rim = np.exp(-edge*10)
        weight = (.43 + .59*rim if finish in ("wood","stone") else .12+.93*rim)
        if owner == "mailbox":
            weight = np.maximum(weight, np.exp(-((x-.84)**2+(y-.52)**2)*45))
        if finish == "wood":
            rough -= .043*rim
        # Keep gutters and their repeated edge texels intact.
        weight *= local_wear.graphs.smooth((edge-.029)*30)
        adjust(cell, tone*weight, rough*weight, mode)


def canvas(owner, image, mode="gloss"):
    width, height = image.width, image.height
    grid(owner, np.frombuffer(image.pixels, np.uint8).reshape(height, width, 4), mode)


def props(pigment, finish):
    """Preserve projector optics, rubber, brass and unpainted zones using the ARM bake."""
    for tag, x, y, size in (("Welder",0,0,512), ("Press",512,0,512),
                             ("Projector",0,512,512), ("Pump",512,512,256)):
        color = pigment[y:y+size,x:x+size]
        channels = finish[y:y+size,x:x+size]
        metal = channels[...,0].astype(np.float32)/255
        smooth = channels[...,3].astype(np.float32)/255
        saturation = np.ptp(color[...,:3], axis=2)
        exposed = (metal > .27) & (smooth < .64) & (color[...,0] > 32)
        if tag == "Projector":
            exposed &= (saturation > 9)
        axis = (np.arange(size, dtype=np.float32)+.5)/size
        tone, rough = local_wear.detail("enamel",axis[None,:],axis[:,None],size)
        adjust(color, tone*exposed*.64, 0, "rgb")
        adjust(channels, 0, rough*exposed*.64, "smooth")

