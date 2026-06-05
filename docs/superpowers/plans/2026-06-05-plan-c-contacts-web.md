# Plan C: Contacts/Sessions/Rounds — mediator-web Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the single-relationship dashboard with a contacts list → contact page (sessions with topics, rounds, results) → round flow; invite becomes a confirm-to-link screen.

**Architecture:** New pages `ContactsPage` (home) and `ContactPage`; existing token-based round flow (CoachingChat/Reports/JointChat) moves from `/session/:token` to `/round/:token` unchanged inside. New `RoundResults` page. `useWiki` re-pointed at contact-scoped endpoints. Spec: `docs/superpowers/specs/2026-06-05-contacts-sessions-rounds-design.md`.

**Tech Stack:** React 18 + TypeScript, react-router, Tailwind, Vitest + Testing Library.

**Build/test commands** (run from `mediator-web/`):
- Tests: `npx vitest run`
- Build: `npm run build`

**Styling conventions:** cards `bg-white rounded-3xl shadow-sm border border-slate-100 p-6`, primary buttons `bg-blue-600 hover:bg-blue-700 text-white rounded-2xl`, status chips with `bg-amber-50 text-amber-600` (pending) / `bg-green-50 text-green-600` (active). Copy in Russian. Follow Dashboard.tsx idioms (CopyButton component etc.).

---

### Task C1: API client — new surface

**Files:**
- Modify: `src/api/client.ts`

- [ ] **Step 1: Replace the Relationships/Sessions/Wiki sections** of the `api` object (Auth/Coaching/Reports/Joint/Profile entries stay, with renames noted):

```typescript
// Contacts
listContacts: () =>
  req<{
    contactId: string
    otherName: string | null
    status: string
    inviteToken: string | null
    awaitsMe: boolean
    activeSessionCount: number
  }[]>('/api/contacts'),
createContactInvite: () =>
  req<{ contactId: string; inviteToken: string; inviteExpiresAt: string }>(
    '/api/contacts', { method: 'POST' }),
getInviteInfo: (token: string) =>
  req<{ inviterName: string }>(`/api/contacts/invite/${token}`),
acceptInvite: (token: string) =>
  req<{ contactId: string; status: string }>(`/api/contacts/accept/${token}`, { method: 'POST' }),
getContact: (id: string) =>
  req<ContactDetail>(`/api/contacts/${id}`),

// Sessions (topics)
createSession: (contactId: string, topic: string) =>
  req<{ sessionId: string; roundId: string; myToken: string }>(
    `/api/contacts/${contactId}/sessions`,
    { method: 'POST', body: JSON.stringify({ topic }) }),
createNextRound: (sessionId: string) =>
  req<{ roundId: string; roundNumber: number; myToken: string }>(
    `/api/sessions/${sessionId}/rounds`, { method: 'POST' }),
resolveSession: (sessionId: string) =>
  req(`/api/sessions/${sessionId}/resolve`, { method: 'POST' }),

// Rounds (token-based; was "sessions")
createAnonymousRound: () =>
  req<{ roundId: string; tokenA: string; tokenB: string }>('/api/rounds/anonymous', { method: 'POST' }),
getRound: (token: string) =>
  req<{ displayName: string; roundStatus: string; isReady: boolean }>(`/api/rounds/${token}`),
setName: (token: string, displayName: string) =>
  req(`/api/rounds/${token}/name`, { method: 'PUT', body: JSON.stringify({ displayName }) }),
getRoundResults: (token: string) =>
  req<{
    roundNumber: number
    topic: string | null
    roundStatus: string
    personalReport: string | null
    sharedReport: string | null
    closing: string | null
    agreement: string | null
  }>(`/api/reports/${token}/results`),

// Wiki (contact-scoped download/status; rebuild stays user-scoped)
downloadWiki: (contactId: string) => `${BASE}/api/contacts/${contactId}/wiki/download`,
wikiStatus: (contactId: string) => req<{
  rebuilding: boolean
  progressDone: number | null
  progressTotal: number | null
  hasWiki: boolean
}>(`/api/contacts/${contactId}/wiki/status`),
rebuildWiki: () => req<{
  started: boolean
  total: number
  message?: string
  alreadyRunning?: boolean
}>('/api/wiki/rebuild', { method: 'POST' }),
```

Add the shared interface near `JointMsg`:

```typescript
export interface RoundSummary {
  roundId: string
  roundNumber: number
  status: string
  createdAt: string
  myToken: string | null
}

export interface SessionSummary {
  sessionId: string
  topic: string
  status: string
  createdAt: string
  roundCount: number
  lastActivityAt: string
  currentRound: (Omit<RoundSummary, 'createdAt'> & { startedByMe: boolean }) | null
  rounds: RoundSummary[]
}

export interface ContactDetail {
  contactId: string
  otherName: string | null
  status: string
  inviteToken: string | null
  sessions: SessionSummary[]
}
```

**Delete:** `getActiveRelationship`, `createRelationship`, `archiveRelationship`, `createAnonymousSession`, `getSession`, `listSessions`, old `acceptInvite` (replaced above), old `downloadWiki`/`wikiStatus` signatures. In `getCoachingDialog`'s return type rename `sessionStatus` → `roundStatus` (API renamed it in Plan A2).

- [ ] **Step 2:** `npx tsc --noEmit` — expect errors in pages still using deleted methods; they're fixed in C2–C6. Note them, don't fix here.

---

### Task C2: Routes + round flow rename

**Files:**
- Modify: `src/App.tsx`
- Modify: `src/pages/CoachingChat.tsx`, `WaitingRoom.tsx`, `Reports.tsx`, `JointChat.tsx`, `CreateSession.tsx` (only renamed identifiers/navigation paths inside)

- [ ] **Step 1: New `App.tsx` routes:**

```tsx
<Routes>
  {/* Public */}
  <Route path="/login" element={<Login />} />
  <Route path="/auth/magic" element={<AuthMagic />} />
  <Route path="/invite/:token" element={<InvitePage />} />

  {/* Round flow (token-based, no auth required) */}
  <Route path="/round/:token" element={<RoundPage />} />
  <Route path="/round/:token/waiting" element={<WaitingPage />} />
  <Route path="/round/:token/reports" element={<ReportsPage />} />
  <Route path="/round/:token/joint" element={<JointPage />} />
  <Route path="/round/:token/results" element={<RoundResultsPage />} />

  {/* Authenticated */}
  <Route path="/" element={<RequireAuth><ContactsPage /></RequireAuth>} />
  <Route path="/contacts/:id" element={<RequireAuth><ContactPage /></RequireAuth>} />
  <Route path="/profile" element={<RequireAuth><ProfilePage /></RequireAuth>} />
  <Route path="/start" element={<CreateSession />} />
</Routes>
```

(`/` now goes to ContactsPage when authed; Login redirects post-auth to `/`. Check `Login.tsx`/`AuthMagic.tsx`/`RequireAuth.tsx` for hardcoded `/dashboard` redirects → change to `/`. Keep a `<Route path="/dashboard" element={<Navigate to="/" replace />} />` alias.)

- [ ] **Step 2: Rename navigations inside round-flow pages:** grep `'/session/` across `src/` — every `navigate(\`/session/${token}...\`)` becomes `/round/...`. In `CoachingChat`/`Reports`/`JointChat`/`WaitingRoom` rename `sessionStatus` → `roundStatus` where the API response is consumed, and `api.createAnonymousSession()` → `api.createAnonymousRound()` in `CreateSession.tsx` (field `tokenA` unchanged). The "return to dashboard" links in JointChat → `to="/"`.

- [ ] **Step 3:** `npx tsc --noEmit` — remaining errors should only mention ContactsPage/ContactPage/RoundResults (C3–C5) and Dashboard/ProjectPage (deleted in C3/C4).

---

### Task C3: ContactsPage (home)

**Files:**
- Create: `src/pages/ContactsPage.tsx`
- Delete: `src/pages/Dashboard.tsx`
- Test: `tests/ContactsPage.test.tsx`

- [ ] **Step 1: Write failing test:**

```tsx
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { ContactsPage } from '../src/pages/ContactsPage'
import { api } from '../src/api/client'

vi.mock('../src/api/client', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    api: {
      listContacts: vi.fn(),
      createContactInvite: vi.fn(),
      getProfile: vi.fn().mockResolvedValue({ name: 'Ольга', gender: null }),
    },
  }
})

const mocked = vi.mocked(api)

describe('ContactsPage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('renders contacts with awaitsMe badge', async () => {
    mocked.listContacts.mockResolvedValue([
      { contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null, awaitsMe: true, activeSessionCount: 1 },
      { contactId: 'c2', otherName: null, status: 'Pending', inviteToken: 'tok-2', awaitsMe: false, activeSessionCount: 0 },
    ])
    render(<MemoryRouter><ContactsPage /></MemoryRouter>)
    await waitFor(() => expect(screen.getByText('Эдуард')).toBeInTheDocument())
    expect(screen.getByText(/ждёт тебя/i)).toBeInTheDocument()
    expect(screen.getByText(/ждём принятия/i)).toBeInTheDocument()
  })

  it('shows empty state with add-contact button', async () => {
    mocked.listContacts.mockResolvedValue([])
    render(<MemoryRouter><ContactsPage /></MemoryRouter>)
    await waitFor(() =>
      expect(screen.getByRole('button', { name: /добавить контакта/i })).toBeInTheDocument())
  })
})
```

(Adapt the mock pattern to whatever `tests/CreateSession.test.tsx` already does — reuse its AuthProvider wrapper if ContactsPage consumes auth context via AppLayout.)

- [ ] **Step 2: Run** `npx vitest run tests/ContactsPage.test.tsx` → FAIL.

- [ ] **Step 3: Implement `ContactsPage.tsx`:**

```tsx
import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import { AppLayout } from '../components/AppLayout'

interface ContactItem {
  contactId: string
  otherName: string | null
  status: string
  inviteToken: string | null
  awaitsMe: boolean
  activeSessionCount: number
}

function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  return (
    <button
      onClick={() => { navigator.clipboard.writeText(text); setCopied(true); setTimeout(() => setCopied(false), 2000) }}
      className={`text-xs px-3 py-1.5 rounded-lg font-medium transition-all ${copied ? 'bg-green-100 text-green-700' : 'bg-slate-100 hover:bg-slate-200 text-slate-600'}`}
    >
      {copied ? '✓ Скопировано' : 'Копировать'}
    </button>
  )
}

export function ContactsPage() {
  const [contacts, setContacts] = useState<ContactItem[] | undefined>(undefined)
  const [creating, setCreating] = useState(false)

  function refresh() { api.listContacts().then(setContacts) }
  useEffect(refresh, [])

  async function handleAddContact() {
    setCreating(true)
    try { await api.createContactInvite(); refresh() } finally { setCreating(false) }
  }

  if (contacts === undefined) {
    return (
      <AppLayout>
        <div className="flex items-center justify-center py-20">
          <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
        </div>
      </AppLayout>
    )
  }

  const hasPendingInvite = contacts.some(c => c.status === 'Pending')

  return (
    <AppLayout>
      <div className="space-y-6">
        <div className="flex items-center justify-between">
          <div>
            <h1 className="text-2xl font-bold text-slate-800">Контакты</h1>
            <p className="text-slate-500 text-sm mt-1">Люди, с которыми вы ведёте медиацию</p>
          </div>
          {!hasPendingInvite && (
            <button
              onClick={handleAddContact}
              disabled={creating}
              className="bg-blue-600 hover:bg-blue-700 text-white px-4 py-2.5 rounded-2xl font-medium text-sm transition-all disabled:opacity-50 shadow-sm shadow-blue-200"
            >
              + Добавить контакта
            </button>
          )}
        </div>

        {contacts.length === 0 && (
          <div className="bg-white rounded-3xl shadow-sm border border-slate-100 p-8 text-center space-y-3">
            <p className="text-slate-500">Пока никого нет.</p>
            <button
              onClick={handleAddContact}
              disabled={creating}
              className="bg-blue-600 hover:bg-blue-700 text-white px-5 py-3 rounded-2xl font-medium text-sm transition-all disabled:opacity-50"
            >
              Добавить контакта
            </button>
          </div>
        )}

        <div className="space-y-3">
          {contacts.map(c => c.status === 'Pending' ? (
            <div key={c.contactId} className="bg-white rounded-3xl shadow-sm border border-slate-100 p-5 space-y-3">
              <div className="flex items-center justify-between">
                <span className="font-medium text-slate-800">Приглашение отправлено</span>
                <span className="text-xs px-2.5 py-1 rounded-full bg-amber-50 text-amber-600 font-medium">ждём принятия</span>
              </div>
              <div className="bg-slate-50 rounded-2xl px-4 py-3 flex items-center justify-between gap-3">
                <span className="font-mono text-xs text-slate-500 break-all">
                  {`${window.location.origin}/invite/${c.inviteToken}`}
                </span>
                <CopyButton text={`${window.location.origin}/invite/${c.inviteToken}`} />
              </div>
              <p className="text-xs text-slate-400">Перешлите ссылку любым способом — Telegram, WhatsApp, почта. Действует 72 часа.</p>
            </div>
          ) : (
            <Link
              key={c.contactId}
              to={`/contacts/${c.contactId}`}
              className="block bg-white rounded-3xl shadow-sm border border-slate-100 p-5 hover:shadow-md transition-shadow"
            >
              <div className="flex items-center justify-between">
                <div className="flex items-center gap-3">
                  <div className="w-10 h-10 bg-blue-50 rounded-2xl flex items-center justify-center font-semibold text-blue-600">
                    {(c.otherName ?? '?').charAt(0).toUpperCase()}
                  </div>
                  <div>
                    <span className="font-medium text-slate-800">{c.otherName ?? 'Без имени'}</span>
                    <p className="text-xs text-slate-400 mt-0.5">
                      {c.activeSessionCount > 0 ? `Активных сессий: ${c.activeSessionCount}` : 'Нет активных сессий'}
                    </p>
                  </div>
                </div>
                {c.awaitsMe && (
                  <span className="text-xs px-2.5 py-1 rounded-full bg-blue-600 text-white font-medium animate-pulse">
                    ждёт тебя
                  </span>
                )}
              </div>
            </Link>
          ))}
        </div>
      </div>
    </AppLayout>
  )
}
```

- [ ] **Step 4: Run test** → PASS. **Step 5: Delete `Dashboard.tsx`**, fix any imports. **Step 6: Commit:**

```bash
git add -A
git commit -m "feat(web): contacts list home page"
```

---

### Task C4: ContactPage (sessions + rounds + wiki)

**Files:**
- Create: `src/pages/ContactPage.tsx`
- Modify: `src/hooks/useWiki.ts` (contactId param)
- Delete: `src/pages/ProjectPage.tsx`
- Modify: `src/pages/ProfilePage.tsx` (drop unified-vault buttons; keep persona-only download `GET /api/wiki/profile/download` + rebuild button via useWiki-less direct calls — see Step 4)
- Test: `tests/ContactPage.test.tsx`

- [ ] **Step 1: Failing test:**

```tsx
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { ContactPage } from '../src/pages/ContactPage'
import { api } from '../src/api/client'

vi.mock('../src/api/client', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    api: {
      getContact: vi.fn(),
      wikiStatus: vi.fn().mockResolvedValue({ rebuilding: false, progressDone: null, progressTotal: null, hasWiki: false }),
    },
  }
})
const mocked = vi.mocked(api)

function renderAt(id: string) {
  return render(
    <MemoryRouter initialEntries={[`/contacts/${id}`]}>
      <Routes><Route path="/contacts/:id" element={<ContactPage />} /></Routes>
    </MemoryRouter>
  )
}

describe('ContactPage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('shows sessions with statuses and a join button when a round awaits me', async () => {
    mocked.getContact.mockResolvedValue({
      contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
      sessions: [{
        sessionId: 's1', topic: 'Уборка', status: 'Active', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05',
        currentRound: { roundId: 'r1', roundNumber: 1, status: 'Waiting', myToken: 'tok', startedByMe: false },
        rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Waiting', createdAt: '2026-06-05', myToken: 'tok' }],
      }],
    })
    renderAt('c1')
    await waitFor(() => expect(screen.getByText('Уборка')).toBeInTheDocument())
    expect(screen.getByText(/присоединиться/i)).toBeInTheDocument()
  })

  it('completed round shows results link', async () => {
    mocked.getContact.mockResolvedValue({
      contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
      sessions: [{
        sessionId: 's1', topic: 'Уборка', status: 'Resolved', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null,
        rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Agreed', createdAt: '2026-06-05', myToken: 'tok' }],
      }],
    })
    renderAt('c1')
    await waitFor(() => expect(screen.getByText(/итоги раунда/i)).toBeInTheDocument())
  })
})
```

- [ ] **Step 2: Run** → FAIL. **Step 3: Implement `ContactPage.tsx`:**

```tsx
import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, ContactDetail, SessionSummary } from '../api/client'
import { AppLayout } from '../components/AppLayout'
import { useWiki } from '../hooks/useWiki'

// Where to send the user for an in-progress round, by its status.
function roundPath(token: string, status: string): string {
  if (status === 'JointSession') return `/round/${token}/joint`
  if (status === 'ReportsReady') return `/round/${token}/reports`
  return `/round/${token}`
}

const ROUND_STATUS_LABEL: Record<string, string> = {
  Waiting: 'Коучинг',
  Synthesizing: 'Синтез…',
  ReportsReady: 'Отчёты готовы',
  JointSession: 'Совместная сессия',
  Agreed: 'Завершён',
  Failed: 'Ошибка синтеза',
}

function SessionCard({ session, otherName, onNewRound, onResolve }: {
  session: SessionSummary
  otherName: string
  onNewRound: (sessionId: string) => void
  onResolve: (sessionId: string) => void
}) {
  const cur = session.currentRound
  const lastRound = session.rounds[session.rounds.length - 1]
  const canContinue = cur?.myToken
  const awaitsMe = cur && !cur.startedByMe && cur.status === 'Waiting'

  return (
    <div className="bg-white rounded-3xl shadow-sm border border-slate-100 p-5 space-y-3">
      <div className="flex items-center justify-between">
        <div>
          <h3 className="font-semibold text-slate-800">{session.topic}</h3>
          <p className="text-xs text-slate-400 mt-0.5">Раундов: {session.roundCount}</p>
        </div>
        <span className={`text-xs px-2.5 py-1 rounded-full font-medium ${
          session.status === 'Active' ? 'bg-blue-50 text-blue-600' : 'bg-green-50 text-green-600'}`}>
          {session.status === 'Active' ? 'Активна' : 'Решена'}
        </span>
      </div>

      {cur && canContinue && (
        <div className="bg-blue-50 rounded-2xl p-4 flex items-center justify-between">
          <div>
            <p className="text-sm font-medium text-blue-800">
              Раунд {cur.roundNumber} — {ROUND_STATUS_LABEL[cur.status] ?? cur.status}
            </p>
            {awaitsMe && (
              <p className="text-xs text-blue-500 mt-0.5">{otherName} приглашает обсудить эту тему</p>
            )}
          </div>
          <Link
            to={roundPath(cur.myToken!, cur.status)}
            className="bg-blue-600 hover:bg-blue-700 text-white px-4 py-2 rounded-xl text-sm font-medium transition-all"
          >
            {awaitsMe ? 'Присоединиться' : 'Продолжить'} →
          </Link>
        </div>
      )}

      {/* Round history with results for completed rounds */}
      <div className="space-y-1.5">
        {session.rounds.filter(r => r.status === 'Agreed').map(r => (
          <div key={r.roundId} className="flex items-center justify-between text-sm py-1.5 px-3 bg-slate-50 rounded-xl">
            <span className="text-slate-600">Раунд {r.roundNumber} · завершён</span>
            {r.myToken && (
              <Link to={`/round/${r.myToken}/results`} className="text-blue-600 hover:text-blue-700 font-medium text-xs">
                Итоги раунда →
              </Link>
            )}
          </div>
        ))}
      </div>

      {session.status === 'Active' && !cur && (
        <div className="flex gap-2">
          {lastRound && (lastRound.status === 'Agreed' || lastRound.status === 'Failed') && (
            <button
              onClick={() => onNewRound(session.sessionId)}
              className="flex-1 bg-blue-600 hover:bg-blue-700 text-white py-2.5 rounded-2xl text-sm font-medium transition-all"
            >
              Новый раунд
            </button>
          )}
          <button
            onClick={() => onResolve(session.sessionId)}
            className="flex-1 border border-green-200 hover:bg-green-50 text-green-600 py-2.5 rounded-2xl text-sm font-medium transition-all"
          >
            Тема решена
          </button>
        </div>
      )}
    </div>
  )
}

export function ContactPage() {
  const { id } = useParams<{ id: string }>()
  const [contact, setContact] = useState<ContactDetail | undefined>(undefined)
  const [newTopic, setNewTopic] = useState('')
  const [showTopicInput, setShowTopicInput] = useState(false)
  const [busy, setBusy] = useState(false)
  const navigate = useNavigate()
  const { wikiMsg, rebuilding, hasWiki, handleRebuild, handleDownload } = useWiki(id!)

  function refresh() { api.getContact(id!).then(setContact) }
  useEffect(refresh, [id])

  async function handleCreateSession() {
    if (!newTopic.trim()) return
    setBusy(true)
    try {
      const { myToken } = await api.createSession(id!, newTopic.trim())
      navigate(`/round/${myToken}`)
    } finally { setBusy(false) }
  }

  async function handleNewRound(sessionId: string) {
    setBusy(true)
    try {
      const { myToken } = await api.createNextRound(sessionId)
      navigate(`/round/${myToken}`)
    } catch { refresh() } finally { setBusy(false) }
  }

  async function handleResolve(sessionId: string) {
    if (!window.confirm('Отметить тему решённой? Новые раунды по ней будут недоступны.')) return
    await api.resolveSession(sessionId).catch(() => undefined)
    refresh()
  }

  if (!contact) {
    return (
      <AppLayout>
        <div className="flex items-center justify-center py-20">
          <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
        </div>
      </AppLayout>
    )
  }

  const name = contact.otherName ?? 'Контакт'

  return (
    <AppLayout>
      <div className="space-y-6">
        <div className="flex items-center justify-between">
          <div>
            <Link to="/" className="text-xs text-slate-400 hover:text-slate-600">← Контакты</Link>
            <h1 className="text-2xl font-bold text-slate-800 mt-1">{name}</h1>
          </div>
          {!showTopicInput && (
            <button
              onClick={() => setShowTopicInput(true)}
              className="bg-blue-600 hover:bg-blue-700 text-white px-4 py-2.5 rounded-2xl font-medium text-sm transition-all shadow-sm shadow-blue-200"
            >
              + Новая сессия
            </button>
          )}
        </div>

        {showTopicInput && (
          <div className="bg-white rounded-3xl shadow-sm border border-slate-100 p-5 space-y-3">
            <label className="text-sm font-medium text-slate-700">Тема для обсуждения</label>
            <input
              autoFocus
              value={newTopic}
              onChange={e => setNewTopic(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && handleCreateSession()}
              maxLength={200}
              placeholder="Например: уборка, планы на отпуск…"
              className="w-full border border-slate-200 rounded-2xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-200"
            />
            <div className="flex gap-2">
              <button
                onClick={handleCreateSession}
                disabled={busy || !newTopic.trim()}
                className="flex-1 bg-blue-600 hover:bg-blue-700 text-white py-2.5 rounded-2xl text-sm font-medium transition-all disabled:opacity-50"
              >
                {busy ? 'Создаём…' : 'Начать сессию'}
              </button>
              <button
                onClick={() => { setShowTopicInput(false); setNewTopic('') }}
                className="px-4 border border-slate-200 hover:bg-slate-50 text-slate-500 rounded-2xl text-sm transition-all"
              >
                Отмена
              </button>
            </div>
          </div>
        )}

        {contact.sessions.length === 0 && !showTopicInput && (
          <div className="bg-white rounded-3xl shadow-sm border border-slate-100 p-8 text-center">
            <p className="text-slate-500 text-sm">Сессий пока не было. Начните первую — выберите тему, которую хотите обсудить с {name}.</p>
          </div>
        )}

        <div className="space-y-3">
          {contact.sessions.map(s => (
            <SessionCard
              key={s.sessionId}
              session={s}
              otherName={name}
              onNewRound={handleNewRound}
              onResolve={handleResolve}
            />
          ))}
        </div>

        {/* Pair wiki */}
        <div className="bg-white rounded-3xl shadow-sm border border-slate-100 p-5 space-y-3">
          <h3 className="font-semibold text-slate-800 text-sm">Вики пары</h3>
          {wikiMsg && <p className="text-xs text-slate-500">{wikiMsg}</p>}
          <div className="flex gap-2">
            <button
              onClick={handleDownload}
              disabled={rebuilding || !hasWiki}
              className="flex-1 border border-slate-200 hover:bg-slate-50 text-slate-600 py-2.5 rounded-2xl text-sm font-medium transition-all disabled:opacity-50"
            >
              Скачать вики
            </button>
            <button
              onClick={handleRebuild}
              disabled={rebuilding}
              className="flex-1 border border-slate-200 hover:bg-slate-50 text-slate-600 py-2.5 rounded-2xl text-sm font-medium transition-all disabled:opacity-50"
            >
              {rebuilding ? 'Пересоздаётся…' : 'Пересоздать вики'}
            </button>
          </div>
        </div>
      </div>
    </AppLayout>
  )
}
```

- [ ] **Step 4: Update `useWiki.ts`** — signature `useWiki(contactId: string)`; internally `api.wikiStatus(contactId)`, `api.downloadWiki(contactId)`; expose `hasWiki` in the returned object (it already tracks it internally — read the current hook first and keep its polling/confirm/409 logic byte-for-byte where possible). `ProfilePage.tsx`: remove the unified-vault buttons + useWiki usage; keep persona-only download (`GET /api/wiki/profile/download` — direct fetch with auth header, as it does today) and remove the rebuild button (rebuild lives on the contact page now; it's user-scoped server-side but contextually belongs where the vault is). Delete `ProjectPage.tsx` and its route imports.

- [ ] **Step 5: Run tests** → PASS. **Step 6: Commit:**

```bash
git add -A
git commit -m "feat(web): contact page — topic sessions, rounds, results links, pair wiki"
```

---

### Task C5: InvitePage confirm screen + RoundResults page

**Files:**
- Rewrite: `src/pages/InvitePage.tsx` (read current version first — keep its login-redirect mechanics)
- Create: `src/pages/RoundResults.tsx`
- Test: `tests/InvitePage.test.tsx`

- [ ] **Step 1: Failing test for invite confirm:**

```tsx
// Mock api.getInviteInfo → { inviterName: 'Ольга' } and an authed context;
// assert the screen shows 'Ольга приглашает' and a 'Подтвердить' button;
// clicking it calls api.acceptInvite and navigates to /contacts/{id}.
// Follow the AuthProvider mock pattern from tests/CreateSession.test.tsx.
it('shows inviter name and confirms link', async () => {
  mocked.getInviteInfo.mockResolvedValue({ inviterName: 'Ольга' })
  mocked.acceptInvite.mockResolvedValue({ contactId: 'c1', status: 'Active' })
  renderInviteAt('/invite/tok-1')
  await waitFor(() => expect(screen.getByText(/Ольга приглашает/)).toBeInTheDocument())
  await userEvent.click(screen.getByRole('button', { name: /подтвердить/i }))
  await waitFor(() => expect(mocked.acceptInvite).toHaveBeenCalledWith('tok-1'))
})
```

- [ ] **Step 2: Rewrite `InvitePage.tsx`:** flow = on mount `api.getInviteInfo(token)` (anonymous endpoint — works before login): show «**{inviterName}** приглашает вас создать связь для медиации» + explanation card. If NOT authed → button «Войти и подтвердить» leading to the existing magic-link login with redirect back to `/invite/{token}` (preserve the current redirect mechanism — read the old file). If authed → button «Подтвердить» → `api.acceptInvite(token)` → navigate(`/contacts/${contactId}`). Error states: `invite_expired` → «Ссылка истекла — попросите новое приглашение», `invite_self` → «Это ваша собственная ссылка», `invite_not_found` → «Приглашение не найдено».

- [ ] **Step 3: Create `RoundResults.tsx`:**

```tsx
import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api/client'

interface Results {
  roundNumber: number
  topic: string | null
  roundStatus: string
  personalReport: string | null
  sharedReport: string | null
  closing: string | null
  agreement: string | null
}

const SECTIONS: { key: keyof Results; title: string }[] = [
  { key: 'personalReport', title: 'Мой отчёт' },
  { key: 'sharedReport', title: 'Совместный отчёт' },
  { key: 'closing', title: 'Итоги и советы ИИ' },
  { key: 'agreement', title: 'Соглашение' },
]

export function RoundResults() {
  const { token } = useParams<{ token: string }>()
  const [results, setResults] = useState<Results | null | undefined>(undefined)
  const [open, setOpen] = useState<string | null>('personalReport')

  useEffect(() => {
    api.getRoundResults(token!).then(setResults).catch(() => setResults(null))
  }, [token])

  if (results === undefined) {
    return <div className="flex items-center justify-center py-20">
      <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
    </div>
  }
  if (results === null) {
    return <div className="max-w-2xl mx-auto p-6 text-center text-slate-500">
      Итоги недоступны — раунд ещё не завершён.
      <div className="mt-4"><Link to="/" className="text-blue-600">← К контактам</Link></div>
    </div>
  }

  return (
    <div className="max-w-2xl mx-auto p-6 space-y-4">
      <div>
        <Link to="/" className="text-xs text-slate-400 hover:text-slate-600">← К контактам</Link>
        <h1 className="text-2xl font-bold text-slate-800 mt-1">
          {results.topic ? `«${results.topic}» — раунд ${results.roundNumber}` : `Раунд ${results.roundNumber}`}
        </h1>
      </div>
      {SECTIONS.filter(s => results[s.key]).map(s => (
        <div key={s.key} className="bg-white rounded-3xl shadow-sm border border-slate-100 overflow-hidden">
          <button
            onClick={() => setOpen(open === s.key ? null : s.key)}
            className="w-full flex items-center justify-between p-5 text-left"
          >
            <span className="font-semibold text-slate-800 text-sm">{s.title}</span>
            <span className="text-slate-400">{open === s.key ? '−' : '+'}</span>
          </button>
          {open === s.key && (
            <div className="px-5 pb-5 text-sm text-slate-600 whitespace-pre-wrap">
              {results[s.key] as string}
            </div>
          )}
        </div>
      ))}
    </div>
  )
}
```

Wire `RoundResultsPage` wrapper in `App.tsx` (`const { token } = useParams(); return <RoundResults />` — or route the component directly since it reads params itself).

- [ ] **Step 4: Run all web tests + build:** `npx vitest run && npm run build` → green. **Step 5: Commit:**

```bash
git add -A
git commit -m "feat(web): invite confirm screen + round results page"
```

---

### Task C6: Sweep + E2E checklist

- [ ] **Step 1: Grep sweep:**

```bash
grep -rn "relationship" src/ tests/ --include='*.ts*' -i
grep -rn "'/session/" src/ tests/
grep -rn "dashboard" src/ tests/ -il
```

Fix every hit (except the `/dashboard` → `/` alias route).

- [ ] **Step 2:** `npx tsc --noEmit && npx vitest run && npm run build` → all green.

- [ ] **Step 3: Commit + record the manual E2E checklist** in the PR body (from spec "Testing / E2E"): add contact by link → both see contact → start «уборка» → partner joins via badge → full round → results buttons → round 2 → resolve → parallel session «отпуск» → wiki rebuild → vault has `сессии/уборка/…` + `сессии/отпуск/…`.
