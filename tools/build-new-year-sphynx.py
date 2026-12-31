"""Polya's two film poses. Share the tabby's pivots without replacing its assets."""

import argparse
import importlib.util
import sys
from math import cos, sin, tau
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location(
    "holiday_cat", Path(__file__).with_name("build-new-year-lap-cat.py")
)
cat = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cat)


def skin_atlas():
    # A single padded chart for both poses. Skin has soft changes of pigment
    # and narrow compression folds, with no coat markings or strand texture.
    a = np.clip((np.arange(128) + 0.5 - 8) / 112, 0, 1)
    u, v = np.meshgrid(a, a)
    x = abs(2 * u - 1)
    grain = cat.mm.sample("rough", u * 0.24, v * 0.26)
    grain -= grain.mean()
    palette = [
        (186, 143, 139),
        (188, 144, 141),
        (194, 150, 146),
        (169, 128, 128),
        (230, 182, 167),
        (224, 175, 159),
        (210, 140, 135),
        (39, 25, 31),
        (134, 201, 161),
        (255, 250, 222),
        (119, 60, 65),
        (142, 99, 103),
    ]
    sheet = np.empty((384, 512, 3), dtype=np.uint8)
    for i, base in enumerate(palette):
        field = np.full((128, 128, 3), base, float)
        if i <= cat.EAR:
            field += (11 * grain + 11 * (v - 0.5))[..., None]
        if i == cat.MASK:
            # A darker crown and temples, a warm bridge between the eyes.
            field -= (cat.mm.smooth((v - 0.43) * 2) + 0.45 * x)[..., None] * (
                49,
                38,
                30,
            )
            field += np.exp(-(((x - 0.36) / 0.21) ** 2) - ((v - 0.33) / 0.12) ** 2)[
                ..., None
            ] * (28, 8, 4)
        if i == cat.EAR:
            # UV rows follow the back, rolled rim and recessed pink concha.
            field -= cat.mm.smooth((0.45 - v) * 3)[..., None] * (64, 27, 20)
            field += np.exp(-(((v - 0.55) / 0.10) ** 2))[..., None] * (23, 39, 30)
            field -= cat.mm.smooth((v - 0.68) * 3)[..., None] * (57, 57, 44)
        if i == cat.EYE:
            field += (u - 0.45)[..., None] * (91, 44, -40)
        if i in (cat.MASK, cat.BUFF, cat.LEGS):
            rows = {
                cat.MASK: (0.605, 0.688, 0.758),
                cat.BUFF: (0.70, 0.79, 0.88),
                cat.LEGS: (0.23, 0.295),
            }[i]
            for j, level in enumerate(rows):
                d = (
                    v
                    - level
                    + (0.062 - 0.008 * j) * x * x
                    + 0.012 * np.cos(11 * x + j)
                    + 0.006 * grain
                )
                fold = -44 * np.exp(-((d / 0.014) ** 2)) + 23 * np.exp(
                    -(((d - 0.021) / 0.018) ** 2)
                )
                field += (fold * (1 - cat.mm.smooth((x - 0.4) * 2.2)))[..., None]
        y, z = (i // 4) * 128, (i % 4) * 128
        sheet[y : y + 128, z : z + 128] = np.clip(field, 0, 255)
    return cat.png(sheet)


class SkinPart(cat.Part):
    def form(self, tint, profile, n=12):
        # Keep the hip and shoulder contacts. The bald shins and wrists
        # taper more than the haunches, and the throat narrows into the jaw.
        slim = 1
        if tint == cat.LEGS:
            slim = 0.79
        elif tint == cat.COAT and n == 16:
            profile = [
                (x, y, z, rx * k, rz * k)
                for (x, y, z, rx, rz), k in zip(
                    profile,
                    (0.98, 0.99, 1, 0.95, 0.89, 0.84, 0.79)
                    if len(profile) == 7
                    else (0.98, 0.99, 1, 1, 0.93, 0.88, 0.91, 0.87, 0.82, 0.83),
                    strict=True,
                )
            ]
        elif tint == cat.COAT:
            slim = 0.91
        elif tint == cat.BUFF and profile[0][0] == 0:
            slim = 0.86
        super().form(
            tint, [(x, y, z, rx * slim, rz * slim) for x, y, z, rx, rz in profile], n
        )

    def arc(self, tint, points, n=8):
        # The thin whip tail follows the same curve in both animations.
        if tint == cat.RINGS:
            points = [
                (x, y, z, r * (0.69 - 0.32 * i / (len(points) - 1)))
                for i, (x, y, z, r) in enumerate(points)
            ]
        super().arc(tint, points, n)


def ear(p, side):
    # A folded shell rather than a second triangle painted over the ear.
    # Leave the centre of the skull clear for the small Christmas cap.
    outline = (
        (34, 275, 64),
        (58, 269, 61),
        (76, 283, 61),
        (86, 316, 58),
        (90, 347, 52),
        (87, 356, 50),
        (81, 355, 50),
        (60, 337, 56),
        (44, 307, 61),
        (36, 285, 64),
    )
    p.loft(
        [
            [
                (side * (64 + (x - 64) * k), 306 + (y - 306) * k, z + depth)
                for x, y, z in outline
            ]
            for k, depth in (
                (0.43, -27),
                (0.85, -18),
                (1, -8),
                (0.98, -1),
                (0.91, 2),
                (0.77, 0),
                (0.58, -8),
                (0.26, -14),
            )
        ],
        cat.EAR,
    )


def eye(p, side):
    # Raised outer corners, a dark waterline, translucent-looking jade
    # irises and a single catchlight. Restrain the pupil size at bar scale.
    def lens(tint, width, height, z):
        rings = []
        for k, depth in ((0.84, -5), (1, 0), (0.78, 2), (0.25, 3)):
            row = []
            for i in range(16):
                a = tau * i / 16
                dx = width * k * cos(a)
                dy = height * k * sin(a) * (0.62 + 0.38 * abs(sin(a)))
                row.append(
                    (side * (27 + dx), 256 + 0.19 * dx + dy, z - 0.34 * dx + depth)
                )
            rings.append(row)
        p.loft(rings, tint)

    lens(cat.INK, 19.5, 13, 114)
    lens(cat.EYE, 16.5, 10.5, 116.6)
    p.oval(cat.INK, (side * 26, 256, 119.8), (5, 10, 3.2), 8)
    p.oval(cat.LIGHT, (side * 26 - 2, 261, 122.8), (2.5, 2.5, 1.5), 6)


def head():
    p = cat.Part()
    # High cheekbones and a wedge-shaped chin. Match the moving palm at
    # y=230..282 mm and the neck joint shared by both FBXs.
    p.form(
        cat.MASK,
        [
            (0, 204, 78, 17, 25),
            (0, 215, 74, 36, 37),
            (0, 230, 68, 60, 44),
            (0, 244, 66, 68, 51),
            (0, 256, 66, 68, 51),
            (0, 270, 66, 64, 50),
            (0, 283, 66, 60, 46),
            (0, 294, 66, 47, 39),
            (0, 302, 66, 31, 30),
            (0, 307, 66, 9, 11),
        ],
        20,
    )
    p.oval(cat.BUFF, (0, 219, 113), (19, 12, 14), 8)
    for side in (-1, 1):
        ear(p, side)
        eye(p, side)
        # Defined whisker pads without long hairs.
        p.oval(cat.CREAM, (side * 14, 232, 114), (17, 13, 16))
        p.arc(
            cat.SEPIA,
            [
                (side * 2, 221, 127, 1.1),
                (side * 11, 220, 126, 1.3),
                (side * 19, 222, 122, 0.65),
            ],
            4,
        )
    p.form(
        cat.MASK, [(0, 237, 119, 8, 9), (0, 244, 117, 12, 10), (0, 268, 106, 7, 8)], 8
    )
    p.form(
        cat.NOSE, [(0, 231, 130, 2, 2), (0, 239, 129, 10, 5), (0, 242, 127, 8, 4)], 8
    )
    return p


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=cat.OUT)
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    skin = skin_atlas()
    atlas = args.model_dir / "SphynxLap.png"
    if args.validate_only:
        assert atlas.read_bytes() == skin
    else:
        atlas.write_bytes(skin)
    for name, build in (
        ("SphynxLap", cat.seated_cat),
        ("SphynxDance", cat.dancing_cat),
    ):
        root = build(SkinPart, head)
        root.name = name
        root.children[0].data.materials[0].name = "Sphynx"
        cat.validate(root, name == "SphynxDance")
        meshes = {o.name: o for o in root.children}
        # No old whisker fans or long coat at the cheek. Both ears clear
        # the hat's turned hem in the common head coordinate frame.
        skull = meshes["Head"]
        verts = np.array([cat.base.source(v.co) for v in skull.data.vertices]) * 1000
        for side in (-1, 1):
            high = verts[(side * verts[:, 0] > 45) & (verts[:, 1] > 100)]
            assert high[:, 1].max() >= 140 and (side * high[:, 0]).max() >= 89
        assert abs(verts[:, 2].max() - 82) < 0.1
        if not args.validate_only:
            cat.base.export(root, args.model_dir / (name + ".fbx"))


if __name__ == "__main__":
    main()
