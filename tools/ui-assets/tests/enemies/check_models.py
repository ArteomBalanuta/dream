"""The finished enemy models: the made-up enemy passes every rule and each damaged copy of it is refused.

Usage: python check_models.py [--full [--hound FILE --skeleton FILE --wolf FILE [--drafts DIR]]] [--only PATTERN]

With --full and the three clip files every real enemy is built twice and held to the same rules; with --drafts the
files are also compared with the drafts, byte for byte.
"""
import argparse
import fnmatch
import functools
import io
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[4]
TOOLS = ROOT / "tools" / "ui-assets"
FORGE = TOOLS / "enemies"
sys.path.insert(0, str(TOOLS))

import _judge as judge  # noqa: E402

GATE = "quick"

# model: (most bytes, most triangles of a whole look, fewest bright points of a side at night)
LIMITS = {"example": (200_000, 2_600, 2), "hound": (620_000, 10_000, 10), "hound-looks": (900_000, 10_500, 10),
          "skeleton": (900_000, 12_000, 10), "skeleton-looks": (1_040_000, 12_000, 10),
          "greywolf": (650_000, 9_000, 2), "direwolf": (650_000, 9_000, 2), "ashen-prowler": (650_000, 9_000, 2)}
# model: (the picture it is counted in, pixels, and the place of the enemy the camera looks at)
VIEWS = {"example": ((120, 100), (0, .3, 0)), "hound": ((172, 146), (0, .36, .17)),
         "hound-looks": ((172, 146), (0, .36, .17)), "skeleton": ((140, 150), (0, .56, .05)),
         "skeleton-looks": ((140, 150), (0, .56, .05)), "greywolf": ((126, 108), (0, .26, .06)),
         "direwolf": ((166, 142), (0, .35, .08)), "ashen-prowler": ((166, 142), (0, .35, .08))}


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def forge(*arguments, environment=None):
    return subprocess.run([sys.executable, str(FORGE), *map(str, arguments)], capture_output=True, text=True,
                          env=environment)


def listed():
    done = forge("list")
    expect(done.returncode == 0, "the forge made no file")
    return {model["name"]: model for model in json.loads(done.stdout)["models"]}


@functools.lru_cache(maxsize=None)
def example():
    """The made-up enemy's bytes, what `list` says of it, and its limits."""
    with tempfile.TemporaryDirectory() as folder:
        done = forge("example", "--out", folder)
        path = Path(folder) / "example.glb"
        expect(done.returncode == 0 and path.is_file(), "the forge made no file")
        return path.read_bytes(), listed()["example"]


def rules(name, data, about, folder=None, source=None, looks=None):
    """Every rule, for one model. `folder` and `source` hold the movements that are not in the model itself."""
    model = judge.Model(data)
    most_bytes, most_triangles, least = LIMITS[name]
    box, focus = VIEWS[name]
    looks = looks or about["looks"]
    extra = [judge.Model((source if f == "input" else folder / f).read_bytes()) for f in about["movements"]]
    sources = [model, *extra]
    faults = judge.file_faults(model, most_bytes, about["rest_height"])
    faults += judge.look_faults(model, looks, most_triangles)
    faults += judge.ground_faults(model, sources, looks, about["scale"])
    counts = judge.night_counts(model, sources, about["idle"], looks, about["scale"], box, focus)
    return faults + judge.night_faults(counts, least)


def damaged(change):
    """The example's bytes after `change(document, binary)`."""
    document, binary = judge.split(example()[0])
    binary = bytearray(binary)
    change(document, binary)
    return judge.join(document, bytes(binary))


def refused(data, rule, *named):
    """The file rules find `rule` and nothing else."""
    faults = judge.file_faults(judge.Model(data), LIMITS["example"][0])
    expect(faults and all(f.startswith(f"{rule}:") for f in faults), f"wanted {rule} alone, got {faults}")
    expect(all(word in " ".join(faults) for word in named), f"{rule} does not name {named}: {faults}")


def add_view(document, binary, raw):
    while len(binary) % 4:
        binary.append(0)
    document["bufferViews"].append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(raw)})
    binary.extend(raw)
    return len(document["bufferViews"]) - 1


def place(document, number):
    """Where an accessor's values start in the binary chunk."""
    accessor = document["accessors"][number]
    return document["bufferViews"][accessor["bufferView"]].get("byteOffset", 0) + accessor.get("byteOffset", 0)


def png(size, grey):
    stream = io.BytesIO()
    Image.new("RGB", (size, size), (grey, grey, grey)).save(stream, format="PNG")
    return stream.getvalue()


def case_example_passes():
    data, about = example()
    faults = rules("example", data, about)
    expect(not faults, f"the example is refused: {faults}")


def case_broken_files_are_refused():
    def open_edge(document, binary):
        document["accessors"][document["meshes"][0]["primitives"][0]["indices"]]["count"] -= 3

    def shares(document, binary):
        start = place(document, document["meshes"][0]["primitives"][0]["attributes"]["WEIGHTS_0"])
        binary[start:start + 4] = bytes((100, 0, 0, 0))

    def two_skins(document, binary):
        document["skins"].append(dict(document["skins"][0]))

    def many_joints(document, binary):
        skin = document["skins"][0]
        start = place(document, skin["inverseBindMatrices"])
        first = bytes(binary[start:start + 64])
        all_of_them = bytes(binary[start:start + 64 * len(skin["joints"])])
        more = 33 - len(skin["joints"])
        view = add_view(document, binary, all_of_them + first * more)
        document["accessors"].append({"bufferView": view, "componentType": 5126, "count": 33, "type": "MAT4"})
        skin["inverseBindMatrices"] = len(document["accessors"]) - 1
        skin["joints"] = skin["joints"] + skin["joints"][:1] * more

    def unbound(document, binary):
        joint = document["nodes"][document["skins"][0]["joints"][-1]]
        moved = joint.get("translation", [0, 0, 0])
        joint["translation"] = [moved[0] + .01, moved[1], moved[2]]

    def two_draws(document, binary):
        primitives = document["meshes"][0]["primitives"]
        whole = document["accessors"][primitives[0]["indices"]]
        half = whole["count"] // 6 * 3
        rest = dict(whole, count=whole["count"] - half, byteOffset=whole.get("byteOffset", 0) + half * 2)
        whole["count"] = half
        document["accessors"].append(rest)
        primitives.append(dict(primitives[0], indices=len(document["accessors"]) - 1))

    def bright(document, binary):
        document["images"][0]["bufferView"] = add_view(document, binary, png(64, 128))

    def odd_texture(document, binary):
        document["images"][0]["bufferView"] = add_view(document, binary, png(384, 50))

    def large_texture(document, binary):
        document["images"][0]["bufferView"] = add_view(document, binary, png(1024, 50))

    refused(damaged(open_edge), "open-edge", "body")
    refused(damaged(shares), "shares", "body")
    refused(damaged(two_skins), "skin")
    refused(damaged(many_joints), "joints")
    refused(damaged(unbound), "bind")
    refused(damaged(two_draws), "draws", "body")
    refused(damaged(bright), "colour")
    refused(damaged(odd_texture), "texture", "384")
    refused(damaged(large_texture), "texture", "1024")
    too_long = damaged(lambda document, binary: binary.extend(bytes(LIMITS["example"][0])))
    refused(too_long, "bytes")


def case_whole_looks_are_counted():
    data, about = example()
    model = judge.Model(data)
    counts = {name: sum(len(p["faces"]) for p in ps) for name, ps in model.parts().items()}
    limit = sum(counts.values()) - 1
    expect(max(counts.values()) <= limit, "a part of the example is as large as a whole look")
    faults = judge.look_faults(model, about["looks"], limit)
    expect(len(faults) == 1 and faults[0].startswith("triangles: look geared"), f"got {faults}")
    faults = judge.look_faults(model, {"plain": ["body"]}, limit)
    expect(faults == ["look-parts: look-gear belongs to no look"], f"got {faults}")


def case_a_look_in_the_ground():
    data, about = example()
    model = judge.Model(data)
    looks = about["looks"]
    low = judge.lowest_points(model, [model], looks, about["scale"])
    geared = min(height for (look, _), (height, _) in low.items() if look == "geared")

    def sink(document, binary):
        clip = document["animations"][0]
        tail = [node["name"] for node in document["nodes"]].index("tail")
        channel = next(c for c in clip["channels"] if c["target"] == {"node": tail, "path": "translation"})
        keys = clip["samplers"][channel["sampler"]]["output"]
        start = place(document, keys)
        values = np.frombuffer(bytes(binary[start:start + 36]), "<f4").reshape(3, 3).copy()
        values[1, 1] -= (geared + .020) / about["scale"]
        binary[start:start + 36] = values.astype("<f4").tobytes()

    faults = judge.ground_faults(judge.Model(damaged(sink)), [judge.Model(damaged(sink))], looks, about["scale"])
    expect(len(faults) == 1, f"one look in one movement wanted, got {faults}")
    expect(all(word in faults[0] for word in ("look geared", "20.0 mm", " in idle", "at 0.50 s")), f"got {faults}")


def case_dark_at_night():
    about = example()[1]

    def put_out(document, binary):
        material = document["materials"][0]
        del material["emissiveTexture"]

    model = judge.Model(damaged(put_out))
    box, focus = VIEWS["example"]
    counts = judge.night_counts(model, [model], about["idle"], about["looks"], about["scale"], box, focus)
    faults = judge.night_faults(counts, LIMITS["example"][2])
    expect(len(faults) == len(about["looks"]), f"every look should be too dark, got {faults}")
    expect(all(f"by side {counts[look]}" in " ".join(faults) and len(counts[look]) == 12 for look in counts),
           f"the count of each side is missing: {faults}")


def case_full_needs_files():
    if os.environ.get("ENEMY_FULL_CHECK"):
        return
    done = subprocess.run([sys.executable, __file__, "--full", "--only", "full-needs-files"], capture_output=True,
                          text=True, env=dict(os.environ, ENEMY_FULL_CHECK="1"))
    expect("full build NOT run: no clip files given" in done.stdout, "--full without clip files does not say so")
    expect(done.returncode == 0, "--full without clip files fails")


def full_build(files, drafts):
    """Every enemy built twice; the problems found."""
    models = listed()
    models.pop("example")
    environment = dict(os.environ, OPENBLAS_NUM_THREADS="1")
    options = [word for name, path in files.items() for word in (f"--{name}", path)]
    with tempfile.TemporaryDirectory() as first, tempfile.TemporaryDirectory() as second:
        folders = Path(first), Path(second)
        for folder in folders:
            done = forge("build", "--out", folder, *options, environment=environment)
            if done.returncode:
                return [f"the build ended with {done.returncode}: {done.stderr.strip()[-400:]}"]
        made = sorted(f.relative_to(folders[0]).as_posix() for f in folders[0].rglob("*.glb"))
        problems = [] if len(made) == 13 else [f"{len(made)} files, 13 wanted"]
        for name in made:
            data = (folders[0] / name).read_bytes()
            if data != (folders[1] / name).read_bytes():
                problems.append(f"{name} differs between two builds")
            same = ""
            if drafts:
                same = "  same as the draft" if data == (drafts / name).read_bytes() else "  DIFFERS from the draft"
                if "DIFFERS" in same:
                    problems.append(f"{name} differs from its draft")
            print(f"  {name:28s} {len(data):>9,} bytes{same}")
        for name, about in models.items():
            data = (folders[0] / about["file"]).read_bytes()
            faults = rules(name, data, about, folders[0], files.get(about["input"]))
            print(f"  {name:16s} {'accepted' if not faults else faults}")
            problems += [f"{name}: {fault}" for fault in faults]
    return problems


CASES = {n[5:].replace("_", "-"): f for n, f in list(globals().items()) if n.startswith("case_")}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="also build every enemy, when the clip files are given")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    for name in ("hound", "skeleton", "wolf"):
        parser.add_argument(f"--{name}", type=Path, metavar="FILE", help=f"the {name}'s clip file")
    parser.add_argument("--drafts", type=Path, metavar="DIR", help="files to compare with")
    args = parser.parse_args(argv)
    chosen = {n: f for n, f in CASES.items() if args.only is None or fnmatch.fnmatch(n, args.only)}
    if not chosen:
        print(f"no case matches {args.only!r}; cases: {', '.join(CASES)}")
        return 2
    problems = 0
    for name, case in chosen.items():
        try:
            case()
        except Exception as error:
            problems += 1
            print(f"FAIL {name}: {type(error).__name__}: {' '.join(str(error).split())[:400]}")
    if args.full:
        files = {name: getattr(args, name) for name in ("hound", "skeleton", "wolf")}
        if not all(files.values()):
            print("full build NOT run: no clip files given")
        else:
            found = full_build(files, args.drafts)
            for problem in found:
                print(f"FAIL full build: {problem}")
            problems += len(found)
    print(f"models: {problems} problems in {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
