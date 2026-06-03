import { useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api } from '../api/client'

export function InvitePage() {
  const { token } = useParams<{ token: string }>()
  const navigate = useNavigate()
  const [status, setStatus] = useState<'idle' | 'loading' | 'error'>('idle')
  const [errorMsg, setErrorMsg] = useState('')

  async function handleAccept() {
    setStatus('loading')
    try {
      await api.acceptInvite(token!)
      navigate('/dashboard', { replace: true })
    } catch {
      setErrorMsg('Could not accept invite. The link may have expired.')
      setStatus('error')
    }
  }

  return (
    <div className="max-w-md mx-auto mt-20 p-6">
      <h1 className="text-2xl font-semibold mb-4">You've been invited</h1>
      <p className="text-slate-600 mb-6">
        Your partner has invited you to a private mediation project.
      </p>
      {status === 'error' && (
        <p role="alert" className="text-red-600 text-sm mb-4">{errorMsg}</p>
      )}
      <button
        onClick={handleAccept}
        disabled={status === 'loading'}
        className="w-full bg-slate-800 text-white rounded px-4 py-2 hover:bg-slate-700 disabled:opacity-50"
      >
        {status === 'loading' ? 'Accepting…' : 'Accept invitation'}
      </button>
    </div>
  )
}
