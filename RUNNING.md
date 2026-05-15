# AI Mediator — Running the System

Two ways to run the system: **Docker Compose** (recommended, one command) or **manually** (three terminals, useful for development).

---

## Option A — Docker Compose (recommended)

### Prerequisites
- [Docker](https://www.docker.com/get-started) with Compose v2 (`docker compose version`)

### 1. Create your AI service config

```bash
cp mediator-ai/.env.example mediator-ai/.env
```

Edit `mediator-ai/.env` and set your API key:
```env
LLM_API_KEY=your-deepseek-api-key-here
LLM_BASE_URL=https://api.deepseek.com
LLM_MODEL=deepseek-v4-pro
LLM_TEMPERATURE=0
```

### 2. Start everything

```bash
docker compose up --build
```

That's it. Docker Compose will:
- Start PostgreSQL and wait until it's healthy
- Build and start `mediator-api` — runs DB migrations automatically on first boot
- Build and start `mediator-ai`
- Build and start `mediator-web` (nginx on port 3000)

### 3. Open the app

**http://localhost:3000**

### Useful commands

```bash
# Run in background
docker compose up --build -d

# View logs
docker compose logs -f

# View logs for one service
docker compose logs -f mediator-api

# Stop everything
docker compose down

# Stop and delete database volume (full reset)
docker compose down -v
```

### Port map

| Service | URL |
|---|---|
| Frontend | http://localhost:3000 |
| API | http://localhost:5000 |
| AI service | http://localhost:8000 |
| PostgreSQL | localhost:5432 |

---

## Option B — Manual (3 terminals)

### Prerequisites

| Tool | Version | Install |
|---|---|---|
| .NET SDK | 8.x | [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/8.0) |
| dotnet-ef | latest | `dotnet tool install -g dotnet-ef` |
| Docker | any | [docker.com](https://www.docker.com/get-started) |
| Python | 3.11+ | [python.org](https://www.python.org/downloads/) |
| Node.js | 18+ | [nodejs.org](https://nodejs.org/) |

---

## Step 1 — Start PostgreSQL

```bash
docker run -d \
  --name mediator-postgres \
  -e POSTGRES_PASSWORD=postgres \
  -p 5432:5432 \
  postgres:16
```

Verify it's running:
```bash
docker ps | grep mediator-postgres
```

---

## Step 2 — Configure mediator-api

```bash
cd mediator-api/src/Mediator.Api
cp appsettings.Development.json.example appsettings.Development.json
```

`appsettings.Development.json` defaults (no changes needed for local dev):
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=mediator_dev;Username=postgres;Password=postgres"
  },
  "Encryption": {
    "Key": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAM="
  },
  "AiService": {
    "BaseUrl": "http://localhost:8000"
  }
}
```

> **Note:** The default encryption key is for development only. Generate a real 32-byte key for production:
> ```bash
> node -e "console.log(require('crypto').randomBytes(32).toString('base64'))"
> ```

Run database migrations:
```bash
cd mediator-api
dotnet ef database update --project src/Mediator.Api
```

Expected output ends with: `Done.`

---

## Step 3 — Start mediator-api

```bash
cd mediator-api
dotnet run --project src/Mediator.Api
```

The API starts on **http://localhost:5000**.

Verify it's healthy:
```bash
curl http://localhost:5000/api/sessions -X POST
# Should return: {"sessionId":"...","tokenA":"...","tokenB":"..."}
```

---

## Step 4 — Configure mediator-ai

```bash
cd mediator-ai
cp .env.example .env
```

Edit `.env` and set your API key:
```env
LLM_API_KEY=your-deepseek-api-key-here
LLM_BASE_URL=https://api.deepseek.com
LLM_MODEL=deepseek-v4-pro
LLM_TEMPERATURE=0
```

**Other providers** — change these three lines:

| Provider | `LLM_BASE_URL` | `LLM_MODEL` |
|---|---|---|
| DeepSeek | `https://api.deepseek.com` | `deepseek-v4-pro` |
| Anthropic | `https://api.anthropic.com/v1` | `claude-sonnet-4-6` |
| OpenAI | `https://api.openai.com/v1` | `gpt-4o` |

Install Python dependencies (first time only):
```bash
cd mediator-ai
python3 -m venv .venv
.venv/bin/pip install -r requirements.txt
```

---

## Step 5 — Start mediator-ai

```bash
cd mediator-ai
set -a && source .env && set +a
.venv/bin/uvicorn src.api:app --port 8000 --reload
```

The AI service starts on **http://localhost:8000**.

Verify it's healthy:
```bash
curl http://localhost:8000/health
# Should return: {"status":"ok"}
```

---

## Step 6 — Start mediator-web

```bash
cd mediator-web
npm install        # first time only
npm run dev
```

The frontend starts on **http://localhost:5173**.

> By default it talks to `http://localhost:5000`. To use a different API URL:
> ```bash
> VITE_API_URL=http://localhost:5000 npm run dev
> ```

---

## All Three Running — Quick Reference

Open three terminals from the repo root:

```bash
# Terminal 1 — API
cd mediator-api && dotnet run --project src/Mediator.Api

# Terminal 2 — AI service
cd mediator-ai && set -a && source .env && set +a && .venv/bin/uvicorn src.api:app --port 8000 --reload

# Terminal 3 — Frontend
cd mediator-web && npm run dev
```

Open **http://localhost:5173** in your browser.

---

## End-to-End Test

1. Open **http://localhost:5173** → click **Создать сессию**
2. Two token links appear — copy each one
3. Open **Token A link** in Tab 1 → enter a name → complete the coaching conversation (5–8 exchanges) → click **Готово — жду партнёра**
4. Open **Token B link** in Tab 2 → enter a name → complete the coaching → click **Готово**
5. Both tabs show **"AI анализирует..."** while synthesis runs (~30–60 seconds)
6. Both tabs auto-navigate to the Reports page
7. Verify: personal report in Tab 1 ≠ personal report in Tab 2
8. Verify: shared document is identical in both tabs

---

## Running Tests

```bash
# mediator-api (.NET)
cd mediator-api && dotnet test

# mediator-ai (Python)
cd mediator-ai && LLM_API_KEY=test .venv/bin/pytest -v

# mediator-web (React)
cd mediator-web && npx vitest run
```

---

## Troubleshooting

**PostgreSQL connection refused**
```bash
docker start mediator-postgres
```

**`dotnet-ef` not found**
```bash
dotnet tool install -g dotnet-ef
export PATH="$PATH:$HOME/.dotnet/tools"   # add to ~/.bashrc to persist
```

**mediator-ai: `LLM_API_KEY` not set**
```bash
# Make sure you've sourced .env before starting uvicorn:
set -a && source mediator-ai/.env && set +a
```

**mediator-ai: model not found / 404 from DeepSeek**
Check your `LLM_MODEL` value in `.env`. Valid DeepSeek models: `deepseek-chat`, `deepseek-reasoner`, `deepseek-v4-pro`.

**CORS errors in browser**
The .NET API allows all origins in development. If you see CORS errors, verify `mediator-api` is running on port 5000 and `VITE_API_URL` points to it.
