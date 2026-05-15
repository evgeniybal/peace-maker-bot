import { render, screen, waitFor } from '@testing-library/react'
import { vi } from 'vitest'
import Reports from '../src/pages/Reports'

vi.mock('../src/api/client', () => ({
  api: {
    getPersonalReport: vi.fn().mockResolvedValue({ report: 'Твои скрытые потребности...' }),
    getSharedReport: vi.fn().mockResolvedValue({ report: 'Общий отчёт', commonThemes: '[]' }),
  }
}))

test('shows personal report content', async () => {
  render(<Reports token="test-token" />)
  await waitFor(() => expect(screen.getByText(/Твои скрытые потребности/i)).toBeInTheDocument())
})
