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
  getCoachingDialog: (token: string) =>
    req<{ displayName: string; dialog: { role: 'user' | 'assistant'; content: string }[]; isComplete: boolean; isReady: boolean; sessionStatus: string }>(
      `/api/coaching/${token}/dialog`),
  markReady: (token: string, finalDialog: object[]) =>
    req<{ bothReady: boolean }>(`/api/coaching/${token}/ready`,
      { method: 'POST', body: JSON.stringify({ finalDialog }) }),
  retrySynthesis: (token: string) =>
    req<{ retrying: boolean }>(`/api/coaching/${token}/retry-synthesis`, { method: 'POST' }),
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
  saveAgreement: (token: string, text: string, agreementType: string) =>
    req(`/api/joint/${token}/agreement`, { method: 'POST', body: JSON.stringify({ text, agreementType }) }),
  getAgreement: (token: string) =>
    req<{ text: string; agreementType: string; createdAt: string }>(`/api/reports/${token}/agreement`),
}

export interface JointMsg {
  id: string
  senderToken: string | null
  content: string
  createdAt: string
}
