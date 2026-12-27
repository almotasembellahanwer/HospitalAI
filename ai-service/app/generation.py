import asyncio
import time
from collections.abc import Awaitable, Callable
from typing import Annotated

from fastapi import Depends, Request

from app.config import Settings
from app.errors import ApiError
from app.providers.base import LLMProvider, ProviderUnavailableError, UnknownProviderError
from app.providers.registry import ProviderRegistry

MAX_ATTEMPTS = 2


def get_registry(request: Request) -> ProviderRegistry:
    return request.app.state.providers


def get_settings_from_app(request: Request) -> Settings:
    return request.app.state.settings


RegistryDep = Annotated[ProviderRegistry, Depends(get_registry)]
SettingsDep = Annotated[Settings, Depends(get_settings_from_app)]


async def run_generation[T](
    registry: ProviderRegistry,
    settings: Settings,
    provider_name: str,
    model: str,
    generate: Callable[[LLMProvider], Awaitable[T]],
) -> tuple[T, int]:
    """Check the provider and model, run `generate`, and return the result and latency in ms."""
    try:
        provider = registry.get(provider_name)
    except UnknownProviderError:
        raise ApiError(400, "unknown_provider", f"unknown provider: {provider_name}") from None

    started = time.perf_counter()
    try:
        async with asyncio.timeout(settings.request_timeout_seconds):
            if model not in await provider.list_models():
                raise ApiError(400, "unknown_model", f"unknown model: {model}")
            result = await generate(provider)
    except ProviderUnavailableError as error:
        raise ApiError(503, "provider_unavailable", str(error)) from error
    except TimeoutError:
        raise ApiError(503, "provider_unavailable", "provider timed out") from None

    return result, round((time.perf_counter() - started) * 1000)
