import { describe, it, expect, vi, beforeEach } from 'vitest'
import { setAccessToken, getAccessToken } from './client'

describe('auth token management', () => {
  beforeEach(() => setAccessToken(null))

  it('stores and retrieves access token', () => {
    setAccessToken('tok123')
    expect(getAccessToken()).toBe('tok123')
  })

  it('clears token when set to null', () => {
    setAccessToken('tok123')
    setAccessToken(null)
    expect(getAccessToken()).toBeNull()
  })
})
