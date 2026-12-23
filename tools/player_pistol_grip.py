"""Pistol contact on the six production surfaces of either hand, in grip-local mm."""
import hashlib
import json

SHAPE = "PistolGrip"


def author(result, grip, side="R"):
    wrist, distal, across, normal = grip._frame(result, side)
    origin = wrist + distal * .060 + normal * .030

    def local(x, y, z):
        return origin + (distal * z - across * y - normal * x) * .001

    # The index lies along the frame. The other rows wrap the sloping front
    # strap at successively lower stations. Ends taper with the source mesh.
    profiles = (
        ((29, 25, 7), (28, 29, 23), (25, 30, 38), (24, 29, 46)),
        ((29, 8, 13), (22, 8, 34), (1, 7, 36), (-9, 6, 34)),
        ((29, -10, 10), (22, -10, 29), (3, -11, 32), (-6, -12, 31)),
        ((28, -27, 6), (23, -27, 21), (10, -28, 26), (3, -29, 27)),
        ((14, 25, -38), (-11, 33, -36), (-29, 37, -14)),
    )
    authored = {}
    for row in result.parts:
        obj = row.obj
        points, matrix = grip._source_points(result, obj)
        if obj.name == "GEO_Hand." + side:
            target = []
            for p in points:
                offset = (p - origin) * 1000
                x, y, z = -offset.dot(normal), -offset.dot(across), offset.dot(distal)
                # Keep the cuff seam fixed. Curl the heel behind the backstrap,
                # flatten the palm against the panel and stagger the knuckles.
                if z > -20:
                    x = max(19.2, x - 3)
                    y *= .94
                    if z > 0:
                        z += 4 + y * .13 - max(0, x - 33) * .30
                elif z > -55:
                    x = max(19, x - 9)
                    z += 5
                target.append(local(x, y, z))
        else:
            if "Finger" in obj.name:
                index = int(obj.name.split("Finger")[1][0])
                width, length = ((-.023, .033), (-.007, .042), (.009, .039), (.024, .030))[index]
                start = wrist + (distal * .052 + across * width) * 1.20
                end = start + (distal * length + normal * .004) * 1.20
            else:
                index = 4
                start = wrist + (distal * .018 - across * .022) * 1.12
                end = wrist + (distal * .055 - across * .041 + normal * .002) * 1.20
            centres = [local(*v) for v in profiles[index]]
            target = grip._bend(points, start, end, centres)
        # Extra shapes are deltas from the held index. Leave PistolGrip at full
        # weight so contact owners can reassert the grip without erasing a pull.
        if obj.name == "GEO_Finger0.R":
            for name, profile in (
                ("TriggerReady", ((29, 25, 7), (27, 29, 32), (17, 29, 49), (0, 28, 53.8))),
                ("TriggerPressed", ((29, 25, 7), (28, 29, 31), (17, 29, 45), (0, 28, 50.2))),
            ):
                bent = grip._bend(points, start, end, [local(*v) for v in profile])
                grip._shape(obj, matrix, [p + (b-a) for p, a, b in zip(points, target, bent)], name)
                authored[name] = [[round(v, 7) for v in point] for point in bent]
        if side == "L":
            # The cartridge is held along the thumb axis, between the two pads.
            if obj.name == "GEO_Finger0.L":
                pinch = ((29, 27, 3), (24, 29, 18), (17, 30, 28), (11, 30, 32))
            elif obj.name == "GEO_Thumb.L":
                pinch = ((23, 25, -38), (-9, 31, -12), (-13, 30, 31))
            else:
                pinch = None
            if pinch:
                shape = grip._bend(points, start, end, [local(*v) for v in pinch])
            else:
                shape = [a.lerp(matrix @ b.co, .55) for a, b in zip(points, obj.data.shape_keys.key_blocks["CylindricalGrip"].data)]
            grip._shape(obj, matrix, shape, "CartridgeGrip")
            authored["CartridgeGrip" + obj.name] = [[round(v, 7) for v in point] for point in shape]
        grip._shape(obj, matrix, target, SHAPE)
        authored[obj.name] = [[round(v, 7) for v in point] for point in target]
    if not set(grip._names(side)).issubset(authored):
        raise ValueError("Incomplete pistol hand")
    return hashlib.sha256(json.dumps(authored, sort_keys=True).encode()).hexdigest()
