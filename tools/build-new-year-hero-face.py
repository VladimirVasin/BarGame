"""Bake the hero's clean speech cells with a short, trimmed beard."""
import argparse
import sys
from pathlib import Path

sys.dont_write_bytecode = True

import player_corruption as appearance
from atlas_kit import PixelCanvas, read_generated_png
from dialogue_face_atlas import CELL, COLUMNS, copy_tile, crop
from player_face_paint import draw_identity

OUTPUT = Path(__file__).resolve().parents[1] / "Assets/Resources/NewYearSet/HeroSpeech.png"


def bake():
    width, height, source = read_generated_png(appearance.SOURCES["Dialogue"])
    assert (width, height) == (COLUMNS * CELL, 8 * CELL)
    # The second four rows hold soiled expressions, never used in the film.
    height //= 2
    atlas = PixelCanvas(width, height)
    skin = PixelCanvas(CELL, CELL)
    draw_identity(skin)
    # One growth pattern under all vowels. Only cover exposed skin, so
    # opening the mouth doesn't make the beard recede over the whole chin.
    beard = appearance.texture_pixels("Face", (CELL, CELL, skin.pixels), 0., beard_amount=.46)
    mask = [i for i in range(0, len(skin.pixels), 4)
            if beard.pixels[i:i+4] != skin.pixels[i:i+4]]
    assert mask and min(mask) >= 30 * CELL * 4
    for index in range(COLUMNS * (height // CELL)):
        row, column = divmod(index, COLUMNS)
        tile = crop((width, height, source), column * CELL, row * CELL)
        before = bytes(tile.pixels)
        for i in mask:
            if before[i:i+4] == skin.pixels[i:i+4]:
                tile.pixels[i:i+4] = beard.pixels[i:i+4]
        assert tile.pixels != before, f"Missing beard on speech cell {index}"
        for y in range(44, 51):
            inset = 24 if y == 50 else 23
            lip = slice((y*CELL + inset)*4, ((y+1)*CELL - inset)*4)
            assert before[lip] == tile.pixels[lip], f"Lip contact changed in cell {index}"
        copy_tile(tile, atlas, index)
    return atlas.png_bytes()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    data = bake()
    if parser.parse_args().check:
        assert OUTPUT.read_bytes() == data, "Stale holiday speech atlas"
    else:
        OUTPUT.write_bytes(data)
    print("Holiday beard and clean speech cells OK")
