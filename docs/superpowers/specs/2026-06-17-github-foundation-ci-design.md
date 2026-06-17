# Foundation CI — Design Spec

**Date:** 2026-06-17
**Branch:** `feature/github-ci`
**Status:** Approved (design)

## Goal

Establish the foundational Continuous Integration (CI) layer for the mediator
monorepo on GitHub Actions. This is **Layer 1** of a larger learning roadmap for
integrating Claude into the GitHub workflow. The foundation runs deterministic,
read-only checks (tests, lint, format, build) on every pull request so that later
Claude-powered layers (automated PR review, `@claude` interactive fixes) have real
signals to react to.

## Scope

In scope:
- A single GitHub Actions workflow that runs tests, lint, format-check, and build
  for all three services.
- One prerequisite repo change: add a `test` script to the web package.

Explicitly out of scope (later layers / refinements):
- Path filtering (run only the changed service's job).
- Branch protection / required status checks (a GitHub settings step done after
  the workflow exists and is green).
- Claude PR review and `@claude` interactive automation (Layer 2+).
- Python linting via `ruff` (not currently configured — YAGNI).
- Deployment (Coolify already auto-deploys on push to `main` via webhook).

## Context

Monorepo with three services:

| Service        | Path            | Stack            | Test cmd       | Lint/format                         |
|----------------|-----------------|------------------|----------------|-------------------------------------|
| `mediator-api` | `mediator-api/` | .NET 8 (net8.0)  | `dotnet test`  | `dotnet format --verify-no-changes` |
| `mediator-ai`  | `mediator-ai/`  | Python 3.12      | `pytest`       | (none yet)                          |
| `mediator-web` | `mediator-web/` | React 19 + Vite  | `vitest run`   | `eslint` (existing `lint` script)   |

Facts confirmed during brainstorming:
- `.NET` target is `net8.0`; no `global.json`, so the workflow pins `8.0.x`.
- Python deps in `requirements.txt`; `pytest` config lives in `pyproject.toml`
  (`testpaths = ["tests"]`, `pythonpath = ["src", "."]`, `asyncio_mode = "auto"`).
- Web has `vitest` installed but **no `test` npm script** — must be added.
- No `.github/workflows/` directory exists yet.

## Design

### Workflow file: `.github/workflows/ci.yml`

Triggers:
- `pull_request` targeting `main`
- `push` to `main`

Three independent jobs run in parallel (separate runners). Each job's failure is
reported as its own status check on the PR.

```
PR opened/updated ──► ci.yml ──┬─► job: api   (.NET 8)
                               ├─► job: ai    (Python 3.12)
                               └─► job: web   (Node 20)
```

#### Job `api`
Runner: `ubuntu-latest`, working directory `mediator-api/`.
1. `actions/checkout`
2. `actions/setup-dotnet` with `dotnet-version: 8.0.x` (built-in NuGet caching enabled)
3. `dotnet restore`
4. `dotnet format --verify-no-changes` — **hard failure** if code is not formatted
   (CI verifies, never mutates).
5. `dotnet build --no-restore --configuration Release`
6. `dotnet test --no-build --configuration Release`

#### Job `ai`
Runner: `ubuntu-latest`, working directory `mediator-ai/`.
1. `actions/checkout`
2. `actions/setup-python` with `python-version: 3.12` and pip caching keyed on
   `requirements.txt`
3. `pip install -r requirements.txt`
4. `pytest`

#### Job `web`
Runner: `ubuntu-latest`, working directory `mediator-web/`.
1. `actions/checkout`
2. `actions/setup-node` with `node-version: 20` and npm caching keyed on
   `mediator-web/package-lock.json`
3. `npm ci`
4. `npm run lint`
5. `npm run build`
6. `npm test`

### Prerequisite repo change

Add to `mediator-web/package.json` scripts:
```json
"test": "vitest run"
```
`vitest run` performs a single non-watch pass and exits — required so CI does not
hang in watch mode.

## Design principles applied

- **CI verifies, does not mutate.** Format and lint checks fail the build rather
  than rewriting files. This keeps CI deterministic and read-only, and leaves
  auto-fixing as a deliberate Claude-powered action in a later layer.
- **Simple before optimized.** All three jobs run on every PR. Path-filtering is a
  later lesson once the base pipeline is understood and green.
- **Fast, cheap, reproducible.** Dependency caching via the `setup-*` actions;
  `npm ci` (not `npm install`) for lockfile-exact installs.

## Success criteria

- Opening a PR triggers three parallel checks (`api`, `ai`, `web`).
- A PR with passing tests, clean format, and clean lint shows all checks green.
- A PR that breaks a test, lint rule, or .NET formatting shows the corresponding
  check red.
- Pushes to `main` run the same checks.

## Roadmap (later layers, for reference)

1. **Layer 1 (this spec):** Foundation CI.
2. **Layer 2:** Automated Claude PR review (`anthropics/claude-code-action`).
3. **Layer 3:** Interactive `@claude` mentions in PRs/issues.
4. **Refinements:** path filtering, branch protection + required checks, `ruff`
   for Python, enterprise auth (Bedrock/Vertex), trigger gating, cost controls.
