"""Today's part models of the C# catalogues, read as text."""
from typing import Callable

Read = Callable[[str], bytes]  # a path from the repository root


def read_palette(path, enum_name):
    raise NotImplementedError


def read_models(path, enum_name):
    raise NotImplementedError


def load_obj(path):
    raise NotImplementedError


def obj(text):
    raise NotImplementedError


def known(read: Read) -> list[str]:
    raise NotImplementedError


def sets(read: Read) -> dict[str, dict[str, str]]:
    raise NotImplementedError


def tier(read: Read, name: str) -> str:
    raise NotImplementedError
