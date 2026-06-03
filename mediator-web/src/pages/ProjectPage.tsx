import { useEffect, useState } from 'react'
import { api } from '../api/client'

interface SessionSummary {
  sessionId: string
  roundNumber: number
  status: string
  createdAt: string
}

async function loadSessions(): Promise<SessionSummary[]> {
  const rel = await api.getActiveRelationship()
  if (!rel) return []
  try {
    const res = await fetch(
      `${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/api/sessions?relationshipId=${rel.relationshipId}`,
      {
        headers: {
          'Content-Type': 'application/json',
          ...(localStorage.getItem('token')
            ? { Authorization: `Bearer ${localStorage.getItem('token')}` }
            : {}),
        },
        credentials: 'include',
      }
    )
    if (!res.ok) return []
    return res.json()
  } catch {
    return []
  }
}

export function ProjectPage() {
  const [sessions, setSessions] = useState<SessionSummary[]>([])

  useEffect(() => { loadSessions().then(setSessions) }, [])

  function handleDownload() {
    window.open(api.downloadProjectWiki(), '_blank')
  }

  return (
    <div className="max-w-lg mx-auto mt-16 p-6">
      <div className="flex items-center justify-between mb-6">
        <h1 className="text-2xl font-semibold">Our project</h1>
        <button
          onClick={handleDownload}
          className="text-sm border rounded px-3 py-1.5 hover:bg-slate-100"
        >
          Download wiki (Obsidian)
        </button>
      </div>
      <h2 className="font-medium text-slate-700 mb-3">Session history</h2>
      {sessions.length === 0 ? (
        <p className="text-slate-500 text-sm">No sessions yet.</p>
      ) : (
        <ul className="space-y-2">
          {sessions.map((s) => (
            <li key={s.sessionId} className="border rounded px-4 py-3 text-sm">
              <span className="font-medium">Round {s.roundNumber}</span>
              <span className="text-slate-500 ml-2">
                {s.status} · {new Date(s.createdAt).toLocaleDateString()}
              </span>
            </li>
          ))}
        </ul>
      )}
      <a href="/dashboard" className="mt-6 inline-block text-sm text-slate-500 hover:underline">
        ← Back to dashboard
      </a>
    </div>
  )
}
