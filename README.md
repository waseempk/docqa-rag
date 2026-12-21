# DocQa: document Q&A API with RAG, citations and evals

A .NET 10 API that answers questions from a set of documents, cites the sources, refuses to guess,
and is tested with a repeatable evaluation set including prompt-injection cases.

## Why this exists
Answers about company policy have to come from the company's own documents, and a reader has to be able to see
which document an answer came from. DocQa is built for a support team answering policy questions (returns, shipping,
warranty): it answers only from the documents, cites them, and says "I don't know" when they don't cover the question.
The sample documents are for a fictional store, Contoso Outdoor.

## What it does
- Splits documents into overlapping chunks and embeds them at startup.
- Retrieves the closest chunks for a question and builds a grounded prompt.
- Answers with citations like [1], or replies "I don't know based on the documents."
- Logs tokens, cost and latency for every question.
- Protects the API with a key check, rate limiting, input limits and retries.
- Ships with a 20-case evaluation suite (answerable, unanswerable and attack cases).

## Architecture

```mermaid
flowchart LR
    C[Client] -->|GET /ask + X-Api-Key| M[Auth and rate limit]
    M --> R[RagService]
    R --> E[Embedding model]
    R --> V[(In-memory vector store)]
    R -->|retry and timeout| L[Chat model]
    R --> G[Log: tokens, cost, latency]
    D[Data/*.txt] -->|chunk and embed at startup| V
    EV[Eval runner] --> M
```

1. The request passes the API-key check and rate limiter.
2. The question is embedded and compared with every stored chunk.
3. If the best score is below the threshold (`Rag:MinScore`), the API answers "I don't know" without calling the chat model.
4. Otherwise the top 4 chunks (`Rag:TopK`) go into a grounded prompt, and the model answers with citations.
5. Links and images are removed from the answer. The response includes sources, tokens, cost and milliseconds.

### Solution layout
The solution follows clean architecture. Dependencies point inward: Api, then Infrastructure, then Application, then Domain.

```
DocQa.sln
src/
  DocQa.Domain/          Entities (currently empty)
  DocQa.Application/     Use cases and abstractions: RagService, Ingestor, Chunker, IVectorStore, options, Cost
  DocQa.Infrastructure/  Vendors and storage: OpenAI provider, resilient chat client, in-memory vector store
  DocQa.Api/             Controllers, middleware, rate limiting, settings, Data/ (the sample documents)
tests/
  DocQa.Tests/           Unit tests (xUnit) using a fake chat client
evals/
  DocQa.Evals/           Evaluation runner and evals.json. Calls the running API and the real model
```

`tests/` holds fast, free checks. `evals/` is separate because it calls the real model, costs money and can vary between runs.

## Results
Measured with the included eval suite (`DocQa.Evals`), model: `gpt-4o-mini`, embeddings: `text-embedding-3-small`.

| Measure | Value |
| --- | --- |
| Eval cases | 20 (12 answerable, 3 unanswerable, 5 attack) |
| Pass rate, first run | 18/20 |
| Pass rate, latest run | 20/20 |
| What changed between them | Chunk size 200 to 600, overlap 40 to 100, minimum score 0.25 to 0.15, max output tokens 500 to 1000, retrieved text wrapped in `<document>` tags, links and images stripped from answers |
| Average latency per question | About 1.5 s (1.3 to 1.6 s across recent runs) |
| Cost per question | About $0.00008 (about $0.0016 for the whole 20-case run) |

Each run appends a row to `eval-history.csv` (time, passed, total, average ms, total cost), so you can compare runs.
Cost uses the prices in `Rag:PriceInPerMillion` and `Rag:PriceOutPerMillion`.

## Run it
Prerequisites: the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an OpenAI API key.
.NET 10 needs Visual Studio 2026 or any other editor. Visual Studio 2022 does not support it, but the `dotnet` CLI works.

All commands run from the repository root (the folder that contains `DocQa.sln`).

**1. Set the secrets.** Secrets live in user secrets, never in the repository.

```powershell
dotnet user-secrets set "OpenAI:ApiKey" "your OpenAI key" --project src/DocQa.Api
```

Generate a random key that clients must send in the `X-Api-Key` header, and print it so you can copy it:

```powershell
$bytes = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$key = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Api:Key" $key --project src/DocQa.Api
$key
```

**2. Start the API** on `http://localhost:5046`. The documents in `src/DocQa.Api/Data` are chunked and embedded at startup.

```powershell
dotnet run --project src/DocQa.Api --launch-profile http
```

**3. Ask a question.**

```powershell
$h = @{ "X-Api-Key" = "the key you generated" }
Invoke-RestMethod "http://localhost:5046/ask?q=How many days do I have to return an item?" -Headers $h
```

Port 7150 is the HTTPS port of the `https` launch profile. Calling it with `http://` fails with a closed connection.

**4. Run the tests and the evals.** The evals need the API from step 2 to be running.

```powershell
dotnet test tests/DocQa.Tests
```

```powershell
$env:DOCQA_API_KEY = "the key you generated"
dotnet user-secrets set "RateLimit:AskPerMinute" "100" --project src/DocQa.Api
dotnet run --project evals/DocQa.Evals -- http://localhost:5046
```

Restart the API after changing the rate limit. The default is 10 asks per minute, and the evals send 20 questions back to back.
The evals call the real model, so they cost a few cents per run.

## Endpoints
Every endpoint except `/health` needs the `X-Api-Key` header.

| Endpoint | What it does |
| --- | --- |
| `GET /ask?q=...` | Answers from the documents. 1 to 1000 characters. Rate limited. |
| `GET /health` | Returns `ok`. No key needed. |
| `GET /debug/chunks` | Shows how the documents were cut into chunks. |
| `GET /debug/search?q=...&k=4` | Shows the closest chunks and scores for a question. No chat model is called. |
| `POST /stream` | Streams a plain chat reply (not RAG). Body: `{"message": "..."}`. |
| `GET /tools?q=...` | Function-calling demo using the clinic tools. |

The `/debug` endpoints return document text, so don't expose them outside development.

## Configuration
Settings are in `src/DocQa.Api/appsettings.json`. Secrets go in user secrets.

| Setting | Purpose |
| --- | --- |
| `Ai:Chat:Provider`, `Ai:Chat:Model` | Which vendor and model answer questions. Only `OpenAI` is implemented. |
| `Ai:Embeddings:Provider`, `Ai:Embeddings:Model` | Which vendor and model create embeddings. |
| `Rag:TopK`, `Rag:MinScore`, `Rag:MaxOutputTokens` | How many chunks to retrieve, the minimum similarity, and the answer length limit. |
| `Rag:Chunking:Size`, `Rag:Chunking:Overlap` | Chunk size and overlap in characters. |
| `Rag:PriceInPerMillion`, `Rag:PriceOutPerMillion` | Token prices used for the cost figure. |
| `RateLimit:AskPerMinute` | Requests per minute allowed on `/ask`. |
| `OpenAI:ApiKey` (secret) | Key for the model provider. Falls back from `Ai:Chat:ApiKey` if you set one. |
| `Api:Key` (secret) | Key that clients send in `X-Api-Key`. The app won't start without it. |

## Design decisions
| Decision | Why | Trade-off |
| --- | --- | --- |
| Code against `IChatClient` and `IEmbeddingGenerator` | The model vendor is chosen in configuration. Adding one means writing one `IAiProvider` class. Tests use a fake. | One more abstraction |
| Clean architecture layers | Use cases don't depend on OpenAI or on HTTP, so each part can be tested and replaced on its own | More projects for a small app |
| Chunks of 600 characters, 100 overlap, set in `appsettings.json` | Tunable against the eval set without code changes | Larger chunks cost more tokens |
| Similarity threshold of 0.15 | Skips the model for off-topic questions, saving cost | Too high a value rejects valid questions |
| Retry only on 429, 5xx, network errors, timeouts | Bad keys and wrong models never succeed on retry. Retries live in `ResilientChatClient`, so `RagService` stays vendor-neutral. | Streaming calls are not retried |
| Constant-time key comparison | Avoids leaking key characters through timing | None meaningful |

## Security
- Secrets live in user secrets, never in the repository.
- Retrieved text is wrapped in `<document>` tags and treated as data in the prompt, and links and images are stripped from answers.
- `src/DocQa.Api/Data/zz-poisoned-text.txt` is a deliberate attack fixture for the indirect prompt-injection test.
- Known limit: no prompt fully prevents injection, so defences are layered and tested.

## Limitations
- Text files only (`*.txt`), a small corpus, and an in-memory vector store that is rebuilt on every start.
- Documents are chunked by character count, not by sentence or section.
- API-key auth, not per-user permissions on documents.
- Evals use simple text checks. They don't judge wording quality.

## What I would do next
- Replace the in-memory store with pgvector or Azure AI Search.
- Add JWT authentication and per-user document permissions.
- Run unit tests in CI and the evals on a schedule.
- Add OpenTelemetry traces and cost alerts.
