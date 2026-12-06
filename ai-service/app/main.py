from collections.abc import Sequence

from fastapi import APIRouter, Depends, FastAPI

from app.config import Settings, get_settings
from app.security import require_api_key


def create_app(
    settings: Settings | None = None,
    extra_v1_routers: Sequence[APIRouter] = (),
) -> FastAPI:
    app = FastAPI(title="Hospital AI Service")
    app.state.settings = settings or get_settings()

    @app.get("/health")
    def health() -> dict[str, str]:
        return {"status": "ok"}

    for router in extra_v1_routers:
        app.include_router(router, dependencies=[Depends(require_api_key)])

    return app


def build_app() -> FastAPI:
    return create_app()


def __getattr__(name: str):
    if name == "app":
        return build_app()
    raise AttributeError(name)
