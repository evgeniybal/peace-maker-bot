import { describe, it, expect, vi, beforeEach } from 'vitest'
import { renderHook, act } from '@testing-library/react'
import { AuthProvider, useAuth } from './AuthContext'

vi.mock('../api/client', () => ({
  setAccessToken: vi.fn(),
  api: {
    logout: vi.fn().mockResolvedValue(undefined),
  },
}))

describe('AuthContext', () => {
  it('starts unauthenticated', () => {
    const { result } = renderHook(() => useAuth(), { wrapper: AuthProvider })
    expect(result.current.isAuthenticated).toBe(false)
    expect(result.current.userId).toBeNull()
  })

  it('login sets authenticated state', () => {
    const { result } = renderHook(() => useAuth(), { wrapper: AuthProvider })
    act(() => result.current.login('tok123', 'user-abc'))
    expect(result.current.isAuthenticated).toBe(true)
    expect(result.current.userId).toBe('user-abc')
  })

  it('logout clears state', async () => {
    const { result } = renderHook(() => useAuth(), { wrapper: AuthProvider })
    act(() => result.current.login('tok123', 'user-abc'))
    await act(() => result.current.logout())
    expect(result.current.isAuthenticated).toBe(false)
    expect(result.current.userId).toBeNull()
  })
})
