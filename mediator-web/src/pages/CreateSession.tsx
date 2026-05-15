import { useState } from 'react'
import { api } from '../api/client'

export default function CreateSession() {
  const [tokens, setTokens] = useState<{ tokenA: string; tokenB: string } | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const create = async () => {
    setLoading(true)
    setError(null)
    try {
      const r = await api.createSession()
      setTokens({ tokenA: r.tokenA, tokenB: r.tokenB })
    } catch {
      setError('Не удалось создать сессию. Попробуйте ещё раз.')
    } finally {
      setLoading(false)
    }
  }

  if (tokens) return (
    <div className="max-w-lg mx-auto mt-20 p-8 bg-white rounded-2xl shadow space-y-6">
      <h1 className="text-2xl font-semibold text-slate-800">Сессия создана</h1>
      <p className="text-slate-500 text-sm">Отправьте каждую ссылку своему партнёру отдельно</p>
      {[tokens.tokenA, tokens.tokenB].map((t, i) => (
        <div key={i} className="p-4 bg-slate-50 rounded-xl">
          <p className="text-xs text-slate-400 mb-1">Ссылка {i + 1}</p>
          <p className="font-mono text-sm break-all text-slate-700">
            {window.location.origin}/session/{t}
          </p>
          <button onClick={() => navigator.clipboard.writeText(`${window.location.origin}/session/${t}`)}
            className="mt-2 text-xs text-blue-500 hover:text-blue-700">Скопировать</button>
        </div>
      ))}
    </div>
  )

  return (
    <div className="max-w-lg mx-auto mt-20 p-8 bg-white rounded-2xl shadow text-center">
      <h1 className="text-3xl font-semibold text-slate-800 mb-2">AI Mediator</h1>
      <p className="text-slate-500 mb-8">Безопасное пространство для честного разговора</p>
      {error && <p className="text-red-500 text-sm mb-4">{error}</p>}
      <button onClick={create} disabled={loading}
        className="bg-blue-600 hover:bg-blue-700 text-white px-8 py-3 rounded-xl font-medium disabled:opacity-50">
        {loading ? 'Создаём...' : 'Создать сессию'}
      </button>
    </div>
  )
}
