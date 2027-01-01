from collections.abc import Sequence

from fastapi import APIRouter, Depends, FastAPI

from app.config import Settings, get_settings
from app.errors import install_error_handlers
from app.providers.embeddings import OpenAIEmbedder
from app.providers.registry import build_registry
from app.routers import answers, embeddings, notes, providers, summaries
from app.security import require_api_key


def create_app(
    settings: Settings | None = None,
    extra_v1_routers: Sequence[APIRouter] = (),
) -> FastAPI:
    app = FastAPI(title="Hospital AI Service")
    app.state.settings = settings or get_settings()
    app.state.providers = build_registry(app.state.settings)
    app.state.embedder = OpenAIEmbedder(
        app.state.settings.embedding_url,
        app.state.settings.embedding_timeout_seconds,
        app.state.settings.embedding_api_key,
    )
    install_error_handlers(app)

    @app.get("/health")
    def health() -> dict[str, str]:
        return {"status": "ok"}

    routers = (
        providers.router,
        notes.router,
        summaries.router,
        embeddings.router,
        answers.router,
    )
    for router in (*routers, *extra_v1_routers):
        app.include_router(router, dependencies=[Depends(require_api_key)])

    return app


def build_app() -> FastAPI:
    return create_app()


def __getattr__(name: str):
    if name == "app":
        return build_app()
    raise AttributeError(name)
