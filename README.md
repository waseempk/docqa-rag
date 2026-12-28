# DocQa: chat with your documents, with permissions, citations and evals

A .NET 10 and React application. People create chats, upload documents, add members and ask questions.
Answers come only from that chat's documents and cite them. A separate API offers single-question answers and a
support agent with tool guardrails.

## Features
- **Chats**: upload PDF, DOCX, TXT or MD (PDF citations show the page number); files are embedded in the background.
- **Figures**: pictures and charts in PDF and DOCX files are found, described by the model so they can be searched, and shown under the answers that cite them.
- **Conversations**: everyone can have several in each chat, private to them. A new one is named after its first question and can be renamed.
- **Permissions**: admins manage users; some users can create chats; others can only ask.
- **Answers**: streamed, cited, "I don't know" when the documents don't cover the question, private history.
- **Agent API**: document search, order status and ticket drafts that a person approves.
- **MCP server**: a read-only order lookup for MCP clients.

## Run it with Docker
You need Docker Desktop and an OpenAI API key.

```powershell
Copy-Item .env.example .env
```

Fill in every line of `.env`, then:

```powershell
docker compose up -d --build
```

Open http://localhost:8080 and sign in with `ADMIN_EMAIL` and `ADMIN_PASSWORD`.

| Container | What it does |
| --- | --- |
| `migrate` | Updates the database, creates the limited account, then stops. |
| `app` | Serves the web page and the API. |
| `worker` | Reads and embeds uploaded files. |
| `backup` | Saves a copy of the database every day and keeps 7 days. |
| `db` | PostgreSQL with pgvector. |

### On a real server
Point a domain at the server, set `SITE_ADDRESS=docqa.example.com` in `.env`, and open ports 80 and 443. Caddy gets the
certificate, and the app then accepts HTTPS only.

```powershell
docker compose -f docker-compose.yml -f docker-compose.https.yml up -d --build
```

### Backups
List them, then restore one into a new database called `restored` to check it:

```powershell
docker compose exec backup ls -l /backups
```
```powershell
docker compose exec backup bash -c "createdb restored && pg_restore -d restored /backups/<file>.dump"
```

Copy the files to another machine as well, because the volume is lost with the server.

## Roles
| Action | Admin | Can create chats | Chat only |
| --- | --- | --- | --- |
| Create users and set permissions | Yes | No | No |
| Create a chat | Yes | Yes | No |
| Upload, delete, add members | Own chats | Own chats | No |
| Ask questions | Chats they belong to | Chats they belong to | Chats they belong to |

An admin can't read a chat they aren't a member of. If an owner is disabled, an admin can hand the chat to one of its
members. Everyone picks their own password the first time they sign in after an admin sets it.

## Architecture

```mermaid
flowchart LR
    B[React app] -->|cookie| A[ASP.NET Core API]
    P[Programs] -->|API key| A
    A --> DB[(PostgreSQL + pgvector)]
    W[Worker process] -->|takes pending files| DB
    W -->|one short-lived process per file| X[Text extractor]
    W --> E[Embedding model]
    A --> E
    A --> L[Chat model]
```

1. The API saves an upload and marks it pending. The worker, a separate process, takes it from the database, extracts
   the text and figures, chunks and embeds the text and marks it ready. Several workers can run at once.
   Each figure is one extra call to the chat model, at most `Figures:MaxPerDocument` (20) per file. Charts made in
   Word are drawn from their own numbers and need no call.
2. A question is embedded and compared only with the chunks of that chat, filtered in SQL.
3. If nothing is close enough, the answer is "I don't know" and the chat model isn't called.
4. Otherwise the best chunks go into a grounded prompt, and the answer streams back with its sources.

```
src/
  DocQa.Domain/          Entities (currently empty)
  DocQa.Application/     RAG, chat answering, permission rules, agent, interfaces
  DocQa.Infrastructure/  OpenAI, EF Core and pgvector, file text extraction
  DocQa.Api/             Controllers, sign-in, limits, settings
  DocQa.Worker/          Embeds files, updates the database, Data/ (sample documents)
  DocQa.Mcp/             MCP server
web/                     React and TypeScript front end
tests/
  DocQa.Tests/              Fast unit tests with fakes
  DocQa.IntegrationTests/   Permissions, limits and the worker on a real Postgres in a container
evals/DocQa.Evals/       Calls the running API and the real model
```

## Develop
Needs the .NET 10 SDK, Node.js 24 and Docker. Set the secrets:

```powershell
dotnet user-secrets set "OpenAI:ApiKey" "your key" --project src/DocQa.Api
```

Set these the same way: `Api:Key`, `Api:SupportKey` (16 characters or more each), `Admin:Email`, `Admin:Password` (12 characters or more), and
`ConnectionStrings:Postgres` (`Host=localhost;Port=5433;Database=docqa;Username=docqa;Password=<POSTGRES_PASSWORD>`).

```powershell
docker compose up -d db
```
```powershell
dotnet run --project src/DocQa.Worker -- migrate
```

Then, each in its own terminal:

```powershell
dotnet run --project src/DocQa.Api --launch-profile http
```
```powershell
dotnet run --project src/DocQa.Worker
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

The evals call the real model. Raise `RateLimit:AskPerMinute` to 100, restart the API with the worker running, then:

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
Send the key in `X-Api-Key`. These endpoints use the sample documents, not uploaded chats.

| Endpoint | What it does |
| --- | --- |
| `GET /ask?q=...` | Answers from the sample documents. |
| `GET /agent?q=...` | Runs the support agent and returns the answer and tool trace. |
| `GET /tickets/drafts`, `POST /tickets/drafts/{id}/approve` | Support key only. |
| `POST /stream` | Streams a plain chat answer. |
| `GET /debug/chunks`, `GET /debug/search?q=...` | Only in Development. |
| `GET /health` | No key needed. |

## Security
- **Sign-in:** cookies are HttpOnly and SameSite Strict, and changes need a custom header. Five wrong passwords block that
  email from that address for five minutes, without locking the owner out elsewhere.
- **Isolation:** every chat search is filtered by chat, and membership is checked on each request.
- **Uploads:** each file is read in its own process with a time limit, a memory limit and no secrets.
- **Database:** the app and the worker use an account that can only read and write rows. It can't change the audit log.
- **Limits:** chats, storage, uploads and questions per person. See `Limits` in `appsettings.json`.
- **Browser:** a content security policy allows only this site's own scripts. Answers are formatted from Markdown with raw
  HTML, links and images removed.
- **Prompt injection:** retrieved text is treated as data and can't close its own tag. No prompt fully prevents injection,
  so permissions and human approval limit the damage.
- **Admin changes** are recorded and shown on the Users page.

`evals/DocQa.Evals/Attacks/` holds deliberate attack files for the evals. Release builds leave them out.

## Limitations
- One web instance: the sign-in and API rate limits are kept in its memory.
- No password reset by email, single sign-on, virus scanning or reading of scanned images.
- Backups stay on the same server until you copy them.
- No vector index; search compares every chunk in a chat.

## Next
- Deployment, OpenTelemetry tracing, an HNSW index, and rewriting follow-up questions before search.
