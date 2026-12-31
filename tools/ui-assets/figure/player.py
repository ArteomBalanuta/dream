"""The player's body: one closed skin on the rig, in plain colours."""


def require_closed(faces) -> None:
    """Every edge of the triangles belongs to exactly two of them, else ShapeError."""
    raise NotImplementedError("figure: require_closed")


def build() -> bytes:
    """animations/players/human.glb."""
    raise NotImplementedError("figure: build")
