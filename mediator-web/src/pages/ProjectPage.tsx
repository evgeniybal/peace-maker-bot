import { useEffect, useState } from 'react'
import { api, getAccessToken } from '../api/client'
import { AppLayout } from '../components/AppLayout'

interface SessionSummary {
  sessionId: string
  roundNumber: number
  status: string
  createdAt: string
}

async function loadSessions(): Promise<SessionSummary[]> {
  const rel = await api.getActiveRelationship()
  if (!rel) return []
  try {
    const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5000'
    const token = getAccessToken()
    const res = await fetch(`${BASE}/api/sessions?relationshipId=${rel.relationshipId}`, {
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
      credentials: 'include',
    })
    if (!res.ok) return []
    return res.json()
  } catch {
    return []
  }
}

const statusLabel: Record<string, string> = {
  Active: 'В процессе',
  SynthesisReady: 'Завершён',
  Failed: 'Ошибка',
}

export function ProjectPage() {
  const [sessions, setSessions] = useState<SessionSummary[]>([])
  const [loading, setLoading] = useState(true)
  const [wikiMsg, setWikiMsg] = useState('')

  useEffect(() => {
    loadSessions().then(s => { setSessions(s); setLoading(false) })
  }, [])

  async function handleDownload() {
    const url = api.downloadProjectWiki()
    const res = await fetch(url, { credentials: 'include' })
    if (res.status === 404) {
      setWikiMsg('Вики появится после завершения первой сессии')
      return
    }
    if (!res.ok) { setWikiMsg('Ошибка при скачивании'); return }
    const blob = await res.blob()
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = 'project-wiki.zip'
    a.click()
  }

  return (
    <AppLayout>
      <div className="space-y-6">
        <div className="flex items-center justify-between">
          <div>
            <h1 className="text-2xl font-bold text-slate-800">История проекта</h1>
            <p className="text-slate-500 text-sm mt-1">Все раунды медиации</p>
          </div>
          <div className="text-right">
          <button
            onClick={handleDownload}
            className="text-sm border border-slate-200 hover:bg-slate-50 text-slate-600 px-4 py-2 rounded-xl transition-all"
          >
            Скачать вики
          </button>
          {wikiMsg && <p className="text-xs text-slate-400 mt-1">{wikiMsg}</p>}
          </div>
        </div>

        <div className="bg-white rounded-3xl border border-slate-100 shadow-sm divide-y divide-slate-50">
          {loading ? (
            <div className="flex items-center justify-center py-12">
              <div className="w-5 h-5 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
            </div>
          ) : sessions.length === 0 ? (
            <div className="py-12 text-center text-slate-400 text-sm">
              Сессий пока нет
            </div>
          ) : (
            sessions.map((s) => (
              <div key={s.sessionId} className="px-6 py-4 flex items-center justify-between">
                <div>
                  <span className="font-medium text-slate-800">Раунд {s.roundNumber}</span>
                  <span className="text-slate-400 text-sm ml-3">
                    {new Date(s.createdAt).toLocaleDateString('ru-RU')}
                  </span>
                </div>
                <span className={`text-xs px-3 py-1 rounded-full font-medium ${
                  s.status === 'SynthesisReady' ? 'bg-green-50 text-green-600' :
                  s.status === 'Failed' ? 'bg-red-50 text-red-500' :
                  'bg-blue-50 text-blue-500'
                }`}>
                  {statusLabel[s.status] ?? s.status}
                </span>
              </div>
            ))
          )}
        </div>
      </div>
    </AppLayout>
  )
}
