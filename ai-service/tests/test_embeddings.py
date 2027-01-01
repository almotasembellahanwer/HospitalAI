import asyncio
import json

import httpx
import pytest
import respx
from fastapi.testclient import TestClient

from app.config import Settings
from app.main import create_app
from tests.conftest import API_KEY

EMBED_URL = "http://127.0.0.1:8082/v1/embeddings"
URL = "/v1/embeddings"
HEADERS = {"X-Api-Key": API_KEY}


def payload(**overrides):
    return {"model": "bge-m3", "texts": ["chest pain", "ألم في الصدر"], **overrides}


def post(client, body=None, headers=HEADERS):
    return client.post(URL, json=payload() if body is None else body, headers=headers)


def vectors(*items):
    return {"data": [{"index": index, "embedding": vector} for index, vector in items]}


@respx.mock
def test_returns_one_vector_per_text_in_order(client):
    route = respx.post(EMBED_URL).respond(json=vectors((0, [0.1, 2]), (1, [0.3, -0.4])))
    response = post(client)
    assert response.status_code == 200
    assert response.json() == {"model": "bge-m3", "vectors": [[0.1, 2.0], [0.3, -0.4]]}
    assert json.loads(route.calls[0].request.content) == {
        "model": "bge-m3",
        "input": ["chest pain", "ألم في الصدر"],
    }
    assert "Authorization" not in route.calls[0].request.headers


@respx.mock
def test_vectors_are_matched_to_texts_by_index(client):
    respx.post(EMBED_URL).respond(json=vectors((1, [2.0]), (0, [1.0])))
    assert post(client).json()["vectors"] == [[1.0], [2.0]]


@respx.mock
@pytest.mark.parametrize(
    "texts,status",
    [
        ([], 422),
        ([""], 422),
        (["ok", " \n\t"], 422),
        (["a" * 1000] * 16, 200),
        (["a"] * 17, 422),
        (["a" * 1001], 422),
        ([5], 422),
    ],
)
def test_text_limits(client, texts, status):
    route = respx.post(EMBED_URL).respond(
        json=vectors(*[(index, [1.0]) for index in range(len(texts))])
    )
    assert post(client, payload(texts=texts)).status_code == status
    assert route.called == (status == 200)


@pytest.mark.parametrize(
    "answer",
    [
        {"side_effect": httpx.ConnectError("refused")},
        {"side_effect": httpx.ReadTimeout("slow")},
        {"return_value": httpx.Response(500)},
        {"return_value": httpx.Response(200, text="not json")},
        {"return_value": httpx.Response(200, json=[])},
        {"return_value": httpx.Response(200, json={})},
        {"return_value": httpx.Response(200, json=vectors((0, [1.0])))},
        {"return_value": httpx.Response(200, json=vectors((0, [1.0]), (0, [1.0])))},
        {"return_value": httpx.Response(200, json=vectors((0, [1.0]), (2, [1.0])))},
        {"return_value": httpx.Response(200, json=vectors((0, [1.0]), (1, ["2"])))},
        {"return_value": httpx.Response(200, json=vectors((0, [1.0]), (1, [None])))},
        {"return_value": httpx.Response(200, json=vectors((0, [1.0]), (1, [True])))},
        {
            "return_value": httpx.Response(
                200,
                text='{"data":[{"index":0,"embedding":[NaN]},{"index":1,"embedding":[1]}]}',
            )
        },
        {
            "return_value": httpx.Response(
                200,
                text='{"data":[{"index":0,"embedding":[1e999]},{"index":1,"embedding":[1]}]}',
            )
        },
    ],
)
@respx.mock
def test_unavailable_or_unexpected_answer_is_503(client, answer):
    respx.post(EMBED_URL).mock(**answer)
    response = post(client)
    assert response.status_code == 503
    assert response.json()["code"] == "provider_unavailable"
    assert "chest pain" not in response.text


@respx.mock
@pytest.mark.parametrize("status", [401, 403, 404, 429])
def test_setup_faults_are_503(client, status):
    respx.post(EMBED_URL).respond(status)
    response = post(client)
    assert response.status_code == 503
    assert response.json()["code"] == "provider_unavailable"


@respx.mock
@pytest.mark.parametrize("status", [400, 413, 422])
def test_rejected_texts_are_502(client, status):
    route = respx.post(EMBED_URL).respond(status, json={"error": "chest pain is too large"})
    response = post(client)
    assert response.status_code == 502
    assert response.json()["code"] == "embedding_rejected"
    assert "chest pain" not in response.text
    assert route.call_count == 1


@respx.mock
def test_configured_url_key_and_model_are_used():
    settings = Settings(
        api_key=API_KEY,
        embedding_url="http://embed.test:9/",
        embedding_api_key="secret",
        embedding_timeout_seconds=7,
    )
    route = respx.post("http://embed.test:9/v1/embeddings").respond(
        json=vectors((0, [1.0]), (1, [2.0]))
    )
    response = post(TestClient(create_app(settings)), payload(model="other:latest"))
    assert response.json()["model"] == "other:latest"
    assert route.calls[0].request.headers["Authorization"] == "Bearer secret"
    assert route.calls[0].request.extensions["timeout"]["read"] == 7


def test_request_timeout_is_503_without_hanging():
    async def slow(request):
        await asyncio.sleep(5)
        return httpx.Response(200, json=vectors((0, [1.0]), (1, [1.0])))

    with respx.mock:
        respx.post(EMBED_URL).mock(side_effect=slow)
        app = create_app(Settings(api_key=API_KEY, request_timeout_seconds=0.2))
        assert post(TestClient(app)).status_code == 503


@pytest.mark.parametrize("headers", [{}, {"X-Api-Key": "wrong"}])
def test_auth_comes_before_validation(client, headers):
    assert post(client, {"garbage": True}, headers).status_code == 401


@pytest.mark.parametrize(
    "body",
    [
        payload(patientName="x"),
        {"texts": ["a"]},
        {"model": "bge-m3"},
        payload(model=1),
    ],
)
def test_unknown_or_missing_fields_are_422(client, body):
    assert post(client, body).status_code == 422


@respx.mock
@pytest.mark.parametrize("model", ["", "  ", "\n\t", None])
def test_blank_or_null_model_is_422(client, model):
    route = respx.post(EMBED_URL).respond(json=vectors((0, [1.0]), (1, [1.0])))
    assert post(client, payload(model=model)).status_code == 422
    assert not route.called
