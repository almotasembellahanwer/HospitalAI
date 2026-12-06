import asyncio
import time
from typing import Annotated

from fastapi import APIRouter, Depends, Request
from pydantic import ValidationError

from app.config import Settings
from app.errors import ApiError
from app.prompts import soap_v1
from app.providers.base import ProviderUnavailableError, UnknownProviderError
from app.providers.registry import ProviderRegistry
from app.schemas import SoapContent, SoapDraftRequest, SoapDraftResponse

router = APIRouter(prefix="/v1")

MAX_ATTEMPTS = 2


def get_registry(request: Request) -> ProviderRegistry:
    return request.app.state.providers


def get_settings_from_app(request: Request) -> Settings:
    return request.app.state.settings


def unavailable(reason: str) -> ApiError:
    return ApiError(503, "provider_unavailable", reason)


async def generate_soap(provider, body: SoapDraftRequest) -> SoapContent:
    system = soap_v1.build_system(body.language)
    prompt = soap_v1.build_prompt(body.patient, body.raw_notes)
    schema = SoapContent.model_json_schema()
    for _ in range(MAX_ATTEMPTS):
        raw = await provider.generate_json(body.model, system, prompt, schema)
        try:
            return SoapContent.model_validate_json(raw)
        except ValidationError:
            continue
    raise ApiError(502, "invalid_model_output", "the model did not return a valid SOAP draft")


@router.post("/notes/soap-draft")
async def soap_draft(
    body: SoapDraftRequest,
    registry: Annotated[ProviderRegistry, Depends(get_registry)],
    settings: Annotated[Settings, Depends(get_settings_from_app)],
) -> SoapDraftResponse:
    try:
        provider = registry.get(body.provider)
    except UnknownProviderError:
        raise ApiError(400, "unknown_provider", f"unknown provider: {body.provider}") from None

    started = time.perf_counter()
    try:
        async with asyncio.timeout(settings.request_timeout_seconds):
            if body.model not in await provider.list_models():
                raise ApiError(400, "unknown_model", f"unknown model: {body.model}")
            content = await generate_soap(provider, body)
    except ProviderUnavailableError as error:
        raise unavailable(str(error)) from error
    except TimeoutError:
        raise unavailable("provider timed out") from None

    return SoapDraftResponse(
        **content.model_dump(),
        provider=provider.name,
        model=body.model,
        latency_ms=round((time.perf_counter() - started) * 1000),
    )
