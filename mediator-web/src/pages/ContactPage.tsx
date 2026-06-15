import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api } from '../api/client'
import type { ContactDetail, SessionSummary } from '../api/client'
import { AppLayout } from '../components/AppLayout'
import { useWiki } from '../hooks/useWiki'
import { Avatar } from '../components/Avatar'
import Markdown from '../components/Markdown'

// Where to send the user for an in-progress round, by its status.
function roundPath(token: string, status: string): string {
  if (status === 'JointSession') return `/round/${token}/joint`
  if (status === 'ReportsReady') return `/round/${token}/reports`
  return `/round/${token}`
}

const ROUND_STATUS_LABEL: Record<string, string> = {
  Waiting: 'Коучинг',
  Synthesizing: 'Синтез…',
  ReportsReady: 'Отчёты готовы',
  JointSession: 'Совместная сессия',
  Agreed: 'Завершён',
  Failed: 'Ошибка синтеза',
  Declined: 'Отклонён',
}

function SessionCard({ session, otherName, onNewRound, onResolve, onDecline }: {
  session: SessionSummary
  otherName: string
  onNewRound: (sessionId: string) => void
  onResolve: (sessionId: string) => void
  onDecline: (token: string) => void
}) {
  const cur = session.currentRound
  const lastRound = session.rounds[session.rounds.length - 1]
  const canContinue = cur?.myToken
  const awaitsMe = cur && !cur.startedByMe && cur.status === 'Waiting'

  return (
    <div className="bg-raised rounded-md border border-hairline p-5 space-y-3">
      <div className="flex items-center justify-between">
        <div>
          <h3 className="font-semibold text-ink">{session.topic}</h3>
          <p className="text-xs text-muted mt-0.5">Раундов: {session.roundCount}</p>
        </div>
        <span className={`text-xs px-2.5 py-1 rounded-full font-medium ${
          session.status === 'Active' ? 'bg-raised text-accent' : 'bg-green-50 dark:bg-green-950 text-green-700 dark:text-green-400'}`}>
          {session.status === 'Active' ? 'Активна' : 'Решена'}
        </span>
      </div>

      {cur && canContinue && (
        <div className="bg-raised rounded-md p-4 flex items-center justify-between">
          <div>
            <p className="text-sm font-medium text-accent">
              Раунд {cur.roundNumber} — {ROUND_STATUS_LABEL[cur.status] ?? cur.status}
            </p>
            {awaitsMe && (
              <p className="text-xs text-accent mt-0.5">{otherName} приглашает обсудить эту тему</p>
            )}
          </div>
          <div className="flex flex-col items-end gap-1">
            <Link
              to={roundPath(cur.myToken!, cur.status)}
              className="border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright px-4 py-2 rounded-md text-sm font-medium transition-all"
            >
              {awaitsMe ? 'Присоединиться' : 'Продолжить'} →
            </Link>
            {cur.status === 'Waiting' && (
              <button
                onClick={() => onDecline(cur.myToken!)}
                className="text-xs text-muted hover:text-caution transition-colors"
              >
                Отказаться
              </button>
            )}
          </div>
        </div>
      )}

      {/* Round history with results for completed and declined rounds */}
      <div className="space-y-1.5">
        {session.rounds.filter(r => r.status === 'Agreed' || r.status === 'Declined').map(r => (
          <div key={r.roundId} className="flex items-center justify-between text-sm py-1.5 px-3 bg-raised rounded-md">
            <span className="text-muted">
              Раунд {r.roundNumber} · {r.status === 'Agreed' ? 'завершён' : 'отклонён'}
            </span>
            {r.status === 'Agreed' && r.myToken && (
              <Link to={`/round/${r.myToken}/results`} className="text-accent hover:text-accent font-medium text-xs">
                Итоги раунда →
              </Link>
            )}
          </div>
        ))}
      </div>

      {session.status === 'Active' && !cur && (
        <div className="flex gap-2">
          {lastRound && (lastRound.status === 'Agreed' || lastRound.status === 'Failed') && (
            <button
              onClick={() => onNewRound(session.sessionId)}
              className="flex-1 border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright py-2.5 rounded-md text-sm font-medium transition-all"
            >
              Новый раунд
            </button>
          )}
          <button
            onClick={() => onResolve(session.sessionId)}
            className="flex-1 border border-green-200 hover:bg-green-50 dark:hover:bg-green-950 text-green-600 dark:text-green-400 py-2.5 rounded-md text-sm font-medium transition-all"
          >
            Тема решена
          </button>
        </div>
      )}

      {/* «Итог темы» block for resolved sessions */}
      {session.status === 'Resolved' && (
        session.resolutionSummary ? (
          <details className="bg-green-50/50 dark:bg-obsidian rounded-md px-4 py-3">
            <summary className="text-sm font-medium text-green-700 dark:text-green-300 cursor-pointer">Итог темы</summary>
            <div className="mt-2 text-sm text-muted leading-relaxed">
              <Markdown>{session.resolutionSummary}</Markdown>
            </div>
          </details>
        ) : (
          <p className="text-xs text-muted">Итог темы готовится…</p>
        )
      )}
    </div>
  )
}

export function ContactPage() {
  const { id } = useParams<{ id: string }>()
  const [contact, setContact] = useState<ContactDetail | undefined>(undefined)
  const [newTopic, setNewTopic] = useState('')
  const [showTopicInput, setShowTopicInput] = useState(false)
  const [busy, setBusy] = useState(false)
  const [actionMsg, setActionMsg] = useState('')
  const navigate = useNavigate()
  const { wikiMsg, rebuilding, hasWiki, handleRebuild, handleDownload } = useWiki(id!)

  function refresh() {
    setActionMsg('')
    api.getContact(id!).then(setContact)
  }
  useEffect(refresh, [id])

  async function handleCreateSession() {
    if (!newTopic.trim()) return
    setBusy(true)
    try {
      const { myToken } = await api.createSession(id!, newTopic.trim())
      navigate(`/round/${myToken}`)
    } finally { setBusy(false) }
  }

  async function handleNewRound(sessionId: string) {
    setBusy(true)
    try {
      const { myToken } = await api.createNextRound(sessionId)
      navigate(`/round/${myToken}`)
    } catch {
      setActionMsg('Не удалось начать раунд — обновляю состояние')
      refresh()
    } finally { setBusy(false) }
  }

  async function handleResolve(sessionId: string) {
    if (!window.confirm('Отметить тему решённой? Новые раунды по ней будут недоступны.')) return
    try {
      await api.resolveSession(sessionId)
    } catch {
      setActionMsg('Не удалось отметить тему решённой — обновляю состояние')
    }
    refresh()
  }

  async function handleDecline(token: string) {
    const name = contact?.otherName ?? 'Контакт'
    if (!window.confirm(`Отказаться от этого раунда? ${name} увидит, что раунд отклонён. Уже написанное в коучинге будет закрыто.`)) return
    try { await api.declineRound(token) } catch { /* refresh syncs state */ }
    refresh()
  }

  // A resolved session without a summary means the Hangfire job is still running —
  // poll lazily until it lands.
  useEffect(() => {
    if (!contact?.sessions.some(s => s.status === 'Resolved' && !s.resolutionSummary)) return
    const t = setInterval(refresh, 10000)
    return () => clearInterval(t)
  }, [contact])

  if (!contact) {
    return (
      <AppLayout>
        <div className="flex items-center justify-center py-20">
          <div className="w-6 h-6 border-2 border-accent border-t-transparent rounded-full animate-spin" />
        </div>
      </AppLayout>
    )
  }

  const name = contact.otherName ?? 'Контакт'

  return (
    <AppLayout>
      <div className="space-y-6">
        <div className="flex items-center justify-between">
          <div>
            <Link to="/" className="text-xs text-muted hover:text-muted dark:hover:text-muted">← Контакты</Link>
            <div className="flex items-center gap-3 mt-1">
              <Avatar userId={contact.otherUserId} name={contact.otherName} className="w-10 h-10" />
              <h1 className="text-2xl font-bold text-ink">{name}</h1>
            </div>
          </div>
          {!showTopicInput && (
            <button
              onClick={() => setShowTopicInput(true)}
              className="border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright px-4 py-2.5 rounded-md font-medium text-sm transition-all"
            >
              + Новая сессия
            </button>
          )}
        </div>

        {showTopicInput && (
          <div className="bg-raised rounded-md border border-hairline p-5 space-y-3">
            <label className="text-sm font-medium text-ink">Ситуация для обсуждения</label>
            <input
              autoFocus
              value={newTopic}
              onChange={e => setNewTopic(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && handleCreateSession()}
              maxLength={200}
              placeholder="Коротко назовите ситуацию, которую хотите разобрать…"
              className="w-full border border-hairline rounded-md px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-200 bg-raised dark:text-ink"
            />
            <div className="flex gap-2">
              <button
                onClick={handleCreateSession}
                disabled={busy || !newTopic.trim()}
                className="flex-1 border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright py-2.5 rounded-md text-sm font-medium transition-all disabled:opacity-50"
              >
                {busy ? 'Создаём…' : 'Начать сессию'}
              </button>
              <button
                onClick={() => { setShowTopicInput(false); setNewTopic('') }}
                className="px-4 border border-hairline hover:bg-raised dark:hover:bg-raised text-muted rounded-md text-sm transition-all"
              >
                Отмена
              </button>
            </div>
          </div>
        )}

        {contact.sessions.length === 0 && !showTopicInput && (
          <div className="bg-raised rounded-md border border-hairline p-8 text-center">
            <p className="text-muted text-sm">Сессий пока не было. Начните первую — выберите тему, которую хотите обсудить с {name}.</p>
          </div>
        )}

        {actionMsg && <p className="text-sm text-muted">{actionMsg}</p>}

        <div className="space-y-3">
          {contact.sessions.map(s => (
            <SessionCard
              key={s.sessionId}
              session={s}
              otherName={name}
              onNewRound={handleNewRound}
              onResolve={handleResolve}
              onDecline={handleDecline}
            />
          ))}
        </div>

        {/* Pair wiki */}
        <div className="bg-raised rounded-md border border-hairline p-5 space-y-3">
          <h3 className="font-semibold text-ink text-sm">Вики пары</h3>
          {wikiMsg && <p className="text-xs text-muted">{wikiMsg}</p>}
          <div className="flex gap-2">
            <button
              onClick={() => navigate(`/contacts/${id}/wiki`)}
              disabled={rebuilding || !hasWiki}
              className="flex-1 border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright py-2.5 rounded-md text-sm font-medium transition-all disabled:opacity-50"
            >
              Просмотр
            </button>
            <button
              onClick={handleDownload}
              disabled={rebuilding || !hasWiki}
              className="flex-1 border border-hairline hover:bg-raised dark:hover:bg-raised text-muted py-2.5 rounded-md text-sm font-medium transition-all disabled:opacity-50"
            >
              Скачать вики
            </button>
            <button
              onClick={handleRebuild}
              disabled={rebuilding}
              className="flex-1 border border-hairline hover:bg-raised dark:hover:bg-raised text-muted py-2.5 rounded-md text-sm font-medium transition-all disabled:opacity-50"
            >
              {rebuilding ? 'Пересоздаётся…' : 'Пересоздать вики'}
            </button>
          </div>
        </div>
      </div>
    </AppLayout>
  )
}
