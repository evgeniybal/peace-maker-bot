import { useState, useRef, useEffect } from 'react'
import { api } from '../api/client'

type Msg = { role: 'user' | 'assistant'; content: string }

function PartnerLinkPanel({ partnerToken }: { partnerToken: string }) {
  const [copied, setCopied] = useState(false)
  const url = `${window.location.origin}/round/${partnerToken}`

  const copy = () => {
    navigator.clipboard.writeText(url)
    setCopied(true)
    setTimeout(() => setCopied(false), 2000)
  }

  return (
    <div className="px-4 py-2 bg-slate-50 dark:bg-slate-900 border-b border-slate-100 dark:border-slate-700 flex items-center gap-3 text-xs text-slate-500 dark:text-slate-400">
      <span className="shrink-0 font-medium text-slate-600 dark:text-slate-300">Ссылка для партнёра:</span>
      <span className="flex-1 truncate text-slate-400 dark:text-slate-300 font-mono">{url}</span>
      <button onClick={copy}
        className={`shrink-0 px-3 py-1 rounded-lg font-medium transition-all ${
          copied ? 'bg-green-100 dark:bg-green-900 text-green-700 dark:text-green-300' : 'bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-slate-500 dark:text-slate-400 hover:bg-slate-50 dark:hover:bg-slate-700'
        }`}>
        {copied ? '✓ Скопировано' : 'Скопировать'}
      </button>
    </div>
  )
}

export default function CoachingChat({ token }: { token: string }) {
  const [onboardingDone, setOnboardingDone] = useState(false)
  const [name, setName] = useState('')
  const [nameSet, setNameSet] = useState(false)
  const [msgs, setMsgs] = useState<Msg[]>([])
  const [input, setInput] = useState('')
  const [loading, setLoading] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [readyLoading, setReadyLoading] = useState(false)
  const [restoring, setRestoring] = useState(true)
  const partnerToken = sessionStorage.getItem(`partnerToken_${token}`) ?? null
  const bottom = useRef<HTMLDivElement>(null)
  const textareaRef = useRef<HTMLTextAreaElement>(null)

  // On (re)open: route finished sessions away, otherwise restore any in-progress
  // coaching so a reload / lost connection resumes where it left off.
  useEffect(() => {
    api.getCoachingDialog(token).then(s => {
      if (s.roundStatus === 'ReportsReady' || s.roundStatus === 'JointSession' || s.roundStatus === 'Agreed') {
        window.location.href = `/round/${token}/reports`
        return
      }
      if (s.isReady) {
        window.location.href = `/round/${token}/waiting`
        return
      }
      if (s.dialog && s.dialog.length > 0) {
        // Resume an existing conversation: skip onboarding/name screens.
        if (s.displayName) setName(s.displayName)
        setNameSet(true)
        setOnboardingDone(true)
        setMsgs(s.dialog.map(m => ({ role: m.role, content: m.content })))
        setDone(s.isComplete)
      } else if (s.displayName) {
        // Name pre-populated from profile — skip name form, auto-start coaching
        setName(s.displayName)
        setNameSet(true)
      }
      setRestoring(false)
    }).catch(() => setRestoring(false))
  }, [token])

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [msgs])

  // Auto-start first coach message when name is pre-filled from profile
  useEffect(() => {
    if (nameSet && onboardingDone && msgs.length === 0 && !loading && !restoring) {
      setLoading(true)
      api.sendCoachMessage(token, [])
        .then(r => setMsgs([{ role: 'assistant', content: r.message }]))
        .catch(() => setError('Не удалось подключиться. Попробуйте ещё раз.'))
        .finally(() => setLoading(false))
    }
  }, [nameSet, onboardingDone, restoring])

  const autoResize = () => {
    const el = textareaRef.current
    if (!el) return
    el.style.height = 'auto'
    el.style.height = Math.min(el.scrollHeight, 160) + 'px'
  }

  const submitName = async () => {
    if (!name.trim()) return
    setError(null)
    try {
      await api.setName(token, name.trim())
      setNameSet(true)
      setLoading(true)
      const r = await api.sendCoachMessage(token, [])
      setMsgs([{ role: 'assistant', content: r.message }])
    } catch {
      setError('Не удалось подключиться. Попробуйте ещё раз.')
    } finally {
      setLoading(false)
    }
  }

  const send = async () => {
    if (!input.trim() || loading) return
    const updated: Msg[] = [...msgs, { role: 'user', content: input }]
    setMsgs(updated)
    setInput('')
    if (textareaRef.current) textareaRef.current.style.height = 'auto'
    setLoading(true)
    setError(null)
    try {
      const r = await api.sendCoachMessage(token, updated)
      setMsgs([...updated, { role: 'assistant', content: r.message }])
      if (r.isComplete) setDone(true)
    } catch {
      setError('Ошибка отправки. Попробуйте ещё раз.')
      setMsgs(msgs)
    } finally {
      setLoading(false)
    }
  }

  const markReady = async () => {
    setReadyLoading(true)
    try {
      await api.markReady(token, msgs)
      window.location.href = `/round/${token}/waiting`
    } catch {
      setError('Не удалось отправить. Попробуйте ещё раз.')
      setReadyLoading(false)
    }
  }

  // While we check for an existing conversation, show nothing to avoid a flash
  // of the onboarding screen before a resumed chat loads.
  if (restoring) return (
    <div className="min-h-screen flex items-center justify-center">
      <div className="w-8 h-8 rounded-full border-4 border-blue-500 border-t-transparent animate-spin" />
    </div>
  )

  // Screen 0: Onboarding
  if (!onboardingDone) return (
    <div className="max-w-md mx-auto mt-20 p-8 bg-white dark:bg-slate-800 rounded-2xl shadow space-y-6">
      <h2 className="text-xl font-semibold text-slate-800 dark:text-slate-100">Как работает эта сессия</h2>
      <div className="space-y-3 text-slate-600 dark:text-slate-300 text-sm leading-relaxed">
        <p>Это приватное пространство для разбора конфликта.</p>
        <p>AI поговорит с каждым из вас отдельно, затем вы встретитесь в совместной сессии с AI-модератором.</p>
        <p>Твой разговор останется приватным — партнёр не увидит, что ты написал(а).</p>
        <p>Займёт около 15–20 минут.</p>
      </div>
      <button onClick={() => setOnboardingDone(true)}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium">
        Начать
      </button>
    </div>
  )

  // Screen 1: Name entry
  if (!nameSet) return (
    <div className="max-w-md mx-auto mt-20 p-8 bg-white dark:bg-slate-800 rounded-2xl shadow space-y-4">
      <h2 className="text-xl font-semibold text-slate-800 dark:text-slate-100">Как тебя зовут?</h2>
      <p className="text-slate-500 dark:text-slate-400 text-sm">Это имя увидит только AI — партнёру оно не передаётся</p>
      <input value={name} onChange={e => setName(e.target.value)}
        onKeyDown={e => e.key === 'Enter' && submitName()}
        className="w-full border border-slate-200 dark:border-slate-500 rounded-xl px-4 py-3 focus:outline-none focus:ring-2 focus:ring-blue-300 dark:bg-slate-900 dark:text-slate-100"
        placeholder="Твоё имя" autoFocus />
      {error && <p className="text-red-500 dark:text-red-400 text-sm">{error}</p>}
      <button onClick={submitName} disabled={loading}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium disabled:opacity-50">
        {loading ? 'Подключаемся...' : 'Далее'}
      </button>
    </div>
  )

  // Screen 2: Chat
  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-white dark:bg-slate-800 border-b border-slate-100 dark:border-slate-700 flex items-center gap-3">
        <div className="w-2 h-2 rounded-full bg-green-400" />
        <span className="text-sm text-slate-500 dark:text-slate-400">AI коуч слушает тебя</span>
      </div>

      {partnerToken && <PartnerLinkPanel partnerToken={partnerToken} />}

      <div className="flex-1 overflow-y-auto p-4 space-y-4">
        {msgs.map((m, i) => (
          <div key={i} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div className={`max-w-[75%] px-4 py-3 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap ${
              m.role === 'user'
                ? 'bg-blue-600 text-white rounded-br-sm'
                : 'bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-bl-sm shadow-sm'
            }`}>
              {m.content}
            </div>
          </div>
        ))}
        {loading && (
          <div className="flex justify-start">
            <div className="bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-2xl rounded-bl-sm px-4 py-3 shadow-sm">
              <span className="flex gap-1">
                <span className="w-2 h-2 rounded-full bg-slate-300 dark:bg-slate-400 animate-bounce" style={{ animationDelay: '0ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 dark:bg-slate-400 animate-bounce" style={{ animationDelay: '150ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 dark:bg-slate-400 animate-bounce" style={{ animationDelay: '300ms' }} />
              </span>
            </div>
          </div>
        )}
        <div ref={bottom} />
      </div>

      {done ? (
        <div className="p-4 bg-green-50 dark:bg-green-950 border-t border-green-100 text-center space-y-2">
          <p className="text-green-700 dark:text-green-300 text-sm font-medium">Разговор завершён ✓</p>
          <p className="text-green-600 dark:text-green-400 text-xs">Нажми кнопку когда будешь готов(а) ждать партнёра</p>
          <button onClick={markReady} disabled={readyLoading}
            className="w-full bg-green-600 text-white py-3 rounded-xl text-sm font-medium disabled:opacity-50">
            {readyLoading ? 'Отправляем...' : 'Готово — жду партнёра'}
          </button>
        </div>
      ) : (
        <div className="p-3 border-t border-slate-100 dark:border-slate-700 bg-white dark:bg-slate-800">
          {error && <p className="text-red-500 dark:text-red-400 text-xs mb-2 px-1">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize() }}
              onKeyDown={e => {
                if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() }
              }}
              rows={1}
              className="flex-1 border border-slate-200 dark:border-slate-500 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300 resize-none leading-relaxed dark:bg-slate-900 dark:text-slate-100"
              placeholder="Напиши... (Enter — отправить, Shift+Enter — новая строка)"
              disabled={loading}
            />
            <button onClick={send} disabled={loading || !input.trim()}
              className="bg-blue-600 text-white px-4 py-3 rounded-xl text-sm disabled:opacity-40 shrink-0 font-medium">
              →
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
