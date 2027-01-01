from datetime import date
from typing import Annotated, Literal

from pydantic import (
    AfterValidator,
    BaseModel,
    ConfigDict,
    Field,
    StrictBool,
    StrictStr,
    field_validator,
)
from pydantic.alias_generators import to_camel

Language = Literal["en", "ar"]

MAX_RAW_NOTES_LENGTH = 8000
MAX_SOAP_FIELD_LENGTH = 8000
MAX_VISITS = 20
MAX_EMBEDDING_TEXTS = 16
MAX_PASSAGE_LENGTH = 1000
MAX_PASSAGES = 10
MAX_QUESTION_LENGTH = 500


def _not_blank(value: str) -> str:
    if not value.strip():
        raise ValueError("must not be blank")
    return value


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, extra="forbid")


class Patient(CamelModel):
    age_years: float = Field(ge=0, strict=True)
    sex: StrictStr
    allergies: list[StrictStr]
    chronic_conditions: list[StrictStr]


class SoapDraftRequest(CamelModel):
    provider: StrictStr
    model: StrictStr
    language: Language
    patient: Patient
    raw_notes: StrictStr = Field(max_length=MAX_RAW_NOTES_LENGTH)

    @field_validator("raw_notes")
    @classmethod
    def raw_notes_must_not_be_blank(cls, value: str) -> str:
        if not value.strip():
            raise ValueError("rawNotes must not be blank")
        return value


class SoapContent(BaseModel):
    model_config = ConfigDict(extra="forbid")

    subjective: str
    objective: str
    assessment: str
    plan: str

    @field_validator("subjective", "objective", "assessment", "plan")
    @classmethod
    def field_must_not_be_blank(cls, value: str) -> str:
        if not value.strip():
            raise ValueError("field must not be blank")
        return value


class SoapDraftResponse(CamelModel):
    subjective: str
    objective: str
    assessment: str
    plan: str
    provider: str
    model: str
    latency_ms: int


NonBlankStr = Annotated[StrictStr, AfterValidator(_not_blank)]
PassageText = Annotated[NonBlankStr, Field(max_length=MAX_PASSAGE_LENGTH)]


class EmbeddingsRequest(CamelModel):
    model: NonBlankStr
    texts: list[PassageText] = Field(min_length=1, max_length=MAX_EMBEDDING_TEXTS)


class EmbeddingsResponse(CamelModel):
    model: str
    vectors: list[list[float]]


class Visit(CamelModel):
    date: date
    assessment: StrictStr = Field(max_length=MAX_SOAP_FIELD_LENGTH)
    plan: StrictStr = Field(max_length=MAX_SOAP_FIELD_LENGTH)


class PatientSummaryRequest(CamelModel):
    provider: StrictStr
    model: StrictStr
    language: Language
    patient: Patient
    visits: list[Visit] = Field(min_length=1, max_length=MAX_VISITS)


class PatientSummaryResponse(CamelModel):
    summary: str
    visits_used: int
    provider: str
    model: str
    latency_ms: int


class Passage(CamelModel):
    number: int = Field(ge=1, strict=True)
    date: date
    section: Literal["Subjective", "Objective", "Assessment", "Plan"]
    text: StrictStr = Field(min_length=1, max_length=MAX_PASSAGE_LENGTH)


class PatientQuestionRequest(CamelModel):
    provider: StrictStr
    model: StrictStr
    language: Language
    patient: Patient
    question: NonBlankStr = Field(max_length=MAX_QUESTION_LENGTH)
    passages: list[Passage] = Field(min_length=1, max_length=MAX_PASSAGES)

    @field_validator("passages")
    @classmethod
    def passage_numbers_must_be_unique(cls, value: list[Passage]) -> list[Passage]:
        if len({passage.number for passage in value}) != len(value):
            raise ValueError("passage numbers must be unique")
        return value


class ModelAnswer(BaseModel):
    model_config = ConfigDict(extra="forbid")

    answered: StrictBool
    answer: str | None


class PatientQuestionResponse(CamelModel):
    answered: bool
    answer: str | None
    provider: str
    model: str
    latency_ms: int
