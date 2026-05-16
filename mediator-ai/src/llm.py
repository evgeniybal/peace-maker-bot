import os
from openai import AsyncOpenAI

_client: AsyncOpenAI | None = None


def get_client() -> AsyncOpenAI:
    global _client
    if _client is None:
        _client = AsyncOpenAI(
            api_key=os.environ["LLM_API_KEY"],
            base_url=os.environ.get("LLM_BASE_URL", "https://api.deepseek.com"),
        )
    return _client


MODEL: str = os.environ.get("LLM_MODEL", "deepseek-v4-pro")
TEMPERATURE: float = float(os.environ.get("LLM_TEMPERATURE", "0"))
