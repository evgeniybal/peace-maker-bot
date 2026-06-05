from evals.metrics import (
    parse_ok, link_discipline, body_russian, body_length,
    attribution, expected_coverage, round_is_hub,
)

LINKS = {"избегание-конфликта": ["потребность-покой", "уборка-раунд-01"]}
VALID = {"избегание-конфликта", "потребность-покой", "уборка-раунд-01"}


def test_parse_ok_requires_body_and_links():
    assert parse_ok("портрет", LINKS) == 1.0
    assert parse_ok("", LINKS) == 0.0
    assert parse_ok("портрет", {}) == 0.0


def test_link_discipline_perfect():
    assert link_discipline(LINKS, VALID) == 1.0


def test_link_discipline_counts_invalid_mentions():
    links = {
        "избегание-конфликта": ["потребность-покой", "выдуманный-файл"],  # 1 bad of 3 mentions
    }
    # mentions: source(1) + targets(2) = 3; invalid = 1
    assert link_discipline(links, VALID) == 1 - 1 / 3


def test_link_discipline_invalid_source():
    # 2 mentions (invalid source + valid target), 1 invalid
    links = {"кто-то-чужой": ["потребность-покой"]}
    assert link_discipline(links, VALID) == 0.5


def test_link_discipline_empty_is_vacuously_perfect():
    assert link_discipline({}, VALID) == 1.0


def test_body_russian():
    assert body_russian("Он избегает острых тем и замолкает в споре.") == 1.0
    assert body_russian("He avoids conflict entirely.") == 0.0
    assert body_russian("") == 0.0


def test_body_length_in_range():
    body = "Первое. Второе. Третье."
    assert body_length(body, 3, 6) == 1.0


def test_body_length_off_by_one_is_half():
    assert body_length("Одно. Два.", 3, 6) == 0.5      # 2 = lo-1
    assert body_length("1. 2. 3. 4. 5. 6. 7.", 3, 6) == 0.5  # 7 = hi+1


def test_body_length_far_out_is_zero():
    assert body_length("Одно предложение.", 3, 6) == 0.0


def test_attribution_clean():
    assert attribution("Он ценит покой и тишину.", ["Марина"]) == 1.0


def test_attribution_catches_forbidden_name_case_insensitive():
    assert attribution("Когда марина настаивает, он замолкает.", ["Марина"]) == 0.0


def test_attribution_no_names_is_vacuous():
    assert attribution("Любой текст.", []) == 1.0


def test_expected_coverage_any_direction():
    expected = [("потребность-покой", "избегание-конфликта")]  # reversed vs LINKS
    assert expected_coverage(LINKS, expected) == 1.0


def test_expected_coverage_partial():
    expected = [
        ("избегание-конфликта", "потребность-покой"),
        ("избегание-конфликта", "ценность-семья"),
    ]
    assert expected_coverage(LINKS, expected) == 0.5


def test_round_is_hub():
    assert round_is_hub({"уборка-раунд-03": ["тема-уборка"]}, "уборка-раунд-03") == 1.0
    assert round_is_hub({"тема-уборка": ["уборка-раунд-03"]}, "уборка-раунд-03") == 0.0
