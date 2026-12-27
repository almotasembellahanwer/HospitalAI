from app.config import Settings
from app.providers.base import LLMProvider, UnknownProviderError
from app.providers.ollama import OllamaProvider


class ProviderRegistry:
    def __init__(self, providers: list[LLMProvider]) -> None:
        self._providers = {provider.name: provider for provider in providers}

    def get(self, name: str) -> LLMProvider:
        try:
            return self._providers[name]
        except KeyError:
            raise UnknownProviderError(name) from None

    def all(self) -> list[LLMProvider]:
        return list(self._providers.values())


def build_registry(settings: Settings) -> ProviderRegistry:
    ollama = OllamaProvider(
        settings.ollama_url, settings.ollama_timeout_seconds, settings.ollama_num_ctx
    )
    return ProviderRegistry([ollama])
