import anthropic

PERSONAL_SYS = """Write a SHORT personal insight (3-4 paragraphs) for this person based on their NVC data.
Cover: their hidden needs (gently), what they may not have expressed, one reflection before the conversation.
Write in second person (Ты...). Warm, not clinical. Do NOT mention their partner's words. Write in Russian."""

SHARED_SYS = """Write a shared document for both people to read together based on the mediation analysis.
Cover: neutral situation description (no blame), what BOTH care about, 3 conversation starters.
CRITICAL: Do NOT quote either person. Use "both of you", "there is a shared need for". Write in Russian."""


async def generate_personal_report(nvc_json: str, common_ground: dict) -> str:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=800, system=PERSONAL_SYS,
        messages=[{"role": "user", "content": f"NVC: {nvc_json}\nCommon: {common_ground}"}]
    )
    if not response.content:
        return ""
    return response.content[0].text


async def generate_shared_report(common_ground: dict) -> str:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=1000, system=SHARED_SYS,
        messages=[{"role": "user", "content": str(common_ground)}]
    )
    if not response.content:
        return ""
    return response.content[0].text
