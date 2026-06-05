import { useEffect, useState } from 'react'
import { api, authedFetch } from '../api/client'

// Private images can't ride on <img src> — the API wants a Bearer header.
// Fetch once per user via authedFetch (401-refresh included), keep the object
// URL in a module cache. Cache semantics:
//   string  → photo (object URL)
//   null    → confirmed no avatar (404) — cached to avoid re-fetch storms
//   absent  → not fetched yet, or last attempt failed transiently (will retry)
const cache = new Map<string, string | null>()
// In-flight de-dupe: concurrent mounts of the same userId share one request.
const inflight = new Map<string, Promise<string | null | undefined>>()
// The server replies with Cache-Control: max-age=300, so after upload/delete
// the browser HTTP cache would serve the OLD bytes for up to 5 minutes.
// Bumping a per-user version changes the query string → guaranteed cache miss.
const versions = new Map<string, number>()

export function invalidateAvatar(userId: string) {
  const url = cache.get(userId)
  if (url) URL.revokeObjectURL(url)
  cache.delete(userId)
  inflight.delete(userId) // orphaned request self-discards (see load)
  versions.set(userId, (versions.get(userId) ?? 0) + 1)
}

// Called on logout: avatars are private photos — they must not outlive the session.
export function clearAvatarCache() {
  for (const url of cache.values()) if (url) URL.revokeObjectURL(url)
  cache.clear()
  inflight.clear()
}

function load(userId: string): Promise<string | null | undefined> {
  const existing = inflight.get(userId)
  if (existing) return existing
  const v = versions.get(userId)
  const url = api.avatarUrl(userId) + (v ? `?v=${v}` : '')
  const p: Promise<string | null | undefined> = authedFetch(url)
    .then(async res =>
      res.ok ? URL.createObjectURL(await res.blob())
        : res.status === 404 ? null
          : undefined) // transient (5xx, expired-refresh) — don't cache, retry next mount
    .catch(() => undefined)
    .then(u => {
      if (inflight.get(userId) === p) {
        inflight.delete(userId)
        if (u !== undefined) cache.set(userId, u)
        return u
      }
      // invalidated while in flight — discard, don't poison the cache
      if (typeof u === 'string') URL.revokeObjectURL(u)
      return undefined
    })
  inflight.set(userId, p)
  return p
}

export function useAvatar(userId?: string | null): string | null {
  const [url, setUrl] = useState<string | null>(
    userId ? cache.get(userId) ?? null : null)

  useEffect(() => {
    if (!userId) return
    if (cache.has(userId)) { setUrl(cache.get(userId)!); return }
    let ignore = false
    load(userId).then(u => { if (!ignore) setUrl(u ?? null) })
    return () => { ignore = true }
  }, [userId])

  return url
}
