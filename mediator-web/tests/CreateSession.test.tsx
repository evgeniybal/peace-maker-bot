import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { vi } from 'vitest'
import CreateSession from '../src/pages/CreateSession'

vi.mock('../src/api/client', () => ({
  api: {
    createSession: vi.fn().mockResolvedValue({
      sessionId: 'sess-1', tokenA: 'aaaa-bbbb', tokenB: 'cccc-dddd'
    })
  }
}))

test('shows session links after clicking create', async () => {
  render(<CreateSession />)
  fireEvent.click(screen.getByText(/Создать сессию/i))
  await waitFor(() => expect(screen.getAllByText(/aaaa-bbbb/i).length).toBeGreaterThan(0))
})
