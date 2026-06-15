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
      <div className="bg-raised rounded-md p-8 text-center space-y-3">
        <p className="text-caution font-medium">{error}</p>
        <button onClick={() => window.location.reload()}
          className="text-sm text-accent underline">Обновить страницу</button>
      </div>
    </div>
  )

  if (agreed) return (
    <div className="min-h-screen bg-canvas py-8 px-4">
      <div className="max-w-2xl mx-auto bg-raised rounded-md p-8 space-y-5">
        <div className="text-center space-y-3">
          <div className="w-14 h-14 bg-raised border border-assent rounded-full flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-assent" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
            </svg>
          </div>
          <h2 className="font-display font-normal text-heading-sm text-ink">Итог сессии</h2>
        </div>
        <div className="text-ink text-sm leading-relaxed border-t border-hairline pt-5">
          <Markdown>{agreementText}</Markdown>
        </div>
        <div className="border-t border-hairline pt-4 space-y-3">
          <Link
            to="/"
            className="block w-full text-center border border-hairline text-ink hover:border-accent hover:text-accent py-3 rounded-md font-medium text-sm transition-all"
          >
            Вернуться к контактам
          </Link>
          <p className="text-muted text-xs text-center">
            Сохранено — вы можете вернуться к этому в любой момент по своей ссылке.
          </p>
          <p className="text-muted text-xs text-center leading-relaxed">
            Это бережная поддержка для разговора, а не замена очной психотерапии.
            Если переживания тяжёлые или не отпускают — обратитесь к специалисту.
          </p>
        </div>
      </div>
    </div>
  )

  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-raised border-b border-hairline flex items-center gap-3">
        <div className={`w-2 h-2 rounded-full ${partnerOnline ? 'bg-assent' : 'bg-caution'}`} />
        <span className="text-sm text-muted flex-1">
          Совместная сессия {!partnerOnline && '— партнёр временно отключился'}
        </span>
      </div>

      <div className="flex-1 overflow-y-auto p-4 space-y-4">
        {messages.map((m) => {
          // Three-voice system (see DESIGN-mediator.md §5): identity is carried
          // by a colored side-edge + colored label + alignment — never a fill.
          const ai = isAI(m), me = isMe(m)
          const label = ai ? 'Медиатор' : me ? 'Вы' : 'Собеседник'
          const labelColor = ai ? 'text-voice-mediator' : me ? 'text-voice-b' : 'text-voice-a'
          const edge = ai
            ? 'border-l-2 border-l-voice-mediator'
            : me
              ? 'border-r-2 border-r-voice-b'
              : 'border-l-2 border-l-voice-a'
          return (
            <div key={m.id} className={`flex ${me ? 'justify-end' : 'justify-start'}`}>
              <div className={ai ? 'w-full max-w-[88%]' : 'max-w-[78%]'}>
                <div className={`text-micro font-semibold mb-1 ${labelColor} ${me ? 'text-right' : ''}`}>{label}</div>
                <div className={`border border-hairline ${edge} ${me ? 'bg-raised' : 'bg-canvas'} rounded-md px-4 py-3 text-sm text-ink leading-relaxed whitespace-pre-wrap`}>
                  {ai ? <Markdown>{m.content}</Markdown> : m.content}
                </div>
              </div>
            </div>
          )
        })}
        {loading && (
          <div className="flex justify-start">
            <div className="bg-canvas border border-hairline border-l-2 border-l-voice-mediator rounded-md px-4 py-3">
              <span className="flex gap-1">
                <span className="w-2 h-2 rounded-full bg-fog animate-bounce" style={{ animationDelay: '0ms' }} />
                <span className="w-2 h-2 rounded-full bg-fog animate-bounce" style={{ animationDelay: '150ms' }} />
                <span className="w-2 h-2 rounded-full bg-fog animate-bounce" style={{ animationDelay: '300ms' }} />
              </span>
            </div>
          </div>
        )}
        <div ref={bottom} />
      </div>

      {finishing ? (
        <div className="p-4 border-t border-hairline bg-raised text-center space-y-2">
          <div className="w-6 h-6 mx-auto rounded-full border-2 border-assent border-t-transparent animate-spin" />
          <p className="text-assent text-sm font-medium">AI подводит итог разговора...</p>
          <p className="text-muted text-xs">Собираю выводы и договорённости — это займёт до минуты</p>
        </div>
      ) : confirmFinish ? (
        <div className="p-4 border-t border-hairline bg-raised space-y-3">
          <div className="text-center space-y-1">
            <p className="text-ink text-sm font-semibold">Завершить разговор и подвести итог?</p>
            <p className="text-muted text-xs leading-relaxed">
              AI сделает финальный разбор: выводы, рекомендации и договорённости для вас обоих.
              После этого продолжить переписку будет нельзя.
            </p>
          </div>
          <div className="flex gap-2">
            <button onClick={() => setConfirmFinish(false)}
              className="flex-1 border border-hairline text-muted py-2.5 rounded-md text-sm font-medium hover:border-ink transition-colors">
              Отмена
            </button>
            <button onClick={finish}
              className="flex-1 border border-assent bg-transparent text-assent py-2.5 rounded-md text-sm font-medium hover:opacity-80 transition-opacity">
              Да, подвести итог
            </button>
          </div>
        </div>
      ) : (
        <div className="p-3 border-t border-hairline bg-raised">
          {error && <p className="text-caution text-xs px-1 mb-2">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize() }}
              onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() } }}
              rows={1}
              className="flex-1 bg-canvas text-ink border border-hairline rounded-md px-4 py-3 text-sm focus:outline-none focus:border-accent resize-none leading-relaxed transition-colors"
              placeholder="Напиши... (Enter — отправить)"
              disabled={loading}
            />
            <button onClick={send} disabled={loading || !input.trim()}
              className="border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright px-4 py-3 rounded-md text-sm disabled:opacity-40 shrink-0 font-semibold transition-colors">
              →
            </button>
          </div>
          {/* Separated + understated so it isn't pressed by accident; confirmation follows. */}
          <div className="mt-3 pt-3 border-t border-hairline text-center">
            <button onClick={() => setConfirmFinish(true)}
              className="text-muted hover:text-assent text-xs font-medium transition-colors">
              Завершить разговор и подвести итог →
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
