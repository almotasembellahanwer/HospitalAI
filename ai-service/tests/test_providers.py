import httpx
import pytest
import respx
from fastapi.testclient import TestClient

from app.config import Settings
from app.main import create_app
from app.providers.base import LLMProvider, UnknownProviderError
from app.providers.ollama import OllamaProvider
from app.providers.registry import build_registry
from tests.conftest import API_KEY

TAGS_URL = "http://localhost:11434/api/tags"
UNSLOTH_MODELS_URL = "http://127.0.0.1:8081/v1/models"
UNSLOTH_DOWN = {"provider": "unsloth", "available": False, "models": []}
HEADERS = {"X-Api-Key": API_KEY}


def get_providers(client: TestClient):
    respx.get(UNSLOTH_MODELS_URL).mock(side_effect=httpx.ConnectError("refused"))
    return client.get("/v1/providers", headers=HEADERS)


@respx.mock
def test_lists_installed_model_names(client: TestClient):
    respx.get(TAGS_URL).respond(
        json={"models": [{"name": "qwen2.5:7b", "size": 1}, {"name": "qwen2.5-coder:7b"}]}
    )
    response = get_providers(client)
    assert response.status_code == 200
    assert response.json() == [
        UNSLOTH_DOWN,
        {"provider": "ollama", "available": True, "models": ["qwen2.5:7b", "qwen2.5-coder:7b"]},
    ]


@respx.mock
def test_up_with_no_models_is_available_and_empty(client: TestClient):
    respx.get(TAGS_URL).respond(json={"models": []})
    assert get_providers(client).json() == [
        UNSLOTH_DOWN,
        {"provider": "ollama", "available": True, "models": []},
    ]


@respx.mock
def test_many_models_are_all_listed(client: TestClient):
    names = [f"model-{i}:7b" for i in range(60)]
    respx.get(TAGS_URL).respond(json={"models": [{"name": n} for n in names]})
    assert get_providers(client).json()[1]["models"] == names


@respx.mock
def test_next_call_reflects_installed_and_removed_models(client: TestClient):
    route = respx.get(TAGS_URL)
    route.respond(json={"models": [{"name": "a"}]})
    assert get_providers(client).json()[1]["models"] == ["a"]
    route.respond(json={"models": [{"name": "a"}, {"name": "b"}]})
    assert get_providers(client).json()[1]["models"] == ["a", "b"]
    route.respond(json={"models": [{"name": "b"}]})
    assert get_providers(client).json()[1]["models"] == ["b"]


@respx.mock
def test_ollama_down_is_200_unavailable(client: TestClient):
    respx.get(TAGS_URL).mock(side_effect=httpx.ConnectError("refused"))
    response = get_providers(client)
    assert response.status_code == 200
    assert response.json() == [
        UNSLOTH_DOWN,
        {"provider": "ollama", "available": False, "models": []},
    ]


@respx.mock
def test_ollama_recovers_on_next_call(client: TestClient):
    route = respx.get(TAGS_URL)
    route.mock(side_effect=httpx.ConnectError("refused"))
    assert get_providers(client).json()[1]["available"] is False
    route.mock(return_value=httpx.Response(200, json={"models": [{"name": "a"}]}))
    assert get_providers(client).json()[1] == {
        "provider": "ollama",
        "available": True,
        "models": ["a"],
    }


@respx.mock
def test_ollama_timeout_is_unavailable(client: TestClient):
    respx.get(TAGS_URL).mock(side_effect=httpx.ReadTimeout("slow"))
    response = get_providers(client)
    assert response.status_code == 200
    assert response.json()[1]["available"] is False


def test_configured_timeout_is_used_for_ollama():
    settings = Settings(api_key=API_KEY, ollama_timeout_seconds=7)
    provider = build_registry(settings).get("ollama")
    assert provider.timeout_seconds == 7


@respx.mock
def test_malformed_json_is_unavailable(client: TestClient):
    respx.get(TAGS_URL).respond(content=b"not json")
    response = get_providers(client)
    assert response.status_code == 200
    assert response.json() == [
        UNSLOTH_DOWN,
        {"provider": "ollama", "available": False, "models": []},
    ]


@respx.mock
def test_wrong_shape_is_unavailable(client: TestClient):
    respx.get(TAGS_URL).respond(json={"unexpected": True})
    assert get_providers(client).json()[1]["available"] is False


@respx.mock
@pytest.mark.parametrize("status", [404, 500])
def test_non_200_is_unavailable(client: TestClient, status: int):
    respx.get(TAGS_URL).respond(status_code=status)
    response = get_providers(client)
    assert response.status_code == 200
    assert response.json() == [
        UNSLOTH_DOWN,
        {"provider": "ollama", "available": False, "models": []},
    ]


@respx.mock
def test_uses_configured_ollama_url():
    settings = Settings(api_key=API_KEY, ollama_url="http://ollama.test:1234/")
    route = respx.get("http://ollama.test:1234/api/tags").respond(json={"models": []})
    response = get_providers(TestClient(create_app(settings)))
    assert route.called
    assert response.json()[1]["available"] is True


@pytest.mark.parametrize("headers", [{}, {"X-Api-Key": "wrong"}])
def test_providers_requires_key(client: TestClient, headers: dict[str, str]):
    assert client.get("/v1/providers", headers=headers).status_code == 401


def test_ollama_provider_conforms_to_protocol():
    provider = OllamaProvider("http://localhost:11434", 5)
    assert isinstance(provider, LLMProvider)
    assert provider.name == "ollama"


def test_registry_resolves_ollama(settings: Settings):
    assert isinstance(build_registry(settings).get("ollama"), OllamaProvider)


@pytest.mark.parametrize("name", ["claude", "", "OLLAMA"])
def test_registry_unknown_or_empty_name_raises(settings: Settings, name: str):
    with pytest.raises(UnknownProviderError):
        build_registry(settings).get(name)


@respx.mock
def test_generate_text_posts_without_format():
    route = respx.post("http://localhost:11434/api/generate").respond(json={"response": "hello"})
    provider = OllamaProvider("http://localhost:11434", 5)
    import asyncio

    assert asyncio.run(provider.generate_text("m", "sys", "p")) == "hello"
    import json

    sent = json.loads(route.calls[0].request.content)
    assert "format" not in sent and sent["stream"] is False
