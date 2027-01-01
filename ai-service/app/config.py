from functools import lru_cache

from pydantic import Field, field_validator
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_file=".env", extra="ignore")

    api_key: str
    ollama_url: str = "http://localhost:11434"
    ollama_timeout_seconds: float = Field(default=600, gt=0)
    ollama_num_ctx: int = Field(default=8192, gt=0)
    unsloth_url: str = "http://127.0.0.1:8081"
    unsloth_api_key: str = ""
    unsloth_timeout_seconds: float = Field(default=600, gt=0)
    embedding_url: str = "http://127.0.0.1:8082"
    embedding_api_key: str = ""
    embedding_timeout_seconds: float = Field(default=600, gt=0)
    request_timeout_seconds: float = Field(default=620, gt=0)

    @field_validator("api_key")
    @classmethod
    def api_key_must_not_be_blank(cls, value: str) -> str:
        if not value.strip():
            raise ValueError("api_key must not be empty")
        return value


@lru_cache
def get_settings() -> Settings:
    return Settings()
