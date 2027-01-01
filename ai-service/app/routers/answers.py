import re

from fastapi import APIRouter
from pydantic import ValidationError

from app.errors import ApiError
from app.generation import MAX_ATTEMPTS, RegistryDep, SettingsDep, run_generation
from app.prompts import answer_v1
from app.providers.base import LLMProvider
from app.schemas import ModelAnswer, PatientQuestionRequest, PatientQuestionResponse

router = APIRouter(prefix="/v1")

MARKER = re.compile(r"\[\s*\d+(?:\s*[,،]\s*\d+)*\s*\]")
NUMBER = re.compile(r"\d+")


def _ascii_markers(match: re.Match[str]) -> str:
    return "".join(f"[{int(number)}]" for number in NUMBER.findall(match.group()))


def _cited_answer(answer: str | None, sent: set[int]) -> str | None:
    text = MARKER.sub(_ascii_markers, (answer or "").strip())
    cited = {int(number) for marker in MARKER.findall(text) for number in NUMBER.findall(marker)}
    return text if cited and cited <= sent else None


async def generate_answer(provider: LLMProvider, body: PatientQuestionRequest) -> str | None:
    system = answer_v1.build_system(body.language)
    prompt = answer_v1.build_prompt(body.patient, body.question, body.passages)
    schema = ModelAnswer.model_json_schema()
    sent = {passage.number for passage in body.passages}
    for _ in range(MAX_ATTEMPTS):
        raw = await provider.generate_json(body.model, system, prompt, schema)
        try:
            output = ModelAnswer.model_validate_json(raw)
        except ValidationError:
            continue
        if not output.answered:
            return None
        if answer := _cited_answer(output.answer, sent):
            return answer
    raise ApiError(502, "invalid_model_output", "the model did not return a cited answer")


@router.post("/answers/patient-question")
async def patient_question_answer(
    body: PatientQuestionRequest, registry: RegistryDep, settings: SettingsDep
) -> PatientQuestionResponse:
    answer, latency_ms = await run_generation(
        registry, settings, body.provider, body.model, lambda p: generate_answer(p, body)
    )
    return PatientQuestionResponse(
        answered=answer is not None,
        answer=answer,
        provider=body.provider,
        model=body.model,
        latency_ms=latency_ms,
    )
