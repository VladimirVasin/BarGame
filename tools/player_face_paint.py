"""The hero's shared deterministic 64 px painted identity and expressions.

The clean base and solid-feature palette are shared by every expression. The
mouth inspection retains the production enamel markers and every soiled twin.
This module paints pixels only; geometry, UVs and atlas layouts have other owners.
"""
from __future__ import annotations

import math

from atlas_kit import PixelCanvas

CELL = 64
SKIN = (174, 141, 123, 255)
SKIN_SHADOW = (130, 99, 88, 255)
SKIN_DARK = (57, 45, 46, 255)
# Muted dark blond. The short growth and solid beard locks share a root
# colour, with a slightly darker value than the swept hair on the head.
HAIR = "695A47"
HAIR_HIGHLIGHT = "897762"
BEARD_ROOT = "514536"
BEARD = "60513F"
STUBBLE = (*bytes.fromhex(BEARD_ROOT), 255)
LIP = (112, 76, 71, 255)
SOIL = (96, 84, 46, 255)
SOIL_DARK = (66, 56, 30, 255)
SOIL_PALE = (150, 140, 84, 255)


def _plane(x, y, cx, cy, rx, ry):
    return math.exp(-((x - cx) / rx) ** 2 - ((y - cy) / ry) ** 2)


def _stubble(x, y):
    """Feather a short beard into the cheeks and follow the upper lip."""
    d = abs(x - 31.5)
    jaw = min(1., max(0., (y - 48 + .38*d + .042*max(0., d-14)**2) / 8))
    upper = _plane(d, y, 7, 42.3 + .022*d*d, 10, 2.8)
    lip = min(1., max(0., (math.hypot(d/9.5, (y-47)/5.25) - .76)*2.6))
    grain = ((x*103 + y*571 + x*x*31 + y*y*67) % 193)/193.
    # The underside of the chin shares a long, folded UV strip.
    grain_weight = max(0., min(1., (62-y)/5))
    return max(jaw, upper) * lip * (.31 + .19*(grain**2-.33)*grain_weight)


def draw_identity(canvas: PixelCanvas, ox=0, oy=0):
    """Soft, stable pigment describes the weary face without contour diagrams."""
    for y in range(CELL):
        for x in range(CELL):
            light = 5 * _plane(x, y, 27, 16, 22, 22) + 3 * _plane(x, y, 33, 36, 3, 10)
            cheek = 4 * (_plane(x, y, 15, 36, 9, 7) + _plane(x, y, 49, 36, 9, 7))
            hollow = 9 * (_plane(x, y, 11, 45, 7, 9) + _plane(x, y, 53, 45, 7, 9))
            tired = 16 * (_plane(x, y, 21, 31, 7, 3.5) + _plane(x, y, 43, 32, 7, 3.5))
            nose = (11 * _plane(abs(x - 31.5), y, 3.8, 34, 1.9, 5)
                    - 5 * _plane(x, y, 31.5, 34, 1.6, 5))
            jaw = (6 * _plane(x, y, 32, 58, 22, 7)
                     + 5 * _plane(abs(x - 32), y, 19, 50, 7, 8))
            orbit = 28 * _plane(abs(x - 32), y, 11, 25, 9, 4.5)
            rim = 3 * _plane(abs(x - 32), y, 13, 34, 8, 1.9)
            temple = 6 * (_plane(x, y, 9, 23, 6, 11) + _plane(x, y, 54, 22, 6, 10))
            flush = 13 * _plane(x, y, 32, 37, 6, 4) + 4 * _plane(x, y, 32, 47, 10, 5)
            crease = 12 * _plane(x, y, 32, 53, 8, 1.9) + 8 * _plane(abs(x-32), y, 9, 48, 2, 2)
            crease += 10 * _plane(abs(x-32), y, 6, 39, 1.8, 2.2)
            # Nasolabial fold fading towards the moving mouth corner.
            crease += 8 * _plane(abs(x-32), y, 6 + .55*(y-39), 42, 1.7, 4.2)
            grain = int((x * 11 + y * 7) % 17 == 0) - int((x * 7 + y * 13) % 23 == 0)
            # Match the bare cranial material at the UV boundary; the mesh owns its outline.
            edge = min(1., x / 5., (63 - x) / 5.)
            change = (light + rim - crease - orbit - hollow - tired - nose - jaw - temple + grain) * edge
            color = tuple(round(v + change + edge * ((cheek * 1.25 + flush - jaw * .65) if channel == 0 else tired * .26 if channel == 2 else 0))
                          for channel, v in enumerate(SKIN[:3])) + (255,)
            if y >= 30:
                cover = _stubble(x, y) * edge
                color = tuple(round(a + (b-a)*cover) for a, b in zip(color, STUBBLE))
            canvas.put(ox + x, oy + y, color)


def draw_upper_face(canvas: PixelCanvas, expression="Neutral", ox=0, oy=0):
    """Swatches are sampled by solid brows, locks, lids and irises."""
    pigments = ("594B3D", "3D2D27", BEARD_ROOT, BEARD, "74634E", HAIR_HIGHLIGHT,
                "946C5F", "AA7867", "613C32", "975B50", "311F21", "C5B99F", "B2A68F", "A89A83", "9E7465", "A48172")
    for i, shade in enumerate(pigments):
        canvas.rect(ox+4*i, oy, ox+4*i+4, oy+3, (*bytes.fromhex(shade), 255))
    for side, (x, y) in enumerate(((21, 28), (43, 28))):
        colors = ("AC9989", "405364", "241F1D", "F2E5CE")
        if expression == "ClosedBlink":
            colors = ("6B4C42",)*4
        elif expression == "HalfBlink":
            colors = ("B79E8A", "45535D", "2F2627", "8B8073")
        elif expression == "Drowsy":
            colors = ("B19A87", "4A5E6C", "332B2A", "AEA093")
        elif expression == "Glazed":
            colors = ("D1B39C", "657D83", "3D3841", "F3F0CA")
        elif expression in ("Skeptical", "Slack") and side:
            colors = ("B89B81", "495965", "2F2323", "B3A99C")
        elif expression in ("Watchful", "Emphasis", "Horror"):
            colors = ("F3E1C4", "577488", "1E1918", "FFFAE8")
        for i, shade in enumerate(colors):
            canvas.put(ox+x+i-2, oy+y, (*bytes.fromhex(shade), 255))


def draw_dialogue_upper_face(canvas: PixelCanvas, state: str):
    """Repaint just the upper region from the same identity before posing it."""
    if state == "Rest":
        return
    base = PixelCanvas(CELL, CELL)
    draw_identity(base)
    expression = {"HalfBlink": "HalfBlink", "Blink": "ClosedBlink"}.get(state, state)
    draw_upper_face(base, expression)
    canvas.pixels[:44 * CELL * 4] = base.pixels[:44 * CELL * 4]


def restore_mouth_background(canvas: PixelCanvas, x0=19, y0=44, x1=48, y1=56):
    """Opening the mouth preserves the same painted jaw instead of exposing a flat rectangle."""
    base = PixelCanvas(CELL, CELL)
    draw_identity(base)
    for y in range(y0, y1):
        start, end = (y * CELL + x0) * 4, (y * CELL + x1) * 4
        canvas.pixels[start:end] = base.pixels[start:end]


def draw_face_tile(canvas: PixelCanvas, column: int, top_row: int,
                   expression: str, soiled: bool = False) -> None:
    ox, oy = column * CELL, top_row * CELL
    draw_identity(canvas, ox, oy)
    draw_upper_face(canvas, expression, ox, oy)
    draw_expression_mouth(canvas, ox, oy, column, expression, soiled)


def draw_expression_mouth(canvas, ox, oy, column, expression, soiled):
    if expression in ("TeethDisplay", "TeethInspectHalf", "TeethInspect"):
        # Geometry parts the lip seam and exposes solid teeth. No enamel,
        # opening or shadow is drawn on the skin in any brushing cell.
        if soiled:
            draw_mouth_soil(canvas, ox, oy, column)
        for x in range(22, 43):
            canvas.line(ox+x, oy+46, ox+x, oy+50, LIP)
        return
    inspection = expression == "Horror"
    if soiled and inspection:
        draw_mouth_soil(canvas, ox, oy, column)
    mouth_y = 47
    if expression == "Horror":
        canvas.ellipse(ox + 32, oy + 51, 10, 8, LIP)
        canvas.ellipse(ox + 32, oy + 51, 8, 7, SKIN_DARK)
        canvas.line(ox + 24, oy + 44, ox + 39, oy + 44, LIP)
        canvas.line(ox + 25, oy + 59, ox + 39, oy + 59, SKIN_SHADOW)
    elif expression == "Tense":
        canvas.line(ox + 23, oy + mouth_y, ox + 41, oy + mouth_y, LIP, 2)
    elif expression == "Grimace":
        # The corners pulled down, the middle up: a wince.
        canvas.line(ox + 22, oy + mouth_y + 2, ox + 32, oy + mouth_y - 1, LIP, 2)
        canvas.line(ox + 32, oy + mouth_y - 1, ox + 42, oy + mouth_y + 2, LIP, 2)
    elif expression == "Slack":
        # The jaw hangs: a dark slit of open mouth under the lip.
        canvas.line(ox + 22, oy + mouth_y - 1, ox + 42, oy + mouth_y - 1, LIP)
        canvas.rect(ox + 25, oy + mouth_y, ox + 40, oy + mouth_y + 3, SKIN_DARK)
        canvas.line(ox + 25, oy + mouth_y + 3, ox + 40, oy + mouth_y + 3, LIP)
    elif expression == "Drowsy":
        # The mouth has let go at the corners.
        canvas.line(ox + 22, oy + mouth_y + 1, ox + 28, oy + mouth_y, LIP)
        canvas.line(ox + 28, oy + mouth_y, ox + 37, oy + mouth_y, LIP)
        canvas.line(ox + 37, oy + mouth_y, ox + 43, oy + mouth_y + 1, LIP)
        canvas.line(ox + 25, oy + mouth_y + 2, ox + 40, oy + mouth_y + 2, SKIN_SHADOW)
    elif expression == "Spit":
        # A compact opening at the same mouth centre, no grimacing eyes.
        canvas.ellipse(ox + 32, oy + mouth_y + 1, 5, 3, LIP)
        canvas.ellipse(ox + 32, oy + mouth_y + 1, 3, 2, SKIN_DARK)
        canvas.line(ox + 24, oy + mouth_y, ox + 26, oy + mouth_y + 1, SKIN_SHADOW)
        canvas.line(ox + 38, oy + mouth_y + 1, ox + 41, oy + mouth_y, SKIN_SHADOW)
    else:
        # The seam follows the join between the two sculpted lip surfaces.
        for x in range(23, 42):
            d = abs(x - 32)
            taper = 1 - (d / 9.5)**2
            bow = .8 * _plane(d, 0, 3, 0, 2, 1)
            for y in (44, 45, 46, 48, 49, 50, 51):
                upper = y < mouth_y
                depth = (3.2 + bow if upper else 5.4) * taper
                weight = min(1., max(0., (depth + 1.2 - abs(y-mouth_y)) / 2.))
                if weight:
                    tint = (136, 82, 78) if upper else (153, 95, 89)
                    rgb = tuple(round(a + (b-a)*weight) for a, b in zip(SKIN[:3], tint))
                    canvas.put(ox+x, oy+y, (*rgb, 255))
        canvas.line(ox + 23, oy + mouth_y, ox + 41, oy + mouth_y, (83, 48, 43, 255))
        canvas.line(ox + 24, oy + mouth_y + 1, ox + 40, oy + mouth_y + 1, (126, 78, 68, 255))
    if expression in ("Slack", "Grimace", "Tense", "Drowsy"):
        canvas.put(ox + 21, oy + mouth_y, SKIN_SHADOW)
        canvas.put(ox + 44, oy + mouth_y + 1, SKIN_SHADOW)

    if soiled and not inspection:
        draw_mouth_soil(canvas, ox, oy, column)


def draw_mouth_soil(canvas: PixelCanvas, ox: int, oy: int, column: int) -> None:
    """The soiled twin of a face: the same expression with the drink on it.

    Painted after the mouth so the lips (y=47-48) and Slack's open slit stay
    readable above the band; the soil begins at y=50 and runs down the chin.
    The eyes are never touched - the expression still has to carry.
    """
    canvas.rect(ox + 24, oy + 50, ox + 43, oy + 54, SOIL)
    canvas.rect(ox + 27, oy + 54, ox + 40, oy + 56, SOIL)
    # Where it ran: two drips of unequal length below the band.
    canvas.rect(ox + 30, oy + 56, ox + 32, oy + 59, SOIL_DARK)
    canvas.rect(ox + 37, oy + 56, ox + 38, oy + 58, SOIL_DARK)
    # Smears at the corners of the mouth where the back of a hand went.
    canvas.line(ox + 20, oy + 48, ox + 23, oy + 50, SOIL_DARK, 1)
    canvas.line(ox + 43, oy + 49, ox + 47, oy + 51, SOIL_DARK, 1)
    # Specks across the chin and lower cheeks; the column salts the hash so
    # no two twins carry the same spatter.
    for y in range(46, 59):
        for x in range(17, 49):
            selector = x * 7 + y * 13 + column * 3
            if selector % 17 == 0:
                canvas.put(ox + x, oy + y, SOIL_DARK)
            elif selector % 23 == 0:
                canvas.put(ox + x, oy + y, SOIL_PALE)
