from typing import Literal

from pydantic import BaseModel, ConfigDict, Field, StrictStr, field_validator
from pydantic.alias_generators import to_camel

Language = Literal["en", "ar"]

MAX_RAW_NOTES_LENGTH = 8000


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
