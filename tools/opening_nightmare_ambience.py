"""Render the valley bed and the station strike for the opening nightmare."""
import array
import math
from pathlib import Path
import random
import sys
import wave


def write_valley_hum(path):
    rate, seconds = 24000, 40
    count = rate * seconds
    rng = random.Random(305)
    noise = array.array("f", (rng.uniform(-1, 1) for _ in range(count)))
    samples = array.array("h")
    # Prime each noise filter with the loop's own tail.
    pressure = air = grit = 0.
    for i in range(-rate // 2, count):
        pressure += .013 * (noise[i] - pressure)
        air += .075 * (noise[i] - air)
        grit += .24 * (noise[i] - grit)
        if i < 0:
            continue
        turn = math.tau * i / count
        load = .76 + .14 * math.sin(turn * 2) + .07 * math.sin(turn * 3 + 1.6)
        # One vibrating structure: the faint overtones also carry the low hum on small speakers.
        motor = 1730 * turn + .38 * math.sin(turn) + .11 * math.sin(turn * 5)
        hum = load * (.40 * math.sin(motor) + .18 * math.sin(2 * motor + .3)
                      + .09 * math.sin(3 * motor + .7))
        draft = .5 + .5 * math.sin(turn * 2 + 1.2 * math.sin(turn))
        rubbing = max(0., math.sin(turn * 3 + 1.1 * math.sin(turn + .8))) ** 6
        air_noise = (.085 + .31 * draft * draft) * (air - pressure)
        sheet = rubbing * (.12 * (grit - air) + .027 * math.sin(8457 * turn + 4 * pressure))
        samples.append(round(32767 * (hum + air_noise + sheet)))
    if sys.byteorder != "little":
        samples.byteswap()
    with wave.open(str(path), "wb") as out:
        out.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        out.writeframes(samples.tobytes())


def write_station_strike(path):
    rate = 32000
    rng = random.Random(708)
    pcm = array.array("h")
    grain = 0.
    for i in range(rate):
        t = i / rate
        grain += .45 * (rng.uniform(-1, 1) - grain)
        hammer = .65 * grain * math.exp(-t*115)
        modes = ((86, .40, 10), (218, .23, 6), (532, .15, 5), (831, .09, 7), (1357, .045, 12))
        ring = sum(amp * math.exp(-t*decay) * math.sin(math.tau*hz*t) for hz, amp, decay in modes)
        envelope = min(1., t/.002) * min(1., (1.-t)/.045)
        pcm.append(round(28000 * math.tanh(hammer + ring) * envelope))
    if sys.byteorder != "little":
        pcm.byteswap()
    with wave.open(str(path), "wb") as out:
        out.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        out.writeframes(pcm.tobytes())


if __name__ == "__main__":
    folder = Path(__file__).resolve().parents[1] / "Assets/Resources/Home"
    write_valley_hum(folder / "OpeningValleyHum.wav")
    write_station_strike(folder / "OpeningStationStrike.wav")
