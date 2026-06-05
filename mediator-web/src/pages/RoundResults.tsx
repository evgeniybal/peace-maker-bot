import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api/client'
import Markdown from '../components/Markdown'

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
    return <div className="max-w-2xl mx-auto p-6 text-center text-slate-500 dark:text-slate-400">
      Итоги недоступны — раунд ещё не завершён.
      <div className="mt-4"><Link to="/" className="text-blue-600 dark:text-blue-400">← К контактам</Link></div>
    </div>
  }

  return (
    <div className="max-w-2xl mx-auto p-6 space-y-4">
      <div>
        <Link to="/" className="text-xs text-slate-400 hover:text-slate-600 dark:hover:text-slate-300">← К контактам</Link>
        <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100 mt-1">
          {results.topic ? `«${results.topic}» — раунд ${results.roundNumber}` : `Раунд ${results.roundNumber}`}
        </h1>
      </div>
      {SECTIONS.filter(s => results[s.key]).map(s => (
        <div key={s.key} className="bg-white dark:bg-slate-800 rounded-3xl shadow-sm border border-slate-100 dark:border-slate-700 overflow-hidden">
          <button
            onClick={() => setOpen(open === s.key ? null : s.key)}
            className="w-full flex items-center justify-between p-5 text-left"
          >
            <span className="font-semibold text-slate-800 dark:text-slate-100 text-sm">{s.title}</span>
            <span className="text-slate-400">{open === s.key ? '−' : '+'}</span>
          </button>
          {open === s.key && (
            <div className="px-5 pb-5 text-sm text-slate-600 dark:text-slate-300 leading-relaxed">
              <Markdown>{results[s.key] as string}</Markdown>
            </div>
          )}
        </div>
      ))}
    </div>
  )
}
