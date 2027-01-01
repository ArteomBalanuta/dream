"""The kept old picture on the left, the new art on the right."""


def arguments(command: str, parser) -> None:
    """The command's own options."""
    raise NotImplementedError


def plan(command: str, options, run) -> list[tuple]:
    """(name, moment, look, yaw, size, make, arguments) of every picture; draws nothing."""
    return []
