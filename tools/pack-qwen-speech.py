"""Pack the reviewed Qwen takes for the desktop player. Run from the repository root.

Usage: python tools/pack-qwen-speech.py QwenCast.ru.json path/to/takes
One seekable PCM16 file per voice. The index is little endian with UTF-8 text.
"""

import argparse
import json
import os
import runpy
import struct
import wave
from pathlib import Path

import numpy as np
from scipy.signal import resample_poly

RATE = 22050
ROOT = Path("Assets/StreamingAssets/QwenRu")
INDEX = Path("Assets/Resources/Audio/QwenSpeech.bytes")
api = runpy.run_path(str(Path(__file__).with_name("generate-qwen-speech.py")))


def pcm(path):
    with wave.open(str(path), "rb") as wav:
        if wav.getparams()[:3] != (1, 2, 24000):
            raise ValueError(path)
        samples = (
            np.frombuffer(wav.readframes(wav.getnframes()), "<i2").astype("float32")
            / 32768
        )
    # Preserve the native speech clock used by both the face and subtitles.
    x = resample_poly(samples, 147, 160)
    if not RATE * 0.24 <= len(x) <= RATE * 12 or not np.isfinite(x).all():
        raise ValueError(f"Duration or samples: {path}")
    peak, rms = np.max(np.abs(x)), np.sqrt(np.mean(x * x))
    if peak < 0.02 or rms < 0.008:
        raise ValueError(f"Silent: {path}")
    x *= min(0.72 / peak, 0.105 / rms)
    return np.rint(32767 * x).astype("<i2").tobytes()


def pack(registry, takes):
    groups = api["jobs"](registry)
    total = sum(len(group) for group in groups.values())
    index = bytearray(struct.pack("<4sII", b"QRU1", RATE, total))
    # Complete all checks before replacing any installed file.
    staging = takes / "packed"
    staging.mkdir(exist_ok=True)
    files = []
    seconds = 0
    for voice, texts in sorted(groups.items()):
        path = staging / (voice + ".bytes")
        with path.open("wb") as output:
            for text in sorted(texts):
                name = api["slug"](voice, text)
                data = pcm(takes / (name + ".wav"))
                encoded = text.encode()
                index.extend(
                    struct.pack(
                        "<3sIIH",
                        voice.encode("ascii"),
                        output.tell(),
                        len(data) // 2,
                        len(encoded),
                    )
                )
                index.extend(encoded)
                output.write(data)
                seconds += len(data) / (2 * RATE)
        files.append(path)
    ROOT.mkdir(exist_ok=True)
    for path in files:
        os.replace(path, ROOT / path.name)
    temp = staging / INDEX.name
    temp.write_bytes(index)
    os.replace(temp, INDEX)
    staging.rmdir()
    print(f"Packed {total} takes, {seconds:.1f} seconds, {len(files)} voices")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("registry", type=Path)
    parser.add_argument("takes", type=Path)
    args = parser.parse_args()
    pack(json.loads(args.registry.read_text()), args.takes)
