import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import { useAuth } from '../context/AuthContext'

function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  const copy = () => {
    navigator.clipboard.writeText(text)
    setCopied(true)
    setTimeout(() => setCopied(false), 2000)
  }
  return (
    <button onClick={copy}
      className={`text-xs px-3 py-1.5 rounded-lg font-medium transition-all ${
        copied ? 'bg-green-100 dark:bg-green-900 text-green-700 dark:text-green-300' : 'bg-raised hover:bg-raised dark:hover:bg-raised text-muted'
      }`}>
      {copied ? '✓ Скопировано' : 'Копировать'}
    </button>
  )
}

export default function CreateSession() {
  const [tokens, setTokens] = useState<{ tokenA: string; tokenB: string } | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const { isAuthenticated } = useAuth()
  const navigate = useNavigate()

  const create = async () => {
    if (isAuthenticated) {
      navigate('/')
      return
    }
    setLoading(true)
    setError(null)
    try {
      const r = await api.createAnonymousRound()
      sessionStorage.setItem(`partnerToken_${r.tokenA}`, r.tokenB)
      setTokens({ tokenA: r.tokenA, tokenB: r.tokenB })
    } catch {
      setError('Не удалось создать сессию. Попробуйте ещё раз.')
    } finally {
      setLoading(false)
    }
  }

  if (tokens) {
    const links = [tokens.tokenA, tokens.tokenB].map(t => `${window.location.origin}/round/${t}`)
    return (
      <div className="min-h-screen bg-canvas flex items-center justify-center p-4">
        <div className="w-full max-w-lg bg-raised rounded-md p-8 space-y-6">
          <div className="text-center">
            <div className="w-12 h-12 bg-green-100 dark:bg-green-900 rounded-md flex items-center justify-center mx-auto mb-4">
              <svg className="w-6 h-6 text-green-600 dark:text-green-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M5 13l4 4L19 7" />
              </svg>
            </div>
            <h1 className="font-display font-normal text-heading-sm text-ink">Сессия создана</h1>
            <p className="text-muted text-sm mt-1">Отправьте каждую ссылку участнику отдельно</p>
          </div>

          <div className="space-y-3">
            {links.map((link, i) => (
              <div key={i} className="border border-hairline rounded-md p-4 space-y-2">
                <div className="flex items-center justify-between">
                  <span className="text-xs font-semibold text-muted uppercase tracking-wide">
                    Участник {i + 1}
                  </span>
                  <CopyButton text={link} />
                </div>
                <p className="font-mono text-xs text-muted break-all bg-raised rounded-md px-3 py-2">
                  {link}
                </p>
              </div>
            ))}
          </div>

          <p className="text-xs text-muted text-center leading-relaxed">
            Каждый участник проходит коучинг отдельно и приватно.<br />
            Ни один из вас не увидит ответы другого.
          </p>
        </div>
      </div>
    )
  }

  return (
    <div className="min-h-screen bg-canvas flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-raised rounded-md p-10 text-center space-y-6">
        <div className="w-16 h-16 bg-raised rounded-md flex items-center justify-center mx-auto">
          <svg className="w-8 h-8 text-accent" fill="none" stroke="currentColor" viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
              d="M8 12h.01M12 12h.01M16 12h.01M21 12c0 4.418-4.03 8-9 8a9.863 9.863 0 01-4.255-.949L3 20l1.395-3.72C3.512 15.042 3 13.574 3 12c0-4.418 4.03-8 9-8s9 3.582 9 8z" />
          </svg>
        </div>

        <div>
          <h1 className="font-display font-normal text-heading text-ink">AI Mediator</h1>
          <p className="text-muted mt-2 leading-relaxed">
            Безопасное пространство для честного разговора.<br />
            AI помогает услышать друг друга.
          </p>
        </div>

        {error && (
          <div className="bg-raised text-caution text-sm rounded-md px-4 py-3">{error}</div>
        )}

        <Link to="/login"
          className="block w-full border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright py-4 rounded-md font-semibold text-base text-center transition-all">
          Войти / Зарегистрироваться
        </Link>

        <div className="relative flex items-center gap-3">
          <div className="flex-1 h-px bg-raised" />
          <span className="text-xs text-muted">или</span>
          <div className="flex-1 h-px bg-raised" />
        </div>

        <button onClick={create} disabled={loading}
          className="w-full border border-hairline hover:bg-raised dark:hover:bg-raised text-muted py-3 rounded-md font-medium text-sm transition-all disabled:opacity-50">
          {loading ? (
            <span className="flex items-center justify-center gap-2">
              <svg className="w-4 h-4 animate-spin" fill="none" viewBox="0 0 24 24">
                <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" />
                <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8v8H4z" />
              </svg>
              Создаём...
            </span>
          ) : 'Разовая сессия без аккаунта'}
        </button>

        <p className="text-xs text-muted">Анонимно · Приватно · История не сохраняется</p>
      </div>
    </div>
  )
}
