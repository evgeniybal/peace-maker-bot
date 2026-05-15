import { useState, useEffect, useRef } from 'react'
import { useSignalR } from '../hooks/useSignalR'

export default function WaitingRoom({ token, groupId }: { token: string; groupId: string }) {
  const [status, setStatus] = useState<'waiting' | 'synthesizing' | 'ready' | 'failed'>('waiting')
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null)

  useEffect(() => () => { if (timerRef.current) clearTimeout(timerRef.current) }, [])

  useSignalR(groupId, (event) => {
    if (event === 'SynthesisStarted') setStatus('synthesizing')
    if (event === 'ReportsReady') {
      setStatus('ready')
      timerRef.current = setTimeout(() => { window.location.href = `/session/${token}/reports` }, 1200)
    }
    if (event === 'SynthesisFailed') setStatus('failed')
  })

  const labels = {
    waiting: { icon: '⏳', title: 'Ждём партнёра', sub: 'Как только партнёр завершит — начнётся анализ' },
    synthesizing: { icon: '🔄', title: 'AI анализирует...', sub: 'Займёт около минуты' },
    ready: { icon: '✅', title: 'Готово!', sub: 'Переходим к отчётам...' },
    failed: { icon: '❌', title: 'Ошибка анализа', sub: 'Что-то пошло не так. Попробуйте снова позже.' },
  }[status]

  return (
    <div className="max-w-lg mx-auto mt-20 p-8 bg-white rounded-2xl shadow text-center space-y-3">
      <div className={`text-4xl ${status === 'synthesizing' ? 'animate-spin' : ''}`}>{labels.icon}</div>
      <h2 className="text-xl font-semibold text-slate-800">{labels.title}</h2>
      <p className="text-slate-500 text-sm">{labels.sub}</p>
    </div>
  )
}
