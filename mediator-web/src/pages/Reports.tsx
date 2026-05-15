import { useState, useEffect } from 'react'
import { api } from '../api/client'

function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  const copy = () => {
    navigator.clipboard.writeText(text)
    setCopied(true)
    setTimeout(() => setCopied(false), 2000)
  }
  return (
    <button onClick={copy}
      className={`text-xs px-3 py-1.5 rounded-lg font-medium transition-all ${
        copied ? 'bg-green-100 text-green-700' : 'bg-white/60 hover:bg-white text-slate-500'
      }`}>
      {copied ? '✓ Скопировано' : 'Копировать'}
    </button>
  )
}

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
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 flex items-center justify-center p-4">
      <div className="bg-white rounded-3xl shadow-xl p-8 text-center max-w-sm">
        <p className="text-red-500 text-sm">Не удалось загрузить отчёты.<br />Попробуйте обновить страницу.</p>
      </div>
    </div>
  )

  const content = tab === 'personal' ? personal : shared
  const isPersonal = tab === 'personal'

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50">
      <div className="max-w-2xl mx-auto p-4 space-y-4">
        <div className="pt-6 pb-2">
          <h1 className="text-2xl font-bold text-slate-800">Ваши отчёты</h1>
          <p className="text-slate-500 text-sm mt-1">Результаты совместной сессии</p>
        </div>

        <div className="flex gap-2 bg-white rounded-2xl p-1.5 shadow-sm border border-slate-100">
          {(['personal', 'shared'] as const).map(t => (
            <button key={t} onClick={() => setTab(t)}
              className={`flex-1 py-2.5 rounded-xl text-sm font-semibold transition-all ${
                tab === t
                  ? t === 'personal'
                    ? 'bg-blue-600 text-white shadow-md shadow-blue-200'
                    : 'bg-emerald-600 text-white shadow-md shadow-emerald-200'
                  : 'text-slate-500 hover:text-slate-700'
              }`}>
              {t === 'personal' ? '👤 Личный отчёт' : '🤝 Общий документ'}
            </button>
          ))}
        </div>

        <div className={`rounded-3xl p-6 space-y-4 ${isPersonal ? 'bg-blue-50' : 'bg-emerald-50'}`}>
          <div className="flex items-center justify-between">
            <div>
              <p className={`text-xs font-bold uppercase tracking-widest ${isPersonal ? 'text-blue-400' : 'text-emerald-500'}`}>
                {isPersonal ? 'Только для тебя' : 'Для вас обоих'}
              </p>
              <p className="text-slate-600 text-sm mt-0.5">
                {isPersonal
                  ? 'Персональный анализ твоих чувств и потребностей'
                  : 'Общие темы и пути к взаимопониманию'}
              </p>
            </div>
            {content && <CopyButton text={content} />}
          </div>

          <div className={`rounded-2xl p-5 ${isPersonal ? 'bg-white/70' : 'bg-white/70'}`}>
            {content ? (
              <div className="text-slate-700 text-sm leading-relaxed whitespace-pre-wrap">{content}</div>
            ) : (
              <div className="space-y-3 animate-pulse">
                {[1, 2, 3, 4].map(i => (
                  <div key={i} className={`h-3 rounded-full bg-slate-200 ${i === 4 ? 'w-2/3' : 'w-full'}`} />
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  )
}
