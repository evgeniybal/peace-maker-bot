import shutil
from pathlib import Path
from wiki_writer import WikiWriter
from log import get_logger

log = get_logger("wiki_maintenance")


def archive_low_confidence(
    writer: WikiWriter, owner_type: str, owner_id: str, threshold: float = 0.3
) -> list[str]:
    root = "users" if owner_type == "user" else "projects"
    base = writer._base / root / owner_id
    archived = []
    if not base.exists():
        return archived
    for md_file in list(base.rglob("*.md")):
        if "archived" in md_file.parts:
            continue
        if md_file.name == "index.md":
            continue
        conf = _read_confidence(md_file)
        if conf is not None and conf < threshold:
            dest = base / "archived" / md_file.name
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.move(str(md_file), str(dest))
            log.info("archived low-confidence node %s (conf=%.2f)", md_file.name, conf)
            archived.append(md_file.name)
    return archived


def find_duplicate_filenames(
    writer: WikiWriter, owner_type: str, owner_id: str
) -> list[str]:
    root = "users" if owner_type == "user" else "projects"
    base = writer._base / root / owner_id
    if not base.exists():
        return []
    seen: dict[str, list[Path]] = {}
    for md_file in base.rglob("*.md"):
        if "archived" in md_file.parts or md_file.name == "index.md":
            continue
        seen.setdefault(md_file.name, []).append(md_file)
    return [name for name, paths in seen.items() if len(paths) > 1]


def _read_confidence(path: Path) -> float | None:
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.startswith("confidence:"):
            try:
                return float(line.split(":", 1)[1].strip())
            except ValueError:
                return None
    return None
