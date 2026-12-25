"""Landmarks for city portraits, in millimetres on the worker's bind mesh."""
from typing import NamedTuple


class Face(NamedTuple):
    contour: str
    chin: int       # projection
    eye: int        # half spacing
    span: int       # half aperture width
    tilt: int       # rise to the outer canthus
    level: int
    brow: float     # thickness
    ala: int        # nose wing centre
    tip: int        # tip height adjustment
    bend: int       # lateral deviation
    mouth: int      # half width
    corner: int     # resting lift
    lip: float      # fullness


# Radii at chin, jaw angle, lower cheek, mid cheek, cheekbone and temple.
# All meet the same hat band. Jaw and cheek offsets are added by the tailor.
CONTOURS = {
    "block":   (55, 77, 86, 90, 94, 98),
    "taper":   (27, 48, 65, 80, 94, 99),
    "oval":    (37, 57, 74, 86, 94, 97),
    "pear":    (44, 73, 91, 97, 96, 94),
    "hollow":  (34, 58, 72, 76, 88, 98),
    "round":   (36, 67, 85, 96, 101, 102),
    "diamond": (30, 54, 72, 85, 103, 106),
    "long":    (41, 60, 71, 78, 84, 91),
}

# Explicit casting, independent of clothing, colour, facial hair and RNG.
#                      chin   eye span tilt level brow   ala tip bend   mouth corner lip
FACES = {
    "Preacher":    Face("long",    6, 33, 16, -2,  5, 3.1, 12,-4,  1, 29,-2, .75),
    "Vestibule":   Face("pear",   -6, 41, 14, -3, -4, 5.3, 21, 3, -3, 34,-4, .85),
    "Landing":     Face("diamond", 7, 36, 19,  3,  2, 3.6, 14,-3,  0, 26, 0, 1.15),
    "Host":        Face("block",  10, 33, 16,  0, -3, 6.0, 20,-4, -4, 39,-3, .8),
    "Professor":   Face("long",    7, 37, 16, -3,  3, 3.2, 12,-5,  1, 23,-1, .72),
    "Sleeper":     Face("pear",   -8, 42, 17, -4, -4, 4.5, 22, 4,  5, 31,-5, 1.3),
    "Listener":    Face("taper",  -5, 40, 18, -2, -6, 2.2, 15, 2, -2, 25, 2, 1.1),
    "Conductor":   Face("diamond", 9, 36, 19,  3,  4, 4.9, 16,-1,  4, 36,-3, .68),
    "Tailor":      Face("oval",    0, 34, 14,  1, -2, 2.5, 19, 6,  0, 27, 2, .85),
    "Relief":      Face("round",  -4, 44, 15,  2,  3, 4.1, 17,-5, -3, 35, 1, 1.3),
    "Captain":     Face("block",   8, 35, 17,  1,  4, 5.9, 17,-5,  4, 37,-4, .76),
    "Deckhand":    Face("taper",  -5, 42, 19,  2, -6, 2.6, 13, 7,  0, 26, 3, 1.32),
    "Winch":       Face("long",   10, 32, 15, -3, -1, 4.2, 17, 0, -5, 30,-3, .7),
    "Lookout":     Face("hollow", -4, 38, 17, -4,  6, 2.4, 11,-4,  2, 24, 0, .94),
    "Docker":      Face("pear",    3, 43, 16,  3, -3, 6.1, 22, 4, -3, 40,-2, 1.22),
    "Delivery":    Face("round",  -8, 35, 15, -1,  2, 3.4, 19,-1,  3, 32, 2, 1.1),
    "Preparation": Face("long",    9, 31, 14, -2,  5, 4.4, 11,-5,  2, 22,-4, .65),
    "Retort":      Face("block",   4, 39, 17, -2, -3, 5.5, 21, 5, -2, 37, 0, 1.2),
    "Cellar":      Face("diamond", 8, 42, 15,  2,  6, 4.8, 14,-5, -5, 28,-4, .72),
    "Knit":        Face("round",  -8, 36, 17, -3, -3, 3.0, 20, 5,  1, 30, 3, 1.23),
    "Counter":     Face("block",   7, 31, 14,  3,  5, 5.5, 12,-3, -4, 36,-2, .75),
    "Broom":       Face("hollow", -4, 38, 18, -4,  2, 3.9, 14,-4,  3, 25,-3, .8),
    "Shovel":      Face("pear",    3, 43, 17,  1, -5, 4.1, 21, 6,  0, 38, 2, 1.25),
    "Machinist":   Face("block",   9, 34, 17, -1,  5, 5.4, 18,-4, -5, 36,-4, .68),
    "Carrier":     Face("diamond", 5, 43, 17, -2,  4, 2.7, 17, 1,  3, 32,-1, .9),
    "Tenant":      Face("pear",   -9, 35, 14,  1, -6, 4.4, 22, 5, -2, 25,-3, 1.25),
    "Leash":       Face("oval",   -1, 38, 19,  3, -4, 3.1, 13, 4,  0, 28, 3, 1.2),
    "Bench":       Face("block",  10, 36, 16, -4,  3, 4.5, 16,-5, -2, 39,-2, .76),
    "Fair0":       Face("round",  -5, 42, 17, -4, -2, 4.0, 20, 0,  3, 38, 3, 1.1),
    "Fair1":       Face("long",    9, 32, 14,  2,  5, 2.7, 12,-5, -3, 23,-1, .72),
    "Fair2":       Face("taper",  -4, 39, 17, -2, -3, 3.6, 16, 2,  0, 30,-4, .82),
    "Fair3":       Face("block",   5, 37, 19,  3,  1, 5.8, 21, 5, -5, 36, 0, 1.3),
    "Motel0":      Face("hollow",  8, 33, 15,  2,  4, 4.3, 12,-5,  3, 25,-4, .73),
    "Motel1":      Face("block",   9, 42, 18, -2, -5, 5.3, 21, 5, -2, 38, 2, 1.3),
    "Motel2":      Face("pear",   -9, 36, 14, -4,  1, 2.4, 17,-4, -4, 32,-3, .78),
    "Motel3":      Face("diamond",-3, 39, 19,  3,  3, 3.9, 14, 4,  0, 27, 0, 1.12),
    "Duty0":       Face("block",   6, 33, 15,  1, -4, 4.7, 18, 6,  0, 35,-2, 1.15),
    "Duty1":       Face("pear",   -6, 41, 15, -3,  2, 5.2, 20,-3, -3, 34,-3, .84),
    "Duty2":       Face("long",    5, 32, 14, -2,  5, 2.8, 12,-4,  1, 23, 0, .72),
    "Duty3":       Face("round",  -7, 42, 17, -3, -5, 3.0, 19, 5, -2, 29, 2, 1.22),
    "Duty4":       Face("hollow",  8, 36, 17,  1,  4, 3.7, 15,-4,  4, 36,-3, .72),
    "Duty5":       Face("diamond", 1, 39, 18,  3,  1, 5.1, 14,-1, -1, 31,-2, .92),
    "Transit0":    Face("pear",   -7, 43, 18, -3, -4, 4.9, 21, 5, -4, 38, 1, 1.28),
    "Transit1":    Face("long",    9, 33, 16,  2,  6, 3.1, 12,-4,  2, 25,-3, .71),
    "Trade0":      Face("taper",   6, 41, 17,  2,  2, 4.5, 16, 0, -2, 26,-3, .86),
    "Trade1":      Face("block",   8, 34, 15, -3,  5, 3.4, 18,-4,  4, 37,-2, .7),
    "Trade2":      Face("long",   -2, 35, 17,  1, -5, 2.7, 12, 5,  0, 24, 3, 1.12),
    "Trade3":      Face("round",  -6, 41, 16, -2, -1, 5.5, 20,-3, -3, 35,-4, 1.17),
    "Playbill":     Face("hollow", 8, 39, 14, -3, 4, 2.9, 12, -5, 3, 27, 1, .76),
    "Sleeves":      Face("oval", -4, 41, 19, 2, -5, 4.0, 18, 6, -1, 32, 2, 1.22),
    "Bravo":        Face("block", 9, 34, 17, 2, 5, 5.6, 19, -3, -4, 40, 2, 1.01),
    "BalconySeat":  Face("diamond", 6, 44, 15, -2, 1, 2.6, 14, 3, 1, 26, -2, .87),
    "OperaGlass":   Face("pear", -8, 34, 15, -3, -4, 3.7, 21, -1, 4, 30, -3, 1.2),
    "Gallery":      Face("long", 3, 32, 14, 3, 5, 4.6, 14, -5, -2, 24, 1, 1.02),
    "Usual":        Face("taper", 7, 42, 17, -4, 2, 3.5, 16, 2, -4, 35, -1, .69),
    "Cuff":         Face("block", -3, 36, 18, 0, -5, 3.6, 13, 5, 2, 28, 3, 1.27),
    "Critic":       Face("hollow", 10, 35, 16, 3, 6, 5.4, 11, -4, -4, 33, -4, .68),
    "Interval":     Face("round", -6, 41, 15, -2, -2, 3.1, 18, -3, 3, 36, 1, 1.22),
    "FrontRow":     Face("taper", 1, 37, 19, 0, -5, 3.2, 12, 6, -1, 34, 3, 1.12),
    "Exit":         Face("pear", 4, 39, 17, 1, 3, 5.2, 22, 2, -4, 37, -3, .92),
    "Velvet":       Face("oval", -6, 35, 16, -2, 5, 2.3, 15, -4, 1, 23, -1, .8),
    "Psalter":      Face("long", 8, 34, 14, -4, 5, 4.7, 13, -4, 4, 28, -3, .64),
    "Pew":          Face("diamond", 3, 42, 17, 3, -2, 4.8, 18, 4, -1, 35, 0, 1.07),
    "Sext":         Face("round", -6, 39, 15, -1, -6, 5.3, 20, -4, 3, 30, -2, .87),
    "Hymnal":       Face("taper", -4, 35, 17, -3, 3, 2.6, 11, -5, 0, 25, -3, .94),
    "Kneeler":      Face("block", 7, 32, 14, 1, -2, 4.3, 21, 5, -3, 37, -4, .74),
    "Vesper":       Face("oval", 4, 39, 19, 1, 3, 3.2, 14, 2, 2, 31, -2, 1.11),
    "Sabbath":      Face("hollow", 9, 36, 15, 3, 6, 5.9, 16, -5, -5, 33, 0, .82),
    "Matins":       Face("pear", -9, 43, 15, -4, -2, 2.8, 18, 4, 3, 26, -4, .72),
    "Ash":          Face("diamond", 7, 40, 14, -2, 5, 4.8, 15, -4, -4, 29, -3, .73),
    "Filter":       Face("oval", -4, 32, 15, 2, -5, 3.3, 16, 5, 2, 31, 2, 1.18),
    "Smoke":        Face("pear", 5, 42, 16, 2, 4, 5.7, 21, -2, 4, 38, -3, 1.1),
    "Ember":        Face("hollow", -2, 36, 17, -3, 1, 2.5, 12, -4, 1, 26, 1, .82),
    "Linen":        Face("block", 9, 35, 16, -2, 4, 3.4, 16, -2, 1, 34, 0, .69),
    "Geranium":     Face("round", -7, 41, 18, -1, -3, 3.3, 20, 5, -3, 28, 2, .97),
    "Bargain":      Face("long", 4, 31, 14, 2, 6, 4.2, 13, -5, -2, 28, -3, .83),
    "Window":       Face("pear", -7, 41, 17, -3, -5, 2.9, 21, 4, 3, 33, 3, 1.16),
    "Browser":      Face("diamond", 7, 39, 19, 1, 3, 4.1, 15, -1, -1, 30, 1, .95),
    "ChairBack":    Face("block", 7, 33, 16, 3, 5, 5.5, 18, -3, 5, 36, -1, .94),
    "ChairFeet":    Face("taper", -5, 41, 17, -2, -5, 2.5, 13, 4, 0, 24, 2, 1.25),
    "TableEnd":     Face("round", 3, 37, 16, -2, -4, 5.1, 22, 3, 4, 38, -2, .98),
    "Roll":         Face("hollow", 10, 42, 16, -4, 4, 4.2, 14, -4, 3, 34, 0, .73),
    "Fringe":       Face("block", -4, 35, 18, 1, -4, 4.2, 19, 5, 0, 30, 2, 1.29),
    "Torque":       Face("block", 9, 39, 15, -1, 2, 5.6, 20, -2, -5, 39, -3, .76),
    "Rag":          Face("long", 1, 34, 16, 2, 5, 2.6, 12, -5, 2, 25, 1, .83),
    "Tin":          Face("taper", 6, 37, 15, -3, 1, 3.4, 18, 0, -4, 28, -4, .69),
    "Tide":         Face("diamond", 8, 43, 16, -2, 4, 3.9, 14, -5, -2, 32, -1, .78),
    "Crate":        Face("pear", -3, 38, 17, 0, -5, 4.5, 21, 6, 2, 35, 2, 1.14),
    "Joiner":       Face("oval", 6, 34, 15, 2, 4, 5.3, 13, -2, -3, 26, -4, .85),
}
