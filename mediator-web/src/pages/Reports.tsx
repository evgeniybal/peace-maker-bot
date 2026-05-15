import { useState, useEffect } from 'react'
import { api } from '../api/client'

export default function Reports({ token }: { token: string }) {
  const [personal, setPersonal] = useState<string | null>(null)
  const [shared, setShared] = useState<string | null>(null)
  const [tab, setTab] = useState<'personal' | 'shared'>('personal')
  const [error, setError] = useState(false)

  useEffect(() => {
    Promise.all([
      api.getPersonalReport(token).then(r => setPersonal(r.report)),
      api.getSharedReport(token).then(r => setShared(r.report)),
    ]).catch(() => setError(true))
  }, [token])

  if (error) return (
    <div className="max-w-2xl mx-auto mt-8 p-4">
      <p className="text-red-500 text-sm">Не удалось загрузить отчёты. Попробуйте обновить страницу.</p>
    </div>
  )

  return (
    <div className="max-w-2xl mx-auto mt-8 p-4 space-y-4">
      <div className="flex gap-2">
        {(['personal', 'shared'] as const).map(t => (
          <button key={t} onClick={() => setTab(t)}
            className={`px-4 py-2 rounded-xl text-sm font-medium transition ${
              tab === t
                ? t === 'personal' ? 'bg-blue-600 text-white' : 'bg-emerald-600 text-white'
                : 'bg-slate-100 text-slate-600'}`}>
            {t === 'personal' ? 'Личный отчёт' : 'Общий документ'}
          </button>
        ))}
      </div>
      <div className={`rounded-2xl p-6 ${tab === 'personal' ? 'bg-blue-50' : 'bg-emerald-50'}`}>
        <p className={`text-xs mb-3 font-medium uppercase tracking-wide ${
          tab === 'personal' ? 'text-blue-400' : 'text-emerald-500'}`}>
          {tab === 'personal' ? 'Только для тебя' : 'Для вас обоих'}
        </p>
        <div className="text-slate-700 text-sm leading-relaxed whitespace-pre-wrap">
          {(tab === 'personal' ? personal : shared) ?? 'Загружаем...'}
        </div>
      </div>
    </div>
  )
}
