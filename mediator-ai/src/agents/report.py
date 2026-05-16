import asyncio
import json
from llm import get_client, MODEL, TEMPERATURE

PERSONAL_SYS = """Write a SHORT personal insight (3-4 paragraphs) for this person based on their NVC data.
Cover: their hidden needs (gently), what they may not have expressed, one reflection before the conversation.
Write in second person (Ты...). Warm, not clinical. Do NOT mention their partner's words. Write in Russian."""

SHARED_SYS = """Write a shared document for both people to read together based on the mediation analysis.
Cover: neutral situation description (no blame), what BOTH care about, 3 conversation starters.
CRITICAL: Do NOT quote either person. Use "both of you", "there is a shared need for". Write in Russian."""


async def generate_personal_report(nvc_json: str, common_ground: dict) -> str:
    client = get_client()
    for _ in range(3):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=800, temperature=TEMPERATURE,
                    messages=[{"role": "system", "content": PERSONAL_SYS}, {"role": "user", "content": f"NVC: {nvc_json}\nCommon: {json.dumps(common_ground, ensure_ascii=False)}"}]
                ), timeout=90)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
        except asyncio.TimeoutError:
            continue
    return ""


async def generate_shared_report(common_ground: dict) -> str:
    client = get_client()
    for _ in range(3):
        try:
            response = await asyncio.wait_for(
                client.chat.completions.create(
                    model=MODEL, max_tokens=1000, temperature=TEMPERATURE,
                    messages=[{"role": "system", "content": SHARED_SYS}, {"role": "user", "content": json.dumps(common_ground, ensure_ascii=False)}]
                ), timeout=90)
            if response.choices:
                msg = response.choices[0].message
                text = msg.content or getattr(msg, "reasoning_content", None) or ""
                if text:
                    return text
        except asyncio.TimeoutError:
            continue
    return ""
