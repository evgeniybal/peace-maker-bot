const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5000'

async function req<T>(path: string, opts?: RequestInit): Promise<T> {
  const res = await fetch(`${BASE}${path}`, {
    headers: { 'Content-Type': 'application/json' }, ...opts,
  })
  if (!res.ok) throw new Error(`${res.status} ${path}`)
  if (res.status === 204) return undefined as T
  return res.json()
}

export const api = {
  createSession: () =>
    req<{ sessionId: string; tokenA: string; tokenB: string }>('/api/sessions', { method: 'POST' }),
  getSession: (token: string) =>
    req<{ displayName: string; sessionStatus: string; isReady: boolean }>(`/api/sessions/${token}`),
  setName: (token: string, displayName: string) =>
    req(`/api/sessions/${token}/name`, { method: 'PUT', body: JSON.stringify({ displayName }) }),
  sendCoachMessage: (token: string, dialog: object[]) =>
    req<{ message: string; isComplete: boolean }>(`/api/coaching/${token}/message`,
      { method: 'POST', body: JSON.stringify({ dialog }) }),
  markReady: (token: string, finalDialog: object[]) =>
    req<{ bothReady: boolean }>(`/api/coaching/${token}/ready`,
      { method: 'POST', body: JSON.stringify({ finalDialog }) }),
  getPersonalReport: (token: string) =>
    req<{ report: string }>(`/api/reports/${token}/personal`),
  getSharedReport: (token: string) =>
    req<{ report: string; commonThemes: string }>(`/api/reports/${token}/shared`),
}
