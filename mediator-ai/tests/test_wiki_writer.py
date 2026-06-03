import pytest
from wiki_writer import WikiWriter, WikiNode


@pytest.fixture
def wiki(tmp_path):
    return WikiWriter(str(tmp_path))


def _make_node(owner_type, owner_id, folder, filename, **kwargs):
    defaults = dict(
        title="Test Node", node_type="pattern", tags=["test"],
        confidence=0.8, body="Test body.", links=[],
    )
    defaults.update(kwargs)
    return WikiNode(
        owner_type=owner_type, owner_id=owner_id,
        folder=folder, filename=filename, **defaults,
    )


def test_write_creates_file(wiki, tmp_path):
    node = _make_node("user", "user-123", "patterns", "avoidance.md")
    wiki.write(node)
    assert (tmp_path / "users" / "user-123" / "patterns" / "avoidance.md").exists()


def test_write_creates_valid_frontmatter(wiki, tmp_path):
    node = _make_node("user", "user-123", "needs", "need-recognition.md",
                      title="Need for Recognition", node_type="need",
                      tags=["recognition"], confidence=0.9, body="Needs acknowledgment.")
    wiki.write(node)
    content = (tmp_path / "users" / "user-123" / "needs" / "need-recognition.md").read_text()
    assert "type: need" in content
    assert "confidence: 0.9" in content
    assert "# Need for Recognition" in content
    assert "Needs acknowledgment." in content


def test_write_updates_existing_file(wiki, tmp_path):
    node = _make_node("user", "u1", "patterns", "node.md", body="original")
    wiki.write(node)
    updated = _make_node("user", "u1", "patterns", "node.md", confidence=0.9, body="updated body")
    wiki.write(updated)
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "updated body" in content
    assert "original" not in content


def test_write_preserves_first_seen_on_update(wiki, tmp_path):
    node = _make_node("user", "u1", "patterns", "node.md")
    wiki.write(node)
    original = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    first_seen_line = next(l for l in original.splitlines() if l.startswith("first_seen:"))
    wiki.write(_make_node("user", "u1", "patterns", "node.md", body="updated"))
    updated = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert first_seen_line in updated


def test_read_all_returns_list(wiki, tmp_path):
    for i in range(3):
        wiki.write(_make_node("project", "p1", "themes", f"theme-{i}.md",
                              title=f"Theme {i}", body=f"body {i}"))
    nodes = wiki.read_all("project", "p1")
    assert len(nodes) == 3


def test_read_all_empty_owner_returns_empty(wiki):
    assert wiki.read_all("user", "nonexistent") == []
