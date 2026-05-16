#!/usr/bin/env python3
"""
Simulate a full mediator session end-to-end.

Usage:
    python scripts/simulate.py [--api http://localhost:5000] [--fast]

    --fast   Skip AI coaching; inject pre-built dialogs with COACHING_COMPLETE
             directly. Tests synthesis pipeline only (much faster, no coaching tokens).

Without --fast the script drives a real AI coaching session using pre-scripted
user replies structured to match the NVC coaching flow (facts → feelings → needs
→ wishes), then triggers synthesis and prints all three reports.
"""
import argparse
import json
import sys
import time
import textwrap
import requests

# ── Pre-scripted user turns (real coaching mode) ────────────────────────────
# Lines are ordered to follow NVC: facts first, then feelings, needs, wishes.
# The coach asks one question per turn; these replies are crafted to match.

MASHA_LINES = [
    # Opening — sets the scene briefly
    "Меня беспокоит, что мой парень много общается со своими подругами.",
    # Coach: what happened specifically?
    "На прошлой неделе Иван ушёл на ужин с подругой Катей и не предупредил меня заранее."
    " Я узнала из его Instagram-сторис.",
    # Coach: how did that make you feel?
    "Я почувствовала сильную ревность и страх. Внутри всё сжалось, стало очень одиноко.",
    # Coach: what needs were affected?
    "Мне важно чувствовать себя особенной и знать, что наши отношения для него в приоритете."
    " Я боюсь потерять его.",
    # Coach: what would you like to happen?
    "Хочу, чтобы он предупреждал меня заранее, когда идёт куда-то с подругами,"
    " и проводил больше времени со мной.",
    # Coach: anything else? / deeper reflection
    "Думаю, это связано с детством — папа часто уходил без объяснений,"
    " и я привыкла чувствовать себя брошенной. Хочу, чтобы Иван об этом знал.",
    # Coach might ask a clarifying question — safe general confirmation
    "Да, именно так. Я хочу доверия и ощущения, что я для него важна.",
    "Да, всё правильно. Спасибо.",
]

IVAN_LINES = [
    # Opening
    "Моя девушка постоянно ревнует меня к подругам, это создаёт напряжение в наших отношениях.",
    # Coach: what happened specifically?
    "В прошлую среду я встретился с подругой Катей на ужин. Маша увидела сторис и устроила скандал дома.",
    # Coach: how did that make you feel?
    "Я чувствовал раздражение и усталость. Обидно, что приходится оправдываться за невинный ужин с другом.",
    # Coach: what needs were affected?
    "Мне важна свобода общаться с теми, кем дорожу. Доверие в отношениях — основа всего.",
    # Coach: what would you like to happen?
    "Хочу, чтобы она доверяла мне и мы могли спокойно говорить о таких вещах без скандала.",
    # Coach: deeper reflection
    "Думаю, мог бы предупреждать её заранее. Но не понимал, что это так важно для неё.",
    # Confirmation
    "Да, всё именно так. Я хочу сохранить и дружбу, и отношения с Машей.",
    "Да, спасибо.",
]

# ── Pre-built dialogs for --fast mode ──────────────────────────────────────
# These contain a COACHING_COMPLETE signal with structured NVC JSON so the
# synthesis pipeline has real data to work with without running the coaching AI.

FAST_DIALOG_MASHA = [
    {"role": "user", "content": "Меня беспокоит, что мой парень много общается со своими подругами."},
    {"role": "assistant", "content": "Маша, что именно произошло?"},
    {"role": "user", "content": "На прошлой неделе Иван ушёл ужинать с подругой Катей без предупреждения. Я узнала из Instagram."},
    {"role": "assistant", "content": "Как ты себя почувствовала?"},
    {"role": "user", "content": "Ревность, страх, одиночество. Боюсь его потерять."},
    {"role": "assistant", "content": "Что для тебя важно в отношениях?"},
    {"role": "user", "content": "Чувствовать себя особенной, знать что я в приоритете. Доверие и близость."},
    {"role": "assistant", "content": "Чего ты хочешь?"},
    {"role": "user", "content": "Чтобы он предупреждал, когда идёт с подругами. Больше времени вместе."},
    {"role": "assistant",
     "content": "COACHING_COMPLETE {\"facts\":[\"Иван ушёл на ужин с подругой без предупреждения\",\"Маша узнала из Instagram\"],\"feelings\":[\"ревность\",\"страх\",\"одиночество\"],\"needs\":[\"быть особенной\",\"приоритет в отношениях\",\"доверие\",\"близость\"],\"wishes\":[\"получать предупреждение заранее\",\"больше времени вместе\"]}"},
]

FAST_DIALOG_IVAN = [
    {"role": "user", "content": "Моя девушка ревнует меня к подругам, это создаёт напряжение."},
    {"role": "assistant", "content": "Иван, что конкретно произошло?"},
    {"role": "user", "content": "Я встретился с подругой Катей на ужин. Маша увидела сторис и устроила скандал."},
    {"role": "assistant", "content": "Что ты почувствовал?"},
    {"role": "user", "content": "Раздражение и усталость. Обидно оправдываться за невинный ужин с другом."},
    {"role": "assistant", "content": "Что для тебя важно?"},
    {"role": "user", "content": "Свобода общаться с теми, кем дорожу. Доверие — это основа отношений."},
    {"role": "assistant", "content": "Чего ты хочешь?"},
    {"role": "user", "content": "Чтобы она доверяла мне. Спокойно обсуждать, а не скандалить."},
    {"role": "assistant",
     "content": "COACHING_COMPLETE {\"facts\":[\"встретился с подругой на ужин\",\"Маша устроила скандал после Instagram-сторис\"],\"feelings\":[\"раздражение\",\"усталость\",\"обида\"],\"needs\":[\"свобода общения\",\"доверие\",\"уважение\"],\"wishes\":[\"взаимное доверие\",\"спокойный диалог без обвинений\"]}"},
]


# ── API helpers ──────────────────────────────────────────────────────────────

def create_session(base: str) -> tuple[str, str]:
    r = requests.post(f"{base}/api/sessions", timeout=10)
    r.raise_for_status()
    data = r.json()
    return str(data["tokenA"]), str(data["tokenB"])


def set_name(base: str, token: str, name: str) -> None:
    r = requests.put(
        f"{base}/api/sessions/{token}/name",
        json={"displayName": name}, timeout=10
    )
    r.raise_for_status()


def send_message(base: str, token: str, dialog: list[dict]) -> dict:
    r = requests.post(
        f"{base}/api/coaching/{token}/message",
        json={"dialog": dialog}, timeout=120
    )
    r.raise_for_status()
    return r.json()


def mark_ready(base: str, token: str, dialog: list[dict]) -> dict:
    r = requests.post(
        f"{base}/api/coaching/{token}/ready",
        json={"finalDialog": dialog}, timeout=30
    )
    r.raise_for_status()
    return r.json()


def poll_status(base: str, token: str) -> str:
    r = requests.get(f"{base}/api/sessions/{token}", timeout=10)
    r.raise_for_status()
    return r.json()["sessionStatus"]


def get_personal_report(base: str, token: str) -> str:
    r = requests.get(f"{base}/api/reports/{token}/personal", timeout=10)
    r.raise_for_status()
    return r.json()["report"]


def get_shared_report(base: str, token: str) -> dict:
    r = requests.get(f"{base}/api/reports/{token}/shared", timeout=10)
    r.raise_for_status()
    return r.json()


# ── Coaching simulation ──────────────────────────────────────────────────────

def _next_line(lines: list[str], turn: int) -> str:
    return lines[min(turn, len(lines) - 1)]


def run_coaching(base: str, token: str, name: str, lines: list[str]) -> list[dict]:
    """Drive one participant's coaching session. Returns final dialog."""
    dialog: list[dict] = []
    turn = 0
    max_turns = 20

    print(f"\n{'─'*60}")
    print(f"  Coaching: {name}")
    print(f"{'─'*60}")

    for _ in range(max_turns):
        user_text = _next_line(lines, turn)
        dialog.append({"role": "user", "content": user_text})
        print(f"\n  [{name}] {user_text[:90]}{'…' if len(user_text)>90 else ''}")

        resp = send_message(base, token, dialog)
        msg = resp.get("message", "") or ""
        is_complete = resp.get("isComplete", False)

        assistant_entry: dict = {"role": "assistant", "content": msg}
        if resp.get("reasoningContent"):
            assistant_entry["reasoning_content"] = resp["reasoningContent"]
        dialog.append(assistant_entry)

        if msg:
            print(f"  [AI]  {msg[:110]}{'…' if len(msg)>110 else ''}")

        if is_complete:
            print(f"\n  ✓ {name} coaching complete ({turn+1} turns).")
            break
        turn += 1
    else:
        print(f"  ⚠ Did not complete in {max_turns} turns — marking ready with what we have.")

    return dialog


# ── Main ─────────────────────────────────────────────────────────────────────

def main() -> None:
    parser = argparse.ArgumentParser(description="Simulate a full mediator session.")
    parser.add_argument("--api", default="http://localhost:5000",
                        help="Base URL of mediator-api (default: http://localhost:5000)")
    parser.add_argument("--fast", action="store_true",
                        help="Skip AI coaching; inject pre-built dialogs (tests synthesis only)")
    args = parser.parse_args()
    base = args.api.rstrip("/")

    print(f"\n{'═'*60}")
    print("  AI Mediator — End-to-End Simulation")
    mode = "FAST (pre-built dialogs)" if args.fast else "FULL (real coaching AI)"
    print(f"  Mode: {mode}")
    print(f"  API:  {base}")
    print(f"{'═'*60}")

    # 1. Create session
    print("\n[1/5] Creating session…")
    token_a, token_b = create_session(base)
    print(f"  Token Маша: {token_a}")
    print(f"  Token Иван: {token_b}")

    # 2. Set display names
    print("\n[2/5] Setting display names…")
    set_name(base, token_a, "Маша")
    set_name(base, token_b, "Иван")
    print("  Done.")

    # 3. Get final dialogs
    print("\n[3/5] Coaching conversations…")
    if args.fast:
        print("  Using pre-built dialogs (--fast mode).")
        dialog_a = FAST_DIALOG_MASHA
        dialog_b = FAST_DIALOG_IVAN
    else:
        dialog_a = run_coaching(base, token_a, "Маша", MASHA_LINES)
        dialog_b = run_coaching(base, token_b, "Иван", IVAN_LINES)

    # 4. Mark both ready → triggers synthesis
    print("\n[4/5] Marking both participants ready…")
    result_a = mark_ready(base, token_a, dialog_a)
    print(f"  Маша ready — bothReady={result_a.get('bothReady')}")
    result_b = mark_ready(base, token_b, dialog_b)
    print(f"  Иван ready — bothReady={result_b.get('bothReady')}")

    if not result_b.get("bothReady"):
        print("  ⚠ 'bothReady' not true — synthesis may not have started.")

    # 5. Poll until Done or Failed
    print("\n[5/5] Waiting for synthesis…")
    deadline = time.time() + 600
    dot_count = 0
    while time.time() < deadline:
        status = poll_status(base, token_a)
        dots = "." * (dot_count % 4 + 1)
        print(f"  Status: {status}{dots:<4}", end="\r")
        dot_count += 1
        if status == "Complete":
            print(f"\n  ✓ Synthesis complete!                    ")
            break
        if "Fail" in status:
            print(f"\n  ✗ Synthesis failed. Check API/AI service logs.")
            sys.exit(1)
        time.sleep(5)
    else:
        print("\n  ✗ Timed out waiting for synthesis (10 min).")
        sys.exit(1)

    # 6. Fetch and display reports
    print(f"\n{'═'*60}")
    print("  REPORTS")
    print(f"{'═'*60}")

    report_a = get_personal_report(base, token_a)
    print(f"\n{'─'*60}")
    print("  Personal — Маша")
    print(f"{'─'*60}")
    print(textwrap.indent(report_a, "  "))

    report_b = get_personal_report(base, token_b)
    print(f"\n{'─'*60}")
    print("  Personal — Иван")
    print(f"{'─'*60}")
    print(textwrap.indent(report_b, "  "))

    shared = get_shared_report(base, token_a)
    print(f"\n{'─'*60}")
    print("  Shared (both read together)")
    print(f"{'─'*60}")
    print(textwrap.indent(shared["report"], "  "))

    themes = json.loads(shared.get("commonThemes", "[]") or "[]")
    if themes:
        print(f"\n  Common themes: {', '.join(themes)}")

    print(f"\n{'═'*60}")
    print("  Simulation complete.")
    print(f"{'═'*60}\n")


if __name__ == "__main__":
    main()
