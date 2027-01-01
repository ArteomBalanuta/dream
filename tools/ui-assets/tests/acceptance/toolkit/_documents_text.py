"""The measures of the document tests: a stale statement is gone, a true one stands, and a how-to names real paths.

Text is compared with line breaks and Markdown marks removed. Every measure returns a list of problems, so that a red
test names all that it found.
"""
import re
from pathlib import Path

# A match right after these words denies the stale statement instead of making it.
_DENIED = re.compile(r"\b(no longer|not)\b[^.]{0,20}$", re.I)
_HEADING = re.compile(r"^(#{1,6})\s")
_FENCE = re.compile(r"^\s*(```|~~~)")
_PATH = re.compile(r"(?<![\w./-])(?:\./)?((?:tools|skills|docs|dream|dream\.Tests)/[\w.<>*{}/-]+)")
# A new set is asked for by its own words: "the expected set" of a gate is another thing.
_SET_WORDS = r"(?:(?:new|whole|armour|armor|equipment|gear|item)\s+)*sets?\b(?![ -]up\b)"


def plain(markdown: str) -> str:
    """One line of words: no headings, list, quote, table or emphasis marks. Underscores stay, they are names."""
    lines = (re.sub(r"^\s*(?:#{1,6}\s+|>\s*|[-+*]\s+|\d+\.\s+)", "", line) for line in markdown.splitlines())
    return " ".join(" ".join(re.sub(r"[*`]", "", line).replace("|", " ") for line in lines).split())


def judge(markdown: str, stale: dict[str, str], true: dict[str, str]) -> list[str]:
    """`stale` and `true`: what is said -> its pattern. No stale pattern may match and every true one must."""
    text = plain(markdown)
    problems = []
    for said, pattern in stale.items():
        for found in re.finditer(pattern, text, re.I):
            if not _DENIED.search(text[max(0, found.start() - 40):found.start()]):
                problems.append(f"still says {said}: ...{text[max(0, found.start() - 60):found.end() + 40]}...")
    problems += [f"does not say {said}" for said, pattern in true.items() if not re.search(pattern, text, re.I)]
    return problems


def sections(markdown: str) -> list[str]:
    """Every heading of level 2 and below with all it holds, its subsections included."""
    lines = markdown.splitlines()
    heads, fenced = [], False
    for number, line in enumerate(lines):
        if _FENCE.match(line):
            fenced = not fenced
        elif not fenced and (head := _HEADING.match(line)):
            heads.append((number, len(head[1])))
    found = []
    for index, (start, level) in enumerate(heads):
        if level == 1:
            continue
        end = next((n for n, other in heads[index + 1:] if other <= level), len(lines))
        found.append("\n".join(lines[start:end]))
    return found


def adding(markdown: str, kind: str, folder: str) -> list[str]:
    """The sections that tell how to add a `kind` (item, set or clip) and name `folder`, where its source goes."""
    words = _SET_WORDS if kind == "set" else rf"(?:[\w-]+\s+){{0,2}}?{kind}s?\b"
    phrase = rf"\b(?:add(?:s|ing)?|new)\s+(?:an?\s+[\w-]+(?:,|\s+or|\s+and)\s+)*(?:(?:an?|another|the)\s+)?{words}"
    return [s for s in sections(markdown)
            if re.search(phrase, plain(s), re.I) and folder in s.replace("\\", "/")]


def named_paths(markdown: str) -> list[str]:
    """The repository paths a text names, each cut before its first placeholder such as <id> or *."""
    found = set()
    for path in _PATH.findall(markdown.replace("\\", "/")):
        kept = []
        for part in path.rstrip("./").split("/"):
            if re.search(r"[<>*{}]|YYYY", part):
                break
            kept.append(part)
        found.add("/".join(kept))
    return sorted(found)


def missing_paths(markdown: str, root: Path) -> list[str]:
    return [f"names {path}, which does not exist" for path in named_paths(markdown) if not (root / path).exists()]


def how_to(source: str, documents: list[str], kind: str, folder: str, root: Path) -> list[str]:
    """One source (the skills, a document, the ledger) says how to add a `kind`, and what it names there exists."""
    told = [section for document in documents for section in adding(document, kind, folder)]
    if not told:
        return [f"{source}: no section says how to add {'an' if kind == 'item' else 'a'} {kind} with {folder}"]
    return sorted({f"{source}: {problem}" for section in told for problem in missing_paths(section, root)})
