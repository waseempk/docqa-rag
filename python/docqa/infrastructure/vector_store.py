import math
from pathlib import Path

DATA = Path(__file__).resolve().parents[3] / "src" / "DocQa.Api" / "Data"


def _cosine(a, b) -> float:
    dot = sum(x * y for x, y in zip(a, b))
    return dot / (math.sqrt(sum(x * x for x in a)) * math.sqrt(sum(y * y for y in b)))


class InMemoryRetriever:
    def __init__(self, embedder, size=600, overlap=100, top_k=4):
        self._embedder, self._top_k = embedder, top_k
        chunks = [
            (file.name, text[start:start + size])
            for file in sorted(DATA.glob("*.txt"))
            for text in [file.read_text(encoding="utf-8-sig")]
            for start in range(0, len(text), size - overlap)
        ]
        vectors = embedder.embed_documents([text for _, text in chunks])
        self._items = list(zip(chunks, vectors))

    def search(self, query: str):
        q = self._embedder.embed_query(query)
        ranked = sorted(self._items, key=lambda item: _cosine(q, item[1]), reverse=True)
        return [chunk for chunk, _ in ranked[: self._top_k]]