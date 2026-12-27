from fastapi import APIRouter
from pydantic import ValidationError

from app.errors import ApiError
from app.generation import MAX_ATTEMPTS, RegistryDep, SettingsDep, run_generation
from app.prompts import soap_v1
from app.providers.base import LLMProvider
from app.schemas import SoapContent, SoapDraftRequest, SoapDraftResponse

router = APIRouter(prefix="/v1")


async def generate_soap(provider: LLMProvider, body: SoapDraftRequest) -> SoapContent:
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
    body: SoapDraftRequest, registry: RegistryDep, settings: SettingsDep
) -> SoapDraftResponse:
    content, latency_ms = await run_generation(
        registry, settings, body.provider, body.model, lambda p: generate_soap(p, body)
    )
    return SoapDraftResponse(
        **content.model_dump(),
        provider=body.provider,
        model=body.model,
        latency_ms=latency_ms,
    )
