import { useState, useEffect, useRef } from 'react'
import { useSignalR } from '../hooks/useSignalR'
import { api } from '../api/client'

// Steps shown during synthesis, with the fraction of the estimate at which each
// becomes the "active" step. Calibrated to the ~typical analysis duration.
const SYNTH_STEPS = ['Читаю оба разговора', 'Нахожу общие темы', 'Готовлю отчёты']
const STEP_STARTS = [0, 0.3, 0.65]   // active-step boundaries as fraction of EST
const EST_SECONDS = 90               // typical synthesis duration for the progress bar

function fmt(sec: number): string {
  const m = Math.floor(sec / 60)
  const s = sec % 60
  return `${m}:${s.toString().padStart(2, '0')}`
}

export default function WaitingRoom({ token, groupId }: { token: string; groupId: string }) {
  const [status, setStatus] = useState<'waiting' | 'synthesizing' | 'ready' | 'failed'>('waiting')
  const [retrying, setRetrying] = useState(false)
  const [elapsed, setElapsed] = useState(0)
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null)

  useEffect(() => {
    api.getRound(token).then(s => {
      if (s.roundStatus === 'ReportsReady' || s.roundStatus === 'JointSession' || s.roundStatus === 'Agreed') {
        window.location.href = `/round/${token}/reports`
      } else if (s.roundStatus === 'Synthesizing') {
        setStatus('synthesizing')
      } else if (s.roundStatus === 'Failed') {
        setStatus('failed')
      }
    }).catch(() => {})
  }, [token])

  const retry = async () => {
    setRetrying(true)
    try {
      await api.retrySynthesis(token)
      setElapsed(0)
      setStatus('synthesizing')
    } catch {
      setStatus('failed')
    } finally {
      setRetrying(false)
    }
  }

  // Tick a 1s timer while synthesizing — drives the elapsed clock, progress bar
  // and the auto-advancing step checklist (a calibrated animation, not real
  // backend steps).
  useEffect(() => {
    if (status !== 'synthesizing') return
    setElapsed(0)
    const id = setInterval(() => setElapsed(e => e + 1), 1000)
    return () => clearInterval(id)
  }, [status])

  useEffect(() => () => { if (timerRef.current) clearTimeout(timerRef.current) }, [])

  // Cap the bar at 95% so it never claims "done" before the real event arrives.
  const progress = Math.min(95, Math.round((elapsed / EST_SECONDS) * 100))
  const frac = elapsed / EST_SECONDS
  const activeStep = STEP_STARTS.filter(b => frac >= b).length - 1  // 0..2
  const remaining = Math.max(0, EST_SECONDS - elapsed)

  useSignalR(groupId, (event) => {
    if (event === 'SynthesisStarted') setStatus('synthesizing')
    if (event === 'ReportsReady') {
      setStatus('ready')
      timerRef.current = setTimeout(() => { window.location.href = `/round/${token}/reports` }, 1500)
    }
    if (event === 'SynthesisFailed' || event === 'ConnectionFailed') setStatus('failed')
  })

  return (
    <div className="min-h-screen bg-canvas flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-raised rounded-md p-10 text-center space-y-6">
        {status === 'waiting' && (
          <>
            <div className="w-16 h-16 mx-auto rounded-full border-4 border-hairline flex items-center justify-center">
              <div className="w-8 h-8 rounded-full border-4 border-accent border-t-transparent animate-spin" />
            </div>
            <div>
              <h2 className="text-xl font-bold text-ink">Ждём партнёра</h2>
              <p className="text-muted text-sm mt-2">Как только партнёр завершит коучинг, начнётся совместный анализ</p>
            </div>
            <div className="bg-raised rounded-md px-5 py-4 text-left space-y-2">
              <p className="text-xs font-semibold text-accent uppercase tracking-wide">Как это работает</p>
              <p className="text-sm text-muted leading-relaxed">
                AI прочитает оба разговора и создаст персональный отчёт для тебя и общий документ для пары.
              </p>
            </div>
          </>
        )}

        {status === 'synthesizing' && (
          <>
            <div className="flex items-center justify-between">
              <h2 className="text-xl font-bold text-ink">AI анализирует...</h2>
              <span className="text-sm font-mono text-muted tabular-nums">{fmt(elapsed)}</span>
            </div>

            {/* Progress bar */}
            <div>
              <div className="h-2 w-full bg-raised rounded-full overflow-hidden">
                <div className="h-full bg-accent rounded-full transition-all duration-1000 ease-linear"
                  style={{ width: `${progress}%` }} />
              </div>
              <p className="text-muted text-xs mt-2">
                {remaining > 0
                  ? `Обычно занимает 1–2 минуты · осталось ~${fmt(remaining)}`
                  : 'Почти готово, финальные штрихи...'}
              </p>
            </div>

            {/* Step checklist: done ✓ / active ⟳ / pending ○ */}
            <div className="space-y-2 text-left">
              {SYNTH_STEPS.map((step, i) => {
                const done = i < activeStep
                const active = i === activeStep
                return (
                  <div key={i}
                    className={`flex items-center gap-3 rounded-md px-4 py-2.5 transition-colors ${
                      active ? 'bg-raised' : 'bg-raised'
                    }`}>
                    {done ? (
                      <svg className="w-5 h-5 text-green-500 shrink-0" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
                      </svg>
                    ) : active ? (
                      <div className="w-5 h-5 rounded-full border-2 border-accent border-t-transparent animate-spin shrink-0" />
                    ) : (
                      <div className="w-5 h-5 rounded-full border-2 border-hairline shrink-0" />
                    )}
                    <span className={`text-sm ${done ? 'text-muted' : active ? 'text-ink font-medium' : 'text-muted'}`}>
                      {step}
                    </span>
                  </div>
                )
              })}
            </div>
          </>
        )}

        {status === 'ready' && (
          <>
            <div className="w-16 h-16 bg-green-100 dark:bg-green-900 rounded-full flex items-center justify-center mx-auto">
              <svg className="w-8 h-8 text-green-600 dark:text-green-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
              </svg>
            </div>
            <div>
              <h2 className="font-display font-normal text-heading-sm text-ink">Готово!</h2>
              <p className="text-muted text-sm mt-2">Переходим к отчётам...</p>
            </div>
          </>
        )}

        {status === 'failed' && (
          <>
            <div className="w-16 h-16 bg-raised rounded-full flex items-center justify-center mx-auto">
              <svg className="w-8 h-8 text-caution" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M6 18L18 6M6 6l12 12" />
              </svg>
            </div>
            <div>
              <h2 className="text-xl font-bold text-ink">Ошибка анализа</h2>
              <p className="text-muted text-sm mt-2">
                Что-то пошло не так при анализе. Ваши ответы сохранены — можно перезапустить анализ, не заполняя заново.
              </p>
            </div>
            <button onClick={retry} disabled={retrying}
              className="w-full border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright py-3 rounded-md text-sm font-medium disabled:opacity-50">
              {retrying ? 'Перезапускаем...' : 'Повторить анализ'}
            </button>
          </>
        )}
      </div>
    </div>
  )
}
