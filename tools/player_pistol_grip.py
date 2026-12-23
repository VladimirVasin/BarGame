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
        grip._shape(obj, matrix, target, SHAPE)
        authored[obj.name] = [[round(v, 7) for v in point] for point in target]
    if set(authored) != set(grip._names(side)):
        raise ValueError("Incomplete pistol hand")
    return hashlib.sha256(json.dumps(authored, sort_keys=True).encode()).hexdigest()
