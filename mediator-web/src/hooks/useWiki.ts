import { useEffect, useRef, useState } from 'react'
import { api, getAccessToken } from '../api/client'

type WikiStatus = {
  rebuilding: boolean
  progressDone: number | null
  progressTotal: number | null
  hasWiki: boolean
}

function rebuildMsg(s: WikiStatus): string {
  if (s.progressTotal != null) {
    const current = Math.min((s.progressDone ?? 0) + 1, s.progressTotal)
    return `Вики пересоздаётся — сессия ${current} из ${s.progressTotal}…`
  }
  return 'Вики пересоздаётся — это займёт несколько минут…'
}

// Shared wiki download/rebuild logic for ContactPage.
// The rebuild runs as a server-side Hangfire job: it keeps going when the tab
// is closed, so its status must come from the server, not from component state.
// We poll while a rebuild is in flight.
export function useWiki(contactId: string) {
  const [wikiMsg, setWikiMsg] = useState('')
  const [rebuilding, setRebuilding] = useState(false)
  const [hasWiki, setHasWiki] = useState(false)
  const wasRebuilding = useRef(false)

  useEffect(() => {
    setWikiMsg('')
    wasRebuilding.current = false
    api.wikiStatus(contactId)
      .then(s => {
        setHasWiki(s.hasWiki)
        setRebuilding(s.rebuilding)
        if (s.rebuilding) setWikiMsg(rebuildMsg(s))
      })
      .catch(() => {})
  }, [contactId])

  useEffect(() => {
    if (!rebuilding) return
    wasRebuilding.current = true
    const t = window.setInterval(async () => {
      try {
        const s = await api.wikiStatus(contactId)
        setHasWiki(s.hasWiki)
        if (s.rebuilding) {
          setWikiMsg(rebuildMsg(s))
        } else {
          setRebuilding(false)
          setWikiMsg('Вики готова — можно скачивать')
        }
      } catch {
        /* transient network error — keep polling */
      }
    }, 5000)
    return () => clearInterval(t)
  }, [rebuilding, contactId])

  async function handleRebuild() {
    // Easy to hit by accident — and a rebuild wipes and replays the whole
    // vault for minutes, blocking downloads for both partners meanwhile.
    if (!window.confirm('Пересоздать вики из базы? Это сотрёт текущие файлы вики и займёт несколько минут — скачивание будет недоступно до завершения.')) return
    setWikiMsg('')
    try {
      const data = await api.rebuildWiki()
      if (!data.started) {
        setWikiMsg('Нет завершённых сессий для восстановления')
      } else {
        setWikiMsg(data.alreadyRunning
          ? 'Вики уже пересоздаётся — повторный запуск не нужен'
          : 'Вики пересоздаётся — это займёт несколько минут…')
        setRebuilding(true) // polling effect takes over from here
      }
    } catch {
      setWikiMsg('Ошибка при восстановлении')
    }
  }

  async function handleDownload() {
    const token = getAccessToken()
    const res = await fetch(api.downloadWiki(contactId), {
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
    if (res.status === 409) { setWikiMsg('Вики ещё пересоздаётся — подождите завершения'); setRebuilding(true); return }
    if (res.status === 404) { setWikiMsg('Вики появится после первого синтеза'); return }
    if (!res.ok) { setWikiMsg('Ошибка при скачивании'); return }
    const blob = await res.blob()
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = 'pair-wiki.zip'
    a.click()
    URL.revokeObjectURL(url)
  }

  return { wikiMsg, rebuilding, hasWiki, handleRebuild, handleDownload }
}
