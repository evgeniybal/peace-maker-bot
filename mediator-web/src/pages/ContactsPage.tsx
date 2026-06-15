import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import type { ContactListItem } from '../api/client'
import { AppLayout } from '../components/AppLayout'
import { Avatar } from '../components/Avatar'



function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  return (
    <button
      onClick={() => { navigator.clipboard.writeText(text); setCopied(true); setTimeout(() => setCopied(false), 2000) }}
      className={`text-xs px-3 py-1.5 rounded-lg font-medium transition-all ${copied ? 'bg-green-100 dark:bg-green-900 text-green-700 dark:text-green-300' : 'bg-raised hover:bg-raised dark:hover:bg-raised text-muted'}`}
    >
      {copied ? '✓ Скопировано' : 'Копировать'}
    </button>
  )
}

export function ContactsPage() {
  const [contacts, setContacts] = useState<ContactListItem[] | undefined>(undefined)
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
          <div className="w-6 h-6 border-2 border-accent border-t-transparent rounded-full animate-spin" />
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
            <h1 className="text-2xl font-bold text-ink">Контакты</h1>
            <p className="text-muted text-sm mt-1">Люди, с которыми вы ведёте медиацию</p>
          </div>
          {!hasPendingInvite && (
            <button
              onClick={handleAddContact}
              disabled={creating}
              className="border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright px-4 py-2.5 rounded-md font-medium text-sm transition-all disabled:opacity-50"
            >
              + Добавить контакта
            </button>
          )}
        </div>

        {contacts.length === 0 && (
          <div className="bg-raised rounded-md border border-hairline p-8 text-center space-y-3">
            <p className="text-muted">Пока никого нет.</p>
            <button
              onClick={handleAddContact}
              disabled={creating}
              className="border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright px-5 py-3 rounded-md font-medium text-sm transition-all disabled:opacity-50"
            >
              Добавить контакта
            </button>
          </div>
        )}

        <div className="space-y-3">
          {contacts.map(c => c.status === 'Pending' ? (
            <div key={c.contactId} className="bg-raised rounded-md border border-hairline p-5 space-y-3">
              <div className="flex items-center justify-between">
                <span className="font-medium text-ink">Пригласите собеседника</span>
                <span className="text-xs px-2.5 py-1 rounded-full bg-sky-50 dark:bg-sky-500/15 text-sky-700 dark:text-sky-300 font-medium">ссылка активна</span>
              </div>
              <div className="bg-raised rounded-md px-4 py-3 flex items-center justify-between gap-3">
                <span className="font-mono text-xs text-muted break-all">
                  {`${window.location.origin}/invite/${c.inviteToken}`}
                </span>
                <CopyButton text={`${window.location.origin}/invite/${c.inviteToken}`} />
              </div>
              <p className="text-xs text-muted">Перешлите ссылку одному человеку — Telegram, WhatsApp, почта. Ссылка одноразовая: контактом станет тот, кто примет её первым. Действует 72 часа.</p>
            </div>
          ) : (
            <Link
              key={c.contactId}
              to={`/contacts/${c.contactId}`}
              className="block bg-raised rounded-md border border-hairline p-5 hover:border-accent transition-colors"
            >
              <div className="flex items-center justify-between">
                <div className="flex items-center gap-3">
                  <Avatar userId={c.otherUserId} name={c.otherName} className="w-10 h-10" />
                  <div>
                    <span className="font-medium text-ink">{c.otherName ?? 'Без имени'}</span>
                    <p className="text-xs text-muted mt-0.5">
                      {c.activeSessionCount > 0 ? `Активных сессий: ${c.activeSessionCount}` : 'Нет активных сессий'}
                    </p>
                  </div>
                </div>
                {c.awaitsMe && (
                  <span className="text-xs px-2.5 py-1 rounded-full border border-accent bg-transparent text-accent hover:border-accent-bright hover:text-accent-bright font-medium animate-pulse">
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
