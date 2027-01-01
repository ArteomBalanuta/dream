"""The label strip at the foot of a picture, drawn from a small table of letters."""
import numpy as np

# 5 x 7 letters, one number per row, the left pixel in the highest of 5 bits
_GLYPHS = {
    "A": (14, 17, 17, 31, 17, 17, 17), "B": (30, 17, 17, 30, 17, 17, 30), "C": (14, 17, 16, 16, 16, 17, 14),
    "D": (30, 17, 17, 17, 17, 17, 30), "E": (31, 16, 16, 30, 16, 16, 31), "F": (31, 16, 16, 30, 16, 16, 16),
    "G": (14, 17, 16, 23, 17, 17, 15), "H": (17, 17, 17, 31, 17, 17, 17), "I": (14, 4, 4, 4, 4, 4, 14),
    "J": (7, 2, 2, 2, 2, 18, 12), "K": (17, 18, 20, 24, 20, 18, 17), "L": (16, 16, 16, 16, 16, 16, 31),
    "M": (17, 27, 21, 21, 17, 17, 17), "N": (17, 25, 21, 19, 17, 17, 17), "O": (14, 17, 17, 17, 17, 17, 14),
    "P": (30, 17, 17, 30, 16, 16, 16), "Q": (14, 17, 17, 17, 21, 18, 13), "R": (30, 17, 17, 30, 20, 18, 17),
    "S": (15, 16, 16, 14, 1, 1, 30), "T": (31, 4, 4, 4, 4, 4, 4), "U": (17, 17, 17, 17, 17, 17, 14),
    "V": (17, 17, 17, 17, 17, 10, 4), "W": (17, 17, 17, 21, 21, 21, 10), "X": (17, 17, 10, 4, 10, 17, 17),
    "Y": (17, 17, 10, 4, 4, 4, 4), "Z": (31, 1, 2, 4, 8, 16, 31),
    "0": (14, 17, 19, 21, 25, 17, 14), "1": (4, 12, 4, 4, 4, 4, 14), "2": (14, 17, 1, 2, 4, 8, 31),
    "3": (31, 2, 4, 2, 1, 17, 14), "4": (2, 6, 10, 18, 31, 2, 2), "5": (31, 16, 30, 1, 1, 17, 14),
    "6": (6, 8, 16, 30, 17, 17, 14), "7": (31, 1, 2, 4, 8, 8, 8), "8": (14, 17, 17, 14, 17, 17, 14),
    "9": (14, 17, 17, 15, 1, 2, 12),
    " ": (0, 0, 0, 0, 0, 0, 0), ".": (0, 0, 0, 0, 0, 12, 12), ",": (0, 0, 0, 0, 12, 4, 8),
    ":": (0, 12, 12, 0, 12, 12, 0), ";": (0, 12, 12, 0, 12, 4, 8), "-": (0, 0, 0, 31, 0, 0, 0),
    "_": (0, 0, 0, 0, 0, 0, 31), "+": (0, 4, 4, 31, 4, 4, 0), "/": (0, 1, 2, 4, 8, 16, 0),
    "(": (2, 4, 8, 8, 8, 4, 2), ")": (8, 4, 2, 2, 2, 4, 8), "?": (14, 17, 1, 2, 4, 0, 4),
}
SCALE = 2
_ADVANCE, _LINE, _PAD = 6 * SCALE, 10 * SCALE, 8
_BACK, _INK = (16, 16, 18), (220, 220, 220)


def listed(head: str, names: list[str], width: int = 80) -> list[str]:
    """`head: a, b, c` in lines of about `width` letters, so a long list does not widen or leave the picture."""
    lines = [f"{head}: {names[0]}"]
    for name in names[1:]:
        if len(lines[-1]) + len(name) + 2 > width:
            lines[-1] += ","
            lines.append(f"  {name}")
        else:
            lines[-1] += f", {name}"
    return lines


def size(lines: list[str]) -> tuple[int, int]:
    """(width, height) of the strip that holds `lines`."""
    return max(map(len, lines)) * _ADVANCE + 2 * _PAD, len(lines) * _LINE + 2 * _PAD


def draw(image: np.ndarray, lines: list[str]) -> None:
    """Writes `lines` in a dark strip over the foot of `image` (H,W,3)."""
    height = size(lines)[1]
    image[-height:] = _BACK
    top = image.shape[0] - height + _PAD
    for row, line in enumerate(lines):
        for column, letter in enumerate(line.upper()):
            bits = np.array(_GLYPHS.get(letter, _GLYPHS["?"]))[:, None] >> np.arange(4, -1, -1) & 1
            dots = np.kron(bits, np.ones((SCALE, SCALE), int)).astype(bool)
            y, x = top + row * _LINE, _PAD + column * _ADVANCE
            cell = image[y:y + dots.shape[0], x:x + dots.shape[1]]
            cell[dots[:cell.shape[0], :cell.shape[1]]] = _INK
