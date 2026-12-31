"""Weights that bind points to the joints of the rig."""


def rigid(joint):
    raise NotImplementedError("artkit: rigid")


def lame(joint, helper, share):
    raise NotImplementedError("artkit: lame")


def smooth(points, reach, blend):
    raise NotImplementedError("artkit: smooth")


def cloth(points, chains):
    raise NotImplementedError("artkit: cloth")
