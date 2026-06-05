import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { ContactPage } from '../src/pages/ContactPage'
import { api } from '../src/api/client'
import { AuthProvider } from '../src/context/AuthContext'
import { ThemeProvider } from '../src/context/ThemeContext'

vi.mock('../src/api/client', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    api: {
      getContact: vi.fn(),
      declineRound: vi.fn().mockResolvedValue(undefined),
      wikiStatus: vi.fn().mockResolvedValue({ rebuilding: false, progressDone: null, progressTotal: null, hasWiki: false }),
    },
  }
})
const mocked = vi.mocked(api)

function renderAt(id: string) {
  return render(
    <AuthProvider>
      <ThemeProvider>
        <MemoryRouter initialEntries={[`/contacts/${id}`]}>
          <Routes><Route path="/contacts/:id" element={<ContactPage />} /></Routes>
        </MemoryRouter>
      </ThemeProvider>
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
        roundCount: 1, lastActivityAt: '2026-06-05', resolutionSummary: null,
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
        roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null, resolutionSummary: null,
        rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Agreed', createdAt: '2026-06-05', myToken: 'tok' }],
      }],
    })
    renderAt('c1')
    await waitFor(() => expect(screen.getByText(/итоги раунда/i)).toBeInTheDocument())
  })

  it('waiting round shows decline button; confirm declines', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    mocked.getContact.mockResolvedValue({
      contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
      sessions: [{
        sessionId: 's1', topic: 'Уборка', status: 'Active', createdAt: '2026-06-05',
        roundCount: 1, lastActivityAt: '2026-06-05', resolutionSummary: null,
        currentRound: { roundId: 'r1', roundNumber: 1, status: 'Waiting', myToken: 'tok', startedByMe: false },
        rounds: [{ roundId: 'r1', roundNumber: 1, status: 'Waiting', createdAt: '2026-06-05', myToken: 'tok' }],
      }],
    })
    renderAt('c1')
    await waitFor(() => expect(screen.getByText(/отказаться/i)).toBeInTheDocument())
    await userEvent.click(screen.getByText(/отказаться/i))
    await waitFor(() => expect(mocked.declineRound).toHaveBeenCalledWith('tok'))
  })

  it('resolved session shows итог темы when present and готовится when null', async () => {
    mocked.getContact.mockResolvedValue({
      contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null,
      sessions: [
        { sessionId: 's1', topic: 'Уборка', status: 'Resolved', createdAt: '2026-06-05',
          roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null, rounds: [],
          resolutionSummary: '## С чего вы начали\nТекст итога' },
        { sessionId: 's2', topic: 'Отпуск', status: 'Resolved', createdAt: '2026-06-05',
          roundCount: 1, lastActivityAt: '2026-06-05', currentRound: null, rounds: [],
          resolutionSummary: null },
      ],
    })
    renderAt('c1')
    // s1 has summary → <summary> element shows "Итог темы"
    await waitFor(() => expect(screen.getAllByText(/итог темы/i).length).toBeGreaterThan(0))
    // s2 has null → shows "готовится" text
    expect(screen.getByText(/итог темы готовится/i)).toBeInTheDocument()
  })
})
