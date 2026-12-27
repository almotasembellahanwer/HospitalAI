from typing import Any

import httpx

from app.providers.base import ProviderUnavailableError


class OllamaProvider:
    name = "ollama"

    def __init__(self, base_url: str, timeout_seconds: float, num_ctx: int = 8192) -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout_seconds = timeout_seconds
        self.num_ctx = num_ctx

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
        return await self._generate(model, system, prompt, schema)

    async def generate_text(self, model: str, system: str, prompt: str) -> str:
        return await self._generate(model, system, prompt, None)

    async def _generate(
        self, model: str, system: str, prompt: str, schema: dict[str, Any] | None
    ) -> str:
        payload: dict[str, Any] = {
            "model": model,
            "system": system,
            "prompt": prompt,
            "stream": False,
            "options": {"temperature": 0, "num_ctx": self.num_ctx},
        }
        if schema is not None:
            payload["format"] = schema
        try:
            async with httpx.AsyncClient(timeout=self.timeout_seconds) as client:
                response = await client.post(f"{self.base_url}/api/generate", json=payload)
            response.raise_for_status()
            return response.json()["response"]
        except (httpx.HTTPError, ValueError, KeyError, TypeError) as error:
            raise ProviderUnavailableError(str(error) or type(error).__name__) from error
