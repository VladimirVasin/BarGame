"""Original wordless antiphon for the west loft. Six treble voices and two organ stops."""
import wave
from pathlib import Path

import numpy as np

RATE = 32000
ROOT = Path(__file__).resolve().parents[1]
# Stage the raw choir and its timing together. Publish only after individual mastering.
OUT = ROOT / "Captures/ChurchMusic"
# Root, tenor, alto, treble. A half cadence at the reading, full cadence at the dismissal.
OPEN = [(45, 60, 64, 69), (41, 60, 65, 69), (48, 60, 64, 67), (40, 59, 64, 68),
        (45, 60, 64, 69), (50, 62, 65, 69), (43, 59, 62, 67), (48, 60, 64, 67),
        (41, 60, 65, 69), (38, 62, 65, 69), (40, 59, 64, 68)]
CLOSE = [(48, 60, 64, 67), (43, 59, 62, 71), (45, 60, 64, 72), (41, 60, 65, 69),
         (38, 62, 65, 69), (40, 59, 64, 68), (45, 60, 64, 69)]
# Three six-bar answers swell out of the quieter moving parts below the homily.
ANSWERS = [
    (45, 60, 64, 69), (43, 59, 62, 71), (41, 60, 65, 72),
    (38, 62, 65, 69), (43, 59, 62, 67), (48, 60, 64, 67),
    (41, 60, 65, 69), (48, 60, 64, 67), (38, 62, 65, 69),
    (43, 59, 62, 71), (45, 60, 64, 72), (40, 59, 64, 68),
    (45, 60, 64, 69), (48, 60, 64, 72), (50, 62, 65, 74),
    (41, 60, 65, 72), (40, 59, 64, 71), (45, 60, 64, 69)]
VOWELS = [(510, 1110, 2780), (830, 1280, 2900), (380, 1050, 2600)]


def treble(rng, t, pitch, voice, bar, duration):
    # Pairs share a part but never the same attack, pitch curve, breath or vowel.
    pitch *= 2 ** (rng.uniform(-10, 10) / 1200)
    phase = 2 * np.pi * pitch * (t + .00012 * np.sin(2 * np.pi * rng.uniform(4.4, 5.6) * t)
                                  + .00029 * np.sin(7 * t + voice) + .0013 * np.exp(-15 * t))
    tone = np.zeros_like(t)
    start, end = VOWELS[bar % 3], VOWELS[(bar + 1) % 3]
    morph = np.clip((t / duration - .32) * 2, 0, 1)
    colour = (1.08, 1.14, 1.19, 1.13, 1.09, 1.16)[voice]
    for k in range(1, 18):
        strength = .29 / k
        for a, b, width, gain in zip(start, end, (152, 210, 365), (.75, .32, .092)):
            centre = colour * (a + (b - a) * morph)
            strength += gain * np.exp(-.5 * ((k * pitch - centre) / width) ** 2)
        tone += strength * np.sin(k * phase + rng.uniform(-.3, .3))
    breath = rng.standard_normal(len(t))
    tone += np.diff(breath, prepend=0) * (.002 + .023 * np.exp(-13 * t))
    return tone * (.49 + .17 * np.sin(t * 1.4 + voice))


# Eight bars per line. Each digit is a child's place in the loft, in order
# from 1 to 6. A new lead takes the tune while the other voices sustain it.
VERSES = [
    ("AFCEADGC", "3 3 32 32 2 25 254 254"),
    ("FDGEAFDE", "5 5 53 531 31 31 16 16"),
    ("ACGFDFGE", "6 62 62 624 24 245 2453 2453"),
    ("FDACEGDE", "4 41 41 413 13 136 1365 13652"),
    ("CFAGDFGC", "1 1 14 14 146 46 46 6"),
    ("AGCFDFGE", "63 63 3 31 31 315 15 15"),
    ("FDGCAGFE", "5 52 52 524 5246 46 46 4"),
    ("ADFEAFGC", "42 42 2 21 213 2135 21356 21356"),
    ("AGFDCGCE", "2 2 26 265 65 65 5 54"),
    ("FCGADGCE", "54 541 541 41 41 13 13 3"),
    ("ADFGCEAF", "31 31 315 15 15 152 1526 1526"),
    ("CFDGAEDE", "6 64 64 642 6421 21 213 21345"),
    ("AFCEADGC", "36 36 365 65 65 5 5 51"),
    ("FDGEAFCE", "51 514 14 142 42 42 2 23"),
    ("FDGCFDEA", "23 236 2365 365 36 36 3 3"),
]
HARMONY = dict(zip("AFCEDG", (OPEN[i] for i in (0, 1, 2, 3, 5, 6))))
BAR = 3
LENGTH = 413


def homily():
    rng = np.random.default_rng(9235)
    bars = []
    for verse, (notes, seats) in enumerate(VERSES):
        assert len(notes) == len(seats.split()) == 8
        bars.extend((HARMONY[k], voices, False) for k, voices in zip(notes, seats.split()))
        if verse in (3, 7, 11):
            start = (verse // 4) * 6
            bars.extend((chord, "123456", True) for chord in ANSWERS[start:start + 6])
    assert len(bars) * BAR == LENGTH + 1
    samples = np.zeros(RATE * LENGTH, dtype=np.float32)
    masks = []
    for bar, (chord, seats, answer) in enumerate(bars):
        assert len(set(seats)) == len(seats)
        masks.append(sum(1 << (int(seat) - 1) for seat in seats))
        for rank, seat in enumerate(seats):
            voice = int(seat) - 1
            part = (3, 2, 1)[rank % 3]
            pitch = 440 * 2 ** ((chord[part] - 69) / 12)
            # Stagger inhalations and pass each note across the bar line.
            start = round((bar * BAR + rng.uniform(.01, .085)) * RATE)
            duration = min(BAR + rng.uniform(.21, .36), (len(samples) - start) / RATE)
            t = np.arange(round(duration * RATE)) / RATE
            tone = treble(rng, t, pitch, voice, bar, duration)
            envelope = np.minimum(1., t / .28) * np.clip((duration - t) / .38, 0., 1.)
            level = (.90 if answer else .69) * (1 if rank == 0 else .72) / len(seats)**.34
            samples[start:start + len(t)] += tone * envelope * level
        if answer:
            t = np.arange(BAR * RATE) / RATE
            bass = 2 * np.pi * 440 * 2 ** ((chord[0] - 69) / 12) * t
            organ = .18 * np.sin(bass) + .08 * np.sin(2 * bass)
            samples[bar * BAR * RATE:(bar + 1) * BAR * RATE] += organ * np.clip(np.minimum(t, BAR - t) * 5, 0, 1)
        if bar % 38 == 0:
            print("Choir bar", bar + 1, flush=True)
    assert {v.bit_count() for v in masks} == set(range(1, 7))
    assert np.min(np.std(samples.reshape(-1, RATE // 2), axis=1)) > .01
    write_clip("Response", samples)
    # Export the same cast for visual playback. No per-frame asset lookup or RNG.
    rows = [", ".join(str(v) for v in masks[i:i + 16]) for i in range(0, len(masks), 16)]
    path = OUT / "ChurchChoirScore.cs"
    path.write_text("""// Generated by tools/build-church-music.py alongside Response.wav.
// Each bit belongs to a singer, ordered by ChurchChoirId.
namespace BarPromenade
{
    internal static class ChurchChoirScore
    {
        internal const int BarSeconds = """ + str(BAR) + """;
        private static readonly byte[] Parts =
        {
            """ + ",\n            ".join(rows) + """
        };

        internal static int At(float seconds) => Parts[(int)(seconds / BarSeconds)];
    }
}
""")


def score(name, chords, length, bar_length, first):
    rng = np.random.default_rng(first + 1129)
    samples = np.zeros(length * RATE)
    for bar, chord in enumerate(chords):
        cadence = bar + 1 == len(chords)
        duration = bar_length - .88 if cadence else bar_length
        for i, note in enumerate((*chord, *chord[1:], *chord[1:])):
            singer = i >= 4
            if singer and bar < first:
                continue
            onset = bar * bar_length + rng.uniform(.04, .145) if singer else bar * bar_length
            start = round(onset * RATE)
            t = np.arange(round(duration * RATE)) / RATE
            pitch = 440. * 2 ** ((note - 69.) / 12.)
            if singer:
                tone = treble(rng, t, pitch, i - 4, bar - first, duration)
            else:
                phase = 2 * np.pi * pitch * t
                tone = sum(gain * np.sin(k * phase + k * i) for k, gain in
                           enumerate((0, .6, .39, .11, .19, .042, .036, .018, .016)))
                tone *= .49 if bar >= first else .95
            env = np.minimum(1., t / (.17 if singer else .046))
            env *= np.clip((duration - t) / (.29 if singer else .108), 0., 1.)
            samples[start:start + len(t)] += tone * env
    write_clip(name, samples)


def write_clip(name, samples):
    # Sparse reflections from the nave, with an attenuated, low-passed tail.
    dry = samples.copy()
    for delay in (.046, .083, .131, .17, .214, .285, .362, .455, .565, .7, .91):
        shift = round(RATE * delay)
        dry[1:] = (dry[1:] + dry[:-1]) * .5
        samples[shift:] += .21 * np.exp(-3.55 * delay) * dry[:-shift]
    samples *= .82 / np.max(np.abs(samples))
    assert np.all(np.isfinite(samples)) and .055 < np.std(samples) < .32
    write_pcm(OUT / (name + ".wav"), samples)


def sob():
    # Two caught breaths and an unsteady exhale, close and dry behind the screen.
    rng = np.random.default_rng(488)
    t = np.arange(round(2.45 * RATE)) / RATE
    freq = np.fft.rfftfreq(len(t), 1 / RATE)
    spectrum = np.fft.rfft(rng.normal(size=len(t)))
    spectrum *= sum(gain * np.exp(-.5 * ((freq - centre) / width) ** 2)
                    for gain, centre, width in ((1., 790, 192), (.62, 1510, 320), (.19, 3250, 670)))
    air = np.fft.irfft(spectrum)
    catch = np.exp(-((t - .19) / .092) ** 2) + .79 * np.exp(-((t - .51) / .11) ** 2)
    release = np.clip((t - .71) * 5, 0, 1) * np.exp(-1.95 * np.maximum(0, t - .91))
    pitch = 119 + 46 * catch + 19 * release + 4 * np.sin(38 * t) + rng.normal(0, 3, len(t))
    phase = 2 * np.pi * np.cumsum(pitch) / RATE
    hum = sum(weight * np.sin(n * phase) for n, weight in enumerate((0, .44, .29, .15, .06, .08)))
    samples = air * (catch + .75 * release) + hum * (.46 * catch + .36 * release ** 2)
    samples *= np.clip(np.minimum(t, t[-1] - t) * 9, 0, 1)
    write_pcm(OUT / "ChurchSob.wav", samples * (.55 / np.max(np.abs(samples))))


def write_pcm(path, samples):
    with wave.open(str(path), "wb") as result:
        result.setparams((1, 2, RATE, len(samples), "NONE", "NONE"))
        result.writeframes(np.rint(samples * 32767.).astype("<i2").tobytes())


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    score("Introit", OPEN, 34, 3., 4)
    homily()
    sob()
    score("Recessional", CLOSE, 25, 3.5, 0)
