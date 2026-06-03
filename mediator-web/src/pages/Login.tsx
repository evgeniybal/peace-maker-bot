import { useState } from 'react'
import { api } from '../api/client'

export function Login() {
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [error, setError] = useState('')

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault()
    setError('')
    try {
      await api.requestMagicLink(email)
      setSent(true)
    } catch {
      setError('Something went wrong. Please try again.')
    }
  }

  if (sent) {
    return (
      <div className="max-w-md mx-auto mt-20 p-6">
        <h1 className="text-2xl font-semibold mb-4">Check your email</h1>
        <p>
          We sent a sign-in link to <strong>{email}</strong>.
          It expires in 15 minutes.
        </p>
      </div>
    )
  }

  return (
    <div className="max-w-md mx-auto mt-20 p-6">
      <h1 className="text-2xl font-semibold mb-6">Sign in</h1>
      <form onSubmit={handleSubmit} className="space-y-4">
        <div>
          <label htmlFor="email" className="block text-sm font-medium mb-1">
            Email
          </label>
          <input
            id="email"
            type="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            required
            autoFocus
            className="w-full border rounded px-3 py-2"
          />
        </div>
        <button
          type="submit"
          className="w-full bg-slate-800 text-white rounded px-4 py-2 hover:bg-slate-700"
        >
          Send sign-in link
        </button>
      </form>
      {error && <p role="alert" className="mt-3 text-red-600 text-sm">{error}</p>}
    </div>
  )
}
