import { useState, useEffect, useRef } from 'react'
import { Link } from 'react-router-dom'
import { api, getAccessToken } from '../api/client'
import { AppLayout } from '../components/AppLayout'
import { Avatar } from '../components/Avatar'
import { invalidateAvatar } from '../hooks/useAvatar'
import { useAuth } from '../context/AuthContext'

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
  const [downloadMsg, setDownloadMsg] = useState('')
  const { userId } = useAuth()
  const [avatarKey, setAvatarKey] = useState(0)
  const [avatarMsg, setAvatarMsg] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)

  async function handleAvatarFile(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file || !userId) return
    setAvatarMsg('')
    try {
      await api.uploadAvatar(file)
      invalidateAvatar(userId)
      setAvatarKey(k => k + 1)
    } catch (err) {
      setAvatarMsg((err as Error).message === 'avatar_too_large'
        ? 'Файл больше 2 МБ'
        : 'Не удалось загрузить — нужна картинка JPEG/PNG/WebP')
    }
  }

  async function handleAvatarDelete() {
    if (!userId) return
    await api.deleteAvatar()
    invalidateAvatar(userId)
    setAvatarKey(k => k + 1)
    setAvatarMsg('')
  }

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

  async function handleDownloadPersona() {
    const token = getAccessToken()
    const res = await fetch(api.downloadProfileWiki(), {
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
    if (res.status === 404) { setDownloadMsg('Персональная вики появится после первой сессии'); return }
    if (!res.ok) { setDownloadMsg('Ошибка при скачивании'); return }
    const blob = await res.blob()
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = 'my-persona-wiki.zip'
    a.click()
    URL.revokeObjectURL(url)
    setDownloadMsg('')
  }

  return (
    <AppLayout>
      <div className="space-y-6">
        <div>
          <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100">Мой профиль</h1>
          <p className="text-slate-500 dark:text-slate-400 text-sm mt-1">Личные данные и настройки</p>
        </div>

        {/* Profile form */}
        <div className="bg-white dark:bg-slate-800 rounded-3xl border border-slate-100 dark:border-slate-700 shadow-sm p-6">
          <div className="flex items-center gap-4 mb-6">
            <Avatar key={avatarKey} userId={userId} name={name} className="w-16 h-16 text-xl" />
            <div className="space-y-1">
              <div className="flex gap-3">
                <button
                  type="button"
                  onClick={() => fileRef.current?.click()}
                  className="text-sm text-blue-600 dark:text-blue-400 hover:underline"
                >
                  Загрузить фото
                </button>
                <button
                  type="button"
                  onClick={handleAvatarDelete}
                  className="text-sm text-slate-400 hover:text-red-500 dark:hover:text-red-400"
                >
                  Убрать
                </button>
              </div>
              {avatarMsg && <p className="text-xs text-red-500 dark:text-red-400">{avatarMsg}</p>}
              <p className="text-xs text-slate-400">JPEG, PNG или WebP, до 2 МБ</p>
            </div>
            <input
              ref={fileRef}
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="hidden"
              onChange={handleAvatarFile}
            />
          </div>
          <form onSubmit={handleSave} className="space-y-5">
            <div>
              <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1">Имя</label>
              <input
                type="text"
                value={name}
                onChange={e => setName(e.target.value)}
                placeholder="Как вас называть?"
                maxLength={100}
                className="w-full border border-slate-200 dark:border-slate-500 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500 dark:bg-slate-900 dark:text-slate-100"
              />
            </div>

            <div>
              <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-2">Пол</label>
              <div className="flex gap-5">
                {GENDERS.map(g => (
                  <label
                    key={String(g.value)}
                    className="flex items-center gap-2 text-sm text-slate-600 dark:text-slate-300 cursor-pointer"
                  >
                    <input
                      type="radio"
                      name="gender"
                      checked={gender === g.value}
                      onChange={() => setGender(g.value)}
                      className="accent-blue-600"
                    />
                    {g.label}
                  </label>
                ))}
              </div>
            </div>

            <button
              type="submit"
              disabled={saving}
              className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all disabled:opacity-50 shadow-sm shadow-blue-200 dark:shadow-blue-900"
            >
              {saving ? 'Сохраняем…' : saved ? '✓ Сохранено' : 'Сохранить'}
            </button>
          </form>
        </div>

        {/* Persona wiki (profile-only, not pair wiki) */}
        <div className="bg-white dark:bg-slate-800 rounded-3xl border border-slate-100 dark:border-slate-700 shadow-sm p-6 space-y-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 bg-blue-50 dark:bg-blue-950 rounded-2xl flex items-center justify-center">
              <svg className="w-5 h-5 text-blue-500 dark:text-blue-400" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
              </svg>
            </div>
            <div>
              <h2 className="font-semibold text-slate-800 dark:text-slate-100">Персональная вики</h2>
              <p className="text-slate-500 dark:text-slate-400 text-sm">Ваш личный профиль, обновляется после каждой сессии</p>
            </div>
          </div>
<div className="flex gap-2">
            <Link
              to="/profile/wiki"
              className="flex-1 bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all text-center"
            >
              Просмотр графа
            </Link>
            <button
              onClick={handleDownloadPersona}
              className="flex-1 border border-slate-200 dark:border-slate-700 hover:bg-slate-50 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-300 py-3 rounded-2xl font-medium text-sm transition-all"
            >
              Скачать (Obsidian)
            </button>
          </div>
          {downloadMsg && <p className="text-sm text-slate-400 text-center">{downloadMsg}</p>}
          <p className="text-xs text-slate-400">Вики для пары доступна на странице каждого контакта.</p>
        </div>

        {/* Import history */}
        <div className="bg-white dark:bg-slate-800 rounded-3xl border border-slate-100 dark:border-slate-700 shadow-sm p-6 space-y-2">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 bg-amber-50 dark:bg-amber-950 rounded-2xl flex items-center justify-center">
              <svg className="w-5 h-5 text-amber-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M4 16v1a3 3 0 003 3h10a3 3 0 003-3v-1m-4-8l-4-4m0 0L8 8m4-4v12" />
              </svg>
            </div>
            <div>
              <h2 className="font-semibold text-slate-800 dark:text-slate-100">Импорт истории</h2>
              <p className="text-slate-500 dark:text-slate-400 text-sm">ChatGPT, Gemini — скоро</p>
            </div>
          </div>
          <a
            href="https://github.com/evgeniybal/peace-maker-bot/issues/22"
            target="_blank"
            rel="noreferrer"
            className="text-sm text-blue-500 dark:text-blue-400 hover:underline"
          >
            Следить за прогрессом →
          </a>
        </div>
      </div>
    </AppLayout>
  )
}
