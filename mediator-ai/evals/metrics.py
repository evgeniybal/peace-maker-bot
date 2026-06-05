"""Deterministic metrics over RAW wiki_linker output (pre-validate_links).

Each metric returns 0.0-1.0. The runner short-circuits: if parse_ok is 0,
the whole case scores 0 (other metrics are meaningless on a failed parse).
"""
import re

CYRILLIC = re.compile(r"[а-яё]", re.IGNORECASE)
LETTER = re.compile(r"[a-zа-яё]", re.IGNORECASE)
SENTENCE_END = re.compile(r"[.!?…]+(?:\s|$)")


def parse_ok(body: str, links: dict[str, list[str]]) -> float:
    """Both blocks parsed: non-empty body AND at least one link line."""
    return 1.0 if body and links else 0.0


def link_discipline(links: dict[str, list[str]], valid: set[str]) -> float:
    """1 - share of invalid filename mentions (sources and targets) in raw output.

    Measures how often the model violates 'Never invent filenames'.
    Empty links = vacuously perfect (parse_ok already penalizes empties).
    """
    mentions = 0
    invalid = 0
    for source, targets in links.items():
        mentions += 1 + len(targets)
        if source not in valid:
            invalid += 1
        invalid += sum(1 for t in targets if t not in valid)
    return 1.0 if mentions == 0 else 1 - invalid / mentions


def body_russian(body: str) -> float:
    """Cyrillic letters make up >=70% of all letters."""
    letters = LETTER.findall(body)
    if not letters:
        return 0.0
    return 1.0 if len(CYRILLIC.findall(body)) / len(letters) >= 0.7 else 0.0


def body_length(body: str, lo: int, hi: int) -> float:
    """Sentence count within the prompt's range; +-1 scores half."""
    count = len(SENTENCE_END.findall(body))
    if lo <= count <= hi:
        return 1.0
    if count == lo - 1 or count == hi + 1:
        return 0.5
    return 0.0


def attribution(body: str, forbidden_names: list[str]) -> float:
    """No forbidden (partner) name appears in the body. Case-insensitive."""
    lowered = body.casefold()
    return 0.0 if any(n.casefold() in lowered for n in forbidden_names) else 1.0


def expected_coverage(
    links: dict[str, list[str]], expected: list[tuple[str, str]]
) -> float:
    """Share of expected pairs present in raw output, either direction."""
    if not expected:
        return 1.0
    pairs = {(s, t) for s, targets in links.items() for t in targets}
    hit = sum(1 for a, b in expected if (a, b) in pairs or (b, a) in pairs)
    return hit / len(expected)


def round_is_hub(links: dict[str, list[str]], round_filename: str) -> float:
    """Project mode: the current round note links out to at least one node."""
    return 1.0 if links.get(round_filename) else 0.0
