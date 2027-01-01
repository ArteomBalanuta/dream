"""A made-up enemy of two parts on a rig of four joints, with one movement: what the checks of the forge build.

Between them the body and its look use every shape of `_form.py` and the surfaces bone, iron, cloth and leather; a
band on the back glows.
"""
import math

import numpy as np

from enemies import _atlas
from enemies._form import Flesh, blade, chain, ring, sheet, solid, tube, vec
from enemies._rig import Glb, Joints, pack_glb
from enemies._skins import DEEP, bone, cloth, iron, leather

HEIGHT = 0.6
LOOKS = dict(plain=("body",), geared=("body", "look-gear"))
GLOW = vec(1.0, 0.6, 0.2)
# name, parent, local place
NODES = (("root", None, (0, 0.3, 0)), ("spine", "root", (0, 0.02, 0.1)), ("head", "spine", (0, 0.1, 0.12)),
         ("tail", "root", (0, 0.02, -0.16)))


def _clip_file():
    """The made-up clip file: the rig, and in `idle` the head nods while the tail dips a little."""
    nodes = [dict(name=name, translation=list(place)) for name, _, place in NODES]
    names = [name for name, _, _ in NODES]
    for number, (_, parent, _) in enumerate(NODES):
        if parent:
            nodes[names.index(parent)].setdefault("children", []).append(number)
    nod = [(0, 0, 0, 1), (math.sin(0.1), 0, 0, math.cos(0.1)), (0, 0, 0, 1)]
    tail = NODES[names.index("tail")][2]
    dip = [tail, (tail[0], tail[1] - 0.005, tail[2]), tail]
    tracks = [("SCALAR", [0.0, 0.5, 1.0]), ("VEC4", nod), ("VEC3", dip)]
    data = bytearray()
    views, accessors = [], []
    for kind, values in tracks:
        array = np.asarray(values, "<f4")
        views.append(dict(buffer=0, byteOffset=len(data), byteLength=array.nbytes))
        data.extend(array.tobytes())
        accessors.append(dict(bufferView=len(views) - 1, componentType=5126, count=len(array), type=kind))
    animation = dict(name="idle", samplers=[dict(input=0, output=1), dict(input=0, output=2)],
                     channels=[dict(sampler=0, target=dict(node=names.index("head"), path="rotation")),
                               dict(sampler=1, target=dict(node=names.index("tail"), path="translation"))])
    document = dict(asset=dict(version="2.0"), scene=0, scenes=[dict(nodes=[0])], nodes=nodes, bufferViews=views,
                    accessors=accessors, animations=[animation], buffers=[dict(byteLength=len(data))])
    return Glb(pack_glb(document, data))


def _glowing(texel):
    return dict(c=DEEP, r=0.6, glow=np.broadcast_to(GLOW, texel.position.shape))


def _body(rig):
    flesh = Flesh(rig, 0.03)
    flesh.add("root", (0, 0.3, -0.14), (0, 0.31, 0.0), 0.08, 0.09)
    flesh.add("spine", (0, 0.31, 0.0), (0, 0.33, 0.12), 0.09, 0.08)
    flesh.add("head", (0, 0.4, 0.2), (0, 0.4, 0.28), 0.065, 0.04)
    flesh.sleeve(["root", "spine"], [(0, 0.3, -0.22), (0, 0.31, 0.0), (0, 0.33, 0.2)], (0, -1, 0))
    flesh.sleeve(["head"], [(0, 0.39, 0.13), (0, 0.4, 0.32)], (0, -1, 0))
    forms = [flesh.mesh(0.016, 500, bone(1))]
    forms.append(ring(rig, (0, 0.325, 0.06), (0, 0, 1), 0.095, 0.022, 0.01, "spine", _glowing, sides=16))
    for k in (1, -1):
        leg = [(0.05 * k, 0.28, -0.08, 0.035), (0.08 * k, 0.15, -0.06, 0.022), (0.08 * k, 0.04, -0.07, 0.015)]
        forms.append(solid(rig, tube(leg, 8, 7), "root", bone(2), "leg"))
        claw = blade((0.08 * k, 0.04, -0.07), (0, -0.05, 1), (1, 0, 0), 0.05, 0.02)
        forms.append(solid(rig, claw, "root", iron(3), "claw"))
    return forms


def _gear(rig):
    def flap(u, v):
        return ((v - 0.5) * 0.16, 0.41 - 0.14 * u, -0.06 - 0.08 * u)

    forms = [solid(rig, sheet(flap, 5, 5), "root", cloth(vec(0.1, 0.03, 0.03), vec(0.2, 0.18, 0.14), 4))]
    strap = [(0, 0.32, -0.16, 0.02), (0, 0.28, -0.24, 0.015), (0, 0.22, -0.28, 0.008)]
    forms.append(solid(rig, tube(strap, 6, 6), "tail", leather(seed=5)))
    forms += chain(rig, [(0, 0.22, -0.28), (0, 0.12, -0.3), (0, 0.022, -0.3)], "tail", 7, 0.03, iron(6))
    return forms


def build():
    """The model's bytes; it reads nothing."""
    rig = Joints(_clip_file(), HEIGHT, HEIGHT)
    parts = {"body": _body(rig), "look-gear": _gear(rig)}
    out, texels = _atlas.assemble(parts, 128)
    textures = _atlas.paint(out, texels, directions=16)
    return _atlas.write(rig, "example", out, textures, [(rig.glb, "idle", "idle")])
