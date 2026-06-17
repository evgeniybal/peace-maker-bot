# Foundation CI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a GitHub Actions workflow that runs tests, lint, format-check, and build for all three mediator services (`.NET` API, Python AI, React web) on every pull request and on pushes to `main`.

**Architecture:** A single workflow file (`.github/workflows/ci.yml`) defines three independent, parallel jobs — one per service. Each job is deterministic and read-only (it verifies, never mutates code). One prerequisite repo change adds a `test` script to the web package so CI has a non-watch test command to call.

**Tech Stack:** GitHub Actions, `actions/checkout`, `actions/setup-dotnet` (.NET 8), `actions/setup-python` (3.12), `actions/setup-node` (Node 20), `dotnet test`/`dotnet format`, `pytest`, `vitest`, `eslint`.

## Global Constraints

- Workflow file path MUST be `.github/workflows/ci.yml`.
- .NET version pinned to `8.0.x` (target framework is `net8.0`, no `global.json`).
- Python version pinned to `3.12`.
- Node version pinned to `20`.
- Triggers: `pull_request` targeting `main`, and `push` to `main`.
- CI verifies, never mutates: format/lint checks fail the build, they do not rewrite files.
- Use `npm ci` (lockfile-exact), not `npm install`.
- Web test command MUST be `vitest run` (single non-watch pass).
- Three jobs run in parallel; each reports its own status check. No path filtering in this layer.

---

### Task 1: Add `test` script to the web package

**Files:**
- Modify: `mediator-web/package.json` (the `"scripts"` block)

**Interfaces:**
- Consumes: nothing.
- Produces: an `npm test` command resolving to `vitest run`, relied on by Task 4's `web` job.

- [ ] **Step 1: Confirm vitest is present and no `test` script exists**

Run: `cd mediator-web && grep -E '"(test|vitest)"' package.json`
Expected: a line for `"vitest"` under devDependencies, and **no** `"test"` script line.

- [ ] **Step 2: Add the `test` script**

In `mediator-web/package.json`, edit the `"scripts"` object. It currently reads:

```json
  "scripts": {
    "dev": "vite",
    "build": "tsc -b && vite build",
    "lint": "eslint .",
    "preview": "vite preview"
  },
```

Change it to:

```json
  "scripts": {
    "dev": "vite",
    "build": "tsc -b && vite build",
    "lint": "eslint .",
    "preview": "vite preview",
    "test": "vitest run"
  },
```

- [ ] **Step 3: Verify the test command runs and exits (does not hang in watch mode)**

Run: `cd mediator-web && npm test`
Expected: vitest runs the suite once and the process exits to the shell prompt (exit code 0 if tests pass). It must NOT stay open waiting for file changes.

- [ ] **Step 4: Commit**

```bash
git add mediator-web/package.json
git commit -m "chore(web): add non-watch test script for CI"
```

---

### Task 2: Create the workflow skeleton with the `api` job

**Files:**
- Create: `.github/workflows/ci.yml`

**Interfaces:**
- Consumes: nothing.
- Produces: a valid workflow named `CI` with triggers and a working `api` job. Tasks 3 and 4 append the `ai` and `web` jobs to this same file.

- [ ] **Step 1: Create the workflow file with triggers and the `api` job**

Create `.github/workflows/ci.yml` with exactly this content:

```yaml
name: CI

on:
  pull_request:
    branches: [main]
  push:
    branches: [main]

jobs:
  api:
    name: .NET API
    runs-on: ubuntu-latest
    defaults:
      run:
        working-directory: mediator-api
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 8.0.x
          cache: true
          cache-dependency-path: mediator-api/**/packages.lock.json

      - name: Restore
        run: dotnet restore

      - name: Format check
        run: dotnet format --verify-no-changes

      - name: Build
        run: dotnet build --no-restore --configuration Release

      - name: Test
        run: dotnet test --no-build --configuration Release
```

> NOTE on caching: `setup-dotnet` caching requires a lock file. If
> `mediator-api/**/packages.lock.json` does not exist, remove the `cache: true`
> and `cache-dependency-path` lines in this step (caching is an optimization,
> not required for correctness). Verify in Step 2.

- [ ] **Step 2: Decide on NuGet caching based on lock file presence**

Run: `ls mediator-api/**/packages.lock.json 2>/dev/null || echo "NO LOCK FILE"`
Expected: either a path to a lock file (keep the cache lines) or `NO LOCK FILE`.
If `NO LOCK FILE`: remove the `cache: true` and `cache-dependency-path:` lines from the `setup-dotnet` step, leaving only `dotnet-version: 8.0.x`.

- [ ] **Step 3: Validate YAML syntax locally**

Run: `python3 -c "import yaml,sys; yaml.safe_load(open('.github/workflows/ci.yml')); print('YAML OK')"`
Expected: `YAML OK`

- [ ] **Step 4: Verify the `api` job commands work locally (sanity check before relying on CI)**

Run: `cd mediator-api && dotnet restore && dotnet build --no-restore --configuration Release && dotnet test --no-build --configuration Release`
Expected: build succeeds and tests pass (the same commands the CI job runs).
Then run: `cd mediator-api && dotnet format --verify-no-changes`
Expected: exit code 0. If it fails, run `dotnet format` once, review and commit the formatting changes separately, then re-run the check.

- [ ] **Step 5: Commit**

```bash
git add .github/workflows/ci.yml
git commit -m "ci: add workflow with .NET API job"
```

---

### Task 3: Add the `ai` (Python) job

**Files:**
- Modify: `.github/workflows/ci.yml` (append a new job under `jobs:`)

**Interfaces:**
- Consumes: the existing `ci.yml` from Task 2.
- Produces: an `ai` job running `pytest` for `mediator-ai`.

- [ ] **Step 1: Append the `ai` job**

Add this job to `.github/workflows/ci.yml`, indented at the same level as `api:` (two spaces), after the `api` job block:

```yaml
  ai:
    name: Python AI
    runs-on: ubuntu-latest
    defaults:
      run:
        working-directory: mediator-ai
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-python@v5
        with:
          python-version: "3.12"
          cache: pip
          cache-dependency-path: mediator-ai/requirements.txt

      - name: Install dependencies
        run: pip install -r requirements.txt

      - name: Test
        run: pytest
```

- [ ] **Step 2: Validate YAML syntax**

Run: `python3 -c "import yaml; d=yaml.safe_load(open('.github/workflows/ci.yml')); print('jobs:', list(d['jobs']))"`
Expected: `jobs: ['api', 'ai']`

- [ ] **Step 3: Verify the `ai` job commands work locally**

Run: `cd mediator-ai && pip install -r requirements.txt && pytest`
Expected: dependencies install and the test suite passes.

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/ci.yml
git commit -m "ci: add Python AI job"
```

---

### Task 4: Add the `web` (React) job

**Files:**
- Modify: `.github/workflows/ci.yml` (append a new job under `jobs:`)

**Interfaces:**
- Consumes: the existing `ci.yml` from Tasks 2–3, and the `test` script from Task 1.
- Produces: a `web` job running lint, build, and tests for `mediator-web`.

- [ ] **Step 1: Append the `web` job**

Add this job to `.github/workflows/ci.yml`, indented at the same level as the other jobs (two spaces), after the `ai` job block:

```yaml
  web:
    name: React Web
    runs-on: ubuntu-latest
    defaults:
      run:
        working-directory: mediator-web
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-node@v4
        with:
          node-version: "20"
          cache: npm
          cache-dependency-path: mediator-web/package-lock.json

      - name: Install dependencies
        run: npm ci

      - name: Lint
        run: npm run lint

      - name: Build
        run: npm run build

      - name: Test
        run: npm test
```

- [ ] **Step 2: Validate YAML syntax**

Run: `python3 -c "import yaml; d=yaml.safe_load(open('.github/workflows/ci.yml')); print('jobs:', list(d['jobs']))"`
Expected: `jobs: ['api', 'ai', 'web']`

- [ ] **Step 3: Verify the `web` job commands work locally**

Run: `cd mediator-web && npm ci && npm run lint && npm run build && npm test`
Expected: install, lint, build, and tests all succeed.

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/ci.yml
git commit -m "ci: add React web job"
```

---

### Task 5: Verify the pipeline end-to-end on GitHub

**Files:**
- None (validation only).

**Interfaces:**
- Consumes: the complete `ci.yml` and the branch `feature/github-ci`.
- Produces: confirmation that all three checks run and report status on a PR.

- [ ] **Step 1: Push the branch**

```bash
git push -u origin feature/github-ci
```
Expected: branch pushed; GitHub prints a PR creation link.

- [ ] **Step 2: Open a pull request**

Run: `gh pr create --base main --head feature/github-ci --title "Foundation CI" --fill`
Expected: a PR URL is printed.

- [ ] **Step 3: Watch the checks run**

Run: `gh pr checks --watch`
Expected: three checks appear — `.NET API`, `Python AI`, `React Web` — and all finish green.
If any check is red: open its logs with `gh run view --log-failed`, fix the cause, commit, push, and re-watch.

- [ ] **Step 4: Confirm the green state**

Run: `gh pr checks`
Expected: all three checks show `pass`.

---

## Notes for later layers (not part of this plan)

Once this foundation is green and merged, the roadmap continues:
- **Layer 2:** add `anthropics/claude-code-action` for automated PR review (needs an `ANTHROPIC_API_KEY` repo secret).
- **Layer 3:** `@claude` interactive mentions.
- **Refinements:** path filtering, branch protection + required status checks, `ruff` for Python, enterprise auth (Bedrock/Vertex), trigger gating, cost controls.
