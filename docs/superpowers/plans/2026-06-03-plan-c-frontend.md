# Frontend Implementation Plan (Plan C of 3)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add auth, dashboard, invite, project timeline, and profile pages to `mediator-web`.

**Architecture:** React context for auth state (JWT in memory + refresh via httpOnly cookie). New pages wrap existing coaching flow — no changes to `/coaching`, `/waiting`, `/joint`, `/reports`. Protected route wrapper redirects to `/login` when unauthenticated.

**Tech Stack:** React, TypeScript, Vite, Vitest + Testing Library, existing `mediator-web` stack

**Depends on:** Plan A (auth endpoints), Plan B (wiki download endpoints)

---

### Task 1: API client with auth

**Files:**
- Modify: `mediator-web/src/api/` (check existing structure first)
- Create: `mediator-web/src/api/client.ts`
- Create: `mediator-web/src/api/auth.ts`

- [ ] Check what exists under `mediator-web/src/api/`:

```bash
ls mediator-web/src/api/
```

- [ ] Create `mediator-web/src/api/client.ts` — base fetch wrapper that injects JWT and handles 401 refresh:

```typescript
const API_BASE = import.meta.env.VITE_API_URL ?? "http://localhost:5000/api";

let _accessToken: string | null = null;

export function setAccessToken(token: string | null) {
  _accessToken = token;
}

export function getAccessToken(): string | null {
  return _accessToken;
}

async function refreshAccessToken(): Promise<boolean> {
  const res = await fetch(`${API_BASE}/auth/refresh`, {
    method: "POST",
    credentials: "include",
  });
  if (!res.ok) return false;
  const data = await res.json();
  _accessToken = data.accessToken;
  return true;
}

export async function apiFetch(
  path: string,
  options: RequestInit = {}
): Promise<Response> {
  const headers: Record<string, string> = {
    "Content-Type": "application/json",
    ...(options.headers as Record<string, string>),
  };
  if (_accessToken) headers["Authorization"] = `Bearer ${_accessToken}`;

  let res = await fetch(`${API_BASE}${path}`, {
    ...options,
    headers,
    credentials: "include",
  });

  if (res.status === 401) {
    const refreshed = await refreshAccessToken();
    if (refreshed) {
      headers["Authorization"] = `Bearer ${_accessToken}`;
      res = await fetch(`${API_BASE}${path}`, {
        ...options,
        headers,
        credentials: "include",
      });
    }
  }
  return res;
}
```

- [ ] Write test `mediator-web/src/api/client.test.ts`:

```typescript
import { describe, it, expect, vi, beforeEach } from "vitest";
import { setAccessToken, getAccessToken, apiFetch } from "./client";

describe("client", () => {
  beforeEach(() => setAccessToken(null));

  it("stores and retrieves access token", () => {
    setAccessToken("tok123");
    expect(getAccessToken()).toBe("tok123");
  });

  it("sends Authorization header when token is set", async () => {
    setAccessToken("mytoken");
    const mockFetch = vi.fn().mockResolvedValue(new Response("{}", { status: 200 }));
    vi.stubGlobal("fetch", mockFetch);
    await apiFetch("/test");
    expect(mockFetch.mock.calls[0][1].headers["Authorization"]).toBe("Bearer mytoken");
    vi.unstubAllGlobals();
  });
});
```

- [ ] Run test:

```bash
cd mediator-web
npx vitest run src/api/client.test.ts
```

Expected: 2 tests PASS

- [ ] Commit:

```bash
git add mediator-web/src/api/
git commit -m "feat(web): add API client with JWT injection and auto-refresh"
```

---

### Task 2: Auth context

**Files:**
- Create: `mediator-web/src/context/AuthContext.tsx`
- Test: `mediator-web/src/context/AuthContext.test.tsx`

- [ ] Write failing test in `AuthContext.test.tsx`:

```typescript
import { describe, it, expect, vi } from "vitest";
import { renderHook, act } from "@testing-library/react";
import { AuthProvider, useAuth } from "./AuthContext";

describe("AuthContext", () => {
  it("starts unauthenticated", () => {
    const { result } = renderHook(() => useAuth(), {
      wrapper: AuthProvider,
    });
    expect(result.current.isAuthenticated).toBe(false);
    expect(result.current.userId).toBeNull();
  });

  it("login sets authenticated state", async () => {
    const { result } = renderHook(() => useAuth(), {
      wrapper: AuthProvider,
    });
    act(() => result.current.login("tok123", "user-abc"));
    expect(result.current.isAuthenticated).toBe(true);
    expect(result.current.userId).toBe("user-abc");
  });

  it("logout clears state", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response("{}", { status: 204 })));
    const { result } = renderHook(() => useAuth(), { wrapper: AuthProvider });
    act(() => result.current.login("tok123", "user-abc"));
    await act(() => result.current.logout());
    expect(result.current.isAuthenticated).toBe(false);
    vi.unstubAllGlobals();
  });
});
```

- [ ] Run test to confirm it fails.

- [ ] Create `mediator-web/src/context/AuthContext.tsx`:

```typescript
import {
  createContext,
  useContext,
  useState,
  useCallback,
  type ReactNode,
} from "react";
import { setAccessToken, apiFetch } from "../api/client";

interface AuthState {
  isAuthenticated: boolean;
  userId: string | null;
  login: (accessToken: string, userId: string) => void;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthState | null>(null);

function parseUserId(token: string): string | null {
  try {
    const payload = JSON.parse(atob(token.split(".")[1]));
    return payload.sub ?? null;
  } catch {
    return null;
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [userId, setUserId] = useState<string | null>(null);

  const login = useCallback((accessToken: string, uid: string) => {
    setAccessToken(accessToken);
    setUserId(uid);
  }, []);

  const logout = useCallback(async () => {
    await apiFetch("/auth/logout", { method: "POST" });
    setAccessToken(null);
    setUserId(null);
  }, []);

  return (
    <AuthContext.Provider
      value={{ isAuthenticated: !!userId, userId, login, logout }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth must be used inside AuthProvider");
  return ctx;
}
```

- [ ] Run test:

```bash
cd mediator-web
npx vitest run src/context/AuthContext.test.tsx
```

Expected: 3 tests PASS

- [ ] Commit:

```bash
git add mediator-web/src/context/
git commit -m "feat(web): add AuthContext — login/logout state management"
```

---

### Task 3: Protected route + router updates

**Files:**
- Create: `mediator-web/src/components/RequireAuth.tsx`
- Modify: `mediator-web/src/App.tsx`

- [ ] Create `RequireAuth.tsx`:

```typescript
import { Navigate, useLocation } from "react-router-dom";
import { useAuth } from "../context/AuthContext";
import type { ReactNode } from "react";

export function RequireAuth({ children }: { children: ReactNode }) {
  const { isAuthenticated } = useAuth();
  const location = useLocation();
  if (!isAuthenticated)
    return <Navigate to={`/login?redirect=${encodeURIComponent(location.pathname)}`} replace />;
  return <>{children}</>;
}
```

- [ ] Read the existing `App.tsx` to understand current routing, then add new routes:

```bash
cat mediator-web/src/App.tsx
```

- [ ] Add `AuthProvider` wrapper and new routes to `App.tsx`. Wrap existing routes with `AuthProvider`, add:

```typescript
import { AuthProvider } from "./context/AuthContext";
import { RequireAuth } from "./components/RequireAuth";
import { Login } from "./pages/Login";
import { AuthMagic } from "./pages/AuthMagic";
import { Dashboard } from "./pages/Dashboard";
import { InvitePage } from "./pages/InvitePage";
import { ProjectPage } from "./pages/ProjectPage";
import { ProfilePage } from "./pages/ProfilePage";

// Inside the router, add:
<Route path="/login" element={<Login />} />
<Route path="/auth/magic" element={<AuthMagic />} />
<Route path="/invite/:token" element={<RequireAuth><InvitePage /></RequireAuth>} />
<Route path="/dashboard" element={<RequireAuth><Dashboard /></RequireAuth>} />
<Route path="/project" element={<RequireAuth><ProjectPage /></RequireAuth>} />
<Route path="/profile" element={<RequireAuth><ProfilePage /></RequireAuth>} />
```

Wrap the whole router tree with `<AuthProvider>`.

- [ ] Commit:

```bash
git add mediator-web/src/
git commit -m "feat(web): add RequireAuth guard and new routes"
```

---

### Task 4: Login page

**Files:**
- Create: `mediator-web/src/pages/Login.tsx`
- Test: `mediator-web/src/pages/Login.test.tsx`

- [ ] Write failing test in `Login.test.tsx`:

```typescript
import { describe, it, expect, vi } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { Login } from "./Login";

vi.mock("../api/client", () => ({
  apiFetch: vi.fn().mockResolvedValue(new Response("{}", { status: 200 })),
}));

describe("Login", () => {
  it("renders email input and submit button", () => {
    render(<MemoryRouter><Login /></MemoryRouter>);
    expect(screen.getByRole("textbox", { name: /email/i })).toBeInTheDocument();
    expect(screen.getByRole("button")).toBeInTheDocument();
  });

  it("shows confirmation message after submit", async () => {
    render(<MemoryRouter><Login /></MemoryRouter>);
    fireEvent.change(screen.getByRole("textbox", { name: /email/i }), {
      target: { value: "user@test.com" },
    });
    fireEvent.click(screen.getByRole("button"));
    await waitFor(() =>
      expect(screen.getByText(/check your email/i)).toBeInTheDocument()
    );
  });
});
```

- [ ] Create `mediator-web/src/pages/Login.tsx`:

```typescript
import { useState } from "react";
import { apiFetch } from "../api/client";

export function Login() {
  const [email, setEmail] = useState("");
  const [sent, setSent] = useState(false);
  const [error, setError] = useState("");

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError("");
    const res = await apiFetch("/auth/magic-link", {
      method: "POST",
      body: JSON.stringify({ email }),
    });
    if (res.ok) {
      setSent(true);
    } else {
      setError("Something went wrong. Please try again.");
    }
  }

  if (sent) {
    return (
      <div>
        <h1>Check your email</h1>
        <p>We sent a sign-in link to <strong>{email}</strong>. It expires in 15 minutes.</p>
      </div>
    );
  }

  return (
    <div>
      <h1>Sign in</h1>
      <form onSubmit={handleSubmit}>
        <label htmlFor="email">Email</label>
        <input
          id="email"
          type="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          required
          autoFocus
        />
        <button type="submit">Send sign-in link</button>
      </form>
      {error && <p role="alert">{error}</p>}
    </div>
  );
}
```

- [ ] Run test:

```bash
cd mediator-web
npx vitest run src/pages/Login.test.tsx
```

Expected: 2 tests PASS

- [ ] Commit:

```bash
git add mediator-web/src/pages/Login.tsx mediator-web/src/pages/Login.test.tsx
git commit -m "feat(web): add Login page with magic link form"
```

---

### Task 5: AuthMagic callback handler

**Files:**
- Create: `mediator-web/src/pages/AuthMagic.tsx`

- [ ] Create `mediator-web/src/pages/AuthMagic.tsx`:

```typescript
import { useEffect, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { apiFetch } from "../api/client";
import { useAuth } from "../context/AuthContext";

export function AuthMagic() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { login } = useAuth();
  const [error, setError] = useState("");

  useEffect(() => {
    const token = searchParams.get("token");
    if (!token) { setError("Invalid link."); return; }

    apiFetch(`/auth/magic?token=${token}`)
      .then(async (res) => {
        if (!res.ok) { setError("Link is invalid or expired."); return; }
        const { accessToken } = await res.json();
        const payload = JSON.parse(atob(accessToken.split(".")[1]));
        login(accessToken, payload.sub);
        const redirect = searchParams.get("redirect") ?? "/dashboard";
        navigate(redirect, { replace: true });
      })
      .catch(() => setError("Something went wrong."));
  }, []);

  if (error) return <p role="alert">{error}</p>;
  return <p>Signing you in…</p>;
}
```

- [ ] Commit:

```bash
git add mediator-web/src/pages/AuthMagic.tsx
git commit -m "feat(web): add AuthMagic handler — validates token and redirects to dashboard"
```

---

### Task 6: Dashboard page

**Files:**
- Create: `mediator-web/src/pages/Dashboard.tsx`
- Create: `mediator-web/src/api/relationships.ts`

- [ ] Create `mediator-web/src/api/relationships.ts`:

```typescript
import { apiFetch } from "./client";

export interface ActiveRelationship {
  relationshipId: string;
  status: string;
  roundCount: number;
}

export async function getActiveRelationship(): Promise<ActiveRelationship | null> {
  const res = await apiFetch("/relationships/active");
  if (res.status === 404) return null;
  if (!res.ok) throw new Error("Failed to load relationship");
  return res.json();
}

export async function createInvite(): Promise<{ inviteToken: string; inviteExpiresAt: string }> {
  const res = await apiFetch("/relationships", { method: "POST" });
  if (!res.ok) throw new Error(await res.text());
  return res.json();
}

export async function createSession(): Promise<{ sessionId: string; tokenA: string; tokenB: string; roundNumber: number }> {
  const res = await apiFetch("/sessions", { method: "POST" });
  if (!res.ok) throw new Error("Failed to create session");
  return res.json();
}
```

- [ ] Create `mediator-web/src/pages/Dashboard.tsx`:

```typescript
import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  getActiveRelationship,
  createInvite,
  createSession,
  type ActiveRelationship,
} from "../api/relationships";

export function Dashboard() {
  const [rel, setRel] = useState<ActiveRelationship | null | undefined>(undefined);
  const [inviteUrl, setInviteUrl] = useState("");
  const [loading, setLoading] = useState(false);
  const navigate = useNavigate();

  useEffect(() => {
    getActiveRelationship().then(setRel);
  }, []);

  async function handleCreateInvite() {
    const { inviteToken } = await createInvite();
    const url = `${window.location.origin}/invite/${inviteToken}`;
    setInviteUrl(url);
    setRel(await getActiveRelationship());
  }

  async function handleStartSession() {
    setLoading(true);
    const { tokenA } = await createSession();
    navigate(`/coaching?token=${tokenA}`);
  }

  if (rel === undefined) return <p>Loading…</p>;

  if (rel === null) {
    return (
      <div>
        <h1>Your mediation space</h1>
        <p>Invite your partner to start.</p>
        {inviteUrl ? (
          <div>
            <p>Share this link with your partner:</p>
            <input readOnly value={inviteUrl} onClick={(e) => (e.target as HTMLInputElement).select()} />
            <button onClick={() => navigator.clipboard.writeText(inviteUrl)}>Copy</button>
            <p>Waiting for them to accept…</p>
          </div>
        ) : (
          <button onClick={handleCreateInvite}>Create invite link</button>
        )}
      </div>
    );
  }

  if (rel.status === "Pending") {
    return (
      <div>
        <h1>Waiting for partner</h1>
        <p>Your partner hasn't accepted the invite yet.</p>
      </div>
    );
  }

  return (
    <div>
      <h1>Your project</h1>
      <p>Rounds completed: {rel.roundCount}</p>
      <button onClick={handleStartSession} disabled={loading}>
        {loading ? "Starting…" : "Start new round"}
      </button>
      <br />
      <a href="/project">View full history</a>
      {" · "}
      <a href="/profile">My profile wiki</a>
    </div>
  );
}
```

- [ ] Commit:

```bash
git add mediator-web/src/pages/Dashboard.tsx mediator-web/src/api/relationships.ts
git commit -m "feat(web): add Dashboard page — invite, wait, start session flow"
```

---

### Task 7: Invite acceptance page

**Files:**
- Create: `mediator-web/src/pages/InvitePage.tsx`

- [ ] Create `mediator-web/src/pages/InvitePage.tsx`:

```typescript
import { useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { apiFetch } from "../api/client";

export function InvitePage() {
  const { token } = useParams<{ token: string }>();
  const navigate = useNavigate();
  const [status, setStatus] = useState<"idle" | "loading" | "error">("idle");
  const [errorMsg, setErrorMsg] = useState("");

  async function handleAccept() {
    setStatus("loading");
    const res = await apiFetch(`/relationships/accept/${token}`, { method: "POST" });
    if (res.ok) {
      navigate("/dashboard", { replace: true });
    } else {
      const data = await res.json().catch(() => ({}));
      setErrorMsg(data.error ?? "Could not accept invite. The link may have expired.");
      setStatus("error");
    }
  }

  return (
    <div>
      <h1>You've been invited</h1>
      <p>Your partner has invited you to a private mediation project.</p>
      {status === "error" && <p role="alert">{errorMsg}</p>}
      <button onClick={handleAccept} disabled={status === "loading"}>
        {status === "loading" ? "Accepting…" : "Accept invitation"}
      </button>
    </div>
  );
}
```

- [ ] Commit:

```bash
git add mediator-web/src/pages/InvitePage.tsx
git commit -m "feat(web): add InvitePage — accepts relationship invite"
```

---

### Task 8: Project timeline page

**Files:**
- Create: `mediator-web/src/pages/ProjectPage.tsx`
- Create: `mediator-web/src/api/project.ts`

- [ ] Create `mediator-web/src/api/project.ts`:

```typescript
import { apiFetch } from "./client";

export interface SessionSummary {
  sessionId: string;
  roundNumber: number;
  status: string;
  createdAt: string;
  agreement?: string;
}

export async function getProjectSessions(): Promise<SessionSummary[]> {
  const relRes = await apiFetch("/relationships/active");
  if (!relRes.ok) return [];
  const rel = await relRes.json();
  const res = await apiFetch(`/sessions?relationshipId=${rel.relationshipId}`);
  if (!res.ok) return [];
  return res.json();
}

export async function downloadProjectWiki(): Promise<void> {
  const res = await apiFetch("/wiki/project/download");
  if (!res.ok) return;
  const blob = await res.blob();
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "project-wiki.zip";
  a.click();
  URL.revokeObjectURL(url);
}
```

Note: `GET /sessions?relationshipId=` is a new endpoint needed in `SessionsController` — add it in this task.

- [ ] Add `GetByRelationship` to `SessionsController.cs` in mediator-api:

```csharp
[HttpGet, Authorize]
public async Task<IActionResult> GetByRelationship([FromQuery] Guid relationshipId)
{
    var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);
    var rel = await _relationships.GetActiveAsync(userId);
    if (rel is null || rel.Id != relationshipId) return Forbid();
    var sessions = rel.Sessions
        .OrderBy(s => s.RoundNumber)
        .Select(s => new
        {
            sessionId = s.Id,
            roundNumber = s.RoundNumber,
            status = s.Status.ToString(),
            createdAt = s.CreatedAt,
        });
    return Ok(sessions);
}
```

- [ ] Create `mediator-web/src/pages/ProjectPage.tsx`:

```typescript
import { useEffect, useState } from "react";
import { getProjectSessions, downloadProjectWiki, type SessionSummary } from "../api/project";

export function ProjectPage() {
  const [sessions, setSessions] = useState<SessionSummary[]>([]);

  useEffect(() => { getProjectSessions().then(setSessions); }, []);

  return (
    <div>
      <h1>Our project</h1>
      <button onClick={downloadProjectWiki}>Download project wiki (Obsidian)</button>
      <h2>Session history</h2>
      {sessions.length === 0 && <p>No sessions yet.</p>}
      <ul>
        {sessions.map((s) => (
          <li key={s.sessionId}>
            <strong>Round {s.roundNumber}</strong> — {s.status} —{" "}
            {new Date(s.createdAt).toLocaleDateString()}
            {s.agreement && <span> · Agreement: {s.agreement}</span>}
          </li>
        ))}
      </ul>
      <a href="/dashboard">← Back to dashboard</a>
    </div>
  );
}
```

- [ ] Commit:

```bash
git add mediator-web/src/pages/ProjectPage.tsx mediator-web/src/api/project.ts
git add mediator-api/src/Mediator.Api/Controllers/SessionsController.cs
git commit -m "feat(web+api): add ProjectPage with session timeline and wiki download"
```

---

### Task 9: Profile page

**Files:**
- Create: `mediator-web/src/pages/ProfilePage.tsx`

- [ ] Create `mediator-web/src/pages/ProfilePage.tsx`:

```typescript
import { apiFetch } from "../api/client";

async function downloadProfileWiki(): Promise<void> {
  const res = await apiFetch("/wiki/profile/download");
  if (!res.ok) return;
  const blob = await res.blob();
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "profile-wiki.zip";
  a.click();
  URL.revokeObjectURL(url);
}

export function ProfilePage() {
  return (
    <div>
      <h1>My profile</h1>
      <p>
        Your personal wiki grows after each session — capturing your emotional patterns,
        needs, and values as the AI understands them.
      </p>
      <button onClick={downloadProfileWiki}>Download my profile wiki (Obsidian)</button>
      <p>
        <em>Import conversation history</em> coming soon (
        <a href="https://github.com/evgeniybal/peace-maker-bot/issues/22" target="_blank">
          issue #22
        </a>
        ).
      </p>
      <a href="/dashboard">← Back to dashboard</a>
    </div>
  );
}
```

- [ ] Commit:

```bash
git add mediator-web/src/pages/ProfilePage.tsx
git commit -m "feat(web): add ProfilePage with wiki download and issue #22 placeholder"
```

---

### Task 10: Final wiring + smoke test

- [ ] Run full frontend test suite:

```bash
cd mediator-web
npx vitest run
```

Expected: all tests PASS

- [ ] Start the dev server and manually verify the golden path:

```bash
cd mediator-web
npm run dev
```

1. Open `http://localhost:5173/login` — email form renders
2. Submit email → "Check your email" message appears
3. Navigate to `/dashboard` without auth → redirected to `/login`
4. Navigate to `/invite/fake-token` without auth → redirected to `/login`

- [ ] Fix any TypeScript errors:

```bash
cd mediator-web
npx tsc --noEmit
```

Expected: no errors

- [ ] Commit any fixes:

```bash
git add mediator-web/src/
git commit -m "feat(web): Plan C complete — auth, dashboard, invite, project, profile pages"
```

---

**Plan C complete. All three plans done.**

## Summary of what's been built

| Plan | Service | Delivers |
|---|---|---|
| A | mediator-api | Magic link auth, JWT, user accounts, relationship management |
| B | mediator-ai | Wiki generation from sessions, Obsidian vault files, AI context injection |
| C | mediator-web | Login, dashboard, invite, project timeline, profile pages |

**Coolify env vars to add before deploying:**
- `Jwt__Key` — random 64-char string
- `Email__ResendApiKey` — from resend.com
- `AppBaseUrl` — production frontend URL
- `WikiBasePath` — `/data/wikis` (or leave default)
