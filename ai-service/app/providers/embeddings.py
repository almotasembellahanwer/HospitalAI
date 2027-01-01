from typing import Annotated

import httpx
from pydantic import BaseModel, Field, StrictInt, ValidationError

from app.providers.base import EmbeddingRejectedError, ProviderUnavailableError

REJECTED_TEXT_STATUSES = {400, 413, 422}

Number = Annotated[float, Field(strict=True, allow_inf_nan=False)]


class _Embedding(BaseModel):
    index: StrictInt
    embedding: list[Number]


class _EmbeddingList(BaseModel):
    data: list[_Embedding]


class OpenAIEmbedder:
    def __init__(self, base_url: str, timeout_seconds: float, api_key: str = "") -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout_seconds = timeout_seconds
        self._headers = {"Authorization": f"Bearer {api_key}"} if api_key else {}

    async def embed(self, model: str, texts: list[str]) -> list[list[float]]:
        try:
            async with httpx.AsyncClient(
                timeout=self.timeout_seconds, headers=self._headers
            ) as client:
                response = await client.post(
                    f"{self.base_url}/v1/embeddings", json={"model": model, "input": texts}
                )
            if response.status_code in REJECTED_TEXT_STATUSES:
                raise EmbeddingRejectedError
            response.raise_for_status()
            items = _EmbeddingList.model_validate_json(response.content).data
        except httpx.HTTPError as error:
            raise ProviderUnavailableError(str(error) or type(error).__name__) from error
        except ValidationError:
            raise ProviderUnavailableError("unexpected embeddings") from None

        items.sort(key=lambda item: item.index)
        if [item.index for item in items] != list(range(len(texts))):
            raise ProviderUnavailableError("unexpected embeddings")
        return [item.embedding for item in items]
