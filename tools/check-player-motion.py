"""Compare 60 Hz Unity MovementContinuity replay CSVs (arguments in take order)."""
import csv
import math
import sys
from pathlib import Path

HZ = 60
BONES = ("root", "pelvis", "chest", "head", "boot.L", "boot.R", "grip.L", "grip.R", "camera")


def delta(samples):
    return [tuple((y-x)*HZ for x, y in zip(a, b)) for a, b in zip(samples, samples[1:])]


def rotation_delta(p, q):
    x, y, z, w = p
    a, b, c, d = q
    v = (a*w-d*x-b*z+c*y, b*w-d*y-c*x+a*z, c*w-d*z-a*y+b*x)
    s = math.hypot(*v)
    r = a*x+b*y+c*z+d*w
    k = math.degrees(2*math.atan2(s, abs(r)))*HZ/max(1e-12, s)
    return tuple(i*math.copysign(k, r) for i in v)


def check(path):
    with path.open(encoding="utf-8") as stream:
        data = [list(map(float, row)) for row in csv.reader(stream)]
    if len(data) != 14*HZ or any(len(row) < 69 or row[0] != i or
                                 not all(map(math.isfinite, row)) for i, row in enumerate(data)):
        raise ValueError(f"Incomplete take {path}")
    print(path)

    def extremes(values):
        order = sorted(range(len(values)), key=values.__getitem__)
        tail = order[-1]
        return f"{values[order[int(.95*len(order))]]:.2f}/{values[tail]:.2f}@{tail+len(data)-len(values)}"

    print("p95/max@frame. Speed m/s, angular speed change deg/s per frame, jerk m/s^3")
    for i, name in enumerate(BONES):
        j = 6+7*i
        velocity = delta([r[j:j+3] for r in data])
        angular = [rotation_delta(a[j+3:j+7], b[j+3:j+7]) for a,b in zip(data, data[1:])]
        print(name, extremes([math.hypot(*v) for v in velocity]),
              extremes([math.hypot(*v)/HZ for v in delta(angular)]),
              extremes([math.hypot(*v) for v in delta(delta(velocity))]))
    for key, values in (
        ("yaw speed", [r[2] for r in data]),
        ("pelvis height mm", [1000*(r[14]-r[7]) for r in data]),
        ("blend", [r[4] for r in data]),
        ("run", [r[5] for r in data]),
        ("camera distance mm", [1000*math.dist(r[62:65],r[6:9]) for r in data]),
    ):
        print(key, extremes([abs(a-b) for a,b in zip(values,values[1:])]))
    print("phase", extremes([abs((b[3]-a[3]+.5)%1-.5) for a,b in zip(data,data[1:])]))
    if len(data[0]) > 70:
        print("switches", [int(b[0]) for a,b in zip(data,data[1:]) if a[70] != b[70]])


if __name__ == "__main__":
    for argument in sys.argv[1:]:
        check(Path(argument))
