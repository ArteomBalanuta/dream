"""Charts in an atlas: a rectangle for each chart by the size of its surface, and triangles and texels from the grid."""


def layout(charts, size):
    raise NotImplementedError("artkit: layout")


def build_mesh(charts, layout):
    raise NotImplementedError("artkit: build_mesh")
