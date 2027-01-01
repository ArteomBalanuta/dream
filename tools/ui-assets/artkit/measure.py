"""The measures of a figure: one ruler for the checks of `figure` and `equipment` and for those who make the art."""


def coverage(rig, meshes, joints, yaw, pitch=50., px_per_unit=160.):
    raise NotImplementedError("artkit: coverage")


def show_through(rig, body, items, joints, openings=(), yaws=range(0, 360, 45)):
    raise NotImplementedError("artkit: show_through")


def stretch(rig, mesh, joints, percentile=99.):
    raise NotImplementedError("artkit: stretch")


def piercing(rig, under, over, joints):
    raise NotImplementedError("artkit: piercing")


def clearance(mesh, field):
    raise NotImplementedError("artkit: clearance")


def open_edges(mesh):
    raise NotImplementedError("artkit: open_edges")
