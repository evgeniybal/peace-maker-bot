import { useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import { useAuth } from '../context/AuthContext'

const ghostTeal =
  'w-full border border-accent text-accent rounded-md py-3 font-semibold text-caption hover:border-accent-bright hover:text-accent-bright transition-colors disabled:opacity-50'

function Wordmark() {
  return (
    <div className="flex flex-col items-center gap-3">
      <svg className="w-8 h-8 text-ink" fill="none" stroke="currentColor" strokeWidth={1.5} viewBox="0 0 24 24">
        <path strokeLinecap="round" strokeLinejoin="round"
          d="M21 12c0 4.418-4.03 8-9 8a9.863 9.863 0 01-4.255-.949L3 20l1.395-3.72C3.512 15.042 3 13.574 3 12c0-4.418 4.03-8 9-8s9 3.582 9 8z" />
      </svg>
      <span className="font-wordmark font-bold uppercase tracking-wordmark text-ink text-lg">
        AI&nbsp;Mediator
      </span>
    </div>
  )
}

export function Login() {
  const { isAuthenticated } = useAuth()
  const [searchParams] = useSearchParams()
  const redirect = searchParams.get('redirect') ?? undefined
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')

  if (isAuthenticated) return <Navigate to={redirect ?? '/'} replace />

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault()
    setError('')
    setLoading(true)
    try {
      await api.requestMagicLink(email, redirect)
      setSent(true)
    } catch {
      setError('Не удалось отправить письмо. Попробуйте ещё раз.')
    } finally {
      setLoading(false)
    }
  }

  if (sent) {
    return (
      <div className="min-h-screen bg-canvas flex items-center justify-center p-4">
        <div className="w-full max-w-md bg-raised border border-hairline rounded-md p-8 text-center space-y-5">
          <Wordmark />
          <h1 className="font-display text-heading-sm text-ink">Проверьте почту</h1>
          <p className="text-muted leading-relaxed">
            Мы отправили ссылку для входа на{' '}
            <span className="text-ink">{email}</span>.<br />
            Ссылка действует 15 минут.
          </p>
          <button
            onClick={() => { setSent(false); setEmail('') }}
            className="text-caption text-accent border-b border-transparent hover:border-accent transition-colors"
          >
            Отправить на другой адрес
          </button>
        </div>
      </div>
    )
  }

  return (
    <div className="min-h-screen bg-canvas flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-raised border border-hairline rounded-md p-8 space-y-6">
        <div className="text-center space-y-4">
          <Wordmark />
          <p className="text-muted text-caption">Войдите, чтобы начать или продолжить</p>
        </div>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label htmlFor="email" className="block text-caption text-muted mb-1">
              Email
            </label>
            <input
              id="email"
              type="email"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              required
              autoFocus
              placeholder="you@example.com"
              className="w-full bg-canvas border border-hairline rounded-md px-4 py-3 text-body text-ink placeholder:text-fog focus:outline-none focus:border-accent transition-colors"
            />
          </div>
          <button type="submit" disabled={loading} className={ghostTeal}>
            {loading ? 'Отправляем...' : 'Получить ссылку для входа'}
          </button>
        </form>

        {error && <p role="alert" className="text-caution text-caption text-center">{error}</p>}

        <p className="text-micro text-muted text-center">
          Без пароля — только ссылка на почту
        </p>

        <p className="text-caption text-center">
          <Link to="/about" className="text-accent border-b border-transparent hover:border-accent transition-colors">
            Что это и как работает →
          </Link>
        </p>
      </div>
    </div>
  )
}
