import { useState, useRef, useEffect } from 'react'
import { api } from '../api/client'

type Msg = { role: 'user' | 'assistant'; content: string }

export default function CoachingChat({ token }: { token: string }) {
  const [name, setName] = useState('')
  const [nameSet, setNameSet] = useState(false)
  const [msgs, setMsgs] = useState<Msg[]>([])
  const [input, setInput] = useState('')
  const [loading, setLoading] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [readyLoading, setReadyLoading] = useState(false)
  const bottom = useRef<HTMLDivElement>(null)
  const textareaRef = useRef<HTMLTextAreaElement>(null)

  useEffect(() => {
    api.getSession(token).then(s => {
      if (s.sessionStatus === 'Complete') {
        window.location.href = `/session/${token}/reports`
      } else if (s.isReady) {
        window.location.href = `/session/${token}/waiting`
      }
    }).catch(() => {})
  }, [token])

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [msgs])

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
      window.location.href = `/session/${token}/waiting`
    } catch {
      setError('Не удалось отправить. Попробуйте ещё раз.')
      setReadyLoading(false)
    }
  }

  if (!nameSet) return (
    <div className="max-w-md mx-auto mt-20 p-8 bg-white rounded-2xl shadow space-y-4">
      <h2 className="text-xl font-semibold text-slate-800">Как тебя зовут?</h2>
      <p className="text-slate-500 text-sm">Это имя увидит только AI — партнёру оно не передаётся</p>
      <input value={name} onChange={e => setName(e.target.value)}
        onKeyDown={e => e.key === 'Enter' && submitName()}
        className="w-full border border-slate-200 rounded-xl px-4 py-3 focus:outline-none focus:ring-2 focus:ring-blue-300"
        placeholder="Твоё имя" autoFocus />
      {error && <p className="text-red-500 text-sm">{error}</p>}
      <button onClick={submitName} disabled={loading}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium disabled:opacity-50">
        {loading ? 'Подключаемся...' : 'Начать'}
      </button>
    </div>
  )

  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-white border-b border-slate-100 flex items-center gap-3">
        <div className="w-2 h-2 rounded-full bg-green-400" />
        <span className="text-sm text-slate-500">AI коуч слушает тебя</span>
      </div>

      <div className="flex-1 overflow-y-auto p-4 space-y-4">
        {msgs.map((m, i) => (
          <div key={i} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div className={`max-w-[75%] px-4 py-3 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap ${
              m.role === 'user'
                ? 'bg-blue-600 text-white rounded-br-sm'
                : 'bg-white border border-slate-200 text-slate-800 rounded-bl-sm shadow-sm'
            }`}>
              {m.content}
            </div>
          </div>
        ))}
        {loading && (
          <div className="flex justify-start">
            <div className="bg-white border border-slate-200 rounded-2xl rounded-bl-sm px-4 py-3 shadow-sm">
              <span className="flex gap-1">
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '0ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '150ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '300ms' }} />
              </span>
            </div>
          </div>
        )}
        <div ref={bottom} />
      </div>

      {done ? (
        <div className="p-4 bg-green-50 border-t border-green-100 text-center space-y-2">
          <p className="text-green-700 text-sm font-medium">Разговор завершён ✓</p>
          <p className="text-green-600 text-xs">Нажми кнопку когда будешь готов(а) ждать партнёра</p>
          <button onClick={markReady} disabled={readyLoading}
            className="w-full bg-green-600 text-white py-3 rounded-xl text-sm font-medium disabled:opacity-50">
            {readyLoading ? 'Отправляем...' : 'Готово — жду партнёра'}
          </button>
        </div>
      ) : (
        <div className="p-3 border-t border-slate-100 bg-white">
          {error && <p className="text-red-500 text-xs mb-2 px-1">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize() }}
              onKeyDown={e => {
                if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() }
              }}
              rows={1}
              className="flex-1 border border-slate-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300 resize-none leading-relaxed"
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
