from typing import Any

import httpx

from app.providers.base import ProviderUnavailableError


class UnslothProvider:
    name = "unsloth"

    def __init__(self, base_url: str, timeout_seconds: float, api_key: str = "") -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout_seconds = timeout_seconds
        self._headers = {"Authorization": f"Bearer {api_key}"} if api_key else {}

    async def list_models(self) -> list[str]:
        body = await self._send("GET", "/v1/models")
        try:
            return [model["id"] for model in body["data"]]
        except (KeyError, TypeError) as error:
            raise ProviderUnavailableError("unexpected model list") from error

    async def generate_json(
        self, model: str, system: str, prompt: str, schema: dict[str, Any]
    ) -> str:
        response_format = {
            "type": "json_schema",
            "json_schema": {"name": "output", "schema": schema},
        }
        return await self._generate(model, system, prompt, {"response_format": response_format})

    async def generate_text(self, model: str, system: str, prompt: str) -> str:
        return await self._generate(model, system, prompt, {})

    async def _generate(self, model: str, system: str, prompt: str, extra: dict[str, Any]) -> str:
        payload = {
            "model": model,
            "messages": [
                {"role": "system", "content": system},
                {"role": "user", "content": prompt},
            ],
            "stream": False,
            "temperature": 0,
            "chat_template_kwargs": {"enable_thinking": False},
            **extra,
        }
        body = await self._send("POST", "/v1/chat/completions", payload)
        try:
            return body["choices"][0]["message"]["content"] or ""
        except (KeyError, IndexError, TypeError) as error:
            raise ProviderUnavailableError("unexpected completion") from error

    async def _send(self, method: str, path: str, payload: dict[str, Any] | None = None) -> Any:
        try:
            async with httpx.AsyncClient(
                timeout=self.timeout_seconds, headers=self._headers
            ) as client:
                response = await client.request(method, f"{self.base_url}{path}", json=payload)
            response.raise_for_status()
            return response.json()
        except (httpx.HTTPError, ValueError) as error:
            raise ProviderUnavailableError(str(error) or type(error).__name__) from error
