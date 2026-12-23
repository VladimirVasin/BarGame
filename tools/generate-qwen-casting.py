"""Offline MLX casting on Apple Silicon (Python 3.12, mlx-audio 0.6.13).

Run 'design' in a staging directory for synthetic reference takes, or 'lines'
with the checked-in ArtSource/QwenCasting references. Review before importing.
Keep the design batches intact: changing a neighbouring prompt changes sampling.
"""

import argparse
import wave
from pathlib import Path

import mlx.core as mx
import numpy as np
from huggingface_hub import snapshot_download
from mlx_audio.tts.utils import load_model

DESIGN = "VoiceDesign", "f90d617701d9f7f4ca499291e0b57f2b3c2fd2ee"
BASE = "Base", "e7dd0585652209fa0d7783659aad4e8a324de11c"
REFERENCE = "Маршрут отменили. Я всё равно жду."
LINES = ["Этот стул опять шатается.", "У окна ещё сухо?", "Так хорошо всё начиналось…"]
# The audition IDs are permanent. Indices below are one-based VoiceDesign candidates.
CAST = {
    "M": (1, 2, 34, 6, 8, 9, 13, 15, 17, 19, 23, 24, 26, 28, 30, 32, 33, 35, 37, 40),
    "F": (1, 2, 3, 5, 6, 7, 8, 10, 11, 12),
}
TAKE_SEEDS = {"M02": 8092, "M03": 7034}
MALE = [
    "Elderly man, worn deep raspy bass, slow reflective delivery.",
    "Middle aged man with a robust mid-register baritone. Firm and direct.",
    "Young man, nimble clear tenor, speaking quickly with curiosity.",
    "Man in his forties, very deep resonant chest voice, deadpan and tired.",
    "Elderly male, reedy nasal voice with a slight quiver. Quiet, deliberate.",
    "Male in his thirties. Dark low pitch, dry and sarcastic, precise consonants.",
    "Mature man with a booming powerful bass, gruff and impatient.",
    "Young adult man, soft mid-low pitch, airy and hesitant.",
    "Older man, smoky coarse baritone, drawling with a smile.",
    "Adult man, clipped formal speech, extremely clear diction, medium pitch.",
    "Older male, low soft creaky voice. Confiding, close and intimate.",
    "Young adult male, sharp nasal timbre, casual fast-paced street conversation.",
    "Mature male, gravelly lower register, very matter-of-fact, bored.",
    "Middle aged man. Smooth velvet bass, gentle and reassuring.",
    "Man of thirty with a husky baritone. Worried, with uneven rhythm.",
    "Older man, thin high male tenor. Animated storyteller, surprised.",
    "Very old man. Lived-in rough and breathy voice with a low pitch and long pauses.",
    "Male, warm jovial baritone, round vowels, buoyant and energetic.",
    "Quiet middle-aged man, controlled low monotone with a hint of resignation.",
    "Adult male, loud ringing clear baritone with a metallic edge and short phrases.",
    "Male in his fifties, conversational, mid-low pitch, rough with impatient emphasis.",
    "Male, serious calm bass with natural pauses, restrained.",
    "Young man, natural mid-pitched male voice, cold detached tone.",
    "Adult male, weary and soft, slightly hoarse, low pitch.",
    "Male with a strong deep voice, cheeky and playful.",
    "Elderly man. Deep, grainy, reserved voice, distinct slow rhythm.",
    "Man aged forty, crisp fast bass-baritone, raised voice, annoyed.",
    "Adult male. Very low even pitch, breathy, almost whispering.",
    "成年男声，声音浑厚低沉，语速适中，平静而随意。",
    "中年男声，嗓音低沉沙哑，带着一丝疲倦和无奈。",
    "青年男性的声音，稳重低音，发音干净利落，略显急躁。",
    "低沉有磁性的男中音，冷静克制，平缓而清晰。",
    "老年男性，低哑粗糙，语速缓慢，像是在回忆往事。",
    "成熟的男性低音，音色圆润饱满，语气温和亲切。",
    "男性，低沉粗犷的烟嗓，直率而不耐烦，语速略快。",
    "中年男声，深沉的胸腔共鸣，接近日常交谈，略带幽默。",
    "Adult male, low and very gravelly. Distinct male voice of an old sailor.",
    "Middle aged man with a mellow bass, pauses as if lost in thought.",
    "Deep male announcer voice. Slow, authoritative, crisp articulation.",
    "Adult male with a youthful, smooth, low pitched voice, slightly shy.",
    "Older man, a soft bass and breathy rasp, telling a secret.",
    "Very masculine, resonant, deep and energetic voice, slightly rushed.",
    "Mature male with thick nasal baritone, soft with a weary sigh.",
    "A quiet deep male voice, very casual with an ironic smile.",
]
FEMALE = [
    "Elderly woman, a gentle grandmother, tremulous, slow and kind.",
    "Young woman, light bright head voice, playful and amused.",
    "Middle aged woman, rich warm alto with a hint of sadness, soft-spoken.",
    "Young adult woman, quick, precise and slightly annoyed, piercing high voice.",
    "Older woman, smoky slightly hoarse voice, world-weary and dry.",
    "Female, calm clear warm mezzo-soprano, thoughtful pauses.",
    "Woman in her thirties, lively expressive intonation, bright and friendly.",
    "Mature woman, nasal and stern, brisk and emphatic consonants.",
    "Young adult female, shy and quiet, light airy delicate voice.",
    "Woman aged sixty, firm mature chest voice, measured and very articulate.",
    "Young woman, curious melodic soprano. Chatty and upbeat.",
    "Middle aged woman, unhurried, rich sweet soft voice with a smile.",
]


def load(spec):
    kind, revision = spec
    name = f"mlx-community/Qwen3-TTS-12Hz-1.7B-{kind}-8bit"
    return load_model(snapshot_download(name, revision=revision))


def save(path, result):
    x = np.asarray(result.audio, dtype=np.float32).flatten()
    rate = result.sample_rate
    if (
        rate != 24000
        or not x.size
        or not np.isfinite(x).all()
        or np.max(abs(x)) < 0.005
    ):
        raise ValueError(path)
    active = np.flatnonzero(abs(x) > np.max(abs(x)) * 0.018)
    x = x[max(0, active[0] - rate // 12) : active[-1] + rate // 6].copy()
    fade = min(rate // 125, x.size // 2)
    x[:fade] *= np.linspace(0, 1, fade)
    x[-fade:] *= np.linspace(1, 0, fade)
    x *= min(0.76 / np.max(abs(x)), 0.12 / np.sqrt(np.mean(x * x)))
    print(path.stem, round(len(x) / rate, 2), flush=True)
    with wave.open(str(path), "wb") as wav:
        wav.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        wav.writeframes(np.rint(x * 32767).astype("<i2").tobytes())


def design(out, voices):
    model = load(DESIGN)
    for gender, specs in (("M", MALE), ("F", FEMALE)):
        for i in range(0, len(specs), 4):
            selected = {
                n: f"{gender}{j:02d}"
                for j, n in enumerate(CAST[gender], 1)
                if i < n <= i + 4 and f"{gender}{j:02d}" in voices
            }
            if not selected:
                continue
            seed = (1900 if gender == "M" else 2900) + i
            mx.random.seed(seed)
            prompts = [
                "Native Russian speaker. Natural conversational Russian. " + s
                for s in specs[i : i + 4]
            ]
            for r in model.batch_generate(
                texts=[REFERENCE] * len(prompts),
                lang_code="russian",
                instructs=prompts,
                max_tokens=90,
            ):
                voice = selected.get(i + r.sequence_idx + 1)
                if voice:
                    save(out / f"{voice}.wav", r)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("design", "lines"))
    parser.add_argument("output", type=Path)
    parser.add_argument("--refs", type=Path, default=Path("ArtSource/QwenCasting"))
    ids = [f"{g}{i:02d}" for g, cast in CAST.items() for i in range(1, len(cast) + 1)]
    parser.add_argument("--voices", nargs="+", choices=ids, default=ids)
    parser.add_argument(
        "--seed", type=int, help="Override the selected take with a new seed"
    )
    args = parser.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    if args.mode == "design":
        design(args.output, args.voices)
        return
    model = load(BASE)
    for voice in args.voices:
        path = args.refs / f"{voice}.wav"
        offset = int(voice[1:]) + (100 if voice.startswith("F") else 0)
        mx.random.seed(
            TAKE_SEEDS.get(voice, 7000 + offset)
            if args.seed is None
            else args.seed + offset
        )
        with wave.open(str(path), "rb") as wav:
            if wav.getparams()[:3] != (1, 2, 24000):
                raise ValueError(f"Expected mono 24 kHz PCM16: {path}")
            ref = (
                np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2").astype(
                    "float32"
                )
                / 32768
            )
        rendered = set()
        for result in model.batch_generate(
            texts=LINES,
            lang_code="russian",
            temperature=0.7,
            ref_audio=mx.array(ref),
            ref_text=REFERENCE,
            max_tokens=78,
        ):
            save(args.output / f"{path.stem}_{result.sequence_idx + 1}.wav", result)
            rendered.add(result.sequence_idx)
        if rendered != set(range(len(LINES))):
            raise ValueError(f"Incomplete casting for {voice}")


if __name__ == "__main__":
    main()
