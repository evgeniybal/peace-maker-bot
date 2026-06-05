import { describe, it, expect, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import { Avatar } from './Avatar'
import { useAvatar } from '../hooks/useAvatar'

vi.mock('../hooks/useAvatar', () => ({ useAvatar: vi.fn() }))

describe('Avatar', () => {
  it('falls back to first letter when no photo', () => {
    vi.mocked(useAvatar).mockReturnValue(null)
    render(<Avatar userId="u1" name="Ната" className="w-10 h-10" />)
    expect(screen.getByText('Н')).toBeInTheDocument()
  })

  it('renders img when photo is available', () => {
    vi.mocked(useAvatar).mockReturnValue('blob:fake-url')
    render(<Avatar userId="u1" name="Ната" className="w-10 h-10" />)
    const img = screen.getByRole('img')
    expect(img).toHaveAttribute('src', 'blob:fake-url')
  })
})
