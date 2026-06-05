from agents.session_summarizer import SYSTEM, _format_rounds


def test_system_prompt_has_all_seven_sections():
    for marker in ["С чего вы начали", "Путь", "Вклад каждого", "Новые навыки",
                   "договорённости", "раннего предупреждения", "закрытие"]:
        assert marker.lower() in SYSTEM.lower(), marker


def test_system_prompt_keeps_shared_only_privacy():
    assert "общих" in SYSTEM or "совместных" in SYSTEM


def test_format_rounds_orders_and_includes_closings():
    text = _format_rounds([
        {"round_number": 1, "shared_report": "отчёт-1", "closing": "итог-1"},
        {"round_number": 2, "shared_report": "отчёт-2", "closing": ""},
    ])
    assert text.index("Раунд 1") < text.index("Раунд 2")
    assert "итог-1" in text
    assert "отчёт-2" in text
