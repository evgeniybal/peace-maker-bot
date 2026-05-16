# Deployment Guide — Render + Vercel

## Architecture

```
Vercel (static CDN)        Render (Docker services)
┌─────────────────┐        ┌──────────────────────┐     ┌──────────────────────┐
│  mediator-web   │─HTTPS─▶│    mediator-api      │────▶│    mediator-ai       │
│  (Vite build)   │        │  (.NET 8 + SignalR)  │     │  (Python / FastAPI)  │
└─────────────────┘        └──────────┬───────────┘     │  [Private Service]   │
                                      │                  └──────────────────────┘
                           ┌──────────▼───────────┐
                           │   Render PostgreSQL   │
                           └──────────────────────┘
```

`mediator-ai` is a **Private Service** — reachable only from other services on your Render account, not from the public internet.

---

## Prerequisites

- Render account (paid plan) connected to your GitHub repo
- Vercel account connected to the same GitHub repo
- DeepSeek API key (or another OpenAI-compatible provider)

---

## Step 1 — Generate a secure encryption key

Run this locally and save the output — you'll need it in Step 3.

```bash
openssl rand -base64 32
```

---

## Step 2 — Create the PostgreSQL database

1. Render dashboard → **New → PostgreSQL**
2. Name: `mediator-db`
3. Choose a region close to your users
4. After creation, copy the **Internal Database URL** from the database dashboard
   - Format: `postgres://user:password@host/dbname`

---

## Step 3 — Deploy `mediator-ai` (Private Service)

1. Render dashboard → **New → Private Service**
2. Connect repo: `evgeniybal/peace-maker-bot`
3. **Root directory:** `mediator-ai`
4. **Runtime:** Docker
5. **Port:** `8000`

**Environment variables:**

| Key | Value |
|-----|-------|
| `LLM_API_KEY` | Your DeepSeek (or other provider) API key |
| `LLM_BASE_URL` | `https://api.deepseek.com` |
| `LLM_MODEL` | `deepseek-v4-pro` |
| `LLM_TEMPERATURE` | `0` |

6. Deploy. As a private service it has no public URL — mediator-api reaches it via internal DNS at `http://mediator-ai:8000`.

---

## Step 4 — Deploy `mediator-api` (Web Service)

1. Render dashboard → **New → Web Service**
2. Connect repo: `evgeniybal/peace-maker-bot`
3. **Root directory:** `mediator-api`
4. **Runtime:** Docker
5. **Port:** `5000`

**Environment variables:**

| Key | Value |
|-----|-------|
| `ConnectionStrings__DefaultConnection` | Internal Database URL from Step 2 |
| `AiService__BaseUrl` | `http://mediator-ai:8000` |
| `Encryption__Key` | Base64 key generated in Step 1 |
| `AllowedOrigins` | Your Vercel URL — fill in after Step 5 (e.g. `https://mediator-web.vercel.app`) |

6. Deploy. Note the public URL — `https://mediator-api-xxxx.onrender.com`

> **Note:** The app runs EF Core migrations automatically on startup (`db.Database.Migrate()`). No manual migration step is needed against a fresh database.

---

## Step 5 — Deploy `mediator-web` (Vercel)

1. Vercel dashboard → **Add New Project**
2. Import repo: `evgeniybal/peace-maker-bot`
3. **Framework:** Vite (auto-detected)
4. **Root directory:** `mediator-web`
5. **Build command:** `npm run build`
6. **Output directory:** `dist`

**Environment variable** (set before the first deploy):

| Key | Value |
|-----|-------|
| `VITE_API_URL` | `https://mediator-api-xxxx.onrender.com` (from Step 4) |

> `VITE_*` variables are baked into the JS bundle at build time by Vite. If this variable is missing the frontend will call `localhost:5000` from end-user browsers and fail entirely. Always set it before triggering a build.

7. Deploy. Copy the Vercel URL (e.g. `https://mediator-web.vercel.app`)

---

## Step 6 — Wire CORS

Go back to the `mediator-api` service on Render → **Environment** and set:

```
AllowedOrigins = https://mediator-web.vercel.app
```

If you add a custom domain on Vercel later, add it here as a second comma-separated value:

```
AllowedOrigins = https://mediator-web.vercel.app,https://yourdomain.com
```

Trigger a redeploy of mediator-api after changing this value.

---

## Redeployment

All three services auto-deploy on every push to `main` once connected to GitHub in Render/Vercel dashboards. No manual steps needed for updates.

If you change `VITE_API_URL` on Vercel, trigger a manual redeploy of mediator-web — Vercel does not automatically rebuild when env vars change.

---

## Scaling notes

**SignalR backplane:** mediator-api uses in-memory SignalR message distribution. It must run as a single instance. If you scale to multiple instances, real-time events (synthesis started, reports ready) will stop working for users whose WebSocket lands on a different instance. A Redis backplane would be required before horizontal scaling.

**mediator-ai concurrency:** The synthesis pipeline makes 6+ sequential LLM calls per session. Each call has a 90-second timeout. A single session takes 1–3 minutes end-to-end. Uvicorn handles concurrent sessions fine with async I/O.

---

## Local development

See `RUNNING.md` for running the full stack locally with Docker Compose.
