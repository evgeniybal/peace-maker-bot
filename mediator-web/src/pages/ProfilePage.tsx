import { useState, useEffect } from 'react'
import { api, getAccessToken } from '../api/client'
import { AppLayout } from '../components/AppLayout'

const GENDERS = [
  { value: 'male', label: 'Мужской' },
  { value: 'female', label: 'Женский' },
  { value: null, label: 'Не указывать' },
]

export function ProfilePage() {
  const [name, setName] = useState('')
  const [gender, setGender] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)
  const [saving, setSaving] = useState(false)
  const [wikiMsg, setWikiMsg] = useState('')
  const [rebuilding, setRebuilding] = useState(false)

  useEffect(() => {
    api.getProfile().then(p => {
      setName(p.name ?? '')
      setGender(p.gender ?? null)
    }).catch(() => {})
  }, [])

  async function handleSave(e: React.FormEvent) {
    e.preventDefault()
    setSaving(true)
    await api.updateProfile(name.trim() || null, gender)
    setSaving(false)
    setSaved(true)
    setTimeout(() => setSaved(false), 2500)
  }

  async function handleRebuild() {
    setRebuilding(true)
    setWikiMsg('')
    try {
      const data = await api.rebuildWiki()
      setWikiMsg(data.rebuilt === 0
        ? 'Нет завершённых сессий для восстановления'
        : `Вики восстановлена (${data.rebuilt} сессий)`)
    } catch {
      setWikiMsg('Ошибка при восстановлении')
    } finally {
      setRebuilding(false)
    }
  }

  async function handleDownload() {
    const token = getAccessToken()
    const res = await fetch(api.downloadProfileWiki(), {
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
    if (res.status === 404) { setWikiMsg('Вики создаётся после первого синтеза — когда оба участника завершат коучинг'); return }
    if (!res.ok) { setWikiMsg('Ошибка при скачивании'); return }
    const blob = await res.blob()
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = 'profile-wiki.zip'
    a.click()
  }

  return (
    <AppLayout>
      <div className="space-y-6">
        <div>
          <h1 className="text-2xl font-bold text-slate-800">Мой профиль</h1>
          <p className="text-slate-500 text-sm mt-1">Личные данные и настройки</p>
        </div>

        {/* Profile form */}
        <div className="bg-white rounded-3xl border border-slate-100 shadow-sm p-6">
          <form onSubmit={handleSave} className="space-y-5">
            <div>
              <label className="block text-sm font-medium text-slate-700 mb-1">Имя</label>
              <input
                type="text"
                value={name}
                onChange={e => setName(e.target.value)}
                placeholder="Как вас называть?"
                maxLength={100}
                className="w-full border border-slate-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>

            <div>
              <label className="block text-sm font-medium text-slate-700 mb-2">Пол</label>
              <div className="flex gap-3">
                {GENDERS.map(g => (
                  <button
                    key={String(g.value)}
                    type="button"
                    onClick={() => setGender(g.value)}
                    className={`flex-1 py-2.5 rounded-xl text-sm font-medium border transition-all ${
                      gender === g.value
                        ? 'bg-blue-600 text-white border-blue-600'
                        : 'bg-white text-slate-600 border-slate-200 hover:border-slate-300'
                    }`}
                  >
                    {g.label}
                  </button>
                ))}
              </div>
            </div>

            <button
              type="submit"
              disabled={saving}
              className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all disabled:opacity-50 shadow-sm shadow-blue-200"
            >
              {saving ? 'Сохраняем…' : saved ? '✓ Сохранено' : 'Сохранить'}
            </button>
          </form>
        </div>

        {/* Wiki */}
        <div className="bg-white rounded-3xl border border-slate-100 shadow-sm p-6 space-y-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 bg-blue-50 rounded-2xl flex items-center justify-center">
              <svg className="w-5 h-5 text-blue-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
              </svg>
            </div>
            <div>
              <h2 className="font-semibold text-slate-800">Персональная вики</h2>
              <p className="text-slate-500 text-sm">Обновляется после каждой сессии</p>
            </div>
          </div>
          <button
            onClick={handleDownload}
            className="w-full border border-slate-200 hover:bg-slate-50 text-slate-700 py-3 rounded-2xl font-medium text-sm transition-all"
          >
            Скачать вики (Obsidian)
          </button>
          <button
            onClick={handleRebuild}
            disabled={rebuilding}
            className="w-full border border-slate-200 hover:bg-slate-50 text-slate-500 py-2.5 rounded-2xl font-medium text-xs transition-all disabled:opacity-50"
          >
            {rebuilding ? 'Восстанавливаем…' : 'Пересоздать вики из базы'}
          </button>
          {wikiMsg && <p className="text-sm text-slate-400 text-center">{wikiMsg}</p>}
        </div>

        {/* Import history */}
        <div className="bg-white rounded-3xl border border-slate-100 shadow-sm p-6 space-y-2">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 bg-amber-50 rounded-2xl flex items-center justify-center">
              <svg className="w-5 h-5 text-amber-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M4 16v1a3 3 0 003 3h10a3 3 0 003-3v-1m-4-8l-4-4m0 0L8 8m4-4v12" />
              </svg>
            </div>
            <div>
              <h2 className="font-semibold text-slate-800">Импорт истории</h2>
              <p className="text-slate-500 text-sm">ChatGPT, Gemini — скоро</p>
            </div>
          </div>
          <a
            href="https://github.com/evgeniybal/peace-maker-bot/issues/22"
            target="_blank"
            rel="noreferrer"
            className="text-sm text-blue-500 hover:underline"
          >
            Следить за прогрессом →
          </a>
        </div>
      </div>
    </AppLayout>
  )
}
