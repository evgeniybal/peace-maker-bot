import { useState } from 'react'
import { api } from '../api/client'
import { AppLayout } from '../components/AppLayout'

export function ProfilePage() {
  const [wikiMsg, setWikiMsg] = useState('')

  async function handleDownload() {
    const url = api.downloadProfileWiki()
    const res = await fetch(url, { credentials: 'include' })
    if (res.status === 404) {
      setWikiMsg('Вики появится после завершения первой сессии')
      return
    }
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
          <p className="text-slate-500 text-sm mt-1">Личная вики растёт после каждой сессии</p>
        </div>

        <div className="bg-white rounded-3xl border border-slate-100 shadow-sm p-6 space-y-4">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 bg-blue-50 rounded-2xl flex items-center justify-center">
              <svg className="w-5 h-5 text-blue-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
              </svg>
            </div>
            <div>
              <h2 className="font-semibold text-slate-800">Персональная вики</h2>
              <p className="text-slate-500 text-sm">Эмоциональные паттерны, ценности, потребности</p>
            </div>
          </div>
          <p className="text-slate-600 text-sm leading-relaxed">
            После каждой сессии AI анализирует ваш диалог и обновляет личную вики.
            Скачайте её в формате Obsidian для самостоятельного изучения.
          </p>
          <button
            onClick={handleDownload}
            className="w-full border border-slate-200 hover:bg-slate-50 text-slate-700 py-3 rounded-2xl font-medium text-sm transition-all"
          >
            Скачать вики (Obsidian)
          </button>
          {wikiMsg && <p className="text-sm text-slate-400 text-center">{wikiMsg}</p>}
        </div>

        <div className="bg-white rounded-3xl border border-slate-100 shadow-sm p-6 space-y-3">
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
          <p className="text-slate-500 text-sm">
            Загрузка истории переписки для автоматического создания вики.{' '}
            <a
              href="https://github.com/evgeniybal/peace-maker-bot/issues/22"
              target="_blank"
              rel="noreferrer"
              className="text-blue-500 hover:underline"
            >
              Следить за прогрессом →
            </a>
          </p>
        </div>
      </div>
    </AppLayout>
  )
}
