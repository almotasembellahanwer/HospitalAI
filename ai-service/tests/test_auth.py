import pytest
from fastapi import APIRouter
from fastapi.testclient import TestClient

from app.main import create_app
from tests.conftest import API_KEY


@pytest.fixture
def probe_client(settings) -> TestClient:
    probe = APIRouter()

    @probe.get("/v1/ping")
    def ping():
        return {"ok": True}

    return TestClient(create_app(settings, extra_v1_routers=[probe]))


def test_health_needs_no_key(client: TestClient):
    assert client.get("/health").status_code == 200


def test_v1_route_with_correct_key_passes(probe_client: TestClient):
    response = probe_client.get("/v1/ping", headers={"X-Api-Key": API_KEY})
    assert response.status_code == 200


def test_v1_route_with_wrong_key_is_401(probe_client: TestClient):
    response = probe_client.get("/v1/ping", headers={"X-Api-Key": "wrong"})
    assert response.status_code == 401


def test_v1_route_with_missing_key_is_401(probe_client: TestClient):
    assert probe_client.get("/v1/ping").status_code == 401


def test_every_v1_route_is_401_without_key(probe_client: TestClient):
    operations = [
        (method, path)
        for path, item in probe_client.app.openapi()["paths"].items()
        if path.startswith("/v1/")
        for method in item
    ]
    assert operations
    for method, path in operations:
        assert probe_client.request(method, path).status_code == 401, path
