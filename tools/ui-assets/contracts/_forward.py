"""The forwarding rule of the Python contracts: the implementation is looked up when it is called, never at import."""
import sys
from importlib import import_module


def target(module: str, owner: str, name: str) -> object:
    """`name` of `module`; NotImplementedError("<owner>: <name>") while the module or the name is missing.

    An import error inside an implementation that exists is raised as it is.
    """
    try:
        found = import_module(module)
    except ModuleNotFoundError as error:
        parts = module.split(".")
        if error.name not in {".".join(parts[:i + 1]) for i in range(len(parts))}:
            raise
        found = None
    missing = object()
    value = getattr(found, name, missing)
    # a submodule that shares its name with a function (artkit.raster) is not that function
    if value is missing or isinstance(value, type(sys)):
        raise NotImplementedError(f"{owner}: {name}")
    return value
