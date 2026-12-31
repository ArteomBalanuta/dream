"""Plates and sheets: grids of points that keep their distance from the body."""


def curve(x, y, at):
    raise NotImplementedError("artkit: curve")


def limb(a, b, rows):
    raise NotImplementedError("artkit: limb")


def plate(name, material, rows, weights, *, layer, base, clear, nu=20, nv=6, arc=None, keel=None, hem0=None,
          hem1=None, thick=.012, rim=None, rim_material=None):
    raise NotImplementedError("artkit: plate")


def sheet(name, material, rows, cols, at, weights, *, layer):
    raise NotImplementedError("artkit: sheet")


def mirrored(charts):
    raise NotImplementedError("artkit: mirrored")
