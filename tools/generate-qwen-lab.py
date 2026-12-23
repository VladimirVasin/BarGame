"""Render the optional Russian lab auditions on Apple Silicon, without playback.

Use Python 3.12 with mlx-audio==0.6.13 in an isolated environment.
Pass a staging directory, then review the WAVs before importing in Unity.
"""
import argparse
import wave
from pathlib import Path

import mlx.core as mx
import numpy as np
from huggingface_hub import snapshot_download
from mlx_audio.tts.utils import load_model

MODEL = "mlx-community/Qwen3-TTS-12Hz-1.7B-VoiceDesign-8bit"
REVISION = "f90d617701d9f7f4ca499291e0b57f2b3c2fd2ee"
TEXT = "Маршрут отменили. Я всё равно жду."
VOICES = {
    "Bass": (512, "Middle-aged man, deep resonant bass, slightly gravelly. Tired, restrained and matter-of-fact."),
    "Warm": (620, "Older woman, warm soft slightly breathy voice. Gentle, patient, with a wistful pause."),
    "Dry": (932, "Adult male, natural clear male baritone in his thirties. Dry, slightly impatient, brisk and crisp."),
    "Bright": (257, "Young adult woman, bright higher voice. Conversational, lively, with a hint of amusement."),
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    model = load_model(snapshot_download(MODEL, revision=REVISION))
    for name, (seed, description) in VOICES.items():
        mx.random.seed(seed)
        print("Rendering", name)
        result, = model.generate(
            text=TEXT, lang_code="russian", max_tokens=110,
            instruct="Native Russian speaker. Natural spoken Russian. " + description,
        )
        samples = np.asarray(result.audio, dtype=np.float32).flatten()
        # Keep a short release after the last voiced sound, excluding low room noise.
        active = np.flatnonzero(np.abs(samples) > .025 * np.max(np.abs(samples)))
        if active.size:
            samples = samples[:active[-1] + result.sample_rate // 6]
        duration = samples.size / result.sample_rate
        peak = np.max(np.abs(samples))
        rms = np.sqrt(np.mean(samples ** 2))
        print(f"{duration:.2f}s, peak {peak:.3f}, RMS {rms:.3f}")
        if not (1.5 <= duration <= 7 and np.isfinite(peak) and rms > .001):
            raise ValueError(f"Unexpected output for {name}")
        # Keep the procedural preview's peak and RMS limits.
        gain = min(.72 / peak, .13 / rms)
        with wave.open(str(args.output / f"{name}.wav"), "wb") as wav:
            wav.setparams((1, 2, result.sample_rate, 0, "NONE", "not compressed"))
            wav.writeframes(np.rint(samples * gain * 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    main()
