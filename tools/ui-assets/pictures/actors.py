"""The enemies and the villagers."""


def arguments(command: str, parser) -> None:
    """The command's own options."""
    raise NotImplementedError


def plan(command: str, options, run) -> list[tuple]:
    """(name, moment, look, yaw, size, make, arguments) of every picture; draws nothing."""
    return []


def enemy_frames(sources, enemy: str, clip: str, count: int = 12, speed: float | None = None) -> tuple[list, float]:
    """Per frame its parts and `EnemySample.ground` (model units), then the rig_height."""
    return [], 1.2
