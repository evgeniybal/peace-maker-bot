import { useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import { useAuth } from '../context/AuthContext'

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
      <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 flex items-center justify-center p-4">
        <div className="w-full max-w-md bg-white dark:bg-slate-800 rounded-3xl shadow-xl p-10 text-center space-y-4">
          <div className="w-14 h-14 bg-blue-100 dark:bg-blue-900 rounded-2xl flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-blue-600 dark:text-blue-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                d="M3 8l7.89 5.26a2 2 0 002.22 0L21 8M5 19h14a2 2 0 002-2V7a2 2 0 00-2-2H5a2 2 0 00-2 2v10a2 2 0 002 2z" />
            </svg>
          </div>
          <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100">Проверьте почту</h1>
          <p className="text-slate-500 dark:text-slate-400 leading-relaxed">
            Мы отправили ссылку для входа на{' '}
            <span className="font-medium text-slate-700 dark:text-slate-300">{email}</span>.<br />
            Ссылка действует 15 минут.
          </p>
          <button
            onClick={() => { setSent(false); setEmail('') }}
            className="text-sm text-blue-600 dark:text-blue-400 hover:underline"
          >
            Отправить на другой адрес
          </button>
        </div>
      </div>
    )
  }

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-white dark:bg-slate-800 rounded-3xl shadow-xl p-10 space-y-6">
        <div className="text-center space-y-1">
          <div className="w-14 h-14 bg-blue-100 dark:bg-blue-900 rounded-2xl flex items-center justify-center mx-auto mb-4">
            <svg className="w-7 h-7 text-blue-600 dark:text-blue-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                d="M8 12h.01M12 12h.01M16 12h.01M21 12c0 4.418-4.03 8-9 8a9.863 9.863 0 01-4.255-.949L3 20l1.395-3.72C3.512 15.042 3 13.574 3 12c0-4.418 4.03-8 9-8s9 3.582 9 8z" />
            </svg>
          </div>
          <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100">AI Mediator</h1>
          <p className="text-slate-500 dark:text-slate-400 text-sm">Войдите, чтобы начать или продолжить</p>
        </div>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label htmlFor="email" className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1">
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
              className="w-full border border-slate-200 dark:border-slate-500 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500 bg-white dark:bg-slate-900 dark:text-slate-100"
            />
          </div>
          <button
            type="submit"
            disabled={loading}
            className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-semibold text-sm transition-all disabled:opacity-50 shadow-md shadow-blue-200 dark:shadow-blue-900"
          >
            {loading ? 'Отправляем...' : 'Получить ссылку для входа'}
          </button>
        </form>

        {error && <p role="alert" className="text-red-600 dark:text-red-400 text-sm text-center">{error}</p>}

        <p className="text-xs text-slate-400 text-center">
          Без пароля — только ссылка на почту
        </p>

        <p className="text-sm text-center">
          <Link to="/about" className="text-blue-600 dark:text-blue-400 hover:underline">
            Что это и как работает →
          </Link>
        </p>
      </div>
    </div>
  )
}
