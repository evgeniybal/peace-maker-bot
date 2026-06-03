import pytest
from wiki_writer import WikiWriter, WikiNode
from wiki_maintenance import archive_low_confidence, find_duplicate_filenames


@pytest.fixture
def wiki(tmp_path):
    return WikiWriter(str(tmp_path))


def _write_node(wiki, owner_id, folder, filename, confidence):
    wiki.write(WikiNode(
        owner_type="user", owner_id=owner_id, folder=folder,
        filename=filename, title=filename, node_type="pattern",
        tags=[], confidence=confidence, body="body", links=[],
    ))


def test_archive_low_confidence_moves_file(wiki, tmp_path):
    _write_node(wiki, "u1", "patterns", "weak.md", confidence=0.2)
    archive_low_confidence(wiki, "user", "u1", threshold=0.3)
    assert not (tmp_path / "users" / "u1" / "patterns" / "weak.md").exists()
    assert (tmp_path / "users" / "u1" / "archived" / "weak.md").exists()


def test_archive_low_confidence_keeps_high(wiki, tmp_path):
    _write_node(wiki, "u1", "patterns", "strong.md", confidence=0.8)
    archive_low_confidence(wiki, "user", "u1", threshold=0.3)
    assert (tmp_path / "users" / "u1" / "patterns" / "strong.md").exists()


def test_find_duplicate_filenames_detects_same_name(wiki):
    _write_node(wiki, "u1", "patterns", "tension.md", confidence=0.7)
    _write_node(wiki, "u1", "needs", "tension.md", confidence=0.6)
    dupes = find_duplicate_filenames(wiki, "user", "u1")
    assert "tension.md" in dupes


def test_archive_nonexistent_owner_returns_empty(wiki):
    result = archive_low_confidence(wiki, "user", "nobody", threshold=0.3)
    assert result == []
