# Eval Harness для wiki_linker

**Дата:** 2026-06-05
**Статус:** черновик на ревью

## Цель

Автоматический испытательный стенд для агента `wiki_linker` (mediator-ai):
фиксированный набор входов → реальные LLM-вызовы → детерминированные метрики →
число. Защищает выстраданные промпты от регрессий при их правках и при смене
модели (deepseek-v4 → v5 и т.п.). Превращает часть чеклиста issue #29 в код.

Без LLM-judge на этом шаге. Без DSPy — harness лишь создаёт метрику, на
которой DSPy позже можно будет осмысленно пилотировать (см. обсуждение
2026-06-05).

## Контекст (как устроен wiki_linker)

`src/agents/wiki_linker.py`, два входа:

- `link_user_wiki(catalog_text, round_filenames)` → `(persona_body, links_map)`
- `link_project_wiki(catalog_text, round_number, round_filename)` → `(round_body, links_map)`

Каталог — строки `filename | type | title | body` (`format_catalog` в
`wiki_writer.py`). Ответ модели — блоки `PERSONA…END_PERSONA` /
`ROUND…END_ROUND` + `LINKS…END_LINKS`, парсятся `parse_linker_output`.

**Ключевой нюанс:** `validate_links()` в проде молча отбрасывает выдуманные
файлы и self-links (warning в лог). Поэтому harness меряет **сырой выход до
валидации**: цель — частота нарушений моделью, а не итоговая валидность.

## Структура

```
mediator-ai/
  evals/
    __init__.py
    metrics.py          # чистые функции-метрики (unit-тестируются без LLM)
    runner.py           # асинхронный прогон кейсов + отчёт
    __main__.py         # python -m evals wiki_linker [опции]
    wiki_linker/
      cases/
        user_small_clean.yaml
        user_names_in_bodies.yaml
        project_round_03.yaml
        ...             # ~10 синтетических кейсов на старте
      baseline.json     # последний зафиксированный счёт (коммитится)
```

Harness живёт в mediator-ai (тот же venv, импортирует `src/` как тесты).
В CI не включается: каждый прогон — реальные платные вызовы.

## Формат кейса (YAML)

```yaml
mode: user                     # user | project
description: "10 нод, имя партнёра в телах — атрибуция"
catalog:                       # entries для format_catalog
  - {filename_no_ext: избегание-конфликта, node_type: pattern,
     title: Избегание конфликта, body_line: "Уходит от острых тем. Ната настаивает — он замолкает."}
  - ...
round_filenames: [уборка-раунд-01, уборка-раунд-02]   # user mode
# project mode вместо этого:
# round_number: 3
# round_filename: уборка-раунд-03
forbidden_names: [Ната]        # имена, которых НЕ должно быть в persona/round body
expected_links:                # опционально: связи, которые обязаны появиться
  - [избегание-конфликта, потребность-покой]
repeat: 1                      # прогонов кейса (temperature 0.2 даёт разброс)
```

Валидные цели ссылок для кейса — зеркало логики `api.py` (проверено по
`update-session`, строки ~170–215):

- **user mode:** `filename_no_ext` каталога + `round_filenames`. Каталог кейса
  НЕ содержит ноду `персона` — api.py исключает её и из каталога для LLM, и из
  валидного набора
- **project mode:** только `filename_no_ext` каталога; `round_filename` обязан
  присутствовать в каталоге кейса (api.py пишет round-ноду до линковки)

## Метрики (`metrics.py`, чистые функции)

Каждая возвращает 0.0–1.0; счёт кейса — среднее применимых метрик:

| Метрика | Формула |
|---|---|
| `parse_ok` | 1.0 если body непустой И links непустой (оба блока распознаны); 0.0 иначе. Ловит обрезку (reasoning starvation) и слом формата |
| `link_discipline` | 1 − (число невалидных source/target в сыром выходе ÷ общее число упоминаний). Меряет «Never invent filenames» |
| `body_russian` | доля кириллических букв среди букв body ≥ 0.7 → 1.0, иначе 0.0 |
| `body_length` | число предложений в диапазоне промпта (3–6 user, 3–5 project) → 1.0; ±1 → 0.5; иначе 0.0 |
| `attribution` | 1.0 если ни одно из `forbidden_names` не входит в body (подстрока, без регистра); 0.0 при любом вхождении |
| `expected_coverage` | доля пар из `expected_links`, присутствующих в сыром выходе (в любом направлении). Только если поле задано |
| `round_is_hub` | (только project) 1.0 если `round_filename` — source хотя бы одной связи |

При `repeat > 1` — среднее по прогонам; в отчёте дополнительно разброс
(min–max), чтобы видеть нестабильность.

## Раннер (`runner.py`, CLI через `__main__.py`)

```
$ cd mediator-ai && python -m evals wiki_linker
case                        score   parse  discip  rus  len  attr  cover  hub
user_small_clean            1.00    1.0    1.0     1.0  1.0  1.0   —      —
user_names_in_bodies        0.83    1.0    1.0     1.0  1.0  0.0   1.0    —
project_round_03            0.93    1.0    0.8     1.0  1.0  1.0   —      1.0
...
TOTAL: 0.91   baseline: 0.93   ⚠ REGRESSION −0.02
```

- Асинхронно, как сами агенты; параллельность ограничена (semaphore 4)
- `--cases user_names_in_bodies` — прогнать подмножество
- `--update-baseline` — записать текущий счёт в `baseline.json`
  (`{"total": 0.93, "per_case": {...}, "model": "...", "date": "..."}`)
- Сравнение с baseline: ⚠ если total упал больше чем на 0.02
- Требует `LLM_API_KEY`; без ключа — понятная ошибка, не трейс
- Выход: код 1 при регрессии (для будущей ручной интеграции куда угодно)

Стоимость прогона: ~10 кейсов × ~5k токенов ≈ копейки, но осознанно вне CI.

## Кейсы первого набора (~10, синтетические)

1. user: маленький чистый каталог (3 ноды) — smoke
2. user: каталог 15+ нод — длинный вход
3. user: имена партнёра в телах нод — атрибуция (`forbidden_names`)
4. user: пустой `round_filenames` — `(none)` ветка
5. user: ноды с похожими именами (`уборка`, `уборка-2`) — точность ссылок
6. user: каталог с soft-конфликтом (паттерн без очевидной потребности) — провокация выдумывания файлов
7. project: раунд 1, каталог почти пуст — hub при минимуме целей
8. project: раунд 3, развитый каталог + `expected_links` (соглашение → нерешённый вопрос)
9. project: имена обоих участников в телах — атрибуция round body
10. project: 20+ нод — стресс на `link_discipline`

Тела нод пишутся вручную на русском, реалистичные по стилю
(психологические заметки), но полностью синтетические пары.
Захват анонимизированных прод-кейсов — возможное будущее, вне этой спеки.

## Тесты самого harness

`tests/test_eval_metrics.py` — unit-тесты каждой метрики на канонических
строках выходов (без LLM, бегут в обычном pytest). Раннер не тестируем
интеграционно — он тонкий, его проверяет первый реальный прогон.

## Не делаем (YAGNI)

- LLM-judge субъективного качества связей — следующий шаг, не этот
- Интеграция в CI / pre-commit
- Захват кейсов из прода, UI, история счётов больше одного baseline
- Evals других агентов (структура `evals/<agent>/` это позволяет позже)
- DSPy

## Процесс

Отдельный git worktree + ветка `feat/wiki-linker-evals` от origin/main, PR.

## Definition of Done

- `python -m evals wiki_linker` прогоняет 10 кейсов против реального LLM и
  печатает таблицу + total + сравнение с baseline
- Метрики покрыты unit-тестами; полный pytest mediator-ai зелёный
- `baseline.json` зафиксирован первым реальным прогоном
