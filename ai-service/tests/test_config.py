import pytest
from pydantic import ValidationError

from app.config import Settings


@pytest.fixture(autouse=True)
def clean_env(monkeypatch):
    for name in (
        "API_KEY",
        "OLLAMA_URL",
        "OLLAMA_TIMEOUT_SECONDS",
        "UNSLOTH_URL",
        "UNSLOTH_API_KEY",
        "UNSLOTH_TIMEOUT_SECONDS",
        "REQUEST_TIMEOUT_SECONDS",
    ):
        monkeypatch.delenv(name, raising=False)


def build(**values):
    return Settings(_env_file=None, **values)


def test_values_are_read_from_env(monkeypatch):
    monkeypatch.setenv("API_KEY", "from-env")
    monkeypatch.setenv("OLLAMA_URL", "http://ollama:11434")
    monkeypatch.setenv("OLLAMA_TIMEOUT_SECONDS", "45")
    settings = build()
    assert settings.api_key == "from-env"
    assert settings.ollama_url == "http://ollama:11434"
    assert settings.ollama_timeout_seconds == 45


def test_missing_api_key_refuses_to_start():
    with pytest.raises(ValidationError):
        build()


@pytest.mark.parametrize("value", ["", "   "])
def test_empty_api_key_refuses_to_start(value):
    with pytest.raises(ValidationError):
        build(api_key=value)


def test_defaults_when_unset():
    settings = build(api_key="k")
    assert settings.ollama_url == "http://localhost:11434"
    assert settings.ollama_timeout_seconds == 150
    assert settings.unsloth_url == "http://127.0.0.1:8081"
    assert settings.unsloth_api_key == ""
    assert settings.unsloth_timeout_seconds == 150
    assert settings.request_timeout_seconds == 160


@pytest.mark.parametrize("value", [0, -1, "abc"])
def test_invalid_timeout_refuses_to_start(value):
    with pytest.raises(ValidationError):
        build(api_key="k", ollama_timeout_seconds=value)
    with pytest.raises(ValidationError):
        build(api_key="k", unsloth_timeout_seconds=value)
    with pytest.raises(ValidationError):
        build(api_key="k", request_timeout_seconds=value)
