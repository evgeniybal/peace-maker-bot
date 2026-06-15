import { useState, useEffect, useRef } from 'react'
import { api } from '../api/client'
import Markdown from '../components/Markdown'

export default function Reports({ token }: { token: string }) {
  const [personal, setPersonal] = useState<string | null>(null)
  const [personalError, setPersonalError] = useState(false)
  const [iAmReady, setIAmReady] = useState(false)
  const [enterError, setEnterError] = useState(false)
  const [enterLoading, setEnterLoading] = useState(false)
  const pollRef = useRef<ReturnType<typeof setInterval> | null>(null)

  useEffect(() => {
    api.getPersonalReport(token)
      .then(r => setPersonal(r.report))
      .catch(() => setPersonalError(true))
  }, [token])

  useEffect(() => () => { if (pollRef.current) clearInterval(pollRef.current) }, [])

  const enterJoint = async () => {
    setEnterLoading(true)
    try {
      const result = await api.enterJointSession(token)
      setIAmReady(true)
      if (result.bothReady) {
        window.location.href = `/round/${token}/joint`
        return
      }
      pollRef.current = setInterval(async () => {
        try {
          const s = await api.getRound(token)
          if (s.roundStatus === 'JointSession' || s.roundStatus === 'Agreed') {
            clearInterval(pollRef.current!)
            window.location.href = `/round/${token}/joint`
          }
        } catch {}
      }, 5000)
    } catch {
      setEnterError(true)
    } finally {
      setEnterLoading(false)
    }
  }

  return (
    <div className="min-h-screen bg-canvas">
      <div className="max-w-2xl mx-auto p-4 space-y-4">
        <div className="pt-6 pb-2">
          <h1 className="font-display font-normal text-heading-sm text-ink">Твой личный отчёт</h1>
          <p className="text-muted text-sm mt-1">Только для тебя — партнёр этого не видит</p>
        </div>

        <div className="rounded-md p-6 space-y-4 bg-raised">
          <div className="rounded-md p-5 bg-raised/70 dark:bg-obsidian/70">
            {personalError ? (
              <p className="text-caution text-sm">Не удалось загрузить отчёт. Попробуйте обновить страницу.</p>
            ) : personal ? (
              <div className="text-ink text-sm leading-relaxed"><Markdown>{personal}</Markdown></div>
            ) : (
              <div className="space-y-3 animate-pulse">
                {[1, 2, 3, 4].map(i => (
                  <div key={i} className={`h-3 rounded-full bg-raised ${i === 4 ? 'w-2/3' : 'w-full'}`} />
                ))}
              </div>
            )}
          </div>
        </div>

        <div className="rounded-md p-6 bg-raised border border-hairline space-y-4">
          <div>
            <h2 className="text-lg font-semibold text-ink">Совместная сессия</h2>
            <p className="text-muted text-sm mt-1">
              Когда оба прочитают отчёты — вы встретитесь вместе с AI-модератором
            </p>
          </div>

          {iAmReady ? (
            <div className="space-y-3">
              <div className="flex items-center gap-3 text-sm">
                <span className="w-3 h-3 rounded-full bg-green-400 shrink-0" />
                <span className="text-ink">Ты готов(а)</span>
              </div>
              <div className="flex items-center gap-3 text-sm">
                <span className="w-3 h-3 rounded-full bg-raised shrink-0 animate-pulse" />
                <span className="text-muted">Ждём партнёра...</span>
              </div>
            </div>
          ) : (
            <>
              <button onClick={enterJoint} disabled={enterLoading || !personal}
                className="w-full border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright py-3 rounded-md font-medium disabled:opacity-50">
                {enterLoading ? 'Входим...' : 'Перейти к совместной сессии →'}
              </button>
              {enterError && (
                <p className="text-caution text-xs text-center">
                  Не удалось подключиться. Попробуйте ещё раз.
                </p>
              )}
            </>
          )}
        </div>
      </div>
    </div>
  )
}
