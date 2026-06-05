import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import CreateSession from '../src/pages/CreateSession'
import { AuthProvider } from '../src/context/AuthContext'

vi.mock('../src/api/client', () => ({
  api: {
    createAnonymousSession: vi.fn().mockResolvedValue({
      sessionId: 'sess-1', tokenA: 'aaaa-bbbb', tokenB: 'cccc-dddd'
    }),
  },
  setAccessToken: vi.fn(),
}))

test('shows session links after clicking create', async () => {
  render(
    <AuthProvider>
      <MemoryRouter>
        <CreateSession />
      </MemoryRouter>
    </AuthProvider>
  )
  fireEvent.click(screen.getByText(/Разовая сессия без аккаунта/i))
  await waitFor(() => expect(screen.getAllByText(/aaaa-bbbb/i).length).toBeGreaterThan(0))
})
