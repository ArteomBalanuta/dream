"""The range poses of the fit checks (D-40): what clips/_fit_poses.json holds."""
from contracts import artkit as kit


def table_bytes() -> bytes:
    """The table as canonical JSON."""
    return kit.json_bytes({"schema": "dream.fit-poses/1", "rig": 1, "poses": []})
