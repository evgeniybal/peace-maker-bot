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

## Verifying Claude PR review

This line was added to trigger the Claude auto-review workflow end-to-end.
