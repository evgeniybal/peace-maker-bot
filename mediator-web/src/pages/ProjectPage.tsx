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
  try {
    const all = await api.listSessions()
    // Exclude sessions stuck at Waiting — they never produced content
    // (duplicates from old page-reload bug, or abandoned sessions).
    // Active in-progress session is shown on the dashboard instead.
    return all.filter(s => s.status !== 'Waiting' && s.status !== 'Synthesizing')
  } catch {
    return []
  }
}

const statusLabel: Record<string, string> = {
  Waiting: 'Коучинг',
  Synthesizing: 'Синтез...',
  ReportsReady: 'Отчёты готовы',
  JointSession: 'Совместная сессия',
  Agreed: 'Завершён',
  Failed: 'Ошибка',
}

export function ProjectPage() {
  const [sessions, setSessions] = useState<SessionSummary[]>([])
  const [loading, setLoading] = useState(true)
  const [wikiMsg, setWikiMsg] = useState('')
  const [rebuilding, setRebuilding] = useState(false)

  useEffect(() => {
    loadSessions().then(s => { setSessions(s); setLoading(false) })
  }, [])

  async function handleDownload() {
    const token = getAccessToken()
    const res = await fetch(api.downloadWiki(), {
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
    if (res.status === 404) { setWikiMsg('Вики появится после первого синтеза'); return }
    if (!res.ok) { setWikiMsg('Ошибка при скачивании'); return }
    const blob = await res.blob()
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = 'my-wiki.zip'
    a.click()
  }

  async function handleRebuild() {
    setRebuilding(true)
    setWikiMsg('')
    try {
      const data = await api.rebuildWiki()
      setWikiMsg(!data.started
        ? 'Нет завершённых сессий для восстановления'
        : `Перестройка запущена (${data.total} сессий) — займёт несколько минут. Вики обновится автоматически.`)
    } catch {
      setWikiMsg('Ошибка при восстановлении')
    } finally {
      setRebuilding(false)
    }
  }

  return (
    <AppLayout>
      <div className="space-y-6">
        <div className="flex items-center justify-between">
          <div>
            <h1 className="text-2xl font-bold text-slate-800">История проекта</h1>
            <p className="text-slate-500 text-sm mt-1">Все раунды медиации</p>
          </div>
          <div className="text-right space-y-1">
            <div className="flex gap-2 justify-end">
              <button
                onClick={handleRebuild}
                disabled={rebuilding}
                className="text-sm border border-slate-200 hover:bg-slate-50 text-slate-400 px-3 py-2 rounded-xl transition-all disabled:opacity-50"
              >
                {rebuilding ? '...' : 'Пересоздать вики'}
              </button>
              <button
                onClick={handleDownload}
                className="text-sm border border-slate-200 hover:bg-slate-50 text-slate-600 px-4 py-2 rounded-xl transition-all"
              >
                Скачать вики
              </button>
            </div>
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
