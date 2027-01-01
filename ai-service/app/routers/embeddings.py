import asyncio
from typing import Annotated

from fastapi import APIRouter, Depends, Request

from app.errors import ApiError
from app.generation import SettingsDep
from app.providers.base import Embedder, EmbeddingRejectedError, ProviderUnavailableError
from app.schemas import EmbeddingsRequest, EmbeddingsResponse

router = APIRouter(prefix="/v1")


def get_embedder(request: Request) -> Embedder:
    return request.app.state.embedder


EmbedderDep = Annotated[Embedder, Depends(get_embedder)]


@router.post("/embeddings")
async def embeddings(
    body: EmbeddingsRequest, embedder: EmbedderDep, settings: SettingsDep
) -> EmbeddingsResponse:
    try:
        async with asyncio.timeout(settings.request_timeout_seconds):
            vectors = await embedder.embed(body.model, body.texts)
    except EmbeddingRejectedError:
        raise ApiError(502, "embedding_rejected", "the model server rejected the texts") from None
    except ProviderUnavailableError as error:
        raise ApiError(503, "provider_unavailable", str(error)) from error
    except TimeoutError:
        raise ApiError(503, "provider_unavailable", "provider timed out") from None
    return EmbeddingsResponse(model=body.model, vectors=vectors)
