import os
from openai import AsyncOpenAI

def get_client() -> AsyncOpenAI:
    return AsyncOpenAI(
        api_key=os.environ["LLM_API_KEY"],
        base_url=os.environ.get("LLM_BASE_URL", "https://api.deepseek.com"),
    )

MODEL: str = os.environ.get("LLM_MODEL", "deepseek-v4-pro")
TEMPERATURE: float = float(os.environ.get("LLM_TEMPERATURE", "0"))
