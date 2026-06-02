import os
from openai import AsyncOpenAI
from log import get_logger

log = get_logger("llm")

_client: AsyncOpenAI | None = None

BASE_URL: str = os.environ.get("LLM_BASE_URL", "https://api.deepseek.com")
MODEL: str = os.environ.get("LLM_MODEL", "deepseek-v4-pro")
TEMPERATURE: float = float(os.environ.get("LLM_TEMPERATURE", "0"))


def get_client() -> AsyncOpenAI:
    global _client
    if _client is None:
        key = os.environ.get("LLM_API_KEY", "")
        log.info("LLM config: base_url=%s model=%s temperature=%s api_key=%s",
                 BASE_URL, MODEL, TEMPERATURE,
                 f"set ({len(key)} chars)" if key else "MISSING")
        _client = AsyncOpenAI(api_key=os.environ["LLM_API_KEY"], base_url=BASE_URL)
    return _client
