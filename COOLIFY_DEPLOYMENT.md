# Deployment Guide — Coolify (self-hosted, Docker)

Deploys all three services as a **single Docker Compose resource** on your Coolify
server, with a **dedicated Coolify-managed Postgres** created in the same project.
Only the web service is public; the API and AI service stay private on the stack's
internal network.

## Architecture

```
                         Coolify server (Traefik proxy + Let's Encrypt TLS)
   Internet                ┌──────────────────────────────────────────────┐
  ──────────▶ HTTPS ──────▶│  mediator-web  (nginx)                        │
  mediator.yourdomain.com  │     │  serves SPA + proxies /api/ /hubs/       │
                           │     ▼                                          │
                           │  mediator-api  (.NET 8 + SignalR)  :5000       │
                           │     │                                          │
                           │     ├──▶ mediator-ai (FastAPI) :8000  [private]│
                           │     │                                          │
                           └─────┼──────────────────────────────────────────┘
                                 │  (predefined "coolify" network)
                                 ▼
                  Dedicated Coolify Postgres (this project)  ──▶ database: mediator
```

Why this shape:
- The web bundle is built with `VITE_API_URL=""`, so it makes **relative** requests
  (`/api/...`, `/hubs/session`). nginx reverse-proxies those to `mediator-api:5000`.
  The browser only ever sees **one origin** → no public API domain, **no CORS** to wire.
- `mediator-ai` is reached only by the API over the internal network → never public.
- The API runs `db.Database.Migrate()` on startup → a fresh empty database is enough.

---

## Prerequisites

- A Coolify server (the dedicated **Postgres** resource is created in Step 1).
- This repo connected as a **Git source** in Coolify (GitHub App or deploy key).
- A **domain/subdomain** with DNS you control (e.g. `mediator.yourdomain.com`).
- An LLM provider key (DeepSeek by default; any OpenAI-compatible endpoint works).

---

## Step 0 — Prepare secrets (do this locally, once)

Generate the encryption key (must base64-decode to 16/24/32 bytes):

```bash
openssl rand -base64 32
```

Save the output — it goes into `ENCRYPTION_KEY` in Step 4. Keep your LLM API key handy too.

> ⚠️ Generate a **fresh** key. Do not reuse the placeholder in the local `docker-compose.yml`.
> The encryption key protects message contents at rest; losing/changing it makes existing
> encrypted rows unreadable.

---

## Step 1 — Create the dedicated Postgres resource

In the mediator project: **+ New → Resource → Databases → PostgreSQL**.

1. **Version:** PostgreSQL **18** (your server's recommended default — fine here; the app
   uses no version-specific SQL). 16 would exactly match local dev, but 18 is a good choice.
2. **Name:** e.g. `mediator-db`.
3. **Database / username / password:** Coolify pre-fills these. Optionally rename the
   default database to `mediator`. **Note all three values** — you need them in Step 4.
4. Create the resource and **start** it.
5. Open the resource → copy the **internal hostname** (shown as something like
   `postgresql-<uuid>`). This is the `Host=` value — it's reachable only over Coolify's
   internal network, **never** a public IP.
6. Build the **Npgsql connection string** you'll paste in Step 4:
   ```
   Host=<db-internal-host>;Port=5432;Database=mediator;Username=<user>;Password=<pwd>
   ```

> Coolify shows an internal URL in `postgres://user:pass@host:5432/db` form. The .NET app
> needs the **key-value** form above (`Host=...;Database=...`), not the `postgres://` URL —
> translate the pieces across.

---

## Step 2 — Create the Compose resource in Coolify

1. In your Coolify project → **+ New** → **Resource** → **Docker Compose** (Git-based).
2. Select this repository and the branch (`main`).
3. **Compose file path / location:** `docker-compose.coolify.yml`
   (the repo root is the build context; per-service build contexts are `./mediator-*`).
4. Save. **Don't deploy yet** — finish Steps 3–5 first.

---

## Step 3 — Connect the stack to your Postgres network (critical)

A Coolify-managed Postgres is a **separate resource** on Coolify's shared `coolify`
network. By default a Compose stack gets its own isolated network and **cannot** see the
DB. Fix that:

1. Open the Compose resource → **Settings** (or **Network**).
2. Enable **“Connect to Predefined Network.”**
3. Redeploy later (Step 6) so the setting takes effect.

With this on, `mediator-api` can resolve the DB by the internal hostname you used in the
connection string. (If you skip this, you'll see `Connection refused` / `host not found`
from the API on startup.)

---

## Step 4 — Set environment variables

Open the Compose resource → **Environment Variables**. The `${VAR:?}` placeholders in
`docker-compose.coolify.yml` surface here as required fields. Set:

| Variable | Value | Notes |
|----------|-------|-------|
| `DB_CONNECTION_STRING` | `Host=<db-host>;Port=5432;Database=mediator;Username=<user>;Password=<pwd>` | From Step 1. Mark as secret. |
| `ENCRYPTION_KEY` | base64 key from Step 0 | Secret. Decodes to 32 bytes. |
| `LLM_API_KEY` | your DeepSeek (or other) API key | Secret. |
| `LLM_BASE_URL` | `https://api.deepseek.com` | Default; override for OpenAI/Anthropic-compatible endpoints. |
| `LLM_MODEL` | `deepseek-v4-pro` | Default; set to your provider's model. |
| `LLM_TEMPERATURE` | `0` | Default. |
| `WEB_ORIGIN` | `https://mediator.yourdomain.com` | Optional. Same-origin via nginx means CORS isn't exercised normally; set it for safety/direct API access. |
| `JWT_KEY` | random 64-char string | Secret. Generate: `openssl rand -hex 32`. Required for user auth. |
| `Email__ResendApiKey` | your Resend API key | Secret. From [resend.com](https://resend.com). Required for magic link emails. |
| `Email__From` | `noreply@yourdomain.com` | Sender address for magic link emails. Must be a verified domain in Resend. |
| `AppBaseUrl` | `https://mediator.yourdomain.com` | Base URL used in magic link emails — must match your public domain. |

---

## Step 5 — Assign the domain (web service only)

1. In the Compose resource, find the **`mediator-web`** service.
2. Set its **domain** to `https://mediator.yourdomain.com` (Coolify routes the domain to
   the service's exposed port `80`).
3. **DNS:** create an **A record** for `mediator.yourdomain.com` → your Coolify server's
   public IP. (Coolify/Traefik issues the Let's Encrypt certificate automatically once DNS
   resolves.)
4. Do **not** assign a domain to `mediator-api` or `mediator-ai` — they must stay private.

---

## Step 6 — Deploy

1. Click **Deploy**. Coolify builds all three images and starts the stack.
2. First build pulls .NET SDK, Node, and Python base images — expect a few minutes.
3. On startup `mediator-api` runs EF Core migrations against the empty `mediator` DB.

---

## Step 7 — Verify

From the Coolify **terminal/exec** into the stack, or from your laptop:

```bash
# AI service health (internal — run from inside the stack/server)
curl http://mediator-ai:8000/health        # -> {"status": ...}

# API health (internal)
curl http://mediator-api:5000/health        # -> {"status":"ok"}

# Public entry (from anywhere)
curl -I https://mediator.yourdomain.com      # -> 200, valid TLS
```

Then run the full product flow in the browser:

**Anonymous session (backward compat):**
1. Open `https://mediator.yourdomain.com`, create a session (you get two tokens).
2. Open each token in a separate window; complete personal coaching for both.
3. Wait for synthesis → reports ready (SignalR pushes the event over `/hubs/session`).
4. Enter the joint session and walk through the 3-phase dialogue to an agreement.

**Authenticated flow (new):**
1. Open `/login`, enter your email → check inbox for magic link.
2. Click the link → land on `/dashboard`.
3. Create an invite link → share with partner → partner accepts at `/invite/<token>`.
4. Click "Start new round" — existing coaching/joint flow runs as before.
5. After the session completes, check the wiki volume is populated:
   ```bash
   # From Coolify exec into mediator-api or mediator-ai
   ls /data/wikis/users/
   ls /data/wikis/projects/
   ```

If SignalR events arrive (reports flip to ready without a manual refresh), the WebSocket
proxy through nginx → Traefik is working.

---

## Redeployment

Connect the resource to auto-deploy on push to `main` (Coolify **Webhooks** / GitHub App),
or click **Deploy** manually. No migration step is needed — the API migrates on boot.

---

## Operational notes

- **Single instance only.** `mediator-api` uses an **in-memory SignalR backplane**. Do not
  scale it horizontally — real-time events (synthesis started, reports ready) would break
  for users whose socket lands on a different replica. Horizontal scaling would require a
  Redis backplane first.
- **Synthesis latency.** The synthesis pipeline makes 6+ sequential LLM calls; a session
  takes ~1–3 minutes end-to-end. The API's HTTP client to `mediator-ai` has a 5-minute
  timeout. Uvicorn handles concurrent sessions fine via async I/O.
- **Backups.** Enable Coolify's **scheduled backups** on the `mediator-db` resource
  (Backups tab → set a cron + retention, optionally an S3 destination). Being a dedicated
  managed DB, it backs up and restores independently of the app stack and your other project.

---

## Troubleshooting

| Symptom | Likely cause / fix |
|---------|--------------------|
| API crash-loops on boot, `host not found` / `connection refused` to DB | "Connect to Predefined Network" not enabled (Step 3), or wrong internal DB host in `DB_CONNECTION_STRING`. |
| `Encryption:Key must decode to 16, 24, or 32 bytes` | `ENCRYPTION_KEY` isn't valid base64 of a 16/24/32-byte key. Regenerate with `openssl rand -base64 32`. |
| Web loads but `/api` calls 502 / fail | `mediator-api` unhealthy or not started; check API logs. nginx proxies to `mediator-api:5000` by service name — don't rename services. |
| Reports never flip to "ready" without refresh | WebSocket not upgrading. Confirm the domain is on `mediator-web` (not the API) and Traefik/nginx pass the `Upgrade` header (already in `nginx.conf`). |
| AI calls fail / 500 on synthesis | Check `LLM_API_KEY`/`LLM_BASE_URL`/`LLM_MODEL`; verify the provider endpoint is reachable and the model name is valid. |
| TLS cert not issued | DNS A record not yet resolving to the server, or port 80/443 blocked. Wait for DNS, re-check Traefik. |

---

See `RUNNING.md` for local development with the full `docker-compose.yml` (which includes
a local Postgres). This guide intentionally uses `docker-compose.coolify.yml`, which omits
Postgres and host port bindings.
