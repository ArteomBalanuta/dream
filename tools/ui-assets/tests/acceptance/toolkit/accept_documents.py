"""The skills, the documents and the ledger describe what the repository is now.

Each test holds the stale statement as a pattern and the true one with its fact read from the code, so that a document
which only drops the subject stays red, and so does one that keeps the old sentence beside the new. The r000_ tests
show the measures on made-up text.
"""
import re
import tempfile
from pathlib import Path

from _accept import run
from _documents_text import adding, how_to, judge, missing_paths, named_paths, plain, sections

REQUIREMENTS = ("R000", "R201", "R226", "R227", "R228",
                "R229", "R230", "R231", "R232", "R233", "R234", "R235", "R236")

ROOT = Path(__file__).resolve().parents[5]
SKILL = "skills/generating-dream-assets"
RENDERING = "docs/rendering-and-assets.md"
BRIEF = "docs/handoff/graphics-stack-brief.md"
NO_TONEMAP = r"\b(?:no|without(?: a| any)?) (?:(?:hdr(?: target)?|bloom|gamma encode),? (?:or )?)*tone[- ]?map"
TONE_PASS = (r"tone[- ]?(?:map|shoulder|curve)|shoulder[^.]{0,80}(?:knee|roll|compress|clip)"
             r"|(?:knee|roll|compress)[^.]{0,80}shoulder|postTone")


def read(path: str) -> str:
    return (ROOT / path).read_text(encoding="utf-8")


def read_all(pattern: str) -> list[str]:
    files = sorted(ROOT.glob(pattern))
    assert files, f"no file matches {pattern}"
    return [path.read_text(encoding="utf-8") for path in files]


def check(problems: list[str]) -> None:
    assert not problems, "\n  " + "\n  ".join(problems)


def fact(path: str, pattern: str) -> str:
    """What the code says, as the first group of `pattern`; a pattern that finds nothing is red, never a pass."""
    found = re.search(pattern, read(path))
    assert found, f"{path} no longer holds {pattern!r}: the fact this document test reads has moved"
    return found[1]


# self-tests of the measures -----------------------------------------------------------------------

def r000_marks_and_line_breaks_do_not_hide_a_statement():
    assert plain("## Head\n- There is **no**\n  `tonemap`, see a_b.") == "Head There is no tonemap, see a_b."


def r000_a_true_document_passes_and_each_fault_fails():
    stale, true = {"the size of 144": r"\b144 bytes"}, {"the size of 272": r"\b272 bytes"}
    check(judge("The block is **272 bytes**.", stale, true))
    assert judge("The block is 144 bytes.", stale, true), "a stale statement passed"
    assert judge("The block is a block.", stale, true), "a document that drops the subject passed"
    assert judge("It is 144\nbytes. It is 272 bytes.", stale, true), "the old sentence beside the new passed"


def r000_a_denied_statement_is_not_the_statement():
    stale = {"a fixed rig": r"fixed rig"}
    check(judge("The camera is no longer a fixed rig.", stale, {}))
    assert judge("The camera is a fixed rig.", stale, {})


def r000_a_section_holds_its_subsections():
    text = "# Title\nintro\n## A\none\n### B\ntwo\n```\n# not a heading\n```\n## C\nthree"
    assert [s.splitlines()[0] for s in sections(text)] == ["## A", "### B", "## C"]
    assert "two" in sections(text)[0] and "three" not in sections(text)[0]


def r000_a_how_to_is_found_by_what_it_adds_and_where():
    folder = "tools/ui-assets/equipment/"
    for kind, heading in (("item", "Adding an item"), ("set", "Add a new armour set"),
                          ("set", "To add an item, a set or a clip"), ("clip", "Adding a gait clip")):
        assert adding(f"## {heading}\nWrite tools\\ui-assets\\equipment\\x.py", kind, folder), (kind, heading)
    assert not adding("## Adding an item\nAdd a model to WeaponMeshCatalog.", "item", folder), "no new folder"
    assert not adding("## Equipment\nThe modules lie in tools/ui-assets/equipment/.", "item", folder), "no how-to"
    assert not adding(f"## Gates\nAdd it to the expected set of {folder}.", "set", folder), "a gate's set is not one"
    assert not adding(f"## Adding an item\nSee {folder}.", "clip", folder), "an item how-to is none for clips"


def r000_named_paths_must_exist():
    text = "Run `python tools\\a\\gen.py`, write tools/a/<visual id>.py and dream/x/*.glb, see docs/gone.md."
    assert named_paths(text) == ["docs/gone.md", "dream/x", "tools/a", "tools/a/gen.py"]
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        (root / "tools" / "a").mkdir(parents=True)
        (root / "tools" / "a" / "gen.py").touch()
        (root / "dream" / "x").mkdir(parents=True)
        assert missing_paths(text, root) == ["names docs/gone.md, which does not exist"]
        good = ["## Adding a clip\nWrite tools/a/<clip>.py."]
        check(how_to("the skills", good, "clip", "tools/a", root))
        assert how_to("the skills", [good[0] + " Then tools/gone.py."], "clip", "tools/a", root)
        assert how_to("the skills", [], "clip", "tools/a", root), "no document at all passed"


def r000_a_section_must_give_every_gait_its_speed():
    speeds = {"walk": .64, "run": 1.72, "sprint": 4.0}
    assert not says_gaits("The player walks at .64, runs at 1.72 and sprints at 4 m/s.", speeds)
    assert not says_gaits("The player: walk 0.64, run 1.72, sprint 4.0.", speeds)
    assert says_gaits("The player walks at 1.6, runs at 4.3 and sprints at 6.0.", speeds)
    assert says_gaits("The player walks at .64 and runs at 1.72.", speeds), "a gait left out passed"
    assert says_gaits("The player walks, runs and sprints.", speeds)


# the requirements -------------------------------------------------------------------------------

def r201_the_asset_skill_has_no_rule_against_an_equipment_generator():
    documents = [read(f"{SKILL}/SKILL.md"), *read_all(f"{SKILL}/references/*.md")]
    text = "\n\n".join(documents)
    check(judge(text, {
        "that equipment has no generator": r"(have|has|with) no generator|no equipment generator",
        "that nobody adds one": r"do not add one|do not look for a `?gen_equipment",
        "that a new item costs no asset": r"costs? no (asset|GLB)",
    }, {"where the design module of an item goes (tools/ui-assets/equipment/)": r"tools[/\\]ui-assets[/\\]equipment\b"}))


def says_how_to_add(kind: str, folder: str) -> None:
    """The skills, the rendering document and the ledger each say it."""
    problems = []
    for source, pattern in (("the skills", "skills/**/*.md"), (RENDERING, RENDERING), ("the ledger", "docs/ledger/**/*.md")):
        problems += how_to(source, read_all(pattern), kind, folder, ROOT)
    check(problems)


def r226_the_new_way_to_add_an_item_is_written_down():
    says_how_to_add("item", "tools/ui-assets/equipment")


def r227_the_new_way_to_add_a_set_is_written_down():
    says_how_to_add("set", "tools/ui-assets/equipment")


def r228_the_new_way_to_add_a_clip_is_written_down():
    says_how_to_add("clip", "tools/ui-assets/clips")


def r229_the_graphics_brief_no_longer_denies_the_target_the_tone_pass_specular_and_zoom():
    fact("dream/Rendering/Post/SceneTarget.cs", r"(Rgba16f)")
    fact("dream/shaders/surface.glsl", r"(Blinn-Phong)")
    fact("dream/Client/CameraControl/TacticalCameraLimits.cs", r"(MaxDistanceCap)")
    check(judge(read(BRIEF), {
        "that the only FBO is the shadow map": r"only (?:fbo|framebuffer)[^.]{0,60}shadow map",
        "that there is no HDR target": r"\bno (?:hdr target|post[- ](?:processing )?chain)",
        "that there is no tonemap": NO_TONEMAP,
        "that there is no specular": r"\bno specular",
        "that the zoom is fixed": r"\bfixed (?:rig|zoom|distance)\b|zoom (?:is )?fixed",
    }, {
        "that the world is drawn into an HDR target": r"\bHDR\b|RGBA16F",
        "what rolls off the bright end": TONE_PASS,
        "that there is specular light": r"specular",
        "that the camera zooms": r"zoom[^.]{0,100}(?:range|between|from \d|to \d|wheel|adjust|in and out)"
                                 r"|(?:range|variable|adjustable|wheel)[^.]{0,60}zoom",
    }))


def r230_the_rendering_document_gives_the_real_size_of_frame_lighting():
    size = fact("dream/Rendering/Lighting/FrameLighting.cs", r"SizeInBytes = (\d+);")
    old = {} if size == "144" else {"the size of 144 bytes": r"\b144\b[ -]*(?:bytes?\b|B\b|rounded)"}
    check(judge(read(RENDERING), old, {
        f"that FrameLighting is {size} bytes":
            rf"FrameLighting\b.{{0,200}}?\b{size}[ -]?(?:bytes|B\b)|\b{size}[ -]?(?:bytes|B\b).{{0,80}}?FrameLighting\b",
    }))


def r231_the_rendering_document_no_longer_denies_the_hdr_target_bloom_and_tone_pass():
    fact("dream/Rendering/Post/SceneTarget.cs", r"(Rgba16f)")
    fact("dream/shaders/postTone.glsl", r"(dreamTone\w+)")
    check(judge(read(RENDERING), {
        "that there is no HDR target or bloom":
            r"\bno (?:hdr target|post[- ](?:processing )?chain)|there is no (?:[\w-]+, )*bloom",
        "that there is no tonemap": NO_TONEMAP,
    }, {"that the world is drawn into an HDR target": r"\bHDR\b|RGBA16F",
        "that there is bloom": r"\bbloom", "what rolls off the bright end": TONE_PASS}))


def r232_the_rendering_document_says_the_moon_casts_shadows_at_night():
    fact("dream/Rendering/Core/Render.Shadows.cs", r"(lighting\.MoonDirection\.W \? lighting\.SunDirection)")
    check(judge(read(RENDERING), {
        "that only the sun is shadowed": r"only the sun (?:casts|throws|has)[^.]{0,20}shadow"
                                         r"|against the sun \(multiplied by dreamSunVisibility[^)]*\), the moon",
    }, {"that the moon casts shadows at night":
            r"at night,? moon\) shadow map|at night[^.]{0,80}moon[^.]{0,60}shadow"
            r"|moon[^.]{0,80}shadow[^.]{0,60}night|moon (?:casts|takes)[^.]{0,60}night"}))


def r233_the_rendering_document_names_only_shader_constants_that_exist():
    shaders = "\n".join(read_all("dream/shaders/*.glsl"))
    constants = set(re.findall(r"const\s+float\s+(Equip\w+)", shaders))
    rim = sorted(name for name in constants if re.search(r"Rim|Fresnel", name))
    assert rim, "no shader constant of the equipment edge sheen is left to name"
    document = read(RENDERING)
    named = set(re.findall(r"\bEquip\w*(?:Strength|Base|Metal|Power)\b", document))
    check([f"names {name}, which no shader declares" for name in sorted(named - constants)]
          + judge(document, {}, {f"what sets the edge sheen ({', '.join(rim)})": "|".join(rim)}))


def r234_the_rendering_document_states_the_face_culling_of_actors():
    drawn = set(re.findall(r"enableCulling: (true|false)", read("dream/Rendering/Actors/EnemyRenderer.cs")))
    assert len(drawn) == 1, f"EnemyRenderer.cs draws with culling {drawn or 'unsaid'}: this test must be read again"
    who = r"(?:players|enemies|actors)"
    off = (r"(?:culling (?:is )?(?:off|disabled)|culling turned off|without (?:back[- ]face |face )?culling"
           r"|no (?:back[- ]face |face )?culling|double[- ]sided|both sides)")
    stale = {"that models are always drawn with back-face culling": r"enables depth testing and back[- ]face culling"}
    true = {"that players and enemies are drawn without face culling":
                rf"{who}[^.]{{0,120}}{off}|{off}[^.]{{0,120}}{who}"}
    if drawn == {"true"}:
        stale = {"that actors are drawn without face culling": rf"{who}[^.]{{0,120}}{off}"}
        true = {"that actors are drawn with back-face culling": rf"{who}[^.]{{0,120}}back[- ]face culling"}
    check(judge(read(RENDERING), stale, true))


def r235_the_agent_guide_no_longer_says_the_world_pass_has_no_tonemap():
    fact("dream/shaders/postTone.glsl", r"(dreamTone\w+)")
    check(judge(read("AGENTS.md"), {"that the world pass has no tonemap": NO_TONEMAP},
                {"what rolls off the bright end": TONE_PASS, "that render colours are albedo": r"albedo"}))


def r236_the_rendering_document_describes_the_player_and_its_speeds_as_they_are():
    speeds = {gait: float(fact("dream/Simulation/Players/PlayerCommands.cs",
                               rf"Default{gait.title()}Speed = ([\d.]+)f;")) for gait in ("walk", "run", "sprint")}
    text = read(RENDERING)
    # 1.6, 4.3 and 6.0 are the speeds the old player clips were authored for.
    problems = judge(text, {
        "that the player is the Kenney blocky model": r"kenney blocky (?:player|character model)|\bblocky model\b",
        "that the player has idle and walk only": r"idle for stationary remote actors walk for",
        "an old clip speed": r"(?<![\d.])(?:1\.6|4\.3|6\.0) ?(?:m/s|units?/s|u/s)",
    }, {})
    if not any(not says_gaits(section, speeds) for section in sections(text)):
        listed = ", ".join(f"{gait} {speed:g}" for gait, speed in speeds.items())
        problems.append(f"no section gives the player's gaits with their speeds: {listed}")
    check(problems)


def says_gaits(section: str, speeds: dict[str, float]) -> list[str]:
    """What a section lacks of the player, its three gaits and their speeds."""
    true = {"the player": r"\bplayer"}
    for gait, speed in speeds.items():
        whole, part = f"{speed:.2f}".split(".")
        part = part.rstrip("0")
        if whole == "0":
            number = rf"0?\.{part}0*"
        else:
            number = rf"{whole}\.{part}0*" if part else rf"{whole}(?:\.0+| ?(?:m/s|units?/s|u/s))"
        true[gait] = rf"\b{gait}"
        true[f"{gait} speed"] = rf"(?<![\d.]){number}(?![\d])"
    return judge(section, {}, true)


run(r000_marks_and_line_breaks_do_not_hide_a_statement,
    r000_a_true_document_passes_and_each_fault_fails,
    r000_a_denied_statement_is_not_the_statement,
    r000_a_section_holds_its_subsections,
    r000_a_how_to_is_found_by_what_it_adds_and_where,
    r000_named_paths_must_exist,
    r000_a_section_must_give_every_gait_its_speed,
    r201_the_asset_skill_has_no_rule_against_an_equipment_generator,
    r226_the_new_way_to_add_an_item_is_written_down,
    r227_the_new_way_to_add_a_set_is_written_down,
    r228_the_new_way_to_add_a_clip_is_written_down,
    r229_the_graphics_brief_no_longer_denies_the_target_the_tone_pass_specular_and_zoom,
    r230_the_rendering_document_gives_the_real_size_of_frame_lighting,
    r231_the_rendering_document_no_longer_denies_the_hdr_target_bloom_and_tone_pass,
    r232_the_rendering_document_says_the_moon_casts_shadows_at_night,
    r233_the_rendering_document_names_only_shader_constants_that_exist,
    r234_the_rendering_document_states_the_face_culling_of_actors,
    r235_the_agent_guide_no_longer_says_the_world_pass_has_no_tonemap,
    r236_the_rendering_document_describes_the_player_and_its_speeds_as_they_are)
