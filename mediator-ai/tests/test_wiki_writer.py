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


def test_list_catalog_returns_entries(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "pattern-avoidance.md",
                          title="Avoidance", node_type="pattern", body="Withdraws under stress."))
    wiki.write(_make_node("user", "u1", "needs", "need-safety.md",
                          title="Safety", node_type="need", body="Needs predictability."))
    catalog = wiki.list_catalog("user", "u1")
    assert len(catalog) == 2
    by_name = {e["filename_no_ext"]: e for e in catalog}
    assert by_name["pattern-avoidance"]["node_type"] == "pattern"
    assert by_name["pattern-avoidance"]["title"] == "Avoidance"
    assert by_name["pattern-avoidance"]["body_line"] == "Withdraws under stress."
    assert by_name["pattern-avoidance"]["folder"] == "patterns"


def test_list_catalog_skips_archived(wiki):
    wiki.write(_make_node("user", "u1", "patterns", "keep.md"))
    wiki.write(_make_node("user", "u1", "archived", "old.md"))
    names = [e["filename_no_ext"] for e in wiki.list_catalog("user", "u1")]
    assert names == ["keep"]


def test_list_catalog_empty_owner(wiki):
    assert wiki.list_catalog("user", "nobody") == []


def test_list_catalog_body_line_skips_links(wiki):
    node = _make_node("user", "u1", "patterns", "linked.md",
                      body="Real body.", links=["other-node"])
    wiki.write(node)
    entry = wiki.list_catalog("user", "u1")[0]
    assert entry["body_line"] == "Real body."


def test_format_catalog_renders_lines(wiki):
    from wiki_writer import format_catalog
    wiki.write(_make_node("user", "u1", "patterns", "p1.md",
                          title="P One", node_type="pattern", body="Body one."))
    text = format_catalog(wiki.list_catalog("user", "u1"))
    assert text == "p1 | pattern | P One | Body one."


def test_list_catalog_sanitizes_pipes(wiki):
    wiki.write(_make_node("user", "u1", "patterns", "pipey.md",
                          title="A | B", body="Has | pipe."))
    entry = wiki.list_catalog("user", "u1")[0]
    assert entry["title"] == "A / B"
    assert entry["body_line"] == "Has / pipe."


def test_update_links_appends_links(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "node.md", body="Stable body."))
    assert wiki.update_links("user", "u1", "patterns", "node.md", ["need-safety", "round-01"])
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "[[need-safety]] [[round-01]]" in content
    assert "Stable body." in content
    assert "first_seen:" in content


def test_update_links_replaces_old_links(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "node.md",
                          body="Body.", links=["old-target"]))
    wiki.update_links("user", "u1", "patterns", "node.md", ["new-target"])
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "old-target" not in content
    assert "[[new-target]]" in content


def test_update_links_empty_clears_links(wiki, tmp_path):
    wiki.write(_make_node("user", "u1", "patterns", "node.md",
                          body="Body.", links=["x"]))
    wiki.update_links("user", "u1", "patterns", "node.md", [])
    content = (tmp_path / "users" / "u1" / "patterns" / "node.md").read_text()
    assert "[[" not in content
    assert "Body." in content


def test_update_links_missing_file_returns_false(wiki):
    assert wiki.update_links("user", "u1", "patterns", "ghost.md", ["a"]) is False


# ---- safe_filename: deterministic normalization of LLM-proposed names ----

from wiki_writer import safe_filename


def test_safe_filename_russian_kebab_passthrough():
    assert safe_filename("гипербдительность-после-травмы.md") == "гипербдительность-после-травмы.md"


def test_safe_filename_normalizes_spaces_case_and_yo():
    assert safe_filename("Гипербдительность После Травмы") == "гипербдительность-после-травмы.md"
    assert safe_filename("учёт границ.md") == "учет-границ.md"


def test_safe_filename_strips_punctuation_and_collapses_dashes():
    assert safe_filename("тема: близость / границы!.md") == "тема-близость-границы.md"
    assert safe_filename("--края--.md") == "края.md"


def test_safe_filename_empty_for_garbage():
    assert safe_filename("???") == ""
    assert safe_filename("  ") == ""
