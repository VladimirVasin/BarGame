"""Generate Russian dialogue with the checked-in synthetic references and local MLX Base.
Use the lab's JSON export for speaker/line ownership. The production cast is versioned.
Interrupted batches resume by voice and text, independent of row order.
"""

import argparse
import collections
import hashlib
import json
import os
import runpy
import time
import wave
from pathlib import Path

import numpy as np

CAST = Path("Assets/Resources/Audio/QwenCast.csv")
REFS = Path("ArtSource/QwenCasting")


def slug(voice, text):
    return voice + "_" + hashlib.sha256(text.encode()).hexdigest()[:20]


def jobs(registry):
    rows = CAST.read_text().splitlines()
    cast = dict(line.split(",") for line in rows)
    roles = registry["speakers"]
    if (
        len(cast) != len(rows)
        or len(cast) != len(roles)
        or set(cast) != {role["id"] for role in roles}
    ):
        raise ValueError("Duplicate or missing role in registry or QwenCast.csv")
    lines = {row["key"]: row["text"] for row in registry["lines"]}
    by_voice = collections.defaultdict(set)
    for role in roles:
        by_voice[cast[role["id"]]].update(lines[k] for k in role["keys"])
    return by_voice


def spoken(text):
    return text.strip("«»").replace(" R.", " эр.").replace(" X.", " икс.")


def render(args, groups):
    os.environ["HF_HUB_OFFLINE"] = "1"
    import mlx.core as mx

    api = runpy.run_path(str(Path(__file__).with_name("generate-qwen-casting.py")))
    model = api["load"](api["BASE"])
    start = time.monotonic()
    count = 0
    outputs = (
        [args.work]
        if args.candidates == 1
        else [args.work / str(i + 1) for i in range(args.candidates)]
    )
    for folder in outputs:
        folder.mkdir(exist_ok=True)
    for voice, lines in groups.items():
        if not lines:
            continue
        with wave.open(str(REFS / (voice + ".wav")), "rb") as wav:
            assert wav.getparams()[:3] == (1, 2, 24000)
            ref = mx.array(
                np.frombuffer(wav.readframes(wav.getnframes()), "<i2").astype("float32")
                / 32768
            )
        ordered = sorted(lines, key=lambda text: (len(text), text))
        for j in range(0, len(ordered), args.batch):
            subset = ordered[j : j + args.batch]
            batch = subset * len(outputs)
            paths = [
                folder / (slug(voice, t) + ".wav") for folder in outputs for t in subset
            ]
            if all(path.exists() for path in paths):
                continue
            mx.random.seed(
                args.seed
                + j
                + 1000 * int(voice[1:])
                + (50000 if voice.startswith("F") else 0)
            )
            maximum = max(50, int(27 + 1.55 * len(batch[-1])))
            print("Start", voice, j, len(batch), maximum, flush=True)
            for result in model.batch_generate(
                texts=[spoken(t) for t in batch],
                lang_code="russian",
                temperature=0.63,
                ref_audio=ref,
                ref_text=api["REFERENCE"],
                max_tokens=maximum,
            ):
                path = paths[result.sequence_idx]
                if path.exists():
                    continue
                tmp = path.with_suffix(".tmp")
                api["save"](tmp, result)
                tmp.replace(path)
                count += 1
            if not all(p.is_file() for p in paths):
                raise RuntimeError("Missing batch item")
            print("Progress", count, round(time.monotonic() - start, 1), flush=True)
            mx.clear_cache()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("registry", type=Path)
    parser.add_argument("work", type=Path)
    parser.add_argument("--batch", type=int, default=20)
    parser.add_argument("--seed", type=int, default=8017)
    parser.add_argument(
        "--candidates",
        type=int,
        default=1,
        help="Render alternate takes into numbered subdirectories",
    )
    parser.add_argument(
        "--only",
        type=Path,
        help="List of take stems to regenerate in another directory",
    )
    args = parser.parse_args()
    if args.candidates < 1 or args.batch < 1:
        parser.error("Batch and candidate counts must be positive")
    args.work.mkdir(exist_ok=True, parents=True)
    groups = jobs(json.loads(args.registry.read_text()))
    if args.only:
        only = set(args.only.read_text().splitlines())
        groups = {v: {t for t in ts if slug(v, t) in only} for v, ts in groups.items()}
        if sum(map(len, groups.values())) != len(only):
            parser.error("Unknown take in --only")
    print("Total", sum(map(len, groups.values())), flush=True)
    render(args, groups)


if __name__ == "__main__":
    main()
