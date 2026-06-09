const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5000'

let _accessToken: string | null = null

export function setAccessToken(token: string | null) {
  _accessToken = token
}

export function getAccessToken(): string | null {
  return _accessToken
}

async function refreshAccessToken(): Promise<boolean> {
  const res = await fetch(`${BASE}/api/auth/refresh`, {
    method: 'POST',
    credentials: 'include',
  })
  if (!res.ok) return false
  const data = await res.json()
  _accessToken = data.accessToken
  return true
}

// Authorized fetch for non-JSON payloads (blobs, FormData): same Bearer +
// 401-refresh-retry semantics as req(), without forcing a JSON Content-Type
// (FormData needs the browser-set multipart boundary).
export async function authedFetch(url: string, opts?: RequestInit): Promise<Response> {
  const withAuth = (): RequestInit => ({
    ...opts,
    credentials: 'include',
    headers: {
      ...(opts?.headers as Record<string, string>),
      ...(_accessToken ? { Authorization: `Bearer ${_accessToken}` } : {}),
    },
  })
  let res = await fetch(url, withAuth())
  if (res.status === 401 && (await refreshAccessToken())) {
    res = await fetch(url, withAuth())
  }
  return res
}

async function req<T>(path: string, opts?: RequestInit): Promise<T> {
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    ...(opts?.headers as Record<string, string>),
  }
  if (_accessToken) headers['Authorization'] = `Bearer ${_accessToken}`

  let res = await fetch(`${BASE}${path}`, {
    ...opts,
    headers,
    credentials: 'include',
  })

  if (res.status === 401) {
    const refreshed = await refreshAccessToken()
    if (refreshed) {
      headers['Authorization'] = `Bearer ${_accessToken}`
      res = await fetch(`${BASE}${path}`, { ...opts, headers, credentials: 'include' })
    }
  }

  if (!res.ok) {
    let errCode = `${res.status}`
    try { const body = await res.json(); errCode = body.error ?? errCode } catch { /* ignore */ }
    throw new Error(errCode)
  }
  if (res.status === 204) return undefined as T
  return res.json()
}

export interface JointMsg {
  id: string
  senderToken: string | null
  content: string
  createdAt: string
}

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
  resolutionSummary: string | null
}

export interface ContactListItem {
  contactId: string
  otherName: string | null
  otherUserId: string | null
  status: string
  inviteToken: string | null
  awaitsMe: boolean
  activeSessionCount: number
}

export interface ContactDetail {
  contactId: string
  otherName: string | null
  otherUserId: string | null
  status: string
  inviteToken: string | null
  sessions: SessionSummary[]
}

export interface WikiGraphNode {
  id: string
  title: string
  type: string
  group: string
  content: string
}

export interface WikiGraphLink {
  source: string
  target: string
}

export interface WikiGraph {
  nodes: WikiGraphNode[]
  links: WikiGraphLink[]
}

export interface DayCount {
  date: string
  count: number
}

export interface AdminStats {
  totalUsers: number
  totalSessions: number
  activeSessions: number
  resolvedSessions: number
  totalRounds: number
  registrationsByDay: DayCount[]
  sessionsByDay: DayCount[]
}

export interface AdminUser {
  id: string
  name: string | null
  createdAt: string
  sessionCount: number
  lastActivityAt: string | null
}

export const api = {
  // Auth
  requestMagicLink: (email: string, redirect?: string) =>
    req<{ message: string }>('/api/auth/magic-link', {
      method: 'POST',
      body: JSON.stringify({ email, redirect }),
    }),
  verifyMagicLink: (token: string) =>
    req<{ accessToken: string }>(`/api/auth/magic?token=${token}`),
  logout: () => req('/api/auth/logout', { method: 'POST' }),

  // Contacts
  listContacts: () => req<ContactListItem[]>('/api/contacts'),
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
  declineRound: (token: string) =>
    req(`/api/rounds/${token}/decline`, { method: 'POST' }),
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

  // Coaching
  sendCoachMessage: (token: string, dialog: object[]) =>
    req<{ message: string; isComplete: boolean }>(`/api/coaching/${token}/message`,
      { method: 'POST', body: JSON.stringify({ dialog }) }),
  getCoachingDialog: (token: string) =>
    req<{ displayName: string; dialog: { role: 'user' | 'assistant'; content: string }[]; isComplete: boolean; isReady: boolean; roundStatus: string }>(
      `/api/coaching/${token}/dialog`),
  markReady: (token: string, finalDialog: object[]) =>
    req<{ bothReady: boolean }>(`/api/coaching/${token}/ready`,
      { method: 'POST', body: JSON.stringify({ finalDialog }) }),
  retrySynthesis: (token: string) =>
    req<{ retrying: boolean }>(`/api/coaching/${token}/retry-synthesis`, { method: 'POST' }),

  // Reports
  getPersonalReport: (token: string) =>
    req<{ report: string }>(`/api/reports/${token}/personal`),
  getSharedReport: (token: string) =>
    req<{ report: string; commonThemes: string }>(`/api/reports/${token}/shared`),

  // Joint session
  enterJointSession: (token: string) =>
    req<{ roundId: string; bothReady: boolean; messages: JointMsg[] }>(`/api/joint/${token}/enter`,
      { method: 'POST' }),
  sendJointMessage: (token: string, content: string) =>
    req(`/api/joint/${token}/message`, { method: 'POST', body: JSON.stringify({ content }) }),
  finishSession: (token: string) =>
    req<{ text: string }>(`/api/joint/${token}/finish`, { method: 'POST' }),
  getAgreement: (token: string) =>
    req<{ text: string; agreementType: string; createdAt: string }>(`/api/reports/${token}/agreement`),

  // Profile
  getProfile: () =>
    req<{ name: string | null; gender: string | null }>('/api/profile'),
  updateProfile: (name: string | null, gender: string | null) =>
    req<{ name: string | null; gender: string | null }>('/api/profile', {
      method: 'PUT',
      body: JSON.stringify({ name, gender }),
    }),
  avatarUrl: (userId: string) => `${BASE}/api/users/${userId}/avatar`,
  uploadAvatar: async (file: File) => {
    const form = new FormData()
    form.append('file', file)
    const res = await authedFetch(`${BASE}/api/profile/avatar`, { method: 'POST', body: form })
    if (!res.ok) {
      let err = `${res.status}`
      try { err = (await res.json()).error ?? err } catch { /* ignore */ }
      throw new Error(err)
    }
  },
  deleteAvatar: () => req('/api/profile/avatar', { method: 'DELETE' }),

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
  getContactWikiGraph: (contactId: string) =>
    req<WikiGraph>(`/api/contacts/${contactId}/wiki/graph`),

  // Profile wiki (persona-only download)
  downloadProfileWiki: () => `${BASE}/api/wiki/profile/download`,
  getProfileWikiGraph: () => req<WikiGraph>('/api/wiki/profile/graph'),

  // Admin
  getAdminStats: () => req<AdminStats>('/api/admin/stats'),
  getAdminUsers: () => req<AdminUser[]>('/api/admin/users'),
}
