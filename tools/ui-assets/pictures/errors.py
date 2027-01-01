"""What ends a run with its own exit code, and the nearest names of an unknown one."""


class Usage(Exception):
    """Wrong use or an unknown name: exit 2."""


class Missing(Exception):
    """An asset is missing or breaks its contract: exit 3."""


class NoModel(Missing):
    """There is no file of a model that the game knows; a stand-in may take its place."""


def _distance(first: str, second: str) -> int:
    row = list(range(len(second) + 1))
    for i, a in enumerate(first, 1):
        last, row[0] = row[0], i
        for j, b in enumerate(second, 1):
            last, row[j] = row[j], min(row[j] + 1, row[j - 1] + 1, last + (a != b))
    return row[-1]


def unknown(what: str, name: str, known) -> Usage:
    nearest = sorted(known, key=lambda other: (_distance(name, other), other))[:3]
    hint = f"; nearest: {', '.join(nearest)}" if nearest else ""
    return Usage(f"unknown {what} {name!r}{hint}")
