from typing import Any, Protocol, runtime_checkable


class ProviderUnavailableError(Exception):
    pass


class UnknownProviderError(Exception):
    def __init__(self, name: str) -> None:
        super().__init__(f"unknown provider: {name!r}")
        self.name = name


class EmbeddingRejectedError(Exception):
    pass


class Embedder(Protocol):
    async def embed(self, model: str, texts: list[str]) -> list[list[float]]: ...


@runtime_checkable
class LLMProvider(Protocol):
    name: str

    async def list_models(self) -> list[str]: ...

    async def generate_json(
        self, model: str, system: str, prompt: str, schema: dict[str, Any]
    ) -> str: ...

    async def generate_text(self, model: str, system: str, prompt: str) -> str: ...
