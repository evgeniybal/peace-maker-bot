import { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import { useAuth } from '../context/AuthContext'

export function AuthMagic() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const { login } = useAuth()
  const [error, setError] = useState('')

  useEffect(() => {
    const token = searchParams.get('token')
    if (!token) { setError('Invalid link.'); return }

    api.verifyMagicLink(token)
      .then(({ accessToken }) => {
        const payload = JSON.parse(atob(accessToken.split('.')[1]))
        login(accessToken, payload.sub)
        const redirect = searchParams.get('redirect') ?? '/'
        navigate(redirect, { replace: true })
      })
      .catch(() => setError('Link is invalid or expired.'))
  }, [])

  if (error) return <p role="alert" className="max-w-md mx-auto mt-20 p-6 text-red-600 dark:text-red-400">{error}</p>
  return <p className="max-w-md mx-auto mt-20 p-6 text-slate-600 dark:text-slate-300">Signing you in…</p>
}
