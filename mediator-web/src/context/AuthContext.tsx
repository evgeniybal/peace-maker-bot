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
  isAdmin: boolean
  isLoading: boolean
  login: (accessToken: string, userId: string) => void
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthState | null>(null)

function parseJwtPayload(token: string): Record<string, unknown> {
  try {
    return JSON.parse(atob(token.split('.')[1]))
  } catch {
    return {}
  }
}

function parseUserIdFromJwt(token: string): string | null {
  const p = parseJwtPayload(token)
  return (p.sub ?? p.nameid ?? null) as string | null
}

function parseIsAdminFromJwt(token: string): boolean {
  const p = parseJwtPayload(token)
  // ASP.NET Core may use either compact "role" or the full XML URI claim name
  const role = p['role'] ??
    p['http://schemas.microsoft.com/ws/2008/06/identity/claims/role']
  if (Array.isArray(role)) return role.includes('admin')
  return role === 'admin'
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [userId, setUserId] = useState<string | null>(null)
  const [isAdmin, setIsAdmin] = useState(false)
  const [isLoading, setIsLoading] = useState(true)

  useEffect(() => {
    fetch('/api/auth/refresh', { method: 'POST', credentials: 'include' })
      .then(res => res.ok ? res.json() : null)
      .then(data => {
        if (data?.accessToken) {
          setAccessToken(data.accessToken)
          setUserId(parseUserIdFromJwt(data.accessToken))
          setIsAdmin(parseIsAdminFromJwt(data.accessToken))
        }
      })
      .catch(() => {})
      .finally(() => setIsLoading(false))
  }, [])

  const login = useCallback((accessToken: string, uid: string) => {
    setAccessToken(accessToken)
    setUserId(uid)
    setIsAdmin(parseIsAdminFromJwt(accessToken))
  }, [])

  const logout = useCallback(async () => {
    clearAvatarCache()
    await api.logout()
    setAccessToken(null)
    setUserId(null)
    setIsAdmin(false)
  }, [])

  return (
    <AuthContext.Provider value={{ isAuthenticated: !!userId, userId, isAdmin, isLoading, login, logout }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
