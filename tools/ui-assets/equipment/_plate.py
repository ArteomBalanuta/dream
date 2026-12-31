"""The plate set: the plain cuirass with its shirt and sleeves."""
from contracts.artkit import Chart, Mesh, Painter

CUIRASS: dict = {}


def cuirass(density: float) -> list[Chart]:
    return []


def cuirass_paint(painter: Painter) -> None:
    raise NotImplementedError("cuirass_paint")


def cuirass_down(mesh: Mesh) -> Mesh:
    raise NotImplementedError("cuirass_down")
