from fastapi import APIRouter

from app.errors import ApiError
from app.generation import MAX_ATTEMPTS, RegistryDep, SettingsDep, run_generation
from app.prompts import summary_v1
from app.providers.base import LLMProvider
from app.schemas import PatientSummaryRequest, PatientSummaryResponse

router = APIRouter(prefix="/v1")


async def generate_summary(provider: LLMProvider, model: str, system: str, prompt: str) -> str:
    for _ in range(MAX_ATTEMPTS):
        summary = (await provider.generate_text(model, system, prompt)).strip()
        if summary:
            return summary
    raise ApiError(502, "invalid_model_output", "the model returned an empty summary")


@router.post("/summaries/patient-history")
async def patient_history_summary(
    body: PatientSummaryRequest, registry: RegistryDep, settings: SettingsDep
) -> PatientSummaryResponse:
    system = summary_v1.build_system(body.language)
    prompt, visits_used = summary_v1.build_prompt(body.patient, body.visits)
    summary, latency_ms = await run_generation(
        registry,
        settings,
        body.provider,
        body.model,
        lambda p: generate_summary(p, body.model, system, prompt),
    )
    return PatientSummaryResponse(
        summary=summary,
        visits_used=visits_used,
        provider=body.provider,
        model=body.model,
        latency_ms=latency_ms,
    )
