from typing import Any

import httpx

from app.providers.base import ProviderUnavailableError


class OllamaProvider:
    name = "ollama"

    def __init__(self, base_url: str, timeout_seconds: float) -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout_seconds = timeout_seconds

    async def list_models(self) -> list[str]:
        try:
            async with httpx.AsyncClient(timeout=self.timeout_seconds) as client:
                response = await client.get(f"{self.base_url}/api/tags")
            response.raise_for_status()
            return [model["name"] for model in response.json()["models"]]
        except (httpx.HTTPError, ValueError, KeyError, TypeError) as error:
            raise ProviderUnavailableError(str(error)) from error

    async def generate_json(
        self, model: str, system: str, prompt: str, schema: dict[str, Any]
    ) -> str:
        raise NotImplementedError

    async def generate_text(self, model: str, system: str, prompt: str) -> str:
        raise NotImplementedError
