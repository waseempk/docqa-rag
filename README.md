# DocQa

Chat with your documents and get answers that cite their sources. Built with .NET 10, React and PostgreSQL (pgvector).

- **Chats:** ask questions about PDF, DOCX, TXT and MD files. Answers are streamed, cite the file and page, and show the
  charts and pictures they refer to.
- **Repository:** documents are stored once and can be used in any chat.
- **Permissions:** answers use only that chat's documents, and only its members can open it.
- **Guardrails:** requests to summarise, list or copy out whole documents are refused.
- **Settings:** OpenAI, Anthropic or a local OpenAI-compatible server, changed without a restart.
- **Dashboard:** tokens and approximate cost per chat, for any period up to a year.
- **For programs:** a question API, a support agent with human approval, and a read-only MCP server.

## Run it
You need [Git](https://git-scm.com), [Docker Desktop](https://www.docker.com/products/docker-desktop/) (running) and an
OpenAI API key or a local model server.

1. Get the code:

   ```powershell
   git clone https://github.com/waseempk/docqa-rag.git
   ```
   ```powershell
   cd docqa-rag
   ```

2. Create your settings file:

   ```powershell
   Copy-Item .env.example .env
   ```

3. Open `.env` and fill it in:

   | Setting | Value |
   | --- | --- |
   | `POSTGRES_PASSWORD`, `POSTGRES_APP_PASSWORD` | Two different random values |
   | `API_KEY`, `API_SUPPORT_KEY` | Two different random values, 16 characters or more |
   | `ADMIN_EMAIL`, `ADMIN_PASSWORD` | Your first sign-in. The password needs 12 characters or more |
   | `OPENAI_API_KEY` | Your key, or empty to set up a provider in step 6 |

   This makes one random value. Run it once for each:

   ```powershell
   [guid]::NewGuid().ToString("N")
   ```

4. Build and start everything. The first time takes a few minutes:

   ```powershell
   docker compose up -d --build
   ```

5. Open http://localhost:8080 and sign in with `ADMIN_EMAIL` and `ADMIN_PASSWORD`. They are only used to create the first
   admin, so change the password later in the account menu, not in `.env`.

6. If you left `OPENAI_API_KEY` empty, open **Settings**, add a provider and choose the models.

7. Open **Chats**, create a chat, upload a document, wait until it is ready and ask a question.

| To | Run |
| --- | --- |
| See whether it runs (`migrate` stops when it is done) | `docker compose ps -a` |
| Read the logs | `docker compose logs -f app worker` |
| Update after getting new code | `docker compose up -d --build` |
| Stop, and keep the data | `docker compose down` |

`docker compose down -v` also deletes every user, chat, document and backup.

### On a server
Point a domain at the server, open ports 80 and 443, and add `SITE_ADDRESS=docqa.example.com` to `.env`. The certificate is
fetched automatically.

```powershell
docker compose -f docker-compose.yml -f docker-compose.https.yml up -d --build
```

### Backups
The database is saved every day and kept for 7 days. Copy the files to another machine too.

```powershell
docker compose exec backup ls -l /backups
```

Restore one into a new database called `restored` to check it:

```powershell
docker compose exec backup bash -c "createdb restored && pg_restore -d restored /backups/<file>.dump"
```

API keys entered in Settings can't be read from a backup alone. On another server, enter them again.

## AI providers
| Provider | Answers | Search | Needs |
| --- | --- | --- | --- |
| OpenAI | Yes | Yes | API key |
| Anthropic | Yes | No | API key |
| Local server, such as Ollama or LM Studio | Yes | Yes, up to 1536 numbers per vector | Address |

- From Docker, a server on the same computer is `http://host.docker.internal:<port>/v1`. Ollama uses port 11434.
- Changing the search model prepares all documents again. A document can't be searched until that is done.
- Costs use the prices in Settings. The list prices are from December 2026, so check them with the provider.
- The guardrails were tested with `gpt-4o-mini`. Test them again if you choose another model.

## Who can do what
| | Admin | Can create chats | Chat only |
| --- | --- | --- | --- |
| Ask questions in chats they belong to | Yes | Yes | Yes |
| Create chats, use the repository | Yes | Yes | No |
| Add people who can only ask | Yes | Yes | No |
| Delete from the repository | Any document | Own uploads | No |
| Users, Settings and Dashboard | Yes | No | No |

Everyone who can create chats sees all documents in the repository and all users' names and emails. Nobody, not even an
admin, can open a chat they don't belong to, but admins see all chat names on the dashboard.

## How it works
```mermaid
flowchart LR
    B[React app] --> A[API]
    P[Programs] -->|API key| A
    A --> DB[(PostgreSQL + pgvector)]
    W[Worker] -->|takes new files| DB
    W --> M[AI models]
    A --> M
```

1. The worker takes each upload, extracts text and figures in a separate process, and stores the text with its vectors.
2. A question is checked by the guardrail, then compared only with the documents of that chat.
3. If nothing is close enough, the answer is "I don't know". Otherwise the best passages go to the model.

| Folder | Contents |
| --- | --- |
| `src/DocQa.Api` | Web API, sign-in, limits |
| `src/DocQa.Application` | RAG, guardrails, agent |
| `src/DocQa.Infrastructure` | AI providers, database |
| `src/DocQa.Worker` | File processing, database updates, sample documents |
| `src/DocQa.Mcp` | MCP server |
| `web` | React front end |
| `tests`, `evals` | Tests with a fake model, evals with the real one |

## Develop
You also need the .NET 10 SDK and Node.js 24. Do steps 1 to 3 above first, then:

1. Store the secrets, one command for each row:

   ```powershell
   dotnet user-secrets set "<name>" "<value>" --project src/DocQa.Api
   ```

   | Name | Value |
   | --- | --- |
   | `ConnectionStrings:Postgres` | `Host=localhost;Port=5433;Database=docqa;Username=docqa;Password=<POSTGRES_PASSWORD>` |
   | `OpenAI:ApiKey` | Your key, optional |
   | `Api:Key`, `Api:SupportKey` | As in `.env` |
   | `Admin:Email`, `Admin:Password` | As in `.env` |

2. Start the database and create the tables:

   ```powershell
   docker compose up -d db
   ```
   ```powershell
   dotnet run --project src/DocQa.Worker -- migrate
   ```

3. Install the web packages:

   ```powershell
   npm --prefix web install
   ```

4. Start these three, each in its own terminal, and open http://localhost:5173:

   ```powershell
   dotnet run --project src/DocQa.Api --launch-profile http
   ```
   ```powershell
   dotnet run --project src/DocQa.Worker
   ```
   ```powershell
   npm --prefix web run dev
   ```

### Tests
Docker must be running. The model is faked, so this costs nothing:

```powershell
dotnet test
```

The evals call the real model and cost about $0.002. Set `RateLimit:AskPerMinute` to 100 in
`src/DocQa.Api/appsettings.json`, start the API and the worker as above, then:

```powershell
$env:DOCQA_API_KEY = "<Api:Key>"
```
```powershell
dotnet run --project evals/DocQa.Evals -- http://localhost:5046
```

Latest result: 27 of 27 passed with `gpt-4o-mini`, 1.6 seconds per answer on average.

## API for programs
Send the key in `X-Api-Key`. These use the sample documents, not the chats.

| Endpoint | What it does |
| --- | --- |
| `GET /ask?q=...` | Answers a question |
| `GET /agent?q=...` | Runs the support agent |
| `POST /stream` | Streams a plain chat answer |
| `GET /tickets/drafts`, `POST /tickets/drafts/{id}/approve` | Reviews the agent's tickets, support key only |
| `GET /health` | Says whether the app runs, no key needed |

## Security
- Membership is checked on every request, and every search is limited to the chat's documents in the database query.
- Files are read in a separate process with time and memory limits and no secrets.
- API keys are encrypted and never sent to the browser. Admin changes are logged.
- The app's database account can't change tables or the log.
- Sign-in attempts, questions, uploads and storage are limited. See `Limits` in `appsettings.json`.
- No prompt fully stops prompt injection or a cleverly worded request, so permissions don't depend on the model.

## Limitations
- One web instance, because rate limits are kept in memory.
- No password reset by email, single sign-on, virus scanning or reading of scanned pages.
- Search compares every passage in a chat, without a vector index.
