import textwrap
import pytest
from evals.cases import Case, load_case

USER_YAML = textwrap.dedent("""\
    mode: user
    description: smoke
    catalog:
      - {filename_no_ext: избегание-конфликта, node_type: pattern,
         title: Избегание конфликта, body_line: "Уходит от острых тем."}
    round_filenames: [уборка-раунд-01]
    forbidden_names: [Марина]
    expected_links:
      - [избегание-конфликта, уборка-раунд-01]
    repeat: 2
""")

PROJECT_YAML = textwrap.dedent("""\
    mode: project
    description: hub
    catalog:
      - {filename_no_ext: тема-уборка, node_type: theme,
         title: Уборка, body_line: "Спор о распределении уборки."}
      - {filename_no_ext: уборка-раунд-03, node_type: round,
         title: Раунд 3, body_line: "Третий раунд."}
    round_number: 3
    round_filename: уборка-раунд-03
""")


def test_load_user_case(tmp_path):
    p = tmp_path / "user_smoke.yaml"
    p.write_text(USER_YAML, encoding="utf-8")
    case = load_case(p)
    assert case.name == "user_smoke"
    assert case.mode == "user"
    assert case.repeat == 2
    assert case.forbidden_names == ["Марина"]
    assert case.expected_links == [("избегание-конфликта", "уборка-раунд-01")]
    # user mode: catalog stems + round notes
    assert case.valid_targets == {"избегание-конфликта", "уборка-раунд-01"}


def test_load_project_case(tmp_path):
    p = tmp_path / "project_hub.yaml"
    p.write_text(PROJECT_YAML, encoding="utf-8")
    case = load_case(p)
    assert case.mode == "project"
    assert case.round_number == 3
    assert case.round_filename == "уборка-раунд-03"
    assert case.repeat == 1  # default
    # project mode: catalog stems only (round node must already be in catalog)
    assert case.valid_targets == {"тема-уборка", "уборка-раунд-03"}


def test_project_case_requires_round_in_catalog(tmp_path):
    bad = PROJECT_YAML.replace("уборка-раунд-03,", "другое-имя,").replace(
        "filename_no_ext: уборка-раунд-03", "filename_no_ext: другое-имя")
    p = tmp_path / "bad.yaml"
    p.write_text(bad, encoding="utf-8")
    with pytest.raises(ValueError, match="round_filename"):
        load_case(p)


def test_user_case_rejects_persona_node(tmp_path):
    bad = USER_YAML.replace("filename_no_ext: избегание-конфликта",
                            "filename_no_ext: персона")
    p = tmp_path / "bad.yaml"
    p.write_text(bad, encoding="utf-8")
    with pytest.raises(ValueError, match="персона"):
        load_case(p)
