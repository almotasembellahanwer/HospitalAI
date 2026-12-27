import json

import httpx
import pytest
import respx
from fastapi.testclient import TestClient

from app.config import Settings
from app.main import create_app
from app.prompts import soap_v1, summary_v1
from app.providers.base import LLMProvider
from app.providers.registry import build_registry
from app.providers.unsloth import UnslothProvider
from app.schemas import SoapContent
from tests.conftest import API_KEY

BASE = "http://127.0.0.1:8081"
MODELS_URL = f"{BASE}/v1/models"
CHAT_URL = f"{BASE}/v1/chat/completions"
MODEL = "unsloth/Qwen3.5-4B-GGUF"
HEADERS = {"X-Api-Key": API_KEY}
GOOD = {"subjective": "S text", "objective": "O text", "assessment": "A text", "plan": "P text"}
PATIENT = {
    "ageYears": 42,
    "sex": "female",
    "allergies": ["penicillin"],
    "chronicConditions": ["asthma"],
}


def draft(client: TestClient, **overrides):
    body = {
        "provider": "unsloth",
        "model": MODEL,
        "language": "en",
        "patient": PATIENT,
        "rawNotes": "cough for 3 days",
        **overrides,
    }
    return client.post("/v1/notes/soap-draft", json=body, headers=HEADERS)


def summarise(client: TestClient):
    body = {
        "provider": "unsloth",
        "model": MODEL,
        "language": "ar",
        "patient": PATIENT,
        "visits": [{"date": "2026-01-02", "assessment": "asthma", "plan": "inhaler"}],
    }
    return client.post("/v1/summaries/patient-history", json=body, headers=HEADERS)


def completion(content):
    return httpx.Response(200, json={"choices": [{"message": {"content": content}}]})


def unsloth_returns(*contents):
    respx.get(MODELS_URL).respond(json={"data": [{"id": MODEL}]})
    return respx.post(CHAT_URL).mock(side_effect=[completion(c) for c in contents])


def unsloth_status(client: TestClient):
    respx.get("http://localhost:11434/api/tags").mock(side_effect=httpx.ConnectError("refused"))
    response = client.get("/v1/providers", headers=HEADERS)
    assert response.status_code == 200
    return next(p for p in response.json() if p["provider"] == "unsloth")


def test_registry_resolves_a_conforming_provider(settings: Settings):
    provider = build_registry(settings).get("unsloth")
    assert isinstance(provider, UnslothProvider)
    assert isinstance(provider, LLMProvider)


@respx.mock
def test_loaded_model_is_listed(client: TestClient):
    respx.get(MODELS_URL).respond(json={"data": [{"id": MODEL, "object": "model"}]})
    assert unsloth_status(client) == {"provider": "unsloth", "available": True, "models": [MODEL]}


@respx.mock
@pytest.mark.parametrize(
    "answer",
    [
        {"side_effect": httpx.ConnectError("refused")},
        {"side_effect": httpx.ReadTimeout("slow")},
        {"return_value": httpx.Response(503, json={"error": {"message": "Loading model"}})},
        {"return_value": httpx.Response(401)},
        {"return_value": httpx.Response(200, content=b"not json")},
        {"return_value": httpx.Response(200, json={"unexpected": True})},
        {"return_value": httpx.Response(200, json=[])},
    ],
)
def test_any_failure_to_list_is_unavailable(client: TestClient, answer):
    respx.get(MODELS_URL).mock(**answer)
    assert unsloth_status(client) == {"provider": "unsloth", "available": False, "models": []}


@respx.mock
def test_draft_sends_prompt_schema_and_no_thinking(client: TestClient):
    route = unsloth_returns(json.dumps(GOOD))
    response = draft(client)

    assert response.status_code == 200
    body = response.json()
    assert {k: body[k] for k in GOOD} == GOOD
    assert (body["provider"], body["model"]) == ("unsloth", MODEL)
    request = route.calls[0].request
    assert "Authorization" not in request.headers
    sent = json.loads(request.content)
    assert sent["model"] == MODEL
    assert sent["stream"] is False
    assert sent["temperature"] == 0
    assert sent["chat_template_kwargs"] == {"enable_thinking": False}
    assert sent["response_format"]["json_schema"]["schema"] == SoapContent.model_json_schema()
    assert [m["role"] for m in sent["messages"]] == ["system", "user"]
    assert sent["messages"][0]["content"] == soap_v1.build_system("en")
    assert "cough for 3 days" in sent["messages"][1]["content"]


@respx.mock
def test_summary_is_plain_text(client: TestClient):
    route = unsloth_returns("ملخص")
    response = summarise(client)
    assert response.status_code == 200
    assert response.json()["summary"] == "ملخص"
    sent = json.loads(route.calls[0].request.content)
    assert "response_format" not in sent
    assert sent["messages"][0]["content"] == summary_v1.build_system("ar")


@respx.mock
@pytest.mark.parametrize("bad", ["not json", "", None])
def test_invalid_output_is_retried_once(client: TestClient, bad):
    route = unsloth_returns(bad, json.dumps(GOOD))
    assert draft(client).status_code == 200
    assert route.call_count == 2


@respx.mock
def test_invalid_output_twice_is_502(client: TestClient):
    unsloth_returns("nope", "still nope")
    response = draft(client)
    assert response.status_code == 502
    assert response.json()["code"] == "invalid_model_output"


@respx.mock
def test_model_that_is_not_loaded_is_400(client: TestClient):
    unsloth_returns(json.dumps(GOOD))
    assert draft(client, model="qwen2.5:7b").status_code == 400


@respx.mock
@pytest.mark.parametrize(
    "answer",
    [
        {"side_effect": httpx.ConnectError("refused")},
        {"side_effect": httpx.ReadTimeout("slow")},
        {"return_value": httpx.Response(400, json={"error": "context size exceeded"})},
        {"return_value": httpx.Response(200, json={"choices": []})},
    ],
)
def test_failure_during_generation_is_503(client: TestClient, answer):
    respx.get(MODELS_URL).respond(json={"data": [{"id": MODEL}]})
    respx.post(CHAT_URL).mock(**answer)
    assert draft(client).status_code == 503


@respx.mock
def test_configured_url_key_and_timeout_are_used():
    settings = Settings(
        api_key=API_KEY,
        unsloth_url="http://unsloth.test:9/",
        unsloth_api_key="secret",
        unsloth_timeout_seconds=7,
    )
    route = respx.get("http://unsloth.test:9/v1/models").respond(json={"data": []})
    assert unsloth_status(TestClient(create_app(settings)))["available"] is True
    assert route.calls[0].request.headers["Authorization"] == "Bearer secret"
    assert build_registry(settings).get("unsloth").timeout_seconds == 7
