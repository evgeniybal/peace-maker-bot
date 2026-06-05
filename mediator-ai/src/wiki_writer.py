import re
import shutil
from dataclasses import dataclass, field
from datetime import datetime, timezone
from pathlib import Path


def safe_filename(raw: str) -> str:
    """Deterministic kebab-case normalization for LLM-proposed filenames.

    Filenames are graph node names in Obsidian and dedup keys in the catalog,
    so LLM wobble (spaces, case, ё/е, stray punctuation) must collapse to one
    canonical form. Works for any language; returns "" if nothing usable.
    """
    stem = raw.strip().lower().removesuffix(".md").replace("ё", "е")
    stem = re.sub(r"[\s_]+", "-", stem)
    stem = re.sub(r"[^\w\-]", "", stem)
    stem = re.sub(r"-{2,}", "-", stem).strip("-")
    return f"{stem}.md" if stem else ""


def format_catalog(entries: list[dict]) -> str:
    return "\n".join(
        f"{e['filename_no_ext']} | {e['node_type']} | {e['title']} | {e['body_line']}"
        for e in entries
    )


@dataclass
class WikiNode:
    owner_type: str        # "user" or "project"
    owner_id: str
    folder: str            # e.g. "patterns", "themes", "rounds"
    filename: str          # e.g. "avoidance-under-stress.md"
    title: str
    node_type: str         # "pattern", "need", "theme", "agreement", "round", "event"
    tags: list[str]
    confidence: float
    body: str              # self-contained prose, readable by LLM without following links
    links: list[str] = field(default_factory=list)


class WikiWriter:
    def __init__(self, base_path: str):
        self._base = Path(base_path)

    def _node_path(self, node: WikiNode) -> Path:
        root = "users" if node.owner_type == "user" else "projects"
        return self._base / root / node.owner_id / node.folder / node.filename

    def write(self, node: WikiNode) -> None:
        path = self._node_path(node)
        path.parent.mkdir(parents=True, exist_ok=True)
        existing = path.read_text(encoding="utf-8") if path.exists() else ""
        first_seen = self._extract_first_seen(existing) or datetime.now(timezone.utc).date().isoformat()
        tags_yaml = "\n  - ".join(node.tags) if node.tags else "untagged"
        links_str = " ".join(f"[[{link}]]" for link in node.links)
        content = (
            f"---\n"
            f"type: {node.node_type}\n"
            f"tags:\n  - {tags_yaml}\n"
            f"confidence: {node.confidence}\n"
            f"first_seen: {first_seen}\n"
            f"last_updated: {datetime.now(timezone.utc).date().isoformat()}\n"
            f"---\n"
            f"# {node.title}\n"
            f"{node.body}\n"
        )
        if links_str:
            content += f"{links_str}\n"
        path.write_text(content, encoding="utf-8")

    def read_all(self, owner_type: str, owner_id: str) -> list[dict]:
        root = "users" if owner_type == "user" else "projects"
        base = self._base / root / owner_id
        if not base.exists():
            return []
        results = []
        for md_file in sorted(base.rglob("*.md")):
            if md_file.name == "index.md":
                continue
            results.append({
                "path": str(md_file.relative_to(self._base)),
                "content": md_file.read_text(encoding="utf-8"),
            })
        return results

    def archive(self, owner_type: str, owner_id: str, folder: str, filename: str) -> bool:
        root = "users" if owner_type == "user" else "projects"
        src = self._base / root / owner_id / folder / filename
        if not src.exists():
            return False
        dest = self._base / root / owner_id / "archived" / filename
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.move(str(src), str(dest))
        return True

    def list_catalog(self, owner_type: str, owner_id: str) -> list[dict]:
        """Compact listing of all live nodes — input for extraction memory and the linker."""
        root = "users" if owner_type == "user" else "projects"
        base = self._base / root / owner_id
        if not base.exists():
            return []
        entries = []
        for md_file in sorted(base.rglob("*.md")):
            if "archived" in md_file.parts or md_file.name == "index.md":
                continue
            lines = md_file.read_text(encoding="utf-8").splitlines()
            node_type = next((l.split(":", 1)[1].strip() for l in lines
                              if l.startswith("type:")), "")
            title, body_line = "", ""
            for i, line in enumerate(lines):
                if line.startswith("# "):
                    title = line[2:].strip()
                    body_line = next((l.strip() for l in lines[i + 1:]
                                      if l.strip() and not l.strip().startswith("[[")), "")
                    break
            rel = md_file.relative_to(base)
            entries.append({
                "filename_no_ext": md_file.stem,
                "folder": "" if str(rel.parent) == "." else str(rel.parent),
                "node_type": node_type,
                "title": title.replace("|", "/"),
                "body_line": body_line.replace("|", "/"),
            })
        return entries

    def update_links(self, owner_type: str, owner_id: str,
                     folder: str, filename: str, links: list[str]) -> bool:
        """Rewrite only the trailing wikilinks line; frontmatter and body untouched."""
        root = "users" if owner_type == "user" else "projects"
        path = self._base / root / owner_id / folder / filename
        if not path.exists():
            return False
        lines = path.read_text(encoding="utf-8").splitlines()
        while lines and (not lines[-1].strip() or lines[-1].strip().startswith("[[")):
            lines.pop()
        content = "\n".join(lines) + "\n"
        if links:
            content += " ".join(f"[[{link}]]" for link in links) + "\n"
        path.write_text(content, encoding="utf-8")
        return True

    @staticmethod
    def _extract_first_seen(content: str) -> str | None:
        for line in content.splitlines():
            if line.startswith("first_seen:"):
                return line.split(":", 1)[1].strip()
        return None
