"""Eval case loading. Mirrors api.py's update-session valid-target logic:
user mode = catalog stems + round note names, catalog must NOT contain персона
(api.py excludes it from both the LLM catalog and the valid set);
project mode = catalog stems only, the round node is written before linking
so round_filename must be present in the catalog.
"""
from dataclasses import dataclass, field
from pathlib import Path

import yaml


@dataclass
class Case:
    name: str
    mode: str                      # "user" | "project"
    description: str
    catalog: list[dict]            # entries for wiki_writer.format_catalog
    valid_targets: set[str]
    forbidden_names: list[str] = field(default_factory=list)
    expected_links: list[tuple[str, str]] = field(default_factory=list)
    repeat: int = 1
    # user mode
    round_filenames: list[str] = field(default_factory=list)
    # project mode
    round_number: int = 0
    round_filename: str = ""


def load_case(path: Path) -> Case:
    raw = yaml.safe_load(path.read_text(encoding="utf-8"))
    mode = raw["mode"]
    catalog = raw["catalog"]
    stems = {e["filename_no_ext"] for e in catalog}

    if mode == "user":
        if "персона" in stems:
            raise ValueError(f"{path.name}: user-mode catalog must not contain персона")
        round_filenames = raw.get("round_filenames", [])
        valid = stems | set(round_filenames)
        round_number, round_filename = 0, ""
    elif mode == "project":
        round_filename = raw["round_filename"]
        if round_filename not in stems:
            raise ValueError(
                f"{path.name}: round_filename {round_filename!r} must be in catalog")
        round_filenames = []
        valid = stems
        round_number = raw["round_number"]
    else:
        raise ValueError(f"{path.name}: unknown mode {mode!r}")

    return Case(
        name=path.stem,
        mode=mode,
        description=raw.get("description", ""),
        catalog=catalog,
        valid_targets=valid,
        forbidden_names=raw.get("forbidden_names", []),
        expected_links=[tuple(p) for p in raw.get("expected_links", [])],
        repeat=int(raw.get("repeat", 1)),
        round_filenames=round_filenames,
        round_number=round_number,
        round_filename=round_filename,
    )


def load_all(cases_dir: Path) -> list[Case]:
    return [load_case(p) for p in sorted(cases_dir.glob("*.yaml"))]
