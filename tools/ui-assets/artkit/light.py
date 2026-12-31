"""A triangle rasteriser, and occlusion per texel from depth pictures of the occluders."""


def occlusion(texels, occluders, *, directions=72):
    raise NotImplementedError("artkit: occlusion")


def raster(positions, faces, view, width, height):
    raise NotImplementedError("artkit: raster")
