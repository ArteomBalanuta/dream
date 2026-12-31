"""HumanRig: load it, pose it with its helper joints, skin a mesh to it."""


def load_rig():
    raise NotImplementedError("artkit: load_rig")


def pose(rig, turns, *, pelvis=(0, 0, 0), root=(0, 0, 0)):
    raise NotImplementedError("artkit: pose")


def skin(rig, mesh, joints):
    raise NotImplementedError("artkit: skin")
