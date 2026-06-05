import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import { AppLayout } from '../components/AppLayout'

interface ContactItem {
  contactId: string
  otherName: string | null
  status: string
  inviteToken: string | null
  awaitsMe: boolean
  activeSessionCount: number
}

function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  return (
    <button
      onClick={() => { navigator.clipboard.writeText(text); setCopied(true); setTimeout(() => setCopied(false), 2000) }}
      className={`text-xs px-3 py-1.5 rounded-lg font-medium transition-all ${copied ? 'bg-green-100 dark:bg-green-900 text-green-700 dark:text-green-300' : 'bg-slate-100 dark:bg-slate-700 hover:bg-slate-200 dark:hover:bg-slate-600 text-slate-600 dark:text-slate-300'}`}
    >
      {copied ? '✓ Скопировано' : 'Копировать'}
    </button>
  )
}

export function ContactsPage() {
  const [contacts, setContacts] = useState<ContactItem[] | undefined>(undefined)
  const [creating, setCreating] = useState(false)

  function refresh() { api.listContacts().then(setContacts) }
  useEffect(refresh, [])

  async function handleAddContact() {
    setCreating(true)
    try { await api.createContactInvite(); refresh() } finally { setCreating(false) }
  }

  if (contacts === undefined) {
    return (
      <AppLayout>
        <div className="flex items-center justify-center py-20">
          <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
        </div>
      </AppLayout>
    )
  }

  const hasPendingInvite = contacts.some(c => c.status === 'Pending')

  return (
    <AppLayout>
      <div className="space-y-6">
        <div className="flex items-center justify-between">
          <div>
            <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100">Контакты</h1>
            <p className="text-slate-500 dark:text-slate-400 text-sm mt-1">Люди, с которыми вы ведёте медиацию</p>
          </div>
          {!hasPendingInvite && (
            <button
              onClick={handleAddContact}
              disabled={creating}
              className="bg-blue-600 hover:bg-blue-700 text-white px-4 py-2.5 rounded-2xl font-medium text-sm transition-all disabled:opacity-50 shadow-sm shadow-blue-200 dark:shadow-blue-900"
            >
              + Добавить контакта
            </button>
          )}
        </div>

        {contacts.length === 0 && (
          <div className="bg-white dark:bg-slate-800 rounded-3xl shadow-sm border border-slate-100 dark:border-slate-700 p-8 text-center space-y-3">
            <p className="text-slate-500 dark:text-slate-400">Пока никого нет.</p>
            <button
              onClick={handleAddContact}
              disabled={creating}
              className="bg-blue-600 hover:bg-blue-700 text-white px-5 py-3 rounded-2xl font-medium text-sm transition-all disabled:opacity-50"
            >
              Добавить контакта
            </button>
          </div>
        )}

        <div className="space-y-3">
          {contacts.map(c => c.status === 'Pending' ? (
            <div key={c.contactId} className="bg-white dark:bg-slate-800 rounded-3xl shadow-sm border border-slate-100 dark:border-slate-700 p-5 space-y-3">
              <div className="flex items-center justify-between">
                <span className="font-medium text-slate-800 dark:text-slate-100">Пригласите собеседника</span>
                <span className="text-xs px-2.5 py-1 rounded-full bg-sky-50 dark:bg-sky-500/15 text-sky-700 dark:text-sky-300 font-medium">ссылка активна</span>
              </div>
              <div className="bg-slate-50 dark:bg-slate-900 rounded-2xl px-4 py-3 flex items-center justify-between gap-3">
                <span className="font-mono text-xs text-slate-500 dark:text-slate-400 break-all">
                  {`${window.location.origin}/invite/${c.inviteToken}`}
                </span>
                <CopyButton text={`${window.location.origin}/invite/${c.inviteToken}`} />
              </div>
              <p className="text-xs text-slate-400">Перешлите ссылку одному человеку — Telegram, WhatsApp, почта. Ссылка одноразовая: контактом станет тот, кто примет её первым. Действует 72 часа.</p>
            </div>
          ) : (
            <Link
              key={c.contactId}
              to={`/contacts/${c.contactId}`}
              className="block bg-white dark:bg-slate-800 rounded-3xl shadow-sm border border-slate-100 dark:border-slate-700 p-5 hover:shadow-md transition-shadow"
            >
              <div className="flex items-center justify-between">
                <div className="flex items-center gap-3">
                  <div className="w-10 h-10 bg-blue-50 dark:bg-blue-950 rounded-2xl flex items-center justify-center font-semibold text-blue-600 dark:text-blue-400">
                    {(c.otherName ?? '?').charAt(0).toUpperCase()}
                  </div>
                  <div>
                    <span className="font-medium text-slate-800 dark:text-slate-100">{c.otherName ?? 'Без имени'}</span>
                    <p className="text-xs text-slate-400 mt-0.5">
                      {c.activeSessionCount > 0 ? `Активных сессий: ${c.activeSessionCount}` : 'Нет активных сессий'}
                    </p>
                  </div>
                </div>
                {c.awaitsMe && (
                  <span className="text-xs px-2.5 py-1 rounded-full bg-blue-600 text-white font-medium animate-pulse">
                    ждёт тебя
                  </span>
                )}
              </div>
            </Link>
          ))}
        </div>
      </div>
    </AppLayout>
  )
}
