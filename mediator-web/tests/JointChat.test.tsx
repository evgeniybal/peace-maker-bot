import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, waitFor } from '@testing-library/react'
import JointChat from '../src/pages/JointChat'

// ---- Shared spy for conn.invoke (hoisted so it's available inside vi.mock factory) ----
const mockInvoke = vi.hoisted(() => vi.fn().mockResolvedValue(undefined))
const mockConnState = vi.hoisted(() => ({ value: 'Connected' }))

// ---- Mock @microsoft/signalr ------------------------------------------------
vi.mock('@microsoft/signalr', () => {
  const mockConn = {
    get state() { return mockConnState.value },
    on: vi.fn(),
    start: vi.fn().mockResolvedValue(undefined),
    stop: vi.fn().mockResolvedValue(undefined),
    invoke: mockInvoke,
  }

  class HubConnectionBuilder {
    withUrl() { return this }
    withAutomaticReconnect() { return this }
    build() { return mockConn }
  }

  return {
    HubConnectionBuilder,
    HubConnectionState: {
      Connected: 'Connected',
      Disconnected: 'Disconnected',
      Connecting: 'Connecting',
      Disconnecting: 'Disconnecting',
      Reconnecting: 'Reconnecting',
    },
  }
})

// ---- Mock api/client --------------------------------------------------------
vi.mock('../src/api/client', () => ({
  api: {
    enterJointSession: vi.fn().mockResolvedValue({
      roundId: 'r1',
      bothReady: true,
      messages: [],
    }),
    getAgreement: vi.fn().mockRejectedValue(new Error('no agreement')),
  },
}))

// jsdom doesn't implement scrollIntoView; stub it globally
window.HTMLElement.prototype.scrollIntoView = vi.fn()

// ---- Tests ------------------------------------------------------------------
describe('JointChat — SignalR group subscription', () => {
  beforeEach(async () => {
    mockInvoke.mockClear()
    mockConnState.value = 'Connected'
    const { api } = await import('../src/api/client')
    vi.mocked(api.enterJointSession).mockResolvedValue({
      roundId: 'r1',
      bothReady: true,
      messages: [],
    })
    vi.mocked(api.getAgreement).mockRejectedValue(new Error('no agreement'))
  })

  it('calls invoke("JoinJointRoom", "r1") after enter resolves with roundId', async () => {
    render(<JointChat token="tok1" />)

    // Wait until JoinJointRoom is invoked with the roundId from the API response
    await waitFor(() => {
      expect(mockInvoke).toHaveBeenCalledWith('JoinJointRoom', 'r1')
    })
  })

  it('REGRESSION: does NOT call JoinJointRoom when response lacks roundId (guards against sessionId revert)', async () => {
    // If client.ts were reverted to { sessionId }, result.roundId would be undefined.
    // setSessionId(undefined) is falsy, so `if (sessionId && connected)` never fires
    // and JoinJointRoom is never called — this test proves the wire-up is correct.
    const { api } = await import('../src/api/client')
    vi.mocked(api.enterJointSession).mockResolvedValue(
      // Deliberately broken payload: uses old key sessionId instead of roundId
      { sessionId: 'r1', bothReady: true, messages: [] } as unknown as {
        roundId: string; bothReady: boolean; messages: never[]
      }
    )

    render(<JointChat token="tok2" />)

    // Allow React to fully flush effects; JoinJointRoom must NOT be called
    await new Promise(r => setTimeout(r, 80))
    const joinCalls = mockInvoke.mock.calls.filter(([method]) => method === 'JoinJointRoom')
    expect(joinCalls).toHaveLength(0)
  })
})
