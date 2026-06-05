import { useEffect, useState } from 'react'
import { useNavigate, useParams, useLocation, Link, Navigate } from 'react-router-dom'
import { api } from '../api/client'
import { useAuth } from '../context/AuthContext'

type LoadState = 'loading' | 'ready' | 'invite_expired' | 'invite_self' | 'invite_not_found' | 'error'

export function InvitePage() {
  const { token } = useParams<{ token: string }>()
  const navigate = useNavigate()
  const location = useLocation()
  const { isAuthenticated, isLoading } = useAuth()
  const [inviterName, setInviterName] = useState<string | null>(null)
  const [loadState, setLoadState] = useState<LoadState>('loading')
  const [accepting, setAccepting] = useState(false)

  useEffect(() => {
    api.getInviteInfo(token!)
      .then(data => {
        setInviterName(data.inviterName)
        setLoadState('ready')
      })
      .catch((e: unknown) => {
        const msg = e instanceof Error ? e.message : ''
        if (msg.includes('invite_expired')) setLoadState('invite_expired')
        else if (msg.includes('invite_not_found') || msg.includes('404')) setLoadState('invite_not_found')
        else setLoadState('error')
      })
  }, [token])

  if (isLoading || loadState === 'loading') {
    return (
      <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 flex items-center justify-center">
        <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
      </div>
    )
  }

  // Error states
  if (loadState === 'invite_expired' || loadState === 'invite_not_found' || loadState === 'error') {
    const msg = loadState === 'invite_expired'
      ? 'Ссылка истекла — попросите новое приглашение'
      : loadState === 'invite_not_found'
      ? 'Приглашение не найдено'
      : 'Не удалось загрузить приглашение. Попробуйте ещё раз.'

    return (
      <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 flex items-center justify-center p-4">
        <div className="w-full max-w-md bg-white dark:bg-slate-800 rounded-3xl shadow-xl p-10 text-center space-y-4">
          <div className="w-14 h-14 bg-red-50 dark:bg-red-950 rounded-2xl flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-red-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                d="M12 8v4m0 4h.01M21 12a9 9 0 11-18 0 9 9 0 0118 0z" />
            </svg>
          </div>
          <h1 className="text-xl font-bold text-slate-800 dark:text-slate-100">Не удалось принять</h1>
          <p className="text-slate-500 dark:text-slate-400 text-sm leading-relaxed">{msg}</p>
          <Link to="/"
            className="inline-block w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all">
            На главную
          </Link>
        </div>
      </div>
    )
  }

  // Not authenticated: redirect to login with return path
  if (!isAuthenticated) {
    return <Navigate to={`/login?redirect=${encodeURIComponent(location.pathname)}`} replace />
  }

  async function handleAccept() {
    setAccepting(true)
    try {
      const result = await api.acceptInvite(token!)
      navigate(`/contacts/${result.contactId}`, { replace: true })
    } catch (e: unknown) {
      const msg = e instanceof Error ? e.message : ''
      if (msg.includes('invite_self')) setLoadState('invite_self')
      else if (msg.includes('invite_expired')) setLoadState('invite_expired')
      else if (msg.includes('invite_not_found') || msg.includes('404')) setLoadState('invite_not_found')
      else setLoadState('error')
      setAccepting(false)
    }
  }

  if (loadState === 'invite_self') {
    return (
      <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 flex items-center justify-center p-4">
        <div className="w-full max-w-md bg-white dark:bg-slate-800 rounded-3xl shadow-xl p-10 text-center space-y-4">
          <div className="w-14 h-14 bg-amber-50 dark:bg-amber-950 rounded-2xl flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-amber-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                d="M12 8v4m0 4h.01M21 12a9 9 0 11-18 0 9 9 0 0118 0z" />
            </svg>
          </div>
          <h1 className="text-xl font-bold text-slate-800 dark:text-slate-100">Это ваша ссылка</h1>
          <p className="text-slate-500 dark:text-slate-400 text-sm leading-relaxed">Это ваша собственная ссылка — её нужно передать другому человеку.</p>
          <Link to="/"
            className="inline-block w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all">
            На главную
          </Link>
        </div>
      </div>
    )
  }

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-white dark:bg-slate-800 rounded-3xl shadow-xl p-10 text-center space-y-5">
        <div className="w-14 h-14 bg-blue-50 dark:bg-blue-950 rounded-2xl flex items-center justify-center mx-auto">
          <svg className="w-7 h-7 text-blue-500 dark:text-blue-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
              d="M17 20h5v-2a3 3 0 00-5.356-1.857M17 20H7m10 0v-2c0-.656-.126-1.283-.356-1.857M7 20H2v-2a3 3 0 015.356-1.857M7 20v-2c0-.656.126-1.283.356-1.857m0 0a5.002 5.002 0 019.288 0M15 7a3 3 0 11-6 0 3 3 0 016 0z" />
          </svg>
        </div>
        <div>
          <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100">
            {inviterName ? `${inviterName} приглашает` : 'Вас пригласили'}
          </h1>
          <p className="text-slate-500 dark:text-slate-400 text-sm mt-1 leading-relaxed">
            {inviterName
              ? `${inviterName} приглашает вас создать связь для медиации`
              : 'Партнёр приглашает вас в приватный проект медиации'}
          </p>
        </div>
        <div className="bg-slate-50 dark:bg-slate-900 rounded-2xl px-5 py-4 text-left space-y-2">
          <p className="text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wide">Как это работает</p>
          <p className="text-sm text-slate-600 dark:text-slate-300 leading-relaxed">
            После принятия вы будете связаны как пара. Вы сможете начинать совместные сессии медиации по конкретным темам.
          </p>
        </div>
        <button
          onClick={handleAccept}
          disabled={accepting}
          className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-semibold text-sm transition-all disabled:opacity-50 shadow-md shadow-blue-200 dark:shadow-blue-900"
        >
          {accepting ? (
            <span className="flex items-center justify-center gap-2">
              <svg className="w-4 h-4 animate-spin" fill="none" viewBox="0 0 24 24">
                <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" />
                <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8v8H4z" />
              </svg>
              Принимаем…
            </span>
          ) : 'Подтвердить'}
        </button>
      </div>
    </div>
  )
}
