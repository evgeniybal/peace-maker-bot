import {
  createContext,
  useContext,
  useState,
  useCallback,
  type ReactNode,
} from 'react'
import { setAccessToken, api } from '../api/client'

interface AuthState {
  isAuthenticated: boolean
  userId: string | null
  login: (accessToken: string, userId: string) => void
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [userId, setUserId] = useState<string | null>(null)

  const login = useCallback((accessToken: string, uid: string) => {
    setAccessToken(accessToken)
    setUserId(uid)
  }, [])

  const logout = useCallback(async () => {
    await api.logout()
    setAccessToken(null)
    setUserId(null)
  }, [])

  return (
    <AuthContext.Provider value={{ isAuthenticated: !!userId, userId, login, logout }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
