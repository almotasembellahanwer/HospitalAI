from typing import Annotated

from fastapi import APIRouter, Depends, Request
from pydantic import BaseModel

from app.providers.base import ProviderUnavailableError
from app.providers.registry import ProviderRegistry

router = APIRouter(prefix="/v1")


class ProviderStatus(BaseModel):
    provider: str
    available: bool
    models: list[str]


def get_registry(request: Request) -> ProviderRegistry:
    return request.app.state.providers


@router.get("/providers")
async def list_providers(
    registry: Annotated[ProviderRegistry, Depends(get_registry)],
) -> list[ProviderStatus]:
    statuses = []
    for provider in registry.all():
        try:
            models = await provider.list_models()
            statuses.append(ProviderStatus(provider=provider.name, available=True, models=models))
        except ProviderUnavailableError:
            statuses.append(ProviderStatus(provider=provider.name, available=False, models=[]))
    return statuses
