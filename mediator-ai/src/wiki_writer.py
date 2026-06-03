import shutil
from dataclasses import dataclass, field
from datetime import datetime, timezone
from pathlib import Path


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

    @staticmethod
    def _extract_first_seen(content: str) -> str | None:
        for line in content.splitlines():
            if line.startswith("first_seen:"):
                return line.split(":", 1)[1].strip()
        return None
