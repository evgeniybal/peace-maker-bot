import {
  createContext,
  useContext,
  useState,
  useCallback,
  useEffect,
  type ReactNode,
} from 'react'
import { clearAvatarCache } from '../hooks/useAvatar'
import { setAccessToken, api } from '../api/client'

interface AuthState {
  isAuthenticated: boolean
  userId: string | null
  isLoading: boolean
  login: (accessToken: string, userId: string) => void
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthState | null>(null)

function parseUserIdFromJwt(token: string): string | null {
  try {
    const payload = JSON.parse(atob(token.split('.')[1]))
    return payload.sub ?? payload.nameid ?? null
  } catch {
    return null
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [userId, setUserId] = useState<string | null>(null)
  const [isLoading, setIsLoading] = useState(true)

  // On mount: try to restore session via refresh cookie
  useEffect(() => {
    fetch('/api/auth/refresh', { method: 'POST', credentials: 'include' })
      .then(res => res.ok ? res.json() : null)
      .then(data => {
        if (data?.accessToken) {
          setAccessToken(data.accessToken)
          setUserId(parseUserIdFromJwt(data.accessToken))
        }
      })
      .catch(() => {})
      .finally(() => setIsLoading(false))
  }, [])

  const login = useCallback((accessToken: string, uid: string) => {
    setAccessToken(accessToken)
    setUserId(uid)
  }, [])

  const logout = useCallback(async () => {
    clearAvatarCache() // private photos must not outlive the session
    await api.logout()
    setAccessToken(null)
    setUserId(null)
  }, [])

  return (
    <AuthContext.Provider value={{ isAuthenticated: !!userId, userId, isLoading, login, logout }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
