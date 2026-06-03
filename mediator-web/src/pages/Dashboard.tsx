import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api } from '../api/client'

interface Relationship {
  relationshipId: string
  status: string
  roundCount: number
}

export function Dashboard() {
  const [rel, setRel] = useState<Relationship | null | undefined>(undefined)
  const [inviteToken, setInviteToken] = useState('')
  const [loading, setLoading] = useState(false)
  const navigate = useNavigate()

  useEffect(() => { api.getActiveRelationship().then(setRel) }, [])

  async function handleCreateInvite() {
    const data = await api.createRelationship()
    setInviteToken(data.inviteToken)
    api.getActiveRelationship().then(setRel)
  }

  async function handleStartSession() {
    setLoading(true)
    try {
      const { tokenA } = await api.createSession()
      navigate(`/session/${tokenA}`)
    } finally {
      setLoading(false)
    }
  }

  if (rel === undefined) return <p className="max-w-md mx-auto mt-20 p-6">Loading…</p>

  const inviteUrl = inviteToken
    ? `${window.location.origin}/invite/${inviteToken}`
    : null

  if (!rel) {
    return (
      <div className="max-w-md mx-auto mt-20 p-6">
        <h1 className="text-2xl font-semibold mb-4">Your mediation space</h1>
        <p className="mb-4 text-slate-600">Invite your partner to start.</p>
        {inviteUrl ? (
          <div className="space-y-3">
            <p className="text-sm font-medium">Share this link with your partner:</p>
            <div className="flex gap-2">
              <input
                readOnly
                value={inviteUrl}
                className="flex-1 border rounded px-3 py-2 text-sm"
                onClick={(e) => (e.target as HTMLInputElement).select()}
              />
              <button
                onClick={() => navigator.clipboard.writeText(inviteUrl)}
                className="border rounded px-3 py-2 text-sm hover:bg-slate-100"
              >
                Copy
              </button>
            </div>
            <p className="text-slate-500 text-sm">Waiting for them to accept…</p>
          </div>
        ) : (
          <button
            onClick={handleCreateInvite}
            className="bg-slate-800 text-white rounded px-4 py-2 hover:bg-slate-700"
          >
            Create invite link
          </button>
        )}
      </div>
    )
  }

  if (rel.status === 'Pending') {
    return (
      <div className="max-w-md mx-auto mt-20 p-6">
        <h1 className="text-2xl font-semibold mb-4">Waiting for partner</h1>
        <p className="text-slate-600">Your partner hasn't accepted the invite yet.</p>
      </div>
    )
  }

  return (
    <div className="max-w-md mx-auto mt-20 p-6 space-y-4">
      <h1 className="text-2xl font-semibold">Your project</h1>
      <p className="text-slate-600">Rounds completed: {rel.roundCount}</p>
      <button
        onClick={handleStartSession}
        disabled={loading}
        className="w-full bg-slate-800 text-white rounded px-4 py-2 hover:bg-slate-700 disabled:opacity-50"
      >
        {loading ? 'Starting…' : 'Start new round'}
      </button>
      <div className="flex gap-4 text-sm text-slate-500">
        <a href="/project" className="hover:underline">View full history</a>
        <span>·</span>
        <a href="/profile" className="hover:underline">My profile wiki</a>
      </div>
    </div>
  )
}
