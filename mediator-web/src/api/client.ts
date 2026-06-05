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

  // Relationships
  getActiveRelationship: () =>
    req<{
      relationshipId: string
      status: string
      roundCount: number
      inviteToken: string | null
      activeSession: { sessionStatus: string; myToken: string; roundNumber: number } | null
    } | null>('/api/relationships/active').catch(() => null),
  createRelationship: () =>
    req<{ inviteToken: string; inviteExpiresAt: string }>('/api/relationships', { method: 'POST' }),
  acceptInvite: (inviteToken: string) =>
    req<{ relationshipId: string; status: string; error?: string }>(`/api/relationships/accept/${inviteToken}`, { method: 'POST' }),
  archiveRelationship: () =>
    req('/api/relationships/archive', { method: 'POST' }),

  // Sessions (authenticated)
  createSession: () =>
    req<{ sessionId: string; tokenA: string; tokenB: string; roundNumber: number }>('/api/sessions', { method: 'POST' }),
  createAnonymousSession: () =>
    req<{ sessionId: string; tokenA: string; tokenB: string }>('/api/sessions/anonymous', { method: 'POST' }),
  getSession: (token: string) =>
    req<{ displayName: string; sessionStatus: string; isReady: boolean }>(`/api/sessions/${token}`),
  setName: (token: string, displayName: string) =>
    req(`/api/sessions/${token}/name`, { method: 'PUT', body: JSON.stringify({ displayName }) }),

  // Coaching
  sendCoachMessage: (token: string, dialog: object[]) =>
    req<{ message: string; isComplete: boolean }>(`/api/coaching/${token}/message`,
      { method: 'POST', body: JSON.stringify({ dialog }) }),
  getCoachingDialog: (token: string) =>
    req<{ displayName: string; dialog: { role: 'user' | 'assistant'; content: string }[]; isComplete: boolean; isReady: boolean; sessionStatus: string }>(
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
    req<{ sessionId: string; bothReady: boolean; messages: JointMsg[] }>(`/api/joint/${token}/enter`,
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

  // Sessions list
  listSessions: () =>
    req<{ sessionId: string; roundNumber: number; status: string; createdAt: string }[]>('/api/sessions'),

  // Wiki
  downloadWiki: () => `${BASE}/api/wiki/download`,
  rebuildWiki: () => req<{
    started: boolean
    total: number
    message?: string
    alreadyRunning?: boolean
  }>('/api/wiki/rebuild', { method: 'POST' }),
  wikiStatus: () => req<{
    rebuilding: boolean
    progressDone: number | null
    progressTotal: number | null
    hasWiki: boolean
  }>('/api/wiki/status'),
}

export interface JointMsg {
  id: string
  senderToken: string | null
  content: string
  createdAt: string
}
