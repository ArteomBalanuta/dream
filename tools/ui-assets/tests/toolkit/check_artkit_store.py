"""ArtKit reads files, parses GLBs, hashes designs and compares art.

Usage: python check_artkit_store.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import hashlib
import importlib
import io
import json
import math
import os
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image

GATE = "quick"

TOOLS = Path(__file__).resolve().parents[2]
REPO = TOOLS.parents[1]
DREAM = REPO / "dream"
ENEMIES = {"wolf": (49, 5), "hound": (22, 28), "skeleton": (18, 52)}  # skin joints, primitives
CHILD_SECONDS = 15

sys.path.insert(0, str(TOOLS))

import gltfwrite  # noqa: E402
from contracts.artkit import ArtError, Chart, FormatError, Weights  # noqa: E402

failures: list[str] = []
full = False


def expect(condition: bool, message: str) -> None:
    if not condition:
        failures.append(message)


def refuses(call, error: type, what: str) -> None:
    """`call` raises `error` and nothing else."""
    try:
        call()
    except error:
        return
    except NotImplementedError:
        raise
    except Exception as other:  # noqa: BLE001 - the point is which one
        expect(False, f"{what}: {type(other).__name__} instead of {error.__name__}: {other}")
        return
    expect(False, f"{what}: no {error.__name__}")


def module(name: str):
    loaders = {"store": lambda: importlib.import_module("artkit.store"),
               "glb": lambda: importlib.import_module("artkit.glb"),
               "values": lambda: importlib.import_module("artkit.values")}
    return loaders[name]()


# made-up files -------------------------------------------------------------------------------

def png(pixels: np.ndarray, level: int = 6) -> bytes:
    out = io.BytesIO()
    Image.fromarray(pixels).save(out, format="PNG", compress_level=level)
    return out.getvalue()


def texture() -> np.ndarray:
    return (np.arange(8 * 8 * 4).reshape(8, 8, 4) % 200).astype(np.uint8)


def small_glb(*, move: float = 0.0, weight: float = 0.0, time: float = 0.0, level: int = 6,
              image: np.ndarray | None = None, name: str = "body", roughness: float = 0.9) -> bytes:
    """A skinned, textured, animated tetrahedron written by today's writer."""
    positions = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]], dtype=np.float64)
    uvs = positions[:, :2].copy()  # a move leaves the texture places alone
    positions[1, 0] += move
    normals = np.tile([0.0, 1.0, 0.0], (4, 1))
    joints = np.tile([0, 1, 0, 0], (4, 1))
    weights = np.tile([0.25 + weight, 0.75 - weight, 0.0, 0.0], (4, 1))
    faces = np.array([[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]])
    primitive = gltfwrite.GltfPrimitive(positions, normals, uvs, faces, joints, weights, 0)
    nodes = [gltfwrite.GltfNode("root", None), gltfwrite.GltfNode("tip", 0, translation=(0.0, 1.0, 0.0))]
    times = np.array([0.0, 0.5 + time])
    animation = gltfwrite.GltfAnimation(
        "idle", rotations={1: (times, np.array([[0, 0, 0, 1], [0, 0, 0, 1]]))},
        translations={0: (times, np.array([[0, 0, 0], [0, 0.1, 0]]))})
    material = {"name": name, "roughness": roughness,
                "base_color_png": png(texture() if image is None else image, level)}
    return gltfwrite.build_glb(nodes, [primitive], [0, 1], np.tile(np.eye(4), (2, 1, 1)), [animation], [material])


def split(data: bytes) -> tuple[dict, bytes]:
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length]), data[28 + length:]


def pack(doc, binary: bytes | None) -> bytes:
    text = doc if isinstance(doc, bytes) else json.dumps(doc).encode()
    text += b" " * (-len(text) % 4)
    chunks = struct.pack("<I4s", len(text), b"JSON") + text
    if binary is not None:
        binary += b"\0" * (-len(binary) % 4)
        chunks += struct.pack("<I4s", len(binary), b"BIN\0") + binary
    return struct.pack("<4sII", b"glTF", 2, 12 + len(chunks)) + chunks


def edited(change, data: bytes | None = None) -> bytes:
    doc, binary = split(small_glb() if data is None else data)
    change(doc)
    return pack(doc, binary)


# store ---------------------------------------------------------------------------------------

def read_file_gives_bytes_or_none(tmp: Path) -> None:
    store = module("store")
    path = tmp / "a.bin"
    path.write_bytes(b"\x00\x01\r\n")
    expect(store.read_file(path) == b"\x00\x01\r\n", "read_file does not give the file's bytes")
    expect(store.read_file(tmp / "none.bin") is None, "a missing file is not None")
    expect(store.read_file(tmp / "none" / "a.bin") is None, "a file in a missing folder is not None")


def pixels_reads_png(tmp: Path) -> None:
    store = module("store")
    for shape, mode in (((3, 5), 1), ((3, 5, 3), 3), ((3, 5, 4), 4)):
        source = (np.arange(np.prod(shape)) % 251).astype(np.uint8).reshape(shape)
        got = store.pixels(png(source))
        expect(got.dtype == np.uint8 and got.shape == (3, 5, mode), f"pixels of {shape}: {got.dtype} {got.shape}")
        expect(np.array_equal(got.reshape(shape), source), f"pixels of {shape} differ")
    indexed = Image.new("P", (2, 2), 1)
    indexed.putpalette([0, 0, 0, 10, 20, 30])
    out = io.BytesIO()
    indexed.save(out, format="PNG")
    got = store.pixels(out.getvalue())
    expect(got.shape == (2, 2, 3) and got[0, 0].tolist() == [10, 20, 30], f"a palette PNG gives {got.shape}")
    got[0, 0] = 0  # the caller may write into what it gets


def pixels_refuses_what_is_no_png(tmp: Path) -> None:
    store = module("store")
    good = png(texture())
    for length in range(len(good)):
        refuses(lambda: store.pixels(good[:length]), FormatError, f"a PNG cut at {length}")
    jpeg = io.BytesIO()
    Image.new("RGB", (2, 2)).save(jpeg, format="JPEG")
    refuses(lambda: store.pixels(jpeg.getvalue()), FormatError, "a JPEG")
    deep = io.BytesIO()
    Image.fromarray(np.full((2, 2), 4000, dtype=np.uint16)).save(deep, format="PNG")
    refuses(lambda: store.pixels(deep.getvalue()), FormatError, "a 16 bit PNG")
    broken = bytearray(good)
    broken[len(good) // 2] ^= 0xFF
    refuses(lambda: store.pixels(bytes(broken)), FormatError, "a PNG with a changed byte")


def contract_table_and_shipped_read(tmp: Path) -> None:
    store = module("store")
    rig = store.contract("human_rig")
    expected = json.loads((TOOLS / "contracts" / "human_rig.json").read_bytes())
    expect(rig == expected, "contract('human_rig') is not the file's content")
    wolf = (DREAM / "animations" / "enemies" / "wolf.glb").read_bytes()
    expect(store.shipped("animations/enemies/wolf.glb") == wolf, "shipped gives other bytes than the file")
    # no family has a table yet, so a missing one is all there is to ask for
    refuses(lambda: store.table("figure", "no_such_table"), ArtError, "a missing table")
    refuses(lambda: store.contract("no_such_contract"), ArtError, "a missing contract")
    refuses(lambda: store.shipped("animations/enemies/no_such.glb"), ArtError, "a missing shipped file")


def names_that_leave_their_folder_are_refused(tmp: Path) -> None:
    store = module("store")
    absolute = str(TOOLS / "contracts" / "human_rig")
    for name in ("", ".", "..", "../contracts/human_rig", "..\\contracts\\human_rig", "a/b", absolute, "C:human_rig",
                 "human_rig\0"):
        refuses(lambda: store.contract(name), ArtError, f"contract({name!r})")
        refuses(lambda: store.table("figure", name), ArtError, f"table('figure', {name!r})")
        refuses(lambda: store.table(name, "body_form"), ArtError, f"table({name!r}, ..)")
    for path in ("", "..", "../README.md", "animations/../../README.md", "animations\\enemies\\wolf.glb",
                 "/animations/enemies/wolf.glb", "animations//enemies/wolf.glb", "./animations/enemies/wolf.glb",
                 str(DREAM / "animations" / "enemies" / "wolf.glb"), "animations/.. /x", "a\0b"):
        refuses(lambda: store.shipped(path), ArtError, f"shipped({path!r})")
    for name in ("human_rig", "actor_asset"):
        expect(store.contract(name), f"contract({name!r}) is empty")


# glb -----------------------------------------------------------------------------------------

def parse_reads_what_the_writer_wrote(tmp: Path) -> None:
    glb = module("glb")
    data = small_glb()
    parsed = glb.parse(data)
    doc, _ = split(data)
    expect(parsed.doc == doc, "doc is not the JSON part")
    expect(len(parsed.arrays) == len(doc["accessors"]), "not one array per accessor")
    attributes = doc["meshes"][0]["primitives"][0]["attributes"]
    position = parsed.arrays[attributes["POSITION"]]
    expect(position.shape == (4, 3) and position.dtype == np.float32 and position[1].tolist() == [1, 0, 0],
           f"POSITION is {position.dtype} {position.shape}")
    joints = parsed.arrays[attributes["JOINTS_0"]]
    expect(joints.shape == (4, 4) and joints.dtype == np.uint16, f"JOINTS_0 is {joints.dtype} {joints.shape}")
    indices = parsed.arrays[doc["meshes"][0]["primitives"][0]["indices"]]
    expect(indices.shape == (12,) and indices.dtype == np.uint32, f"indices are {indices.dtype} {indices.shape}")
    matrices = parsed.arrays[doc["skins"][0]["inverseBindMatrices"]]
    expect(matrices.shape == (2, 16), f"MAT4 is {matrices.shape}")
    expect(len(parsed.images) == 1 and parsed.images[0] == png(texture()), "the image is not the embedded PNG")
    position[0, 0] = 5  # the caller may write into what it gets


def parse_reads_the_enemies(tmp: Path) -> None:
    glb = module("glb")
    for name, (joints, primitives) in ENEMIES.items():
        parsed = glb.parse((DREAM / "animations" / "enemies" / f"{name}.glb").read_bytes())
        got = (len(parsed.doc["skins"][0]["joints"]),
               sum(len(mesh["primitives"]) for mesh in parsed.doc["meshes"]))
        expect(got == (joints, primitives), f"{name}: {got} joints and primitives, not {(joints, primitives)}")
        expect(len(parsed.arrays) == len(parsed.doc["accessors"]), f"{name}: not one array per accessor")
        for accessor, array in zip(parsed.doc["accessors"], parsed.arrays):
            expect(len(array) == accessor["count"], f"{name}: an array has {len(array)} rows")


def only_format_errors(data: bytes, what: str) -> None:
    glb = module("glb")
    try:
        glb.parse(data)
    except FormatError:
        pass


def parse_refuses_every_cut(tmp: Path) -> None:
    glb = module("glb")
    data = small_glb()
    for length in range(len(data)):
        refuses(lambda: glb.parse(data[:length]), FormatError, f"a GLB cut at {length}")
    if full:
        for name in ENEMIES:
            enemy = (DREAM / "animations" / "enemies" / f"{name}.glb").read_bytes()
            for length in range(0, len(enemy), len(enemy) // 500):
                refuses(lambda: glb.parse(enemy[:length]), FormatError, f"{name} cut at {length}")
    # cut and then given a header that fits: the parts inside no longer do
    doc, binary = split(data)
    for length in range(0, len(binary) - 3, 4):
        refuses(lambda: glb.parse(pack(doc, binary[:length])), FormatError, f"a BIN chunk cut at {length}")


def parse_raises_nothing_else_for_changed_bytes(tmp: Path) -> None:
    glb = module("glb")
    data = small_glb()
    json_end = 20 + struct.unpack_from("<I", data, 12)[0]
    values = (0, 34, 45, 48, 57, 91, 93, 123, 125, 255) if full else (45, 57, 125)
    for at in range(json_end + 8):
        for value in values:
            changed = data[:at] + bytes([value]) + data[at + 1:]
            try:
                glb.parse(changed)
            except FormatError:
                pass
            except NotImplementedError:
                raise
            except Exception as error:  # noqa: BLE001
                expect(False, f"byte {at} set to {value}: {type(error).__name__}: {error}")
                return


def parse_refuses_wrong_values(tmp: Path) -> None:
    glb = module("glb")
    only_format_errors(small_glb(), "the unchanged file")
    wrong = [None, True, -1, 10 ** 30, 1.5, "0", [], {}]

    def paths(value, at=()):
        if isinstance(value, dict):
            for key, item in value.items():
                yield at + (key,)
                yield from paths(item, at + (key,))
        elif isinstance(value, list):
            for key, item in enumerate(value):
                yield at + (key,)
                yield from paths(item, at + (key,))

    def put(path, value):
        def change(doc):
            for key in path[:-1]:
                doc = doc[key]
            doc[path[-1]] = value
        return change

    for path in list(paths(split(small_glb())[0])):
        for value in wrong:
            try:
                glb.parse(edited(put(path, value)))
            except FormatError:
                pass
            except NotImplementedError:
                raise
            except Exception as error:  # noqa: BLE001
                expect(False, f"{path} = {value!r}: {type(error).__name__}: {error}")
                return


def parse_refuses_foreign_sparse_strided_and_bad_indices(tmp: Path) -> None:
    glb = module("glb")
    refuses(lambda: glb.parse(b""), FormatError, "an empty file")
    refuses(lambda: glb.parse(png(texture())), FormatError, "a PNG")
    good = small_glb()
    refuses(lambda: glb.parse(good + b"\0\0\0\0"), FormatError, "bytes after the last chunk")
    refuses(lambda: glb.parse(good[:4] + struct.pack("<I", 1) + good[8:]), FormatError, "version 1")
    refuses(lambda: glb.parse(pack(b"[1]", None)), FormatError, "JSON that is no object")
    refuses(lambda: glb.parse(pack(b"{\"asset\":", None)), FormatError, "cut JSON")
    refuses(lambda: glb.parse(pack(b"[" * 100000, None)), FormatError, "deeply nested JSON")

    primitive = lambda doc: doc["meshes"][0]["primitives"][0]  # noqa: E731
    cases = {
        "no asset": lambda d: d.pop("asset"),
        "a sparse accessor": lambda d: d["accessors"][0].update(sparse={"count": 1}),
        "an accessor without a view": lambda d: d["accessors"][0].pop("bufferView"),
        "a strided view": lambda d: d["bufferViews"][d["accessors"][0]["bufferView"]].update(byteStride=16),
        "a second buffer": lambda d: d["buffers"].append({"byteLength": 4}),
        "a buffer of another file": lambda d: d["buffers"][0].update(uri="a.bin"),
        "an image of another file": lambda d: d.update(images=[{"uri": "a.png"}]),
        "a required extension": lambda d: d.update(extensionsRequired=["KHR_draco_mesh_compression"]),
        "an unknown component type": lambda d: d["accessors"][0].update(componentType=5130),
        "an unknown accessor type": lambda d: d["accessors"][0].update(type="MAT3"),
        "a view past the buffer": lambda d: d["bufferViews"][0].update(byteLength=10 ** 6),
        "an accessor past its view": lambda d: d["accessors"][0].update(count=10 ** 6),
        "a view of buffer 1": lambda d: d["bufferViews"][0].update(buffer=1),
        "an accessor of view 99": lambda d: d["accessors"][0].update(bufferView=99),
        "attribute 99": lambda d: primitive(d)["attributes"].update(POSITION=99),
        "indices 99": lambda d: primitive(d).update(indices=99),
        "material 99": lambda d: primitive(d).update(material=99),
        "a vertex past the last": lambda d: d["accessors"][primitive(d)["attributes"]["POSITION"]].update(count=3),
        "a joint past the skin": lambda d: d["skins"][0]["joints"].pop(),
        "skin joint 99": lambda d: d["skins"][0].update(joints=[0, 99]),
        "inverse bind 99": lambda d: d["skins"][0].update(inverseBindMatrices=99),
        "skeleton 99": lambda d: d["skins"][0].update(skeleton=99),
        "child 99": lambda d: d["nodes"][0].update(children=[99]),
        "a node below itself": lambda d: d["nodes"][1].update(children=[0]),
        "a node with two parents": lambda d: d["nodes"][2].update(children=[1]),
        "mesh 99": lambda d: d["nodes"][-1].update(mesh=99),
        "skin 99": lambda d: d["nodes"][-1].update(skin=99),
        "scene node 99": lambda d: d["scenes"][0].update(nodes=[99]),
        "scene 99": lambda d: d.update(scene=99),
        "texture 99": lambda d: d["materials"][0]["pbrMetallicRoughness"]["baseColorTexture"].update(index=99),
        "emissive texture 99": lambda d: d["materials"][0].update(emissiveTexture={"index": 99}),
        "texture source 99": lambda d: d["textures"][0].update(source=99),
        "texture sampler 99": lambda d: d["textures"][0].update(sampler=99),
        "image view 99": lambda d: d["images"][0].update(bufferView=99),
        "sampler input 99": lambda d: d["animations"][0]["samplers"][0].update(input=99),
        "sampler output 99": lambda d: d["animations"][0]["samplers"][0].update(output=99),
        "channel sampler 99": lambda d: d["animations"][0]["channels"][0].update(sampler=99),
        "channel node 99": lambda d: d["animations"][0]["channels"][0]["target"].update(node=99),
    }
    for name, change in cases.items():
        refuses(lambda: glb.parse(edited(change)), FormatError, name)


# values --------------------------------------------------------------------------------------

def json_bytes_writes_the_committed_body_form(tmp: Path) -> None:
    values = module("values")
    committed = (TOOLS / "contracts" / "body_form.json").read_bytes()
    expect(values.json_bytes(json.loads(committed)) == committed, "body_form.json comes out differently")


def json_bytes_rounds_and_sorts(tmp: Path) -> None:
    values = module("values")
    got = values.json_bytes({"b": (1, 2.00000049, -0.0, -1e-9), "a": {"d": True, "c": None}, "e": "x"})
    expect(got == b'{"a":{"c":null,"d":true},"b":[1,2.0,0.0,0.0],"e":"x"}\n', f"got {got!r}")
    got = values.json_bytes({"a": np.float32(0.5), "b": np.int64(3), "c": np.array([[0.1234567]]),
                             "d": np.bool_(False)})
    expect(got == b'{"a":0.5,"b":3,"c":[[0.123457]],"d":false}\n', f"numpy values give {got!r}")
    for bad in (math.nan, math.inf, -math.inf, np.float64("nan"), np.array([1.0, np.nan]), {1: 2}, {"a": {1, 2}},
                b"bytes"):
        refuses(lambda: values.json_bytes({"a": bad}), FormatError, f"json_bytes of {bad!r}")
    given = {"a": [0.1234567]}
    values.json_bytes(given)
    expect(given == {"a": [0.1234567]}, "json_bytes changes its argument")


def made_up_design() -> tuple[list[Chart], dict[str, np.ndarray]]:
    points = np.array([[[0, 0, 0], [1, 0, 0]], [[0, 1, 0], [1, 1, 0]]], dtype=np.float64)
    normals = np.tile([0.0, 0.0, 1.0], (2, 2, 1))
    weights = Weights(np.array([[1, 0, 0, 0]]), np.array([[1.0, 0, 0, 0]]))
    charts = [Chart("plate", points, normals, "steel", weights, 1, False),
              Chart("strap", points + 1, normals, "leather", weights, 0, False)]
    return charts, {"base": texture(), "surface": texture()[::2, ::2]}


def design_hash_of(change=None) -> str:
    charts, textures = made_up_design()
    if change:
        charts, textures = change(charts, textures)
    return module("values").design_hash(charts, textures)


def design_hash_follows_geometry_and_paint(tmp: Path) -> None:
    first = design_hash_of()
    expect(len(first) == 64 and int(first, 16) >= 0, f"not a sha256: {first!r}")
    expect(design_hash_of() == first, "the same design gives two hashes")

    def chart(**changed):
        def change(charts, textures):
            old = charts[0]
            fields = {name: getattr(old, name) for name in
                      ("name", "points", "normals", "material", "weights", "layer", "wrap")}
            fields.update(changed)
            return [Chart(**fields), charts[1]], textures
        return change

    points = made_up_design()[0][0].points
    moved = points.copy()
    moved[1, 1, 2] += 1e-4
    noise = points + 1e-9
    other_weights = Weights(np.array([[2, 0, 0, 0]]), np.array([[1.0, 0, 0, 0]]))

    def texel(charts, textures):
        base = textures["base"].copy()
        base[3, 4, 1] += 1
        return charts, {**textures, "base": base}

    expect(design_hash_of(chart(points=noise)) == first, "noise below a rounding step changes the hash")
    expect(design_hash_of(chart(points=points - 0.0)) == first, "the sign of zero changes the hash")
    expect(design_hash_of(lambda c, t: (c, dict(reversed(list(t.items()))))) == first,
           "the order of the textures changes the hash")
    changes = {
        "a moved vertex": chart(points=moved),
        "another normal": chart(normals=-made_up_design()[0][0].normals),
        "another material": chart(material="gold"),
        "another name": chart(name="boss"),
        "another layer": chart(layer=2),
        "a wrap": chart(wrap=True),
        "another joint": chart(weights=other_weights),
        "one texel": texel,
        "a role renamed": lambda c, t: (c, {"base": t["base"], "glow": t["surface"]}),
        "a chart left out": lambda c, t: (c[:1], t),
        "another shape of the grid": chart(points=points.reshape(1, 4, 3),
                                           normals=made_up_design()[0][0].normals.reshape(1, 4, 3)),
    }
    for name, change in changes.items():
        expect(design_hash_of(change) != first, f"{name} leaves the hash as it was")
    refuses(lambda: design_hash_of(chart(points=points * np.nan)), FormatError, "a design with NaN")


def rng_is_seeded_by_the_name(tmp: Path) -> None:
    values = module("values")
    seed = int.from_bytes(hashlib.sha256("plate.iron".encode()).digest(), "big")
    expected = np.random.default_rng(seed).random(8)
    expect(np.array_equal(values.rng("plate.iron").random(8), expected), "rng is not seeded by sha256 of the name")
    expect(np.array_equal(values.rng("plate.iron").random(8), expected), "rng keeps state")
    expect(not np.array_equal(values.rng("plate.steel").random(8), expected), "two names give one stream")


def hash_and_rng_are_the_same_in_two_processes(tmp: Path) -> None:
    here = f"{design_hash_of()} {module('values').rng('a name').random(4).tolist()}"
    code = ("import sys; sys.path.insert(0, sys.argv[1]); import check_artkit_store as c; "
            "print(c.design_hash_of(), c.module('values').rng('a name').random(4).tolist())")
    for seed in ("1", "2"):
        done = subprocess.run([sys.executable, "-c", code, str(Path(__file__).parent)], capture_output=True, text=True,
                              timeout=CHILD_SECONDS, env={**os.environ, "PYTHONHASHSEED": seed})
        expect(done.stdout.strip() == here, f"another process gives {done.stdout.strip()!r} {done.stderr[-300:]}")


def same(a: bytes, b: bytes, suffix: str) -> str | None:
    result = module("values").same_art(a, b, suffix)
    expect(result is None or (isinstance(result, str) and result), f"same_art gives {result!r}")
    return result


def same_art_of_json(tmp: Path) -> None:
    a = b'{"a":[1,0.5],"b":{"c":"x","d":true}}\n'
    expect(same(a, a, ".json") is None, "equal bytes differ")
    expect(same(a, b'{ "b": {"d": true, "c": "x"}, "a": [1.0, 0.500001] }', ".json") is None,
           "other layout and one rounding step differ")
    for name, b in (("a number", a.replace(b"0.5", b"0.500003")), ("a text", a.replace(b'"x"', b'"y"')),
                    ("true for 1", a.replace(b"true", b"1")), ("a longer list", a.replace(b"0.5", b"0.5,2")),
                    ("another key", a.replace(b'"c"', b'"e"')), ("a broken file", a[:-5])):
        expect(same(a, b, ".json") is not None, f"{name} counts as the same")
        expect(same(b, a, ".json") is not None, f"{name} counts as the same the other way round")


def same_art_of_png(tmp: Path) -> None:
    source = texture()
    a, b = png(source, 0), png(source, 9)
    expect(a != b and same(a, b, ".png") is None, "the same pixels compressed otherwise differ")
    near = source.copy()
    near[2, 2, 0] += 2
    expect(same(a, png(near), ".png") is None, "a pixel off by 2 differs")
    far = source.copy()
    far[2, 2, 0] += 3
    expect(same(a, png(far), ".png") is not None, "a pixel off by 3 counts as the same")
    expect(same(a, png(source[:4]), ".png") is not None, "another size counts as the same")
    expect(same(a, png(source[:, :, :3]), ".png") is not None, "other channels count as the same")
    expect(same(a, a[:-20], ".png") is not None, "a cut PNG counts as the same")


def same_art_of_glb(tmp: Path) -> None:
    a = small_glb()
    expect(same(a, small_glb(level=0), ".glb") is None, "a texture compressed otherwise differs")
    for name, other in (("a position", small_glb(move=1e-5)), ("a weight", small_glb(weight=1 / 65535)),
                        ("a time", small_glb(time=1e-6))):
        expect(other != a and same(a, other, ".glb") is None, f"{name} one rounding step off differs")
    pixel = texture()
    pixel[0, 0, 0] += 3
    for name, other in (("a moved vertex", small_glb(move=1e-4)), ("another weight", small_glb(weight=1e-3)),
                        ("another time", small_glb(time=1e-4)), ("another name", small_glb(name="skin")),
                        ("another value", small_glb(roughness=0.8)), ("a pixel off by 3", small_glb(image=pixel)),
                        ("a cut file", a[:-8])):
        expect(same(a, other, ".glb") is not None, f"{name} counts as the same")
        expect(same(other, a, ".glb") is not None, f"{name} counts as the same the other way round")


def same_art_of_other_files(tmp: Path) -> None:
    expect(same(b"abc", b"abc", ".txt") is None, "equal bytes of another kind differ")
    expect(same(b"abc", b"abd", ".txt") is not None, "other bytes of another kind count as the same")


CASES = [
    read_file_gives_bytes_or_none, pixels_reads_png, pixels_refuses_what_is_no_png, contract_table_and_shipped_read,
    names_that_leave_their_folder_are_refused, parse_reads_what_the_writer_wrote, parse_reads_the_enemies,
    parse_refuses_every_cut, parse_raises_nothing_else_for_changed_bytes, parse_refuses_wrong_values,
    parse_refuses_foreign_sparse_strided_and_bad_indices, json_bytes_writes_the_committed_body_form,
    json_bytes_rounds_and_sorts, design_hash_follows_geometry_and_paint, rng_is_seeded_by_the_name,
    hash_and_rng_are_the_same_in_two_processes, same_art_of_json, same_art_of_png, same_art_of_glb,
    same_art_of_other_files,
]


def main() -> int:
    global full
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="more cuts and more changed bytes")
    parser.add_argument("--only", metavar="PATTERN", help="names of cases")
    arguments = parser.parse_args()
    full = arguments.full
    cases = [case for case in CASES if fnmatch.fnmatch(case.__name__, arguments.only or "*")]
    if not cases:
        print(f"no case matches {arguments.only!r}")
        return 2
    problems = 0
    for case in cases:
        failures.clear()
        try:
            with tempfile.TemporaryDirectory() as tmp:
                case(Path(tmp))
        except Exception as error:  # noqa: BLE001 - any exception is a problem of its case
            failures.append(f"{type(error).__name__}: {error}")
        for message in failures[:10]:
            line = " ".join(message.split())[:300]
            print(f"FAIL {case.__name__}: {line}")
        problems += len(failures)
    print(f"artkit store: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
