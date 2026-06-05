import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { ContactPage } from '../src/pages/ContactPage'
import { api } from '../src/api/client'
import { AuthProvider } from '../src/context/AuthContext'

vi.mock('../src/api/client', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    api: {
      getContact: vi.fn(),
      wikiStatus: vi.fn().mockResolvedValue({ rebuilding: false, progressDone: null, progressTotal: null, hasWiki: false }),
    },
  }
})
const mocked = vi.mocked(api)

function renderAt(id: string) {
  return render(
    <AuthProvider>
      <MemoryRouter initialEntries={[`/contacts/${id}`]}>
        <Routes><Route path="/contacts/:id" element={<ContactPage />} /></Routes>
      </MemoryRouter>
    </AuthProvider>
  )
}

describe('ContactPage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('shows sessions with statuses and a join button when a round awaits me', async () => {
    mocked.getContact.mockResolvedValue({
      contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
      sessions: [{
        sessionId: 's1', topic: 'Уборка', status: 'Active', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05',
        currentRound: { roundId: 'r1', roundNumber: 1, status: 'Waiting', myToken: 'tok', startedByMe: false },
        rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Waiting', createdAt: '2026-06-05', myToken: 'tok' }],
      }],
    })
    renderAt('c1')
    await waitFor(() => expect(screen.getByText('Уборка')).toBeInTheDocument())
    expect(screen.getByText(/присоединиться/i)).toBeInTheDocument()
  })

  it('completed round shows results link', async () => {
    mocked.getContact.mockResolvedValue({
      contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
      sessions: [{
        sessionId: 's1', topic: 'Уборка', status: 'Resolved', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null,
        rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Agreed', createdAt: '2026-06-05', myToken: 'tok' }],
      }],
    })
    renderAt('c1')
    await waitFor(() => expect(screen.getByText(/итоги раунда/i)).toBeInTheDocument())
  })
})
