import { useEffect, useState } from 'react'
import { api, getAccessToken } from '../api/client'

// Private images can't ride on <img src> — the API wants a Bearer header.
// Fetch once per user, keep the object URL in a module cache (null = no
// avatar, also cached to avoid re-fetching 404s every render).
const cache = new Map<string, string | null>()

export function invalidateAvatar(userId: string) {
  const url = cache.get(userId)
  if (url) URL.revokeObjectURL(url)
  cache.delete(userId)
}

export function useAvatar(userId?: string | null): string | null {
  const [url, setUrl] = useState<string | null>(
    userId ? cache.get(userId) ?? null : null)

  useEffect(() => {
    if (!userId) return
    if (cache.has(userId)) { setUrl(cache.get(userId)!); return }
    let ignore = false
    const token = getAccessToken()
    fetch(api.avatarUrl(userId), {
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
      .then(async res => (res.ok ? URL.createObjectURL(await res.blob()) : null))
      .catch(() => null)
      .then(u => {
        cache.set(userId, u ?? null)
        if (!ignore) setUrl(u ?? null)
      })
    return () => { ignore = true }
  }, [userId])

  return url
}
