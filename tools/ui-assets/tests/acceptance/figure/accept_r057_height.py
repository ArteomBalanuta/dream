"""R057: the figure keeps today's height."""
import _body as body
from _accept import run

REQUIREMENTS = ("R057",)


WITHIN = .025             # 1 px: one rig unit is 40 px at 1440x1024 and 18 m (picture_tool.md)


def the_crown_and_the_soles_are_where_they_are_today():
    points, _ = body.body()
    low, high = float(points[:, 1].min()), float(points[:, 1].max())
    assert abs(high - body.HEIGHT) <= WITHIN, (
        f"R057 human.glb: crown at {high:.4f}, {body.HEIGHT} within {WITHIN} expected")
    assert abs(low) <= WITHIN, f"R057 human.glb: soles at {low:.4f}, 0 within {WITHIN} expected"

run(body.self_check, the_crown_and_the_soles_are_where_they_are_today)
