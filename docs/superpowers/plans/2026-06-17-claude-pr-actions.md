# Claude in PRs (Layer 2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add automated Claude PR review and interactive `@claude` mentions to the `evgeniybal/peace-maker-bot` repo, authenticated via the user's Claude Code subscription.

**Architecture:** Two GitHub Actions workflows using `anthropics/claude-code-action@v1` — `claude-review.yml` (automation mode: a `prompt` makes it auto-review every PR) and `claude.yml` (interactive mode: no `prompt`, waits for an `@claude` trigger). A short root `CLAUDE.md` gives the bot project context. Auth is a Claude Code OAuth token stored as the repo secret `CLAUDE_CODE_OAUTH_TOKEN` (consumes the user's Pro/Max subscription quota, no per-token billing).

**Tech Stack:** GitHub Actions, `anthropics/claude-code-action@v1`, `actions/checkout@v6`, Claude Sonnet 4.6, `gh` CLI.

## Global Constraints

- Action pinned to `anthropics/claude-code-action@v1`; checkout to `actions/checkout@v6`.
- Auth ONLY via `claude_code_oauth_token: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}` — never an API key, never a hardcoded token.
- Model `claude-sonnet-4-6` in both workflows (via `--model` in `claude_args`).
- `claude-review.yml` permissions: `contents: read`, `pull-requests: write`, `id-token: write` (review comments only — no code pushes).
- `claude.yml` permissions: `contents: write`, `pull-requests: write`, `issues: write`, `id-token: write` (may push fix commits).
- `claude.yml` job gated: runs only when the triggering body contains `@claude`.
- Repo: `evgeniybal/peace-maker-bot`. Workflow files live in `.github/workflows/`.

---

### Task 1: Add root `CLAUDE.md` for bot context

**Files:**
- Create: `CLAUDE.md`

**Interfaces:**
- Consumes: nothing.
- Produces: a root `CLAUDE.md` the `claude-code-action` reads on every run; both workflows in Tasks 2–3 reference its conventions.

- [ ] **Step 1: Create `CLAUDE.md`**

Create `CLAUDE.md` at the repo root with exactly this content:

```markdown
# peace-maker-bot — project context for Claude

AI mediator: helps two people resolve a conflict via honest 1:1 coaching, then a
joint session (A + B + AI) that produces one shared agreement. Monorepo of three
services.

## Services

| Service        | Path            | Stack                  | Test command                |
|----------------|-----------------|------------------------|-----------------------------|
| `mediator-api` | `mediator-api/` | .NET 8 (net8.0)        | `dotnet test`               |
| `mediator-ai`  | `mediator-ai/`  | Python 3.12, FastAPI   | `pytest`                    |
| `mediator-web` | `mediator-web/` | React 19 + Vite + TS   | `npm test` / `npm run lint` |

## Conventions

- Conventional commits (`feat:`, `fix:`, `chore:`, `ci:`, `docs:`, `style:`).
- CI verifies formatting and lint; it does not auto-rewrite. To fix .NET
  formatting, run `dotnet format` locally and commit.
- Feature work happens on branches, not directly on `main`.
- When reviewing, be concise and focus on correctness, security, test coverage,
  and these conventions.
```

- [ ] **Step 2: Verify it is valid and present**

Run: `test -f CLAUDE.md && head -1 CLAUDE.md`
Expected: prints `# peace-maker-bot — project context for Claude`

- [ ] **Step 3: Commit**

```bash
git add CLAUDE.md
git commit -m "docs: add CLAUDE.md for Claude PR bot context"
```

---

### Task 2: Add `claude-review.yml` (automation / auto-review)

**Files:**
- Create: `.github/workflows/claude-review.yml`

**Interfaces:**
- Consumes: repo secret `CLAUDE_CODE_OAUTH_TOKEN` (set manually in Task 4); `CLAUDE.md` from Task 1.
- Produces: a workflow named `Claude Review` that auto-reviews PRs on open/update.

- [ ] **Step 1: Create the workflow file**

Create `.github/workflows/claude-review.yml` with exactly this content:

```yaml
name: Claude Review

on:
  pull_request:
    types: [opened, synchronize]

jobs:
  review:
    name: Claude auto-review
    runs-on: ubuntu-latest
    permissions:
      contents: read
      pull-requests: write
      id-token: write
    steps:
      - uses: actions/checkout@v6
        with:
          fetch-depth: 1

      - uses: anthropics/claude-code-action@v1
        with:
          claude_code_oauth_token: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}
          prompt: |
            REPO: ${{ github.repository }}
            PR NUMBER: ${{ github.event.pull_request.number }}

            Review this pull request. Focus on:
            - Correctness and potential bugs
            - Security issues
            - Test coverage gaps
            - Adherence to the conventions in CLAUDE.md

            Be concise. The PR branch is already checked out.
            Use `gh pr comment` for top-level feedback and
            mcp__github_inline_comment__create_inline_comment for specific lines.
            Only post GitHub comments - do not submit review text as chat messages.
          claude_args: |
            --model claude-sonnet-4-6
            --allowedTools "mcp__github_inline_comment__create_inline_comment,Bash(gh pr comment:*),Bash(gh pr diff:*),Bash(gh pr view:*)"
```

- [ ] **Step 2: Validate YAML syntax**

Run: `python3 -c "import yaml; d=yaml.safe_load(open('.github/workflows/claude-review.yml')); print('name:', d['name']); print('jobs:', list(d['jobs']))"`
Expected: `name: Claude Review` and `jobs: ['review']`

- [ ] **Step 3: Confirm auth and model are correct**

Run: `grep -E "claude_code_oauth_token|claude-sonnet-4-6|anthropics/claude-code-action@v1" .github/workflows/claude-review.yml`
Expected: three matching lines (OAuth token, model, action@v1). There must be NO `anthropic_api_key` line.

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/claude-review.yml
git commit -m "ci: add Claude auto-review workflow"
```

---

### Task 3: Add `claude.yml` (interactive / @claude)

**Files:**
- Create: `.github/workflows/claude.yml`

**Interfaces:**
- Consumes: repo secret `CLAUDE_CODE_OAUTH_TOKEN` (set manually in Task 4); `CLAUDE.md` from Task 1.
- Produces: a workflow named `Claude` that responds to `@claude` in issue/PR comments, reviews, and new issues.

- [ ] **Step 1: Create the workflow file**

Create `.github/workflows/claude.yml` with exactly this content:

```yaml
name: Claude

on:
  issue_comment:
    types: [created]
  pull_request_review_comment:
    types: [created]
  issues:
    types: [opened, assigned]
  pull_request_review:
    types: [submitted]

jobs:
  claude:
    name: Claude interactive
    if: |
      (github.event_name == 'issue_comment' && contains(github.event.comment.body, '@claude')) ||
      (github.event_name == 'pull_request_review_comment' && contains(github.event.comment.body, '@claude')) ||
      (github.event_name == 'pull_request_review' && contains(github.event.review.body, '@claude')) ||
      (github.event_name == 'issues' && contains(github.event.issue.body, '@claude'))
    runs-on: ubuntu-latest
    permissions:
      contents: write
      pull-requests: write
      issues: write
      id-token: write
    steps:
      - uses: actions/checkout@v6
        with:
          fetch-depth: 1

      - uses: anthropics/claude-code-action@v1
        with:
          claude_code_oauth_token: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}
          claude_args: |
            --model claude-sonnet-4-6
```

- [ ] **Step 2: Validate YAML syntax**

Run: `python3 -c "import yaml; d=yaml.safe_load(open('.github/workflows/claude.yml')); print('name:', d['name']); print('jobs:', list(d['jobs'])); print('has_if:', 'if' in d['jobs']['claude'])"`
Expected: `name: Claude`, `jobs: ['claude']`, `has_if: True`

- [ ] **Step 3: Confirm interactive mode (NO prompt) and auth**

Run: `grep -E "prompt:|claude_code_oauth_token|claude-sonnet-4-6" .github/workflows/claude.yml`
Expected: matches for `claude_code_oauth_token` and `claude-sonnet-4-6`, and **no** `prompt:` line (interactive mode is defined by the absence of `prompt`).

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/claude.yml
git commit -m "ci: add interactive @claude workflow"
```

---

### Task 4: Set the OAuth secret and verify end-to-end

**Files:**
- None (manual + verification only).

**Interfaces:**
- Consumes: the three files from Tasks 1–3 on branch `feature/claude-actions`.
- Produces: confirmation that both workflows run against a real PR.

> NOTE: Steps 0–2 are performed by the USER (they require interactive login,
> repo-admin GitHub access, and a personal secret). The implementer should pause
> and ask the user to run them, then continue with Step 3 once confirmed.

- [ ] **Step 0: USER installs the Claude Code GitHub App on the repo**

The OAuth token authenticates Claude; the action separately needs the **Claude
Code GitHub App** installed on the repository to exchange its OIDC token for a
GitHub app token (used to read the PR and post comments). Without it, runs fail
with `401 Unauthorized - Claude Code is not installed on this repository`.

Install via either:
- `/install-github-app` in the user's Claude Code terminal (official installer — also wires the secret), OR
- https://github.com/apps/claude → Install → select `evgeniybal/peace-maker-bot`.

- [ ] **Step 1: USER generates a Claude Code OAuth token**

User runs locally, in their terminal:
```bash
claude setup-token
```
This opens a browser / prints an OAuth token tied to the user's Pro/Max subscription. Copy the token.

- [ ] **Step 2: USER stores it as a repo secret**

User runs (pasting the token when prompted):
```bash
gh secret set CLAUDE_CODE_OAUTH_TOKEN -R evgeniybal/peace-maker-bot
```
Verify it exists:
```bash
gh secret list -R evgeniybal/peace-maker-bot
```
Expected: a row named `CLAUDE_CODE_OAUTH_TOKEN`.

> ⚠️ VERIFICATION TIMING (learned during execution): GitHub Actions refuses to
> run a Claude workflow from the PR that *introduces or modifies* it — the
> workflow file must already exist with identical content on the default branch.
> The action self-skips with a `success` conclusion and the log warning
> "Skipping action due to workflow validation". This is a security feature, not a
> bug. Therefore the workflows CANNOT be verified on this PR. They activate only
> after merge to `main`; verify on the *next* PR opened after merging (Steps 4–5
> below apply to that follow-up PR, not this one).

- [ ] **Step 3: Push the branch and open a PR**

```bash
git push -u origin feature/claude-actions
gh pr create --base main --head feature/claude-actions --title "Claude in PRs (Layer 2)" --fill
```
Expected: a PR URL is printed.

- [ ] **Step 4: Verify auto-review runs**

Run: `gh run list --workflow=claude-review.yml -L 3`
Expected: a run for the PR appears. Watch it:
```bash
gh run watch $(gh run list --workflow=claude-review.yml -L 1 --json databaseId -q '.[0].databaseId')
```
Expected: the run completes successfully and Claude posts review comment(s) on the PR. Confirm with:
```bash
gh pr view --comments
```
Expected: a comment authored by the Claude bot.
If the run fails with an auth error: re-check Step 2 (secret name must be exactly `CLAUDE_CODE_OAUTH_TOKEN`).

- [ ] **Step 5: Verify interactive `@claude` runs**

Post a mention on the PR:
```bash
gh pr comment --body "@claude give a one-paragraph summary of this PR"
```
Then watch:
```bash
gh run list --workflow=claude.yml -L 3
gh run watch $(gh run list --workflow=claude.yml -L 1 --json databaseId -q '.[0].databaseId')
```
Expected: the `claude.yml` run triggers (the `if` gate passes because the comment contains `@claude`), completes, and Claude replies in a PR comment. Confirm with `gh pr view --comments`.

---

## Notes for later (not part of this plan)

- If per-push auto-reviews get noisy or quota-heavy, narrow `claude-review.yml` to `types: [opened]`.
- Path-filtered triggers; branch protection + required checks (Layer 1 refinements).
- Enterprise auth (API key / Bedrock / Vertex) if this moves to a team repo with predictable-billing needs.
