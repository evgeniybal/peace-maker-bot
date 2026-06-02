import { useState, useEffect, useRef } from 'react'
import { useSignalR } from '../hooks/useSignalR'
import { api } from '../api/client'

export default function WaitingRoom({ token, groupId }: { token: string; groupId: string }) {
  const [status, setStatus] = useState<'waiting' | 'synthesizing' | 'ready' | 'failed'>('waiting')
  const [retrying, setRetrying] = useState(false)
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null)

  useEffect(() => {
    api.getSession(token).then(s => {
      if (s.sessionStatus === 'ReportsReady' || s.sessionStatus === 'JointSession' || s.sessionStatus === 'Agreed') {
        window.location.href = `/session/${token}/reports`
      } else if (s.sessionStatus === 'Synthesizing') {
        setStatus('synthesizing')
      } else if (s.sessionStatus === 'Failed') {
        setStatus('failed')
      }
    }).catch(() => {})
  }, [token])

  const retry = async () => {
    setRetrying(true)
    try {
      await api.retrySynthesis(token)
      setStatus('synthesizing')
    } catch {
      setStatus('failed')
    } finally {
      setRetrying(false)
    }
  }

  useEffect(() => () => { if (timerRef.current) clearTimeout(timerRef.current) }, [])

  useSignalR(groupId, (event) => {
    if (event === 'SynthesisStarted') setStatus('synthesizing')
    if (event === 'ReportsReady') {
      setStatus('ready')
      timerRef.current = setTimeout(() => { window.location.href = `/session/${token}/reports` }, 1500)
    }
    if (event === 'SynthesisFailed' || event === 'ConnectionFailed') setStatus('failed')
  })

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-white rounded-3xl shadow-xl p-10 text-center space-y-6">
        {status === 'waiting' && (
          <>
            <div className="w-16 h-16 mx-auto rounded-full border-4 border-slate-200 flex items-center justify-center">
              <div className="w-8 h-8 rounded-full border-4 border-blue-500 border-t-transparent animate-spin" />
            </div>
            <div>
              <h2 className="text-xl font-bold text-slate-800">Ждём партнёра</h2>
              <p className="text-slate-500 text-sm mt-2">Как только партнёр завершит коучинг, начнётся совместный анализ</p>
            </div>
            <div className="bg-blue-50 rounded-2xl px-5 py-4 text-left space-y-2">
              <p className="text-xs font-semibold text-blue-500 uppercase tracking-wide">Как это работает</p>
              <p className="text-sm text-slate-600 leading-relaxed">
                AI прочитает оба разговора и создаст персональный отчёт для тебя и общий документ для пары.
              </p>
            </div>
          </>
        )}

        {status === 'synthesizing' && (
          <>
            <div className="w-16 h-16 mx-auto">
              <svg className="w-16 h-16 text-blue-500 animate-pulse" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M9.663 17h4.673M12 3v1m6.364 1.636l-.707.707M21 12h-1M4 12H3m3.343-5.657l-.707-.707m2.828 9.9a5 5 0 117.072 0l-.548.547A3.374 3.374 0 0014 18.469V19a2 2 0 11-4 0v-.531c0-.895-.356-1.754-.988-2.386l-.548-.547z" />
              </svg>
            </div>
            <div>
              <h2 className="text-xl font-bold text-slate-800">AI анализирует...</h2>
              <p className="text-slate-500 text-sm mt-2">Займёт около минуты</p>
            </div>
            <div className="space-y-2">
              {['Читаю оба разговора', 'Нахожу общие темы', 'Готовлю отчёты'].map((step, i) => (
                <div key={i} className="flex items-center gap-3 bg-slate-50 rounded-xl px-4 py-2.5">
                  <div className="w-5 h-5 rounded-full border-2 border-blue-400 border-t-transparent animate-spin shrink-0" />
                  <span className="text-sm text-slate-600">{step}</span>
                </div>
              ))}
            </div>
          </>
        )}

        {status === 'ready' && (
          <>
            <div className="w-16 h-16 bg-green-100 rounded-full flex items-center justify-center mx-auto">
              <svg className="w-8 h-8 text-green-600" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
              </svg>
            </div>
            <div>
              <h2 className="text-xl font-bold text-slate-800">Готово!</h2>
              <p className="text-slate-500 text-sm mt-2">Переходим к отчётам...</p>
            </div>
          </>
        )}

        {status === 'failed' && (
          <>
            <div className="w-16 h-16 bg-red-100 rounded-full flex items-center justify-center mx-auto">
              <svg className="w-8 h-8 text-red-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M6 18L18 6M6 6l12 12" />
              </svg>
            </div>
            <div>
              <h2 className="text-xl font-bold text-slate-800">Ошибка анализа</h2>
              <p className="text-slate-500 text-sm mt-2">
                Что-то пошло не так при анализе. Ваши ответы сохранены — можно перезапустить анализ, не заполняя заново.
              </p>
            </div>
            <button onClick={retry} disabled={retrying}
              className="w-full bg-blue-600 text-white py-3 rounded-xl text-sm font-medium disabled:opacity-50">
              {retrying ? 'Перезапускаем...' : 'Повторить анализ'}
            </button>
          </>
        )}
      </div>
    </div>
  )
}
