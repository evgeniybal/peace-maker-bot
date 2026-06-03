import { useState } from 'react'
import { useNavigate, useParams, useLocation, Link, Navigate } from 'react-router-dom'
import { api } from '../api/client'
import { useAuth } from '../context/AuthContext'

export function InvitePage() {
  const { token } = useParams<{ token: string }>()
  const navigate = useNavigate()
  const location = useLocation()
  const { isAuthenticated, isLoading } = useAuth()
  const [status, setStatus] = useState<'idle' | 'loading' | 'error'>('idle')
  const [errorCode, setErrorCode] = useState('')

  if (isLoading) return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 flex items-center justify-center">
      <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
    </div>
  )
  if (!isAuthenticated)
    return <Navigate to={`/login?redirect=${encodeURIComponent(location.pathname)}`} replace />

  async function handleAccept() {
    setStatus('loading')
    try {
      await api.acceptInvite(token!)
      navigate('/dashboard', { replace: true })
    } catch (e: unknown) {
      const msg = e instanceof Error ? e.message : ''
      setErrorCode(msg.includes('partner_has_relationship') ? 'partner_has_relationship'
        : msg.includes('invite_self') ? 'invite_self'
        : 'expired')
      setStatus('error')
    }
  }

  if (status === 'error') {
    return (
      <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 flex items-center justify-center p-4">
        <div className="w-full max-w-md bg-white rounded-3xl shadow-xl p-10 text-center space-y-4">
          <div className="w-14 h-14 bg-red-50 rounded-2xl flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-red-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                d="M12 8v4m0 4h.01M21 12a9 9 0 11-18 0 9 9 0 0118 0z" />
            </svg>
          </div>
          <h1 className="text-xl font-bold text-slate-800">Не удалось принять</h1>
          <p className="text-slate-500 text-sm leading-relaxed">
            {errorCode === 'partner_has_relationship'
              ? 'У вас уже есть активный проект медиации. Завершите его перед принятием нового приглашения.'
              : errorCode === 'invite_self'
              ? 'Нельзя принять собственное приглашение.'
              : 'Ссылка истекла или уже была использована. Попросите партнёра создать новую.'}
          </p>
          <Link to="/dashboard"
            className="inline-block w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all">
            На главную
          </Link>
        </div>
      </div>
    )
  }

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-white rounded-3xl shadow-xl p-10 text-center space-y-5">
        <div className="w-14 h-14 bg-blue-50 rounded-2xl flex items-center justify-center mx-auto">
          <svg className="w-7 h-7 text-blue-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
              d="M17 20h5v-2a3 3 0 00-5.356-1.857M17 20H7m10 0v-2c0-.656-.126-1.283-.356-1.857M7 20H2v-2a3 3 0 015.356-1.857M7 20v-2c0-.656.126-1.283.356-1.857m0 0a5.002 5.002 0 019.288 0M15 7a3 3 0 11-6 0 3 3 0 016 0z" />
          </svg>
        </div>
        <div>
          <h1 className="text-2xl font-bold text-slate-800">Вас пригласили</h1>
          <p className="text-slate-500 text-sm mt-1 leading-relaxed">
            Партнёр приглашает вас в приватный проект медиации
          </p>
        </div>
        <button
          onClick={handleAccept}
          disabled={status === 'loading'}
          className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-semibold text-sm transition-all disabled:opacity-50 shadow-md shadow-blue-200"
        >
          {status === 'loading' ? (
            <span className="flex items-center justify-center gap-2">
              <svg className="w-4 h-4 animate-spin" fill="none" viewBox="0 0 24 24">
                <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" />
                <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8v8H4z" />
              </svg>
              Принимаем…
            </span>
          ) : 'Принять приглашение'}
        </button>
      </div>
    </div>
  )
}
