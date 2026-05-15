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

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [msgs])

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
    setMsgs(updated); setInput(''); setLoading(true); setError(null)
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
      <input value={name} onChange={e => setName(e.target.value)}
        onKeyDown={e => e.key === 'Enter' && submitName()}
        className="w-full border border-slate-200 rounded-xl px-4 py-3 focus:outline-none focus:ring-2 focus:ring-blue-300"
        placeholder="Твоё имя" />
      {error && <p className="text-red-500 text-sm">{error}</p>}
      <button onClick={submitName} disabled={loading}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium">Начать</button>
    </div>
  )

  return (
    <div className="max-w-lg mx-auto mt-4 flex flex-col" style={{ height: '90vh' }}>
      <div className="flex-1 overflow-y-auto space-y-3 p-4">
        {msgs.map((m, i) => (
          <div key={i} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div className={`max-w-xs px-4 py-3 rounded-2xl text-sm ${
              m.role === 'user' ? 'bg-blue-600 text-white' : 'bg-slate-100 text-slate-800'}`}>
              {m.content}
            </div>
          </div>
        ))}
        {loading && <p className="text-slate-400 text-sm pl-2">AI печатает...</p>}
        <div ref={bottom} />
      </div>
      {done ? (
        <div className="p-4 bg-green-50 border-t border-green-100 text-center">
          <p className="text-green-700 text-sm mb-3">Разговор завершён</p>
          <button onClick={markReady} disabled={readyLoading}
            className="bg-green-600 text-white px-6 py-2 rounded-xl text-sm font-medium disabled:opacity-50">
            Готово — жду партнёра
          </button>
        </div>
      ) : (
        <div className="p-4 border-t border-slate-100">
          {error && <p className="text-red-500 text-sm mb-2">{error}</p>}
          <div className="flex gap-2">
            <input value={input} onChange={e => setInput(e.target.value)}
              onKeyDown={e => e.key === 'Enter' && send()}
              className="flex-1 border border-slate-200 rounded-xl px-4 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300"
              placeholder="Напиши..." />
            <button onClick={send} disabled={loading}
              className="bg-blue-600 text-white px-4 py-2 rounded-xl text-sm disabled:opacity-40">→</button>
          </div>
        </div>
      )}
    </div>
  )
}
