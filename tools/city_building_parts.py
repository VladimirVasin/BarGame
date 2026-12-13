#!/usr/bin/env python3
"""Pure deterministic geometry recipes for the City building prototype catalog.

The module deliberately has no Blender dependency.  It owns the fixed-metre
source geometry and semantic opening/balcony metadata consumed by
``build-city-buildings-3d-model.py``.  Source coordinates are Blender metres:
X is right, +Y is the authored frontage direction and Z is up.
"""

from __future__ import annotations

import math
from dataclasses import dataclass
from typing import Iterable, Sequence

from interior_kit import door_frame, joint_box, panelled_leaf


Vec2 = tuple[float, float]
Vec3 = tuple[float, float, float]
Face = tuple[int, ...]

PART_ROLES = (
    "FacadePrimary",
    "FacadeSecondary",
    "Plinth",
    "Roof",
    "Metal",
    "WindowFrame",
    "WindowGlass",
)

_ROLE_SURFACE_CONTRACT = {
    "FacadePrimary": ("building_side_atlas_0_1", 0.0),
    "FacadeSecondary": ("building_side_atlas_0_1", 0.0),
    "Plinth": ("full_face_projected_0_1", 0.0),
    "Roof": ("world_metre_projected", 4.0),
    "Metal": ("world_metre_projected", 1.6),
    "WindowFrame": ("world_metre_projected", 0.8),
    "WindowGlass": ("per_window_face_projected_0_1", 0.0),
}


@dataclass(frozen=True)
class Geometry:
    vertices: tuple[Vec3, ...]
    faces: tuple[Face, ...]
    face_slot_ids: tuple[int, ...]


@dataclass(frozen=True)
class WindowSlot:
    slot_id: int
    side: str
    floor: int
    bay: int
    center_source: Vec3
    size_m: Vec2
    opening_kind: str = "Window"


@dataclass(frozen=True)
class BalconySlot:
    stable_id: str
    floor: int
    side: str
    door_slot_id: int
    deck_bounds_min_source: Vec3
    deck_bounds_max_source: Vec3
    npc_dock_source: Vec3
    outward_source: Vec3


@dataclass(frozen=True)
class FacadeAttachmentBounds:
    side: str
    bounds_min_source: Vec3
    bounds_max_source: Vec3


@dataclass(frozen=True)
class PartSpec:
    object_name: str
    role: str
    surface_kind: str
    uv_scheme: str
    meters_per_tile: float
    geometry: Geometry


@dataclass(frozen=True)
class PrototypeSpec:
    stable_id: str
    district: str
    grammar: str
    frontage_width_m: float
    depth_m: float
    height_m: float
    front_anchor_source: Vec3
    roof_attachment_bounds_min_source: Vec3
    roof_attachment_bounds_max_source: Vec3
    facade_attachment_bounds: tuple[FacadeAttachmentBounds, ...]
    window_slots: tuple[WindowSlot, ...]
    parts: tuple[PartSpec, ...]
    balcony_slots: tuple[BalconySlot, ...] = ()
    collision_bounds: tuple[tuple[Vec3, Vec3], ...] = ()
    task_light_anchor_source: Vec3 | None = None
    industrial_purpose: str = ""
    entrance_threshold_source: Vec3 | None = None


ENTRANCE_CLEAR_WIDTH = 1.4
ENTRANCE_CLEAR_HEIGHT = 2.4
ENTRANCE_DEPTH = 1.8


def residential_entrance_x(variant: int) -> float:
    # The through-passage keeps its full throat; the collective entrance
    # belongs to its left pier, not to the middle of the arch.
    return -3.6 if variant == 4 else 0.0


def split_entrance_solids(solids: tuple[tuple[Vec3, Vec3], ...],
                          threshold: Vec3) -> tuple[tuple[Vec3, Vec3], ...]:
    """Subtract the real vestibule from the same solids used by navigation."""
    x, front, _ = threshold
    left, right = x - ENTRANCE_CLEAR_WIDTH * .5, x + ENTRANCE_CLEAR_WIDTH * .5
    back = front - ENTRANCE_DEPTH
    result = []
    for low, high in solids:
        if high[0] <= left or low[0] >= right or high[1] <= back or low[2] >= ENTRANCE_CLEAR_HEIGHT:
            result.append((low, high))
            continue
        # Disjoint left/right/back walls and overhead lintel. Keep their order
        # stable: the C# provider uses this same metre-authored decomposition.
        if low[0] < left:
            result.append((low, (left, high[1], high[2])))
        if high[0] > right:
            result.append(((right, low[1], low[2]), high))
        a, b = max(left, low[0]), min(right, high[0])
        if low[1] < back:
            result.append(((a, low[1], low[2]), (b, back, high[2])))
        result.append(((a, back, ENTRANCE_CLEAR_HEIGHT), (b, high[1], high[2])))
    return tuple(result)


def kit_geometry(item, offset: Vec3, turn: float = 0.0) -> Geometry:
    """Reuse the metre kit in this catalog's +Y-front source frame."""
    vertices, faces = item
    c, s = math.cos(turn), math.sin(turn)
    transformed = tuple((offset[0] + c * x - s * y,
                         offset[1] + s * x + c * y, offset[2] + z)
                        for x, y, z in vertices)
    return Geometry(transformed, tuple(tuple(face) for face in faces), (0,) * len(faces))


def empty() -> Geometry:
    return Geometry((), (), ())


def combine(*geometries: Geometry) -> Geometry:
    vertices: list[Vec3] = []
    faces: list[Face] = []
    slot_ids: list[int] = []
    for geometry in geometries:
        offset = len(vertices)
        vertices.extend(geometry.vertices)
        faces.extend(tuple(index + offset for index in face)
                     for face in geometry.faces)
        slot_ids.extend(geometry.face_slot_ids)
    return Geometry(tuple(vertices), tuple(faces), tuple(slot_ids))


def merge(geometries: Iterable[Geometry]) -> Geometry:
    return combine(*tuple(geometries))


def box(center: Vec3, size: Vec3, slot_id: int = 0) -> Geometry:
    cx, cy, cz = center
    hx, hy, hz = (value * 0.5 for value in size)
    vertices = (
        (cx - hx, cy - hy, cz - hz),
        (cx + hx, cy - hy, cz - hz),
        (cx + hx, cy + hy, cz - hz),
        (cx - hx, cy + hy, cz - hz),
        (cx - hx, cy - hy, cz + hz),
        (cx + hx, cy - hy, cz + hz),
        (cx + hx, cy + hy, cz + hz),
        (cx - hx, cy + hy, cz + hz),
    )
    faces = (
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 1, 5, 4),
        (1, 2, 6, 5),
        (2, 3, 7, 6),
        (3, 0, 4, 7),
    )
    return Geometry(vertices, faces, (slot_id,) * len(faces))


_BOX_FACE_NAMES = (
    "Bottom",
    "Top",
    "Rear",
    "Right",
    "Front",
    "Left",
)


def trim_box(center: Vec3, size: Vec3, width: float = .014) -> Geometry:
    """Relieve exposed details while the building's exact solids own contact."""
    vertices, faces = joint_box(center, size, width)
    return Geometry(tuple(vertices), tuple(faces), (0,) * len(faces))


def box_without_faces(
    center: Vec3,
    size: Vec3,
    omitted_faces: Iterable[str],
    slot_id: int = 0,
) -> Geometry:
    """Build a box whose named flush-join faces are deliberately open.

    A joined mass needs only one face at a shared plane.  Keeping the face on
    both source boxes creates equal-depth fragments after export, because
    ``merge`` concatenates geometry rather than performing a boolean union.
    """

    omitted = frozenset(omitted_faces)
    unknown = omitted.difference(_BOX_FACE_NAMES)
    if unknown:
        raise ValueError(f"Unknown box faces: {sorted(unknown)}")

    geometry = box(center, size, slot_id)
    kept_indices = tuple(
        index for index, name in enumerate(_BOX_FACE_NAMES)
        if name not in omitted)
    return Geometry(
        geometry.vertices,
        tuple(geometry.faces[index] for index in kept_indices),
        tuple(geometry.face_slot_ids[index] for index in kept_indices))


def gable_roof(
    center_xy: Vec2,
    width: float,
    depth: float,
    eave_z: float,
    ridge_z: float,
) -> Geometry:
    cx, cy = center_xy
    left, right = cx - width * 0.5, cx + width * 0.5
    rear, front = cy - depth * 0.5, cy + depth * 0.5
    vertices = (
        (left, rear, eave_z),
        (right, rear, eave_z),
        (cx, rear, ridge_z),
        (left, front, eave_z),
        (right, front, eave_z),
        (cx, front, ridge_z),
    )
    faces = (
        (0, 3, 4, 1),
        (0, 2, 5, 3),
        (2, 1, 4, 5),
        (0, 1, 2),
        (3, 5, 4),
    )
    return Geometry(vertices, faces, (0,) * len(faces))


def shed_roof(
    center_xy: Vec2,
    width: float,
    depth: float,
    low_z: float,
    high_z: float,
    high_on_right: bool,
) -> Geometry:
    cx, cy = center_xy
    left, right = cx - width * 0.5, cx + width * 0.5
    rear, front = cy - depth * 0.5, cy + depth * 0.5
    low_top_z = low_z + 0.30
    left_top = high_z if not high_on_right else low_top_z
    right_top = high_z if high_on_right else low_top_z
    vertices = (
        (left, rear, low_z),
        (right, rear, low_z),
        (right, rear, right_top),
        (left, rear, left_top),
        (left, front, low_z),
        (right, front, low_z),
        (right, front, right_top),
        (left, front, left_top),
    )
    faces = (
        (0, 4, 5, 1),
        (3, 2, 6, 7),
        (0, 1, 2, 3),
        (4, 7, 6, 5),
        (0, 3, 7, 4),
        (1, 5, 6, 2),
    )
    return Geometry(vertices, faces, (0,) * len(faces))


def pyramid_roof(
    center_xy: Vec2,
    width: float,
    depth: float,
    eave_z: float,
    peak_z: float,
) -> Geometry:
    cx, cy = center_xy
    hx, hy = width * 0.5, depth * 0.5
    vertices = (
        (cx - hx, cy - hy, eave_z),
        (cx + hx, cy - hy, eave_z),
        (cx + hx, cy + hy, eave_z),
        (cx - hx, cy + hy, eave_z),
        (cx, cy, peak_z),
    )
    faces = (
        (0, 3, 2, 1),
        (0, 1, 4),
        (1, 2, 4),
        (2, 3, 4),
        (3, 0, 4),
    )
    return Geometry(vertices, faces, (0,) * len(faces))


def cylinder_z(
    center_xy: Vec2,
    bottom_z: float,
    top_z: float,
    radius: float,
    sides: int = 8,
    slot_id: int = 0,
) -> Geometry:
    cx, cy = center_xy
    vertices: list[Vec3] = []
    for z in (bottom_z, top_z):
        for side in range(sides):
            angle = side / sides * math.tau
            vertices.append((cx + math.cos(angle) * radius,
                             cy + math.sin(angle) * radius, z))
    faces: list[Face] = [tuple(reversed(range(sides))),
                         tuple(range(sides, sides * 2))]
    for side in range(sides):
        following = (side + 1) % sides
        faces.append((side, following, sides + following, sides + side))
    return Geometry(tuple(vertices), tuple(faces), (slot_id,) * len(faces))


def facade_panel(
    side: str,
    center: Vec3,
    width: float,
    height: float,
    outward_offset: float,
    slot_id: int,
) -> Geometry:
    x, y, z = center
    half_w, half_h = width * 0.5, height * 0.5
    if side == "Front":
        y += outward_offset
        vertices = ((x - half_w, y, z - half_h),
                    (x - half_w, y, z + half_h),
                    (x + half_w, y, z + half_h),
                    (x + half_w, y, z - half_h))
    elif side == "Rear":
        y -= outward_offset
        vertices = ((x - half_w, y, z - half_h),
                    (x + half_w, y, z - half_h),
                    (x + half_w, y, z + half_h),
                    (x - half_w, y, z + half_h))
    elif side == "Right":
        x += outward_offset
        vertices = ((x, y - half_w, z - half_h),
                    (x, y + half_w, z - half_h),
                    (x, y + half_w, z + half_h),
                    (x, y - half_w, z + half_h))
    elif side == "Left":
        x -= outward_offset
        vertices = ((x, y - half_w, z - half_h),
                    (x, y - half_w, z + half_h),
                    (x, y + half_w, z + half_h),
                    (x, y + half_w, z - half_h))
    else:
        raise ValueError(f"Unsupported facade side {side!r}.")
    return Geometry(vertices, ((0, 1, 2, 3),), (slot_id,))


def window_geometry(
    slots: Sequence[WindowSlot], *, profiled: bool = False,
) -> tuple[Geometry, Geometry]:
    frame_parts: list[Geometry] = []
    glass_parts: list[Geometry] = []
    for slot in slots:
        width, height = slot.size_m
        bar = min(0.14, width * 0.14, height * 0.10)
        glass_parts.append(facade_panel(
            slot.side, slot.center_source, width - bar * 1.35,
            height - bar * 1.35, 0.018, slot.slot_id))
        depth = .030
        if profiled and slot.side == "Front" and slot.opening_kind == "Window":
            # Keep original glass and operable leaves. Flare the exterior lip
            # into the wall and turn the inner bevel back onto the glazing.
            depth = .049 + .010 * ((slot.floor + slot.bay * 2) % 3)
            for inner in (False, True):
                inset = bar if inner else 0.
                back = inset + (.014 if inner else -.014)
                lip = facade_panel(slot.side, slot.center_source, width - 2*inset,
                                   height - 2*inset, depth, slot.slot_id)
                seat = facade_panel(slot.side, slot.center_source, width - 2*back,
                                    height - 2*back, .018 if inner else .0, slot.slot_id)
                quads = tuple((i, i+4, (i+1)%4+4, (i+1)%4) for i in range(4))
                if inner:
                    quads = tuple(q[::-1] for q in quads)
                frame_parts.append(Geometry(lip.vertices + seat.vertices, quads, (slot.slot_id,)*4))
        horizontal_width = width
        vertical_height = max(0.05, height - bar * 2.0)
        if slot.side in {"Front", "Rear"}:
            cx, cy, cz = slot.center_source
            for offset_x in (-width * 0.5 + bar * 0.5,
                             width * 0.5 - bar * 0.5):
                frame_parts.append(facade_panel(
                    slot.side, (cx + offset_x, cy, cz), bar,
                    vertical_height, depth, slot.slot_id))
            for offset_z in (-height * 0.5 + bar * 0.5,
                             height * 0.5 - bar * 0.5):
                frame_parts.append(facade_panel(
                    slot.side, (cx, cy, cz + offset_z),
                    horizontal_width, bar, depth, slot.slot_id))
        else:
            cx, cy, cz = slot.center_source
            for offset_y in (-width * 0.5 + bar * 0.5,
                             width * 0.5 - bar * 0.5):
                frame_parts.append(facade_panel(
                    slot.side, (cx, cy + offset_y, cz), bar,
                    vertical_height, depth, slot.slot_id))
            for offset_z in (-height * 0.5 + bar * 0.5,
                             height * 0.5 - bar * 0.5):
                frame_parts.append(facade_panel(
                    slot.side, (cx, cy, cz + offset_z),
                    horizontal_width, bar, depth, slot.slot_id))
    return merge(frame_parts), merge(glass_parts)


def slots_for_grid(
    start_id: int,
    side: str,
    fixed_coordinate: float,
    bays: Sequence[float],
    floor_heights: Sequence[float],
    size_m: Vec2,
    floor_offset: int = 0,
    bay_offset: int = 0,
    opening_kind: str = "Window",
) -> tuple[WindowSlot, ...]:
    slots: list[WindowSlot] = []
    next_id = start_id
    for floor, height in enumerate(floor_heights, start=floor_offset):
        for bay, horizontal in enumerate(bays, start=bay_offset):
            center = ((horizontal, fixed_coordinate, height)
                      if side in {"Front", "Rear"}
                      else (fixed_coordinate, horizontal, height))
            slots.append(WindowSlot(
                next_id, side, floor, bay, center, size_m, opening_kind))
            next_id += 1
    return tuple(slots)


def facade_bounds(
    width: float,
    depth: float,
    height: float,
) -> tuple[FacadeAttachmentBounds, ...]:
    half_w, half_d = width * 0.5, depth * 0.5
    return (
        FacadeAttachmentBounds(
            "Front", (-half_w + 0.25, half_d - 0.20, 0.5),
            (half_w - 0.25, half_d, height - 0.5)),
        FacadeAttachmentBounds(
            "Rear", (-half_w + 0.25, -half_d, 0.5),
            (half_w - 0.25, -half_d + 0.20, height - 0.5)),
        FacadeAttachmentBounds(
            "Left", (-half_w, -half_d + 0.25, 0.5),
            (-half_w + 0.20, half_d - 0.25, height - 0.5)),
        FacadeAttachmentBounds(
            "Right", (half_w - 0.20, -half_d + 0.25, 0.5),
            (half_w, half_d - 0.25, height - 0.5)),
    )


def parts_for(
    stable_id: str,
    role_geometry: dict[str, Geometry],
    metal_meters_per_tile: float,
) -> tuple[PartSpec, ...]:
    parts: list[PartSpec] = []
    for role in PART_ROLES:
        uv_scheme, meters_per_tile = _ROLE_SURFACE_CONTRACT[role]
        if role == "Metal":
            meters_per_tile = metal_meters_per_tile
        parts.append(PartSpec(
            f"{stable_id}__{role}",
            role,
            role,
            uv_scheme,
            meters_per_tile,
            role_geometry[role]))
    return tuple(parts)


def prism(polygon: Sequence[Vec2], bottom: float, top: float) -> Geometry:
    """Extrude a counterclockwise footprint without internal or doubled walls."""
    count = len(polygon)
    signed_area = sum(polygon[index][0] * polygon[(index + 1) % count][1] -
                      polygon[(index + 1) % count][0] * polygon[index][1]
                      for index in range(count)) * 0.5
    if signed_area <= 0.0 or top <= bottom:
        raise ValueError("Authored prism must have positive signed volume and outward winding.")
    vertices = tuple((x, y, z) for z in (bottom, top) for x, y in polygon)
    faces = [tuple(reversed(range(count))), tuple(range(count, count * 2))]
    faces.extend((index, (index + 1) % count,
                  (index + 1) % count + count, index + count)
                 for index in range(count))
    return Geometry(vertices, tuple(faces), (0,) * len(faces))


def open_balcony_reveals(shell: Geometry, front: float, doors: Sequence[WindowSlot]) -> Geometry:
    """Cut the flat facade, retaining the authored bevels and the lower entrance."""
    intact, inserts = [], []
    for face in shell.faces:
        vertices = [shell.vertices[i] for i in face]
        if len(face) != 4 or not all(abs(y - front) < 1e-6 for _, y, _ in vertices):
            intact.append(face)
            continue
        x0, x1 = min(v[0] for v in vertices), max(v[0] for v in vertices)
        z0, z1 = min(v[2] for v in vertices), max(v[2] for v in vertices)
        overlaps = [(d.center_source[0] - .36, d.center_source[0] + .36,
                     d.center_source[2] - 1.1, d.center_source[2] + 1.06) for d in doors
                    if x0 < d.center_source[0] + .36 and x1 > d.center_source[0] - .36
                    and z0 < d.center_source[2] + 1.06 and z1 > d.center_source[2] - 1.1]
        if not overlaps:
            intact.append(face)
            continue
        cuts = sorted({x0, x1, *(max(x0, min(x1, x)) for box in overlaps for x in box[:2])})
        for a, b in zip(cuts, cuts[1:]):
            middle = (a+b)*.5
            bottom = z0
            for left, right, sill, head in sorted(overlaps, key=lambda box: box[2]):
                if not left < middle < right:
                    continue
                if sill > bottom:
                    inserts.append(facade_panel("Front", (middle, front, (sill+bottom)*.5), b-a, sill-bottom, 0, 0))
                bottom = max(bottom, head)
            if z1 > bottom:
                inserts.append(facade_panel("Front", (middle, front, (z1+bottom)*.5), b-a, z1-bottom, 0, 0))
    return merge([Geometry(shell.vertices, tuple(intact), (0,)*len(intact)), *inserts])


def cut_balcony_room(solids, x, front, floor):
    # A narrow masonry throat opens into a wider room behind the right jamb.
    # Keep the same partition order as the Unity logical collider builder.
    for left, right, back, edge in ((x - .36, x + .36, front - .40, front),
                                     (x - .55, x + 1.65, front - 1.65, front - .40)):
        result = []
        for low, high in solids:
            a, b = max(left, low[0]), min(right, high[0])
            c, d = max(back, low[1]), min(edge, high[1])
            e, f = max(floor, low[2]), min(floor + 2.16, high[2])
            if b - a < 1e-5 or d - c < 1e-5 or f - e < 1e-5:
                result.append((low, high))
                continue
            pieces = ((low, (high[0], high[1], e)), ((low[0], low[1], f), high),
                      ((low[0], low[1], e), (a, high[1], f)), ((b, low[1], e), (high[0], high[1], f)),
                      ((a, low[1], e), (b, c, f)), ((a, d, e), (b, high[1], f)))
            result.extend((p, q) for p, q in pieces if all(v-u > 1e-5 for u, v in zip(p, q)))
        solids = result
    return tuple(solids)


def balcony_room(x, front, floor):
    # Inside-facing lining follows the actual void. Ease each exposed corner,
    # leave the mouth open, and join floor/ceiling to the existing deck datum.
    outline = ((-.37, 0.), (-.36, -.018), (-.36, -.39), (-.37, -.40),
               (-.54, -.40), (-.55, -.41), (-.55, -1.64), (-.54, -1.65),
               (1.64, -1.65), (1.65, -1.64), (1.65, -.41), (1.64, -.40),
               (.37, -.40), (.36, -.39), (.36, -.018), (.37, 0.))
    n = len(outline)
    vertices = tuple((x + dx, front + dy, floor + h)
                     for h in (0., 2.16) for dx, dy in outline)
    faces = [tuple(range(n)), tuple(reversed(range(n, 2*n)))]
    faces.extend((i, i+n, i+1+n, i+1) for i in range(n-1))
    return Geometry(vertices, tuple(faces), (0,) * len(faces))


def facade_prism(polygon: Sequence[Vec2], bottom: float, top: float) -> Geometry:
    """Ease the exposed convex arrises while retaining each face's datum."""
    outline = []
    for index, corner in enumerate(polygon):
        previous, following = polygon[index - 1], polygon[(index + 1) % len(polygon)]
        a = (previous[0] - corner[0], previous[1] - corner[1])
        b = (following[0] - corner[0], following[1] - corner[1])
        if a[0] * b[1] - a[1] * b[0] >= -1e-8 or abs(a[0] * b[0] + a[1] * b[1]) > 1e-8:
            outline.append(corner)
            continue
        length_a, length_b = math.hypot(*a), math.hypot(*b)
        radius = min(.052, .18 * length_a, .18 * length_b)
        for step in range(5):
            angle = step * math.pi / 8
            da, db = radius * (1 - math.sin(angle)), radius * (1 - math.cos(angle))
            outline.append(tuple(corner[axis] + da * a[axis] / length_a + db * b[axis] / length_b
                                 for axis in range(2)))
    return prism(outline, bottom, top)


def collision_bounds_for(prototype: PrototypeSpec) -> tuple[tuple[Vec3, Vec3], ...]:
    """Use authored solids, excluding thin ground skins and the open courtyards."""
    if prototype.collision_bounds:
        return prototype.collision_bounds
    geometry = next(part.geometry for part in prototype.parts
                    if part.role == "FacadePrimary")
    adjacency = [set() for _ in geometry.vertices]
    for face in geometry.faces:
        for vertex in face:
            adjacency[vertex].update(face)
    remaining = set(range(len(geometry.vertices)))
    solids = []
    while remaining:
        pending = [min(remaining)]
        component = set()
        while pending:
            vertex = pending.pop()
            if vertex in component:
                continue
            component.add(vertex)
            pending.extend(adjacency[vertex] - component)
        remaining.difference_update(component)
        low = tuple(min(geometry.vertices[index][axis] for index in component)
                    for axis in range(3))
        high = tuple(max(geometry.vertices[index][axis] for index in component)
                     for axis in range(3))
        if high[2] - low[2] > 0.5:
            solids.append((low, high))
    return tuple(solids)


def coastal_prototype(district: str, variant: int) -> PrototypeSpec:
    """Compact coastal families: three-to-five residential storeys and low working sheds.

    The twenty stable catalog IDs remain a compatibility boundary; production
    uses Residential and Industrial. Former district styles share this rebuilt
    metre-authored fabric instead of retaining a tall night-time city.
    """
    prefixes = {"OldTown": "old-town", "Residential": "residential",
                "Industrial": "industrial", "Nightlife": "nightlife"}
    compact = variant == 1
    wing = variant == 5
    corner = variant == 3
    passage = variant == 4
    heights = {
        "OldTown": (13.4, 15.8, 12.8, 15.8, 10.0),
        "Residential": (13.4, 15.8, 12.8, 15.8, 10.0),
        "Industrial": (8.6, 7.8, 8.4, 7.8, 6.0),
        "Nightlife": (15.8, 12.8, 15.8, 12.8, 10.0),
    }
    height = heights[district][variant - 1]
    # The compact residential pair seats the fixed arch kit on its measured
    # 11.602 m common side facade; retain that native metre datum city-wide.
    width, depth = ((10.0, 6.0) if wing else (15.0, 14.0) if corner else
                    (11.602, 11.602) if compact and district == "Residential" else
                    (12.5, 12.0) if compact and district == "Nightlife" else
                    (14.0, 13.5) if compact else (15.5, 11.5))
    stable_id = f"{prefixes[district]}-prototype-{variant:02d}"
    half_w, half_d = width * 0.5, depth * 0.5
    front_y = half_d - (1.2 if district == "Residential" else 0.0)
    wing_width = 5.0
    inner_x = -half_w + wing_width
    body_top = height - (1.2 if district != "Industrial" else
                         2.0 if compact else 1.2)
    passage_width = 3.6
    passage_top = 4.2 if district == "Industrial" else 3.2
    if corner:
        polygon = ((-half_w, -half_d), (inner_x, -half_d),
                   (inner_x, 0.0), (half_w, 0.0),
                   (half_w, front_y), (-half_w, front_y))
        solids = (((-half_w, 0.0, 0.0), (half_w, front_y, body_top)),
                  ((-half_w, -half_d, 0.0), (inner_x, 0.0, body_top)))
    else:
        polygon = ((-half_w, -half_d), (half_w, -half_d),
                   (half_w, front_y), (-half_w, front_y))
        solids = (((-half_w, -half_d, 0.0),
                   (half_w, front_y, body_top)),)
    if passage:
        left = ((-half_w, -half_d), (-passage_width * 0.5, -half_d),
                (-passage_width * 0.5, front_y), (-half_w, front_y))
        right = ((passage_width * 0.5, -half_d), (half_w, -half_d),
                 (half_w, front_y), (passage_width * 0.5, front_y))
        # Lower wings plus one continuous upper body leave a genuine open
        # throat, including the soffit; no painted rectangle hides a wall.
        facade_primary = merge((facade_prism(left, 0.0, passage_top),
            facade_prism(right, 0.0, passage_top), facade_prism(polygon, passage_top, body_top)))
        solids = (((-half_w, -half_d, 0.0),
                   (-passage_width * 0.5, front_y, passage_top)),
                  ((passage_width * 0.5, -half_d, 0.0),
                   (half_w, front_y, passage_top)),
                  ((-half_w, -half_d, passage_top), (half_w, front_y, body_top)))
        pier_width = half_w - passage_width * 0.5
        plinth = merge(trim_box((sign * (half_w + passage_width * 0.5) * 0.5,
                           front_y - 0.085, 0.35),
                          (pier_width - 0.08, 0.24, 0.7)) for sign in (-1, 1))
        secondary = [trim_box((sign * (half_w + passage_width * 0.5) * 0.5,
                          front_y - 0.055, 2.6),
                         (pier_width - 0.08, 0.24, 0.28)) for sign in (-1, 1)]
    else:
        facade_primary = facade_prism(polygon, 0.0, body_top)
        plinth = trim_box((0.0, front_y - 0.085, 0.35), (width - 0.08, 0.24, 0.7))
        secondary = [trim_box((0.0, front_y - 0.055, 2.6),
                         (width - 0.08, 0.24, 0.28))]
    entrance = None
    entrance_metal = []
    if district == "Residential":
        entrance_x = residential_entrance_x(variant)
        entrance = (entrance_x, front_y, 0.0)
        opening_half, opening_head = .82, 2.52
        back_y = front_y - ENTRANCE_DEPTH

        def vestibule_outline(outline):
            result = []
            for index, point in enumerate(outline):
                following = outline[(index + 1) % len(outline)]
                result.append(point)
                if point[1] == front_y and following[1] == front_y and point[0] > entrance_x > following[0]:
                    result.extend(((entrance_x + opening_half, front_y),
                                   (entrance_x + opening_half, back_y),
                                   (entrance_x - opening_half, back_y),
                                   (entrance_x - opening_half, front_y)))
            return tuple(result)

        if passage:
            facade_primary = merge((facade_prism(vestibule_outline(left), 0.0, opening_head),
                facade_prism(left, opening_head, passage_top), facade_prism(right, 0.0, passage_top),
                facade_prism(polygon, passage_top, body_top)))
        else:
            facade_primary = merge((facade_prism(vestibule_outline(polygon), 0.0, opening_head),
                                    facade_prism(polygon, opening_head, body_top)))
        solids = split_entrance_solids(solids, entrance)
        # Split the plinth rather than painting a door over a continuous base.
        plinth_pieces = []
        intervals = ((-half_w + .04, -1.84), (1.84, half_w - .04)) if passage else ((-half_w + .04, half_w - .04),)
        for a, b in intervals:
            for start, end in ((a, min(b, entrance_x - .86)), (max(a, entrance_x + .86), b)):
                if end > start:
                    plinth_pieces.append(trim_box(((start + end) * .5, front_y - .085, .35),
                                            (end - start, .24, .7)))
        # The vestibule floor is exactly the imported ground datum, matching
        # the continuous approach. Its four edges have no raised threshold.
        floor = Geometry(((entrance_x - opening_half, back_y, 0.),
                          (entrance_x + opening_half, back_y, 0.),
                          (entrance_x + opening_half, front_y + .04, 0.),
                          (entrance_x - opening_half, front_y + .04, 0.)), ((0, 1, 2, 3),), (0,))
        plinth = merge((*plinth_pieces, floor))
        secondary = [Geometry(tuple((x, y, z + .1) for x, y, z in item.vertices),
                              item.faces, item.face_slot_ids) for item in secondary]
        entrance_metal.extend((kit_geometry(door_frame(ENTRANCE_CLEAR_WIDTH,
            ENTRANCE_CLEAR_HEIGHT, .22, jamb=.09, chamfer=.012), (entrance_x, front_y + .02, 0.)),
            # Hinged at the mouth and parked against the left reveal, so the
            # leaf visibly swings into a real volume rather than into a wall.
            kit_geometry(panelled_leaf(1.30, 2.30, .055, panels=0),
                         (entrance_x - .76, front_y - .08, .02), -math.pi * .5),
            kit_geometry(panelled_leaf(1.1, 2.12, .07, panels=0),
                         (entrance_x - .55, back_y + .05, 0.))))
        entrance_metal.append(trim_box((entrance_x - .68, front_y - 1.12, 1.05), (.09, .12, .045)))
    if district == "OldTown":
        roof = (merge((gable_roof((0.0, front_y * 0.5), width, front_y,
                                 body_top, height),
                       gable_roof((-half_w + wing_width * 0.5, -half_d * 0.5),
                                  wing_width, half_d, body_top, height - 0.6)))
                if corner else gable_roof((0.0, (front_y - half_d) * 0.5),
                    width, front_y + half_d, body_top, height))
    elif district == "Industrial" and not corner:
        roof = shed_roof((0.0, (front_y - half_d) * 0.5), width,
                         front_y + half_d, body_top, height, high_on_right=True)
    elif district == "Industrial":
        roof = facade_prism(polygon, body_top, height)
    elif district == "Residential":
        # A low slate stairhead and a real flat roof retain a bed for the
        # canonical greenhouse/laundry instead of stranding them on a slope.
        stair_x = -half_w + 2.5
        stair_y = front_y * .5 if corner else -half_d + 2.0
        roof = merge((facade_prism(polygon, body_top, body_top + .18),
                      trim_box((stair_x, stair_y, body_top + .45), (2.2, 2.8, .54)),
                      gable_roof((stair_x, stair_y), 2.2, 2.8,
                                 body_top + .72, height)))
    else:
        roof = gable_roof((0.0, (front_y - half_d) * .5), width,
                          front_y + half_d, body_top, height)
    if district == "Industrial":
        # A continuous lintel stripe sits above the loading-gate surround.
        secondary = [trim_box((0.0, front_y - 0.055, 4.85),
                         (width - 0.08, 0.24, 0.28))]
    metal = [cylinder_z((-half_w + 0.35, -half_d + 0.4),
                        body_top, height - 0.10, 0.14, 8)]
    metal.extend(entrance_metal)
    # Water runs and patched entrance hardware follow actual building joints.
    # All stay inside the metre envelope and keep the public pavement clear.
    for drain_x in (-half_w + .18, half_w - .18):
        metal.append(trim_box((drain_x, front_y + .02, body_top * .5),
                         (.075, .10, body_top - .4)))
    for floor_band in (2.8, 5.6, 8.4, 11.2):
        if district != "Industrial" and floor_band + .2 < body_top:
            spans = [(-half_w + .06, half_w - .06)]
            if district == "Residential" and floor_band == 2.8:
                for door_x in (-width*.28-.48, width*.28-.48):
                    spans = [(a, b) for left, right in spans
                             for a, b in ((left, min(right, door_x-.375)), (max(left, door_x+.375), right)) if b > a]
            for left, right in spans:
                secondary.append(trim_box(((left+right)*.5, front_y - .055, floor_band + .12),
                                          (right-left, .24, .12)))
    slots: list[WindowSlot] = []
    balconies: list[BalconySlot] = []
    if district == "Residential":
        # Each deck is paired with its own door and neighbouring apartment pane.
        # The front is recessed by the exact 1.2 m deck depth, so no balcony
        # escapes the fixed envelope or consumes a pavement clearance.
        centers = (-width * 0.28, width * 0.28)
        deck_levels = tuple(level for level in (2.8, 5.6, 8.4, 11.2)
                            if level + 2.2 < body_top)
        for floor, deck_level in enumerate(deck_levels, start=1):
            for group, center_x in enumerate(centers):
                door_x, pane_x = center_x - 0.48, center_x + 0.48
                door_id = len(slots) + 1
                slots.append(WindowSlot(door_id, "Front", floor, group * 2,
                    (door_x, front_y, deck_level + 1.1), (0.82, 2.2), "BalconyDoor"))
                slots.append(WindowSlot(len(slots) + 1, "Front", floor, group * 2 + 1,
                    (pane_x, front_y, deck_level + 1.425), (0.72, 1.55)))
                low = (center_x - 1.25, front_y, deck_level - 0.18)
                high = (center_x + 1.25, half_d, deck_level)
                balconies.append(BalconySlot(
                    f"{stable_id}-front-{group}-floor-{floor:02d}", floor,
                    "Front", door_id, low, high,
                    (center_x, front_y + 0.68, deck_level), (0.0, 1.0, 0.0)))
                secondary.append(box((center_x, front_y + 0.6, deck_level - 0.09),
                                     (2.5, 1.2, 0.18)))
                for rail_x in (center_x - 1.21, center_x + 1.21):
                    metal.append(box((rail_x, half_d - 0.04, deck_level + 0.51),
                                     (0.06, 0.06, 1.02)))
                    metal.append(box((rail_x, front_y + 0.6, deck_level + 0.95),
                                     (0.05, 1.12, 0.06)))
                metal.append(box((center_x, half_d - 0.04, deck_level + 0.96),
                                 (2.42, 0.05, 0.06)))
        slots.extend(slots_for_grid(len(slots) + 1, "Front", front_y,
            tuple(value for center in centers for value in (center - 0.48, center + 0.48)
                  if abs(value - entrance[0]) > .82 + .36 + .03),
            (1.6,), (0.72, 1.55)))
    else:
        floor_heights = ((2.1, 5.1, 8.1, 11.1) if district == "OldTown"
                         else (5.6,) if district == "Industrial"
                         else (1.9, 4.9, 7.9, 10.9, 13.9, 16.9, 19.9, 22.9))
        opening = ((1.05, 1.75) if district == "OldTown" else
                   (1.5, 1.35) if district == "Industrial" else (1.0, 1.9))
        floor_heights = tuple(level for level in floor_heights
                              if level + opening[1] * 0.5 < body_top)
        if district == "Industrial" and not floor_heights:
            floor_heights = (body_top - 1.0,)
        bays = tuple(width * fraction for fraction in
                     ((0.18, 0.36) if district == "Industrial" else
                      (-0.36, -0.18, 0.18, 0.36) if passage else
                      (-0.36, -0.18, 0.0, 0.18, 0.36)))
        slots.extend(slots_for_grid(1, "Front", front_y, bays, floor_heights, opening))
        # Front trim follows real storeys; the back remains a quieter service face.
        if district == "OldTown":
            for level in (3.7, 9.7):
                secondary.append(trim_box((0.0, front_y - 0.055, level),
                                     (width - 0.08, 0.24, 0.24)))
        elif district == "Industrial":
            secondary.append(trim_box((-width * 0.26, front_y - 0.08, 3.0),
                                 (4.0, 0.24, 3.0)))
            for level in (4.5, 6.8):
                if level + .05 >= height:
                    continue
                metal.append(trim_box((0.0, front_y + 0.045, level),
                                 (width - 0.7, 0.05, 0.09)))
        else:
            secondary.append(trim_box((width * 0.25, front_y - 0.055, 5.0),
                                 (3.0, 0.24, 1.1)))
            for level in (6.2, 12.2, 18.2):
                if level + .2 < body_top:
                    metal.append(trim_box((half_w - 0.3, 1.2, level),
                                     (0.12, 1.8, 0.08)))
    rear_low, rear_high = (-half_w, inner_x) if corner else (-half_w, half_w)
    rear_bay_count = 2 if corner else (5 if district == "Residential" else 4)
    rear_bays = tuple(rear_low + (index + 0.5) * (rear_high - rear_low) / rear_bay_count
                      for index in range(rear_bay_count))
    rear_floors = ((1.6, 4.4, 7.2, 10.0, 12.8) if district == "Residential" else
                   (5.6,) if district == "Industrial" else
                   (2.1, 5.1, 8.1, 11.1) if district == "OldTown" else
                   (4.9, 10.9, 16.9, 22.9))
    if passage:
        rear_bays = tuple(value for value in rear_bays
                          if abs(value) > passage_width * 0.5 + 0.5)
    rear_floors = tuple(level for level in rear_floors if level + 0.8 < body_top)
    if district == "Industrial" and not rear_floors:
        rear_floors = (body_top - 1.0,)
    slots.extend(slots_for_grid(len(slots) + 1, "Rear", -half_d,
                               rear_bays, rear_floors, (0.85, 1.6)))
    side_floors = ((5.6,) if district == "Industrial" else
        (4.4, 10.0) if district == "Residential" else
        (5.1, 11.1) if district == "OldTown" else (7.9, 16.9))
    side_floors = tuple(level for level in side_floors if level + 0.775 < body_top)
    if district == "Industrial" and not side_floors:
        side_floors = (body_top - 1.0,)
    slots.extend(slots_for_grid(len(slots) + 1, "Left", -half_w,
        (-half_d * 0.55, front_y * 0.55), side_floors, (0.8, 1.55)))
    if district == "Residential":
        secondary.append(trim_box((0., front_y + .015, body_top - .134),
                                  (width - .10, .14, .17), .017))
    frame, glass = window_geometry(slots, profiled=district == "Residential")
    attachments = list(facade_bounds(width, depth, height))
    if corner:
        attachments[1] = FacadeAttachmentBounds("Rear",
            (-half_w + 0.25, -half_d, 0.5), (inner_x - 0.25, -half_d + 0.2, body_top - 0.5))
        attachments[3] = FacadeAttachmentBounds("Right",
            (half_w - 0.2, 0.25, 0.5), (half_w, front_y - 0.25, body_top - 0.5))
    attachments[0] = FacadeAttachmentBounds("Front",
        (-half_w + 0.25, front_y - 0.2, 0.5), (half_w - 0.25, front_y, body_top - 0.5))
    if balconies:
        doors = [slot for slot in slots if slot.opening_kind == "BalconyDoor" and slot.floor == 1]
        if passage:
            # The joined upper/lower masses have internal caps at the arch crown.
            # Only the downward-facing soffit over the open passage is exposed.
            keep = tuple(face for face in facade_primary.faces
                         if not all(abs(facade_primary.vertices[i][2] - passage_top) < 1e-6 for i in face))
            soffit = Geometry(((-1.8, -half_d, passage_top), (-1.8, front_y, passage_top),
                               (1.8, front_y, passage_top), (1.8, -half_d, passage_top)), ((0, 1, 2, 3),), (0,))
            facade_primary = combine(Geometry(facade_primary.vertices, keep, (0,) * len(keep)), soffit)
        facade_primary = open_balcony_reveals(facade_primary, front_y, doors)
        for door in doors:
            x, _, center_z = door.center_source
            floor = center_z - door.size_m[1] * .5
            secondary.append(balcony_room(x, front_y, floor))
            solids = cut_balcony_room(solids, x, front_y, floor)
    role_geometry = {"FacadePrimary": facade_primary, "FacadeSecondary": merge(secondary),
        "Plinth": plinth, "Roof": roof, "Metal": merge(metal),
        "WindowFrame": frame, "WindowGlass": glass}
    return PrototypeSpec(stable_id, district,
        ({"OldTown": "FragmentedPerimeter", "Residential": "SetbackCourtyard",
          "Industrial": "LowWideProcess", "Nightlife": "TallDense"}[district]) if compact else
        "CourtyardWing" if wing else "ThroughPassage" if passage else
        "CornerStreetWing" if corner else "LongStreetBar",
        width, depth, height, (0.0, half_d, 0.0),
        (-half_w + 0.4, 0.4 if corner else -half_d + 0.4, body_top),
        (half_w - 0.4, front_y - 0.4, height), tuple(attachments), tuple(slots),
        parts_for(stable_id, role_geometry, 1.6 if district == "OldTown" else 1.8),
        tuple(balconies), solids, entrance_threshold_source=entrance)


def build_prototypes() -> tuple[PrototypeSpec, ...]:
    from city_industrial_parts import industrial_prototype
    existing = tuple(industrial_prototype(variant) if district == "Industrial"
                     else coastal_prototype(district, variant)
                     for variant in (1, 2, 3, 4, 5)
                     for district in ("OldTown", "Residential", "Industrial", "Nightlife"))
    return existing + tuple(industrial_prototype(variant) for variant in (6, 7, 8))
