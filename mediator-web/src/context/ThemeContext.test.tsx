import { describe, it, expect, beforeEach, vi } from 'vitest'
import { renderHook, act } from '@testing-library/react'
import { ThemeProvider, useTheme } from './ThemeContext'

let listeners: Array<(e: { matches: boolean }) => void> = []
let systemDark = false

beforeEach(() => {
  listeners = []
  systemDark = false
  localStorage.clear()
  document.documentElement.classList.remove('dark')
  vi.stubGlobal('matchMedia', vi.fn().mockImplementation((query: string) => ({
    matches: systemDark,
    media: query,
    addEventListener: (_event: string, cb: (e: { matches: boolean }) => void) => {
      listeners.push(cb)
    },
    removeEventListener: (_event: string, cb: (e: { matches: boolean }) => void) => {
      listeners = listeners.filter((l) => l !== cb)
    },
  })))
})

describe('ThemeContext', () => {
  it('defaults to system', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('system')
  })

  it('restores theme from localStorage', () => {
    localStorage.setItem('theme', 'dark')
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('ignores invalid localStorage value', () => {
    localStorage.setItem('theme', 'banana')
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('system')
  })

  it('setTheme(dark) adds class and persists', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('dark'))
    expect(document.documentElement.classList.contains('dark')).toBe(true)
    expect(localStorage.getItem('theme')).toBe('dark')
  })

  it('setTheme(light) removes class and persists', () => {
    document.documentElement.classList.add('dark')
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('light'))
    expect(document.documentElement.classList.contains('dark')).toBe(false)
    expect(localStorage.getItem('theme')).toBe('light')
  })

  it('system mode follows OS preference', () => {
    systemDark = true
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('system'))
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('system mode reacts to OS theme change', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('system'))
    expect(document.documentElement.classList.contains('dark')).toBe(false)
    act(() => listeners.forEach((cb) => cb({ matches: true })))
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('explicit theme does not react to OS change', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('light'))
    act(() => listeners.forEach((cb) => cb({ matches: true })))
    expect(document.documentElement.classList.contains('dark')).toBe(false)
  })
})
