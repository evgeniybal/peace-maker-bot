import { useState, useRef, useEffect } from 'react'
import { useSignalR } from '../hooks/useSignalR'
import { api } from '../api/client'
import type { JointMsg } from '../api/client'
import Markdown from '../components/Markdown'

export default function JointChat({ token }: { token: string }) {
  const [messages, setMessages] = useState<JointMsg[]>([])
  const [sessionId, setSessionId] = useState<string | null>(null)
  const [input, setInput] = useState('')
  const [loading, setLoading] = useState(false)
  const [partnerOnline, setPartnerOnline] = useState(true)
  const [agreementMode, setAgreementMode] = useState(false)
  const [agreementText, setAgreementText] = useState('')
  const [agreed, setAgreed] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const bottom = useRef<HTMLDivElement>(null)
  const textareaRef = useRef<HTMLTextAreaElement>(null)

  const { invoke, connected } = useSignalR(token, (event, data) => {
    if (event === 'JointMessage' && data) {
      const msg = data as JointMsg
      setMessages(prev => prev.some(m => m.id === msg.id) ? prev : [...prev, msg])
    }
    if (event === 'ParticipantDisconnected') setPartnerOnline(false)
    if (event === 'ParticipantReconnected') setPartnerOnline(true)
    if (event === 'AgreementReached' && data) {
      setAgreed(true)
      setAgreementText((data as { text: string }).text)
    }
  })

  useEffect(() => {
    api.enterJointSession(token).then(result => {
      setSessionId(result.sessionId)
      setMessages(result.messages)
    }).catch(() => setError('Не удалось войти в совместную сессию.'))
  }, [token])

  useEffect(() => {
    if (sessionId && connected) invoke('JoinJointRoom', sessionId)
  }, [sessionId, connected])

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [messages])

  const autoResize = () => {
    const el = textareaRef.current
    if (!el) return
    el.style.height = 'auto'
    el.style.height = Math.min(el.scrollHeight, 160) + 'px'
  }

  const send = async () => {
    if (!input.trim() || loading) return
    const content = input
    setInput('')
    if (textareaRef.current) textareaRef.current.style.height = 'auto'
    setLoading(true)
    try {
      await api.sendJointMessage(token, content)
    } catch {
      setError('Ошибка отправки.')
    } finally {
      setLoading(false)
    }
  }

  const submitAgreement = async () => {
    if (!agreementText.trim()) return
    try {
      await api.saveAgreement(token, agreementText, 'agreed')
    } catch {
      setError('Не удалось сохранить договорённость.')
    }
  }

  const isAI = (msg: JointMsg) => msg.senderToken === null
  const isMe = (msg: JointMsg) => msg.senderToken === token

  if (error) return (
    <div className="min-h-screen flex items-center justify-center">
      <div className="bg-white rounded-2xl p-8 shadow text-center space-y-3">
        <p className="text-red-500 font-medium">{error}</p>
        <button onClick={() => window.location.reload()}
          className="text-sm text-blue-500 underline">Обновить страницу</button>
      </div>
    </div>
  )

  if (agreed) return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-green-50 flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-white rounded-3xl shadow-xl p-10 text-center space-y-6">
        <div className="w-16 h-16 bg-green-100 rounded-full flex items-center justify-center mx-auto">
          <svg className="w-8 h-8 text-green-600" fill="none" stroke="currentColor" viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
          </svg>
        </div>
        <div>
          <h2 className="text-xl font-bold text-slate-800">Договорённость сохранена</h2>
          <p className="text-slate-500 text-sm mt-2 leading-relaxed">{agreementText}</p>
        </div>
      </div>
    </div>
  )

  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-white border-b border-slate-100 flex items-center gap-3">
        <div className={`w-2 h-2 rounded-full ${partnerOnline ? 'bg-green-400' : 'bg-amber-400'}`} />
        <span className="text-sm text-slate-500 flex-1">
          Совместная сессия {!partnerOnline && '— партнёр временно отключился'}
        </span>
      </div>

      <div className="flex-1 overflow-y-auto p-4 space-y-3">
        {messages.map((m) => (
          <div key={m.id} className={`flex ${isAI(m) ? 'justify-center' : isMe(m) ? 'justify-end' : 'justify-start'}`}>
            {isAI(m) ? (
              <div className="max-w-[85%] bg-amber-50 border border-amber-100 rounded-2xl px-4 py-3 text-sm text-slate-700 leading-relaxed">
                <Markdown>{m.content}</Markdown>
              </div>
            ) : (
              <div className={`max-w-[75%] px-4 py-3 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap ${
                isMe(m)
                  ? 'bg-blue-600 text-white rounded-br-sm'
                  : 'bg-white border border-slate-200 text-slate-800 rounded-bl-sm shadow-sm'
              }`}>
                {m.content}
              </div>
            )}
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

      {agreementMode ? (
        <div className="p-4 bg-green-50 border-t border-green-100 space-y-3">
          <p className="text-green-700 text-sm font-medium">Ваша договорённость</p>
          <textarea
            value={agreementText}
            onChange={e => setAgreementText(e.target.value)}
            rows={3}
            className="w-full border border-green-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-green-300 resize-none"
            placeholder="Опишите конкретную договорённость..."
          />
          <div className="flex gap-2">
            <button onClick={() => setAgreementMode(false)}
              className="flex-1 border border-slate-200 text-slate-600 py-2.5 rounded-xl text-sm">
              Назад
            </button>
            <button onClick={submitAgreement} disabled={!agreementText.trim()}
              className="flex-1 bg-green-600 text-white py-2.5 rounded-xl text-sm font-medium disabled:opacity-50">
              Сохранить
            </button>
          </div>
        </div>
      ) : (
        <div className="p-3 border-t border-slate-100 bg-white space-y-2">
          {error && <p className="text-red-500 text-xs px-1">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize() }}
              onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() } }}
              rows={1}
              className="flex-1 border border-slate-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300 resize-none leading-relaxed"
              placeholder="Напиши... (Enter — отправить)"
              disabled={loading}
            />
            <button onClick={send} disabled={loading || !input.trim()}
              className="bg-blue-600 text-white px-4 py-3 rounded-xl text-sm disabled:opacity-40 shrink-0 font-medium">
              →
            </button>
          </div>
          <button onClick={() => setAgreementMode(true)}
            className="w-full text-xs text-slate-400 hover:text-slate-600 py-1">
            Записать договорённость
          </button>
        </div>
      )}
    </div>
  )
}
