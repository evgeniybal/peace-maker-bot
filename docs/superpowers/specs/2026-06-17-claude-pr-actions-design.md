# Claude in PRs (Layer 2) — Design Spec

**Date:** 2026-06-17
**Branch:** `feature/claude-actions`
**Status:** Approved (design)

## Goal

Add Claude to the GitHub workflow as **Layer 2** of the Claude/GitHub roadmap:
automated PR review when a pull request opens or updates, and interactive
`@claude` mentions for asking questions or requesting code changes in PRs and
issues. This builds on Layer 1 (foundation CI), giving Claude real test/lint
signals to react to.

## Scope

In scope:
- `.github/workflows/claude-review.yml` — automation-mode auto-review on PR open/update.
- `.github/workflows/claude.yml` — interactive `@claude` mention handler.
- A short root `CLAUDE.md` so the bot has project context.
- Manual prerequisite (documented, performed by the user): generate a Claude
  Code OAuth token and add it as the repo secret `CLAUDE_CODE_OAUTH_TOKEN`.

Explicitly out of scope:
- API-key / Bedrock / Vertex auth (we use the user's Pro/Max subscription via OAuth token).
- Path filtering, branch protection / required checks (Layer 1 refinements).
- Anything that modifies application code.

## Authentication decision

Auth is via the user's **Claude Code subscription (Pro/Max)**, not a pay-per-token
API key. Mechanism:
1. User runs `claude setup-token` locally → produces a long-lived OAuth token.
2. User adds it as a repo secret: `gh secret set CLAUDE_CODE_OAUTH_TOKEN -R evgeniybal/peace-maker-bot`.
3. Workflows pass `claude_code_oauth_token: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}`.

Cost: consumes subscription quota, no per-token billing. Fine for a personal repo
at a few PRs/day. (Enterprise alternative — API key or Bedrock/Vertex for
predictable billing — noted for future reference, not implemented here.)

`claude_code_oauth_token` authenticates to Claude only; GitHub auth uses the
action's built-in GitHub App OIDC token (`id-token: write`). These are separate.

## Context

- Repo: `evgeniybal/peace-maker-bot`, monorepo (`mediator-api`, `mediator-ai`, `mediator-web`).
- No `.github/workflows/claude*.yml` and no `CLAUDE.md` exist yet.
- Secret `CLAUDE_CODE_OAUTH_TOKEN` not yet set (manual prerequisite).
- Action: `anthropics/claude-code-action@v1`; checkout: `actions/checkout@v6`.
- Two modes, distinguished by presence of `prompt`:
  - **Automation** (`prompt` provided) → runs on its own (auto-review).
  - **Interactive** (no `prompt`) → waits for an `@claude` trigger phrase.
- Model: `claude-sonnet-4-6` for both (cheaper/faster for routine review; set via
  `--model` in `claude_args`).

## Design

### File 1: `.github/workflows/claude-review.yml` (automation / auto-review)

Triggers: `pull_request: types: [opened, synchronize]`.

Permissions (least privilege — review only comments, never pushes code):
```yaml
permissions:
  contents: read
  pull-requests: write
  id-token: write
```

Step:
```yaml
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

      Be concise. Use `gh pr comment` for top-level feedback and
      mcp__github_inline_comment__create_inline_comment for specific lines.
      Only post GitHub comments — do not submit review text as chat messages.
    claude_args: |
      --model claude-sonnet-4-6
      --allowedTools "mcp__github_inline_comment__create_inline_comment,Bash(gh pr comment:*),Bash(gh pr diff:*),Bash(gh pr view:*)"
```

### File 2: `.github/workflows/claude.yml` (interactive / @claude)

Triggers:
```yaml
on:
  issue_comment:
    types: [created]
  pull_request_review_comment:
    types: [created]
  issues:
    types: [opened, assigned]
  pull_request_review:
    types: [submitted]
```

Gating (enterprise concern — only org members can trigger, so randoms can't burn
quota). The job runs only when the comment/issue body contains `@claude` AND the
actor is trusted:
```yaml
jobs:
  claude:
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
```

The action itself also enforces that the triggering actor has write access, so the
`@claude` check plus the action's built-in author-association gate together prevent
abuse.

Step (interactive — **no `prompt`**, so the action waits for `@claude`):
```yaml
- uses: actions/checkout@v6
  with:
    fetch-depth: 1
- uses: anthropics/claude-code-action@v1
  with:
    claude_code_oauth_token: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}
    claude_args: |
      --model claude-sonnet-4-6
```

`contents: write` lets interactive Claude push fix commits when asked.

### File 3: `CLAUDE.md` (root)

Short, factual project context the bot reads on every run:
- One-line project description (AI mediator, 3 services).
- The three services, their stacks, and test commands (mirrors Layer 1 CI):
  - `mediator-api` — .NET 8, `dotnet test`
  - `mediator-ai` — Python 3.12, `pytest`
  - `mediator-web` — React 19 + Vite, `npm test` / `npm run lint`
- Conventions: conventional commits; CI verifies format/lint (don't auto-rewrite);
  feature work on branches.
- Keep it short — it's read on every Claude run.

## Manual prerequisites (user performs, documented in the plan)

Two separate auth setups are required — one for Claude, one for GitHub:

1. **Install the Claude Code GitHub App on the repo** (GitHub-side auth). The
   action exchanges its OIDC token for a GitHub app token to read the PR and post
   comments; without the app installed, runs fail with
   `401 Unauthorized - Claude Code is not installed on this repository`.
   - `/install-github-app` in Claude Code, or https://github.com/apps/claude → Install.
2. **OAuth token** (Claude-side auth):
   ```bash
   claude setup-token                                   # locally → OAuth token
   gh secret set CLAUDE_CODE_OAUTH_TOKEN -R evgeniybal/peace-maker-bot
   ```

## Testing / verification

- After the secret is set and the PR for this branch is open:
  - **Auto-review:** opening/updating the PR triggers `claude-review.yml`; Claude
    posts review comments on the PR within a few minutes.
  - **Interactive:** comment `@claude summarize this PR` on the PR; `claude.yml`
    runs and Claude replies.
- Watch runs with `gh run list` / `gh run view --log`.
- A workflow that errors (e.g. missing/invalid secret) shows a failed Actions run;
  fix the secret and re-trigger.

## Design principles applied

- **Least privilege per workflow:** review is read-only + comment; interactive gets
  `contents: write` because it may push fixes.
- **Subscription auth, no static API key:** OAuth token from the user's plan.
- **Trigger gating:** `@claude` substring + the action's actor-permission check
  keep quota safe from outsiders.
- **Shared context via CLAUDE.md:** same file steers both the local CLI and the bot.

## Roadmap (later)

- Tighten auto-review to `types: [opened]` if per-push reviews get noisy/quota-heavy.
- Path-filtered triggers; branch protection + required checks (Layer 1 refinements).
- Enterprise auth (API key / Bedrock / Vertex) if this moves to a team repo.
