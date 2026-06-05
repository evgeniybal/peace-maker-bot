import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { ContactsPage } from '../src/pages/ContactsPage'
import { api } from '../src/api/client'
import { AuthProvider } from '../src/context/AuthContext'
import { ThemeProvider } from '../src/context/ThemeContext'

vi.mock('../src/api/client', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    api: {
      listContacts: vi.fn(),
      createContactInvite: vi.fn(),
      getProfile: vi.fn().mockResolvedValue({ name: 'Ольга', gender: null }),
    },
  }
})

const mocked = vi.mocked(api)

describe('ContactsPage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('renders contacts with awaitsMe badge', async () => {
    mocked.listContacts.mockResolvedValue([
      { contactId: 'c1', otherName: 'Эдуард', status: 'Active', inviteToken: null, awaitsMe: true, activeSessionCount: 1 },
      { contactId: 'c2', otherName: null, status: 'Pending', inviteToken: 'tok-2', awaitsMe: false, activeSessionCount: 0 },
    ])
    render(<AuthProvider><ThemeProvider><MemoryRouter><ContactsPage /></MemoryRouter></ThemeProvider></AuthProvider>)
    await waitFor(() => expect(screen.getByText('Эдуард')).toBeInTheDocument())
    expect(screen.getByText(/ждёт тебя/i)).toBeInTheDocument()
    expect(screen.getByText(/ссылка активна/i)).toBeInTheDocument()
  })

  it('shows empty state with add-contact button', async () => {
    mocked.listContacts.mockResolvedValue([])
    render(<AuthProvider><ThemeProvider><MemoryRouter><ContactsPage /></MemoryRouter></ThemeProvider></AuthProvider>)
    await waitFor(() =>
      expect(screen.getAllByRole('button', { name: /добавить контакта/i }).length).toBeGreaterThan(0))
  })
})
