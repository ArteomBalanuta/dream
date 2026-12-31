"""The only module of ArtKit that opens anything: files, contracts, tables, shipped art and PNG pixels."""
from __future__ import annotations

import io
import json
import re
from pathlib import Path
from typing import Mapping

import numpy as np
from PIL import Image

from contracts.artkit import ArtError, FormatError

_TOOLS = Path(__file__).resolve().parents[1]
_GAME = _TOOLS.parents[1] / "dream"
# One name of a path: no separator or drive, and no trailing dot or space, which Windows drops (".. " is "..").
_NAME = re.compile(r'[^\x00-\x1f/\\:*?"<>|]*[^\x00-\x1f/\\:*?"<>|. ]')
_PNG = b"\x89PNG\r\n\x1a\n"
_PNG_END = b"\0\0\0\0IEND\xaeB`\x82"


def read_file(path: Path) -> bytes | None:
    """The file's bytes; None when there is no such file."""
    try:
        return Path(path).read_bytes()
    except FileNotFoundError:
        return None


def pixels(png: bytes) -> np.ndarray:
    """(H,W,C) uint8 with C from 1 to 4; a palette comes out as its colours."""
    # Byte 24 is the header's bit depth; Pillow would cut 16 bit colour down to 8 without a word, and it takes a file
    # that lost the end of its end chunk.
    if png[:8] != _PNG or png[-12:] != _PNG_END or png[24] > 8:
        raise FormatError("png: not an 8 bit PNG")
    try:
        with Image.open(io.BytesIO(png), formats=("PNG",)) as image:
            image.verify()  # every chunk's checksum, up to the end chunk
        with Image.open(io.BytesIO(png), formats=("PNG",)) as image:
            image.load()
            see_through = "transparency" in image.info
            if image.mode in ("P", "PA"):
                image = image.convert("RGBA" if see_through or image.mode == "PA" else "RGB")
            elif see_through:
                image = image.convert("LA" if image.mode in ("1", "L") else "RGBA")
            elif image.mode == "1":
                image = image.convert("L")
            array = np.array(image, dtype=np.uint8)
    except Exception as error:  # Pillow raises many kinds for a broken file
        raise FormatError(f"png: {type(error).__name__}: {error}") from error
    return array if array.ndim == 3 else array[:, :, None]


def contract(name: str) -> Mapping:
    """contracts/<name>.json."""
    _check_name(name)
    return _json(_TOOLS / "contracts" / f"{name}.json")


def table(family: str, name: str) -> Mapping:
    """<family>/_<name>.json."""
    _check_name(family)
    _check_name(name)
    return _json(_TOOLS / family / f"_{name}.json")


def shipped(path: str) -> bytes:
    """A generated file under dream/, named with '/'."""
    for name in path.split("/"):
        _check_name(name)
    return _required(_GAME / path)


def _check_name(name: str) -> None:
    if not _NAME.fullmatch(name):
        raise ArtError(f"not a name inside its folder: {name!r}")


def _required(path: Path) -> bytes:
    data = read_file(path)
    if data is None:
        raise ArtError(f"no such file: {path}")
    return data


def _json(path: Path) -> Mapping:
    try:
        return json.loads(_required(path).decode("utf-8"))
    except (ValueError, RecursionError) as error:  # bad text, bad JSON, a number too long
        raise FormatError(f"{path.name}: {error}") from error
