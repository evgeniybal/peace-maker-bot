import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { InvitePage } from '../src/pages/InvitePage'
import { api } from '../src/api/client'
import { AuthProvider } from '../src/context/AuthContext'

vi.mock('../src/api/client', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    api: {
      getInviteInfo: vi.fn(),
      acceptInvite: vi.fn(),
    },
    setAccessToken: vi.fn(),
  }
})

// Mock AuthContext to simulate authenticated user
vi.mock('../src/context/AuthContext', async (orig) => {
  const mod = await orig() as object
  return {
    ...mod,
    useAuth: vi.fn().mockReturnValue({
      isAuthenticated: true,
      isLoading: false,
      logout: vi.fn(),
    }),
  }
})

const mocked = vi.mocked(api)

function renderInviteAt(path: string) {
  return render(
    <AuthProvider>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/invite/:token" element={<InvitePage />} />
          <Route path="/contacts/:id" element={<div>Contact page</div>} />
        </Routes>
      </MemoryRouter>
    </AuthProvider>
  )
}

describe('InvitePage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('shows inviter name and confirms link', async () => {
    mocked.getInviteInfo.mockResolvedValue({ inviterName: 'Ольга' })
    mocked.acceptInvite.mockResolvedValue({ contactId: 'c1', status: 'Active' })
    renderInviteAt('/invite/tok-1')
    await waitFor(() => expect(screen.getByRole('heading', { name: /Ольга приглашает/ })).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /подтвердить/i }))
    await waitFor(() => expect(mocked.acceptInvite).toHaveBeenCalledWith('tok-1'))
  })

  it('shows expired error when invite_expired', async () => {
    mocked.getInviteInfo.mockRejectedValue(new Error('invite_expired'))
    renderInviteAt('/invite/tok-expired')
    await waitFor(() => expect(screen.getByText(/Ссылка истекла/i)).toBeInTheDocument())
  })

  it('shows not found error when invite_not_found', async () => {
    mocked.getInviteInfo.mockRejectedValue(new Error('invite_not_found'))
    renderInviteAt('/invite/tok-missing')
    await waitFor(() => expect(screen.getByText(/Приглашение не найдено/i)).toBeInTheDocument())
  })

  it('shows invite_self error after clicking Подтвердить', async () => {
    mocked.getInviteInfo.mockResolvedValue({ inviterName: 'Анна' })
    mocked.acceptInvite.mockRejectedValue(new Error('invite_self'))
    renderInviteAt('/invite/tok-self')
    await waitFor(() => expect(screen.getByRole('button', { name: /подтвердить/i })).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /подтвердить/i }))
    await waitFor(() =>
      expect(screen.getByText(/Это ваша собственная ссылка — её нужно передать другому человеку\./i)).toBeInTheDocument()
    )
  })
})
