"""The committed body form is what the field gives now, and its rings lie on the field within their limits.

--write makes the file again. It is generated: never edit it.
"""
from __future__ import annotations

import copy
import json
import math
import sys
from pathlib import Path
from types import ModuleType

sys.path[0] = str(Path(__file__).resolve().parents[1])     # replaced, so that `import artkit` never finds contracts/

import numpy as np

from figure import form, sculpt

GATE = "quick"
HERE = Path(__file__).resolve().parent
SAME = 2e-6                    # two builds of one value may differ in the sixth digit
STEP = 0.007                   # spacing of the field's surface points; finer at head and hand
FINE = ((np.array((-0.16, 2.28, -0.17)), np.array((0.16, 2.70, 0.18))),
        (np.array((0.36, 0.92, -0.02)), np.array((0.52, 1.13, 0.14))))
BOUNDS = (np.array((-0.01, -0.02, -0.34)), np.array((0.52, 2.71, 0.31)))     # the left half; the body is symmetric


def differences(built, held, where: str = "body_form") -> list[str]:
    """Where two values differ; numbers count as equal within SAME."""
    if isinstance(built, dict) and isinstance(held, dict):
        if built.keys() != held.keys():
            return [f"{where}: keys {sorted(held)} for {sorted(built)}"]
        return [d for key in built for d in differences(built[key], held[key], f"{where}.{key}")]
    if isinstance(built, list) and isinstance(held, list):
        if len(built) != len(held):
            return [f"{where}: {len(held)} entries for {len(built)}"]
        return [d for i, (a, b) in enumerate(zip(built, held)) for d in differences(a, b, f"{where}[{i}]")]
    if isinstance(built, (int, float)) and isinstance(held, (int, float)):
        return [] if math.isclose(built, held, rel_tol=0.0, abs_tol=SAME) else [f"{where}: {held} for {built}"]
    return [] if built == held else [f"{where}: {held!r} for {built!r}"]


def surface_points(field: sculpt.Field, low: np.ndarray, high: np.ndarray, step: float) -> np.ndarray:
    """Points of the field's surface inside a box: where it changes sign between neighbours of a grid."""
    axes = [np.arange(low[i], high[i] + step, step) for i in range(3)]
    plane = np.stack(np.meshgrid(axes[1], axes[2], indexing="ij"), -1)
    values = np.empty((len(axes[0]),) + plane.shape[:2])
    for i, x in enumerate(axes[0]):
        points = np.concatenate([np.full(plane.shape[:2] + (1,), x), plane], -1)
        values[i] = field(points.reshape(-1, 3)).reshape(plane.shape[:2])
    found = []
    for axis in range(3):
        first = [slice(None)] * 3
        second = [slice(None)] * 3
        first[axis], second[axis] = slice(None, -1), slice(1, None)
        a, b = values[tuple(first)], values[tuple(second)]
        crossing = (a < 0) != (b < 0)
        where = np.argwhere(crossing)
        t = a[crossing] / (a[crossing] - b[crossing])
        points = np.stack([axes[i][where[:, i]] for i in range(3)], 1)
        points[:, axis] += t * step
        found.append(points)
    return np.concatenate(found)


def body_points(field: sculpt.Field) -> np.ndarray:
    coarse = surface_points(field, *BOUNDS, STEP)
    for low, high in FINE:
        coarse = coarse[~np.all((coarse >= low) & (coarse <= high), 1)]
    fine = [surface_points(field, np.maximum(low, BOUNDS[0]), high, 0.0045) for low, high in FINE]
    points = np.concatenate([coarse] + fine)
    return points[points[:, 0] >= -0.001]


def triangles(part: dict) -> np.ndarray:
    """(T,3,3): a part closed as a solid, as form.py states."""
    angles = 2.0 * np.pi * np.arange(form.SAMPLES) / form.SAMPLES
    loops = [np.array(ring["centre"]) + np.array(ring["r"])[:, None]
             * (np.cos(angles)[:, None] * ring["u"] + np.sin(angles)[:, None] * ring["v"]) for ring in part["rings"]]
    result = []
    for a, b in zip(loops, loops[1:]):
        a2, b2 = np.roll(a, -1, 0), np.roll(b, -1, 0)
        result += [np.stack([a, b, b2], 1), np.stack([a, b2, a2], 1)]
    for loop, ring in ((loops[0], part["rings"][0]), (loops[-1], part["rings"][-1])):
        centre = np.broadcast_to(np.array(ring["centre"]), loop.shape)
        result.append(np.stack([centre, loop, np.roll(loop, -1, 0)], 1))
    mesh = np.concatenate(result)
    area = np.linalg.norm(np.cross(mesh[:, 1] - mesh[:, 0], mesh[:, 2] - mesh[:, 0]), axis=1)
    return mesh[area > 1e-12]


def _dot(a, b):
    return np.einsum("...i,...i->...", a, b)


def unsigned(points: np.ndarray, mesh: np.ndarray) -> np.ndarray:
    """Distance from each point to the nearest triangle."""
    a, ab, ac = mesh[:, 0], mesh[:, 1] - mesh[:, 0], mesh[:, 2] - mesh[:, 0]
    bc = ac - ab
    d00, d01, d11 = _dot(ab, ab), _dot(ab, ac), _dot(ac, ac)
    denominator = np.maximum(d00 * d11 - d01 * d01, 1e-30)
    best = np.full(len(points), np.inf)
    for begin in range(0, len(points), 256):
        p = points[begin:begin + 256, None, :]
        ap = p - a
        d20, d21 = _dot(ap, ab), _dot(ap, ac)
        v = (d11 * d20 - d01 * d21) / denominator
        w = (d00 * d21 - d01 * d20) / denominator
        inside = (v >= 0) & (w >= 0) & (v + w <= 1)
        squared = _dot(ap - v[..., None] * ab - w[..., None] * ac, ap - v[..., None] * ab - w[..., None] * ac)
        squared = np.where(inside, squared, np.inf)
        for origin, edge in ((a, ab), (a, ac), (a + ab, bc)):
            q = p - origin
            t = np.clip(_dot(q, edge) / np.maximum(_dot(edge, edge), 1e-30), 0.0, 1.0)
            r = q - t[..., None] * edge
            squared = np.minimum(squared, _dot(r, r))
        best[begin:begin + 256] = np.sqrt(squared.min(1))
    return best


def contained(points: np.ndarray, mesh: np.ndarray) -> np.ndarray:
    """Whether a ray from each point crosses the closed mesh an odd number of times."""
    direction = np.array((0.5377, 0.2113, 0.8161))
    direction /= np.linalg.norm(direction)
    a, ab, ac = mesh[:, 0], mesh[:, 1] - mesh[:, 0], mesh[:, 2] - mesh[:, 0]
    p = np.cross(direction, ac)
    det = _dot(ab, p)
    inverse = 1.0 / np.where(np.abs(det) < 1e-14, 1e-14, det)
    result = np.zeros(len(points), bool)
    for begin in range(0, len(points), 512):
        s = points[begin:begin + 512, None, :] - a
        u = _dot(s, p) * inverse
        q = np.cross(s, ab)
        v = (q @ direction) * inverse
        t = _dot(q, ac) * inverse
        result[begin:begin + 512] = ((u >= 0) & (v >= 0) & (u + v <= 1) & (t > 0)).sum(1) % 2 == 1
    return result


def distances(value: dict, points: np.ndarray, margin: float = 0.03) -> tuple[np.ndarray, np.ndarray]:
    """The distance of each point from the union of the parts, negative inside, and the part that gives it.
    Beyond `margin` outside every part the distance is reported as `margin`."""
    best = np.full(len(points), margin)
    owner = np.zeros(len(points), int)
    for number, part in enumerate(value["parts"]):
        mesh = triangles(part)
        low = mesh.reshape(-1, 3).min(0) - margin
        high = mesh.reshape(-1, 3).max(0) + margin
        near = np.flatnonzero(np.all((points >= low) & (points <= high), 1))
        if not len(near):
            continue
        order = near[np.argsort(points[near][:, 1], kind="stable")]
        for begin in range(0, len(order), 512):                        # slabs of one height share their triangles
            some = order[begin:begin + 512]
            box_low = points[some].min(0) - margin
            box_high = points[some].max(0) + margin
            close = mesh[np.all((mesh.max(1) >= box_low) & (mesh.min(1) <= box_high), 1)]
            d = unsigned(points[some], close) if len(close) else np.full(len(some), margin)
            d = np.where(contained(points[some], mesh), -d, d)
            better = d < best[some]
            best[some[better]] = d[better]
            owner[some[better]] = number
    return best, owner


def measure(value: dict, field: sculpt.Field, points: np.ndarray) -> tuple[list[str], list[str]]:
    """A report line per part and place with its largest distance, and the failures among them."""
    signed, owner = distances(value, points)
    gap = np.abs(signed)
    limit = np.full(len(points), value["tolerance"]["limit"])
    place_of = np.full(len(points), -1)
    for number, place in enumerate(value["tolerance"]["places"]):
        near = np.linalg.norm(points - np.array(place["at"]), axis=1) <= place["radius"]
        wider = near & (place["limit"] > limit)
        limit[wider] = place["limit"]
        place_of[wider] = number
    report, failures = [], []

    def judge(label: str, chosen: np.ndarray, allowed: float) -> None:
        if not chosen.any():
            return
        worst = np.flatnonzero(chosen)[gap[chosen].argmax()]
        line = f"{label}: {gap[worst]:.4f} of {allowed:.3f} at ({', '.join(f'{x:.3f}' for x in points[worst])})"
        report.append(line)
        if gap[worst] > allowed + 1e-9:
            failures.append(f"{line}; {int((gap[chosen] > allowed).sum())} points over")

    for number, part in enumerate(value["parts"]):
        judge(part["name"], (owner == number) & (place_of < 0), value["tolerance"]["limit"])
    for number, place in enumerate(value["tolerance"]["places"]):
        judge(f"place {place['name']} at {place['part']}", place_of == number, place["limit"])

    # the other way round: nothing of a part may stand out from the body farther than the widest crease allows
    for part in value["parts"]:
        mesh = triangles(part)
        probes = np.concatenate([mesh.reshape(-1, 3), mesh.mean(1)])
        out = field(probes)
        worst = out.argmax()
        report.append(f"{part['name']} stands out by at most {max(out[worst], 0):.4f}")
        allowed = value["tolerance"]["limit"]
        for place in value["tolerance"]["places"]:
            near = np.linalg.norm(probes - np.array(place["at"]), axis=1) <= place["radius"]
            out = np.where(near, out - place["limit"] + allowed, out)
        if out.max() > allowed:
            failures.append(f"{part['name']} stands out of the body by {out.max() - allowed:.4f} more than allowed "
                            f"at {probes[out.argmax()].round(3).tolist()}")
    return report, failures


def unmirrored(value: dict) -> list[str]:
    """Rings of the parts stored whole that differ between left and right. Only the left half is measured, so this
    is what makes that measure hold for the right half."""
    found = []
    for part in value["parts"]:
        if part["name"] not in ("torso", "neck", "head"):
            continue
        for number, ring in enumerate(part["rings"]):
            radii = ring["r"]
            half = form.SAMPLES // 2
            if (abs(ring["centre"][0]) > SAME or abs(ring["u"][0] - 1) > SAME
                    or any(abs(radii[k] - radii[(half - k) % form.SAMPLES]) > SAME for k in range(form.SAMPLES))):
                found.append(f"{part['name']} ring {number} is not the same on both sides")
    return found


def figure_tables(rig: dict, built: dict) -> list[str]:
    """The figure family hands this form to ArtKit as its table. Stand-ins take ArtKit's place, so that this holds
    before ArtKit exists and after it."""
    from figure import _family

    found = []
    made = sorted(set(_family.assets()) & {"form", "sculpt", "body_form"})
    if made:
        found.append(f"figure: assets() names {made}; form.py and sculpt.py make no asset")
    held_artkit, real_content = sys.modules.get("artkit"), form.content
    try:
        sys.modules["artkit"] = ModuleType("artkit")
        try:
            _family.tables()
            found.append("figure: tables() answers without ArtKit")
        except NotImplementedError as error:
            if not str(error).startswith("artkit: "):
                found.append(f"figure: tables() raises {error} without ArtKit's name")

        stand_in = sys.modules["artkit"]
        stand_in.contract = lambda name: rig if name == "human_rig" else None
        stand_in.json_bytes = lambda value: json.dumps(value, sort_keys=True).encode()
        form.content = lambda given: built if given is rig else None
        tables = _family.tables()
        if [tuple(table) for table in tables] != [("body_form", json.dumps(built, sort_keys=True).encode())]:
            found.append(f"figure: tables() is not the body form: {[table.name for table in tables]}")
    finally:
        form.content = real_content
        if held_artkit is None:
            del sys.modules["artkit"]
        else:
            sys.modules["artkit"] = held_artkit
    return found


def main() -> int:
    rig = json.loads((HERE / "human_rig.json").read_text(encoding="utf-8"))
    built = form.content(rig)
    target = HERE / "body_form.json"
    if "--write" in sys.argv[1:]:
        with open(target, "w", encoding="utf-8", newline="\n") as out:
            out.write(json.dumps(built, sort_keys=True, separators=(",", ":")) + "\n")
        print(f"wrote {target.name}")
        return 0
    held = json.loads(target.read_text(encoding="utf-8"))          # text mode: CRLF reads like LF
    problems = differences(built, held)
    changed = copy.deepcopy(built)
    changed["parts"][0]["rings"][3]["r"][0] += 0.001
    if not differences(changed, held):
        problems.append("a changed radius is not noticed")
    lopsided = copy.deepcopy(held)
    lopsided["parts"][0]["rings"][3]["r"][0] += 0.001
    if not unmirrored(lopsided):
        problems.append("a ring that differs between left and right is not noticed")
    problems += unmirrored(held)
    problems += figure_tables(rig, built)
    field = sculpt.body(rig)
    report, failures = measure(held, field, body_points(field))
    for line in report:
        print(line)
    problems = problems[:20] + failures
    for line in problems:
        print("FAIL", line)
    print(f"body form: {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
