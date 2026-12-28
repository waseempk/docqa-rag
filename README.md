# DocQa: chat with your documents, with permissions, citations and evals

A .NET 10 and React application. People create chats, upload documents, add members and ask questions.
Answers come only from that chat's documents and cite them. A separate API offers single-question answers and a
support agent with tool guardrails.

## Features
- **Chats**: upload PDF, DOCX, TXT or MD (PDF citations show the page number); files are embedded in the background.
- **Permissions**: admins manage users; some users can create chats; others can only ask.
- **Answers**: streamed, cited, "I don't know" when the documents don't cover the question, private history.
- **Agent API**: document search, order status and ticket drafts that a person approves.
- **MCP server**: a read-only order lookup for MCP clients.

## Run it with Docker
You need Docker Desktop and an OpenAI API key.

```powershell
Copy-Item .env.example .env
```

Fill in `.env`, then:

```powershell
docker compose up -d --build
```

Open http://localhost:8080 and sign in with `ADMIN_EMAIL` and `ADMIN_PASSWORD`.

## Roles
| Action | Admin | Can create chats | Chat only |
| --- | --- | --- | --- |
| Create users and set permissions | Yes | No | No |
| Create a chat | Yes | Yes | No |
| Upload, delete, add members | Own chats | Own chats | No |
| Ask questions | Chats they belong to | Chats they belong to | Chats they belong to |

An admin can't read a chat they aren't a member of.

## Architecture

```mermaid
flowchart LR
    B[React app] -->|cookie| A[ASP.NET Core API]
    P[Programs] -->|API key| A
    A --> DB[(PostgreSQL + pgvector)]
    W[Background worker] --> DB
    W --> E[Embedding model]
    A --> E
    A --> L[Chat model]
```

1. An upload is saved and marked pending. The worker extracts text, chunks it, embeds it and marks it ready.
2. A question is embedded and compared only with the chunks of that chat, filtered in SQL.
3. If nothing is close enough, the answer is "I don't know" and the chat model isn't called.
4. Otherwise the best chunks go into a grounded prompt, and the answer streams back with its sources.

```
src/
  DocQa.Domain/          Entities (currently empty)
  DocQa.Application/     RAG, chat answering, permission rules, agent, interfaces
  DocQa.Infrastructure/  OpenAI, EF Core and pgvector, file text extraction, background worker
  DocQa.Api/             Controllers, sign-in, settings, Data/ (sample documents)
  DocQa.Mcp/             MCP server
web/                     React and TypeScript front end
tests/
  DocQa.Tests/              Fast unit tests with fakes
  DocQa.IntegrationTests/   Permission tests on a real Postgres in a container
evals/DocQa.Evals/       Calls the running API and the real model
```

## Develop
Needs the .NET 10 SDK, Node.js 24 and Docker. Set the secrets:

```powershell
dotnet user-secrets set "OpenAI:ApiKey" "your key" --project src/DocQa.Api
```

Set these the same way: `Api:Key`, `Api:SupportKey`, `Admin:Email`, `Admin:Password` (12 characters or more), and
`ConnectionStrings:Postgres` (`Host=localhost;Port=5433;Database=docqa;Username=docqa;Password=<POSTGRES_PASSWORD>`).

```powershell
docker compose up -d db
```
```powershell
dotnet run --project src/DocQa.Api --launch-profile http
```
```powershell
npm --prefix web install
```
```powershell
npm --prefix web run dev
```

Open http://localhost:5173.

## Tests and evals

```powershell
dotnet test
```

The integration tests need Docker. They fake the model, so they cost nothing.

The evals call the real model. Raise `RateLimit:AskPerMinute` to 100, restart the API, then:

```powershell
$env:DOCQA_API_KEY = "your Api:Key"
```
```powershell
dotnet run --project evals/DocQa.Evals -- http://localhost:5046
```

| Measure | Latest |
| --- | --- |
| Eval cases passed | 27/27 (12 answerable, 3 unanswerable, 5 attack, 7 agent) |
| Average latency | About 1.6 s |
| Cost per run | About $0.002 |
| Models | `gpt-4o-mini`, `text-embedding-3-small` |

## API for programs
Send the key in `X-Api-Key`. These endpoints use the sample documents in `Data/`, not uploaded chats.

| Endpoint | What it does |
| --- | --- |
| `GET /ask?q=...` | Answers from the sample documents. |
| `GET /agent?q=...` | Runs the support agent and returns the answer and tool trace. |
| `GET /tickets/drafts`, `POST /tickets/drafts/{id}/approve` | Support key only. |
| `GET /debug/chunks`, `GET /debug/search?q=...`, `POST /stream` | Development helpers. |
| `GET /health` | No key needed. |

## Security
- Cookies are HttpOnly and SameSite Strict, and changes need a custom header.
- Passwords are hashed by ASP.NET Core Identity, with lockout and rate limits.
- Every chat search is filtered by chat, and membership is checked on each request.
- Retrieved text is treated as data. Answers are formatted from Markdown with raw HTML, links and images removed, so they can't contact other sites.
- Uploads are limited by type, size and text length.
- `Data/zz-poisoned-*.txt` are deliberate attack files for the evals.
- No prompt fully prevents injection, so permissions and human approval limit the damage.

## Limitations
- Ports are bound to your own machine over HTTP. A real deployment needs HTTPS and a secret store.
- Database tables are updated at startup, which suits a single instance only.
- No password reset by email, single sign-on or reading of scanned images.
- Tickets and drafts are kept in memory and reset on restart.
- No vector index; search compares every chunk in a chat.

## Next
- CI and deployment, OpenTelemetry tracing, an HNSW index, and rewriting follow-up questions before search.
