import { useState, useRef, useEffect } from 'react'
import { Link } from 'react-router-dom'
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
  const [agreementText, setAgreementText] = useState('')
  const [agreed, setAgreed] = useState(false)
  const [finishing, setFinishing] = useState(false)
  const [confirmFinish, setConfirmFinish] = useState(false)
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
      setSessionId(result.roundId)
      setMessages(result.messages)
    }).catch(() => setError('Не удалось войти в совместную сессию.'))
    // If the session was already wrapped up, show the saved outcome on reload.
    api.getAgreement(token).then(a => {
      if (a?.text) { setAgreed(true); setAgreementText(a.text) }
    }).catch(() => {})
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

  const finish = async () => {
    if (finishing) return
    setConfirmFinish(false)
    setFinishing(true)
    setError(null)
    try {
      const r = await api.finishSession(token)
      setAgreementText(r.text)
      setAgreed(true)
    } catch {
      setError('Не удалось подвести итог. Попробуйте ещё раз.')
      setFinishing(false)
    }
  }

  const isAI = (msg: JointMsg) => msg.senderToken === null
  const isMe = (msg: JointMsg) => msg.senderToken === token

  if (error) return (
    <div className="min-h-screen flex items-center justify-center">
      <div className="bg-white dark:bg-slate-800 rounded-2xl p-8 shadow text-center space-y-3">
        <p className="text-red-500 dark:text-red-400 font-medium">{error}</p>
        <button onClick={() => window.location.reload()}
          className="text-sm text-blue-500 dark:text-blue-400 underline">Обновить страницу</button>
      </div>
    </div>
  )

  if (agreed) return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-green-50 dark:from-slate-950 dark:to-slate-900 py-8 px-4">
      <div className="max-w-2xl mx-auto bg-white dark:bg-slate-800 rounded-3xl shadow-xl p-8 space-y-5">
        <div className="text-center space-y-3">
          <div className="w-14 h-14 bg-green-100 dark:bg-green-900 rounded-full flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-green-600 dark:text-green-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
            </svg>
          </div>
          <h2 className="text-2xl font-bold text-slate-800 dark:text-slate-100">Итог сессии</h2>
        </div>
        <div className="text-slate-700 dark:text-slate-300 text-sm leading-relaxed border-t border-slate-100 dark:border-slate-700 pt-5">
          <Markdown>{agreementText}</Markdown>
        </div>
        <div className="border-t border-slate-100 dark:border-slate-700 pt-4 space-y-3">
          <Link
            to="/"
            className="block w-full text-center bg-slate-800 hover:bg-slate-700 text-white py-3 rounded-2xl font-medium text-sm transition-all"
          >
            Вернуться к контактам
          </Link>
          <p className="text-slate-400 text-xs text-center">
            Сохранено — вы можете вернуться к этому в любой момент по своей ссылке.
          </p>
          <p className="text-slate-400 text-xs text-center leading-relaxed">
            Это бережная поддержка для разговора, а не замена очной психотерапии.
            Если переживания тяжёлые или не отпускают — обратитесь к специалисту.
          </p>
        </div>
      </div>
    </div>
  )

  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-white dark:bg-slate-800 border-b border-slate-100 dark:border-slate-700 flex items-center gap-3">
        <div className={`w-2 h-2 rounded-full ${partnerOnline ? 'bg-green-400' : 'bg-amber-400'}`} />
        <span className="text-sm text-slate-500 dark:text-slate-400 flex-1">
          Совместная сессия {!partnerOnline && '— партнёр временно отключился'}
        </span>
      </div>

      <div className="flex-1 overflow-y-auto p-4 space-y-3">
        {messages.map((m) => (
          <div key={m.id} className={`flex ${isAI(m) ? 'justify-center' : isMe(m) ? 'justify-end' : 'justify-start'}`}>
            {isAI(m) ? (
              <div className="max-w-[85%] bg-amber-50 dark:bg-amber-950 border border-amber-100 dark:border-amber-900 rounded-2xl px-4 py-3 text-sm text-slate-700 dark:text-slate-300 leading-relaxed">
                <Markdown>{m.content}</Markdown>
              </div>
            ) : (
              <div className={`max-w-[75%] px-4 py-3 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap ${
                isMe(m)
                  ? 'bg-blue-600 text-white rounded-br-sm'
                  : 'bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-bl-sm shadow-sm'
              }`}>
                {m.content}
              </div>
            )}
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

      {finishing ? (
        <div className="p-4 border-t border-green-100 bg-green-50 dark:bg-green-950 text-center space-y-2">
          <div className="w-6 h-6 mx-auto rounded-full border-2 border-green-500 border-t-transparent animate-spin" />
          <p className="text-green-700 dark:text-green-300 text-sm font-medium">AI подводит итог разговора...</p>
          <p className="text-green-600 dark:text-green-400 text-xs">Собираю выводы и договорённости — это займёт до минуты</p>
        </div>
      ) : confirmFinish ? (
        <div className="p-4 border-t border-green-100 bg-green-50 dark:bg-green-950 space-y-3">
          <div className="text-center space-y-1">
            <p className="text-slate-800 dark:text-slate-100 text-sm font-semibold">Завершить разговор и подвести итог?</p>
            <p className="text-slate-500 dark:text-slate-400 text-xs leading-relaxed">
              AI сделает финальный разбор: выводы, рекомендации и договорённости для вас обоих.
              После этого продолжить переписку будет нельзя.
            </p>
          </div>
          <div className="flex gap-2">
            <button onClick={() => setConfirmFinish(false)}
              className="flex-1 border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 py-2.5 rounded-xl text-sm font-medium hover:bg-white dark:bg-green-900 dark:hover:bg-slate-700">
              Отмена
            </button>
            <button onClick={finish}
              className="flex-1 bg-green-600 text-white py-2.5 rounded-xl text-sm font-medium hover:bg-green-700">
              Да, подвести итог
            </button>
          </div>
        </div>
      ) : (
        <div className="p-3 border-t border-slate-100 dark:border-slate-700 bg-white dark:bg-slate-800">
          {error && <p className="text-red-500 dark:text-red-400 text-xs px-1 mb-2">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize() }}
              onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() } }}
              rows={1}
              className="flex-1 border border-slate-200 dark:border-slate-500 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300 resize-none leading-relaxed dark:bg-slate-900 dark:text-slate-100"
              placeholder="Напиши... (Enter — отправить)"
              disabled={loading}
            />
            <button onClick={send} disabled={loading || !input.trim()}
              className="bg-blue-600 text-white px-4 py-3 rounded-xl text-sm disabled:opacity-40 shrink-0 font-medium">
              →
            </button>
          </div>
          {/* Separated + understated so it isn't pressed by accident; confirmation follows. */}
          <div className="mt-3 pt-3 border-t border-slate-100 dark:border-slate-700 text-center">
            <button onClick={() => setConfirmFinish(true)}
              className="text-slate-400 hover:text-green-700 dark:hover:text-green-400 text-xs font-medium transition-colors">
              Завершить разговор и подвести итог →
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
