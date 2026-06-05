import { describe, it, expect, vi, beforeAll, beforeEach } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { WikiGraphPage } from './WikiGraphPage'
import type { WikiGraph } from '../api/client'

// The force-graph lib draws on canvas (unavailable in jsdom) — replace it with
// a button per node so tests can trigger onNodeClick.
vi.mock('react-force-graph-2d', () => ({
  default: (props: {
    graphData: { nodes: { id: string }[] }
    onNodeClick: (n: { id: string }) => void
  }) => (
    <div data-testid="graph">
      {props.graphData.nodes.map(n => (
        <button key={n.id} onClick={() => props.onNodeClick(n)}>{n.id}</button>
      ))}
    </div>
  ),
}))

const getProfileWikiGraph = vi.fn()
const getContactWikiGraph = vi.fn()
vi.mock('../api/client', () => ({
  api: {
    getProfileWikiGraph: () => getProfileWikiGraph(),
    getContactWikiGraph: (id: string) => getContactWikiGraph(id),
  },
}))

const GRAPH: WikiGraph = {
  nodes: [
    { id: 'избегание', title: 'Избегание конфликта', type: 'паттерн', group: 'персона', content: '# Избегание конфликта\nОписание с [[покой]].' },
    { id: 'покой', title: 'Покой', type: 'потребность', group: 'персона', content: '# Покой\nТело.' },
  ],
  links: [{ source: 'избегание', target: 'покой' }],
}

beforeAll(() => {
  // jsdom has no ResizeObserver
  globalThis.ResizeObserver = class {
    observe() {}
    unobserve() {}
    disconnect() {}
  } as unknown as typeof ResizeObserver
})

beforeEach(() => {
  getProfileWikiGraph.mockReset()
  getContactWikiGraph.mockReset()
})

function renderProfile() {
  return render(
    <MemoryRouter initialEntries={['/profile/wiki']}>
      <Routes>
        <Route path="/profile/wiki" element={<WikiGraphPage />} />
      </Routes>
    </MemoryRouter>,
  )
}

function renderContact() {
  return render(
    <MemoryRouter initialEntries={['/contacts/c-1/wiki']}>
      <Routes>
        <Route path="/contacts/:id/wiki" element={<WikiGraphPage />} />
      </Routes>
    </MemoryRouter>,
  )
}

describe('WikiGraphPage', () => {
  it('profile mode loads the profile graph', async () => {
    getProfileWikiGraph.mockResolvedValue(GRAPH)
    renderProfile()
    expect(await screen.findByTestId('graph')).toBeInTheDocument()
    expect(getProfileWikiGraph).toHaveBeenCalled()
    expect(getContactWikiGraph).not.toHaveBeenCalled()
  })

  it('contact mode loads the contact graph', async () => {
    getContactWikiGraph.mockResolvedValue(GRAPH)
    renderContact()
    await screen.findByTestId('graph')
    expect(getContactWikiGraph).toHaveBeenCalledWith('c-1')
  })

  it('shows rebuild message when error is rebuild_in_progress', async () => {
    getContactWikiGraph.mockRejectedValue(new Error('rebuild_in_progress'))
    renderContact()
    expect(await screen.findByText(/пересоздаётся/i)).toBeInTheDocument()
  })

  it('shows empty-wiki message on other errors', async () => {
    getProfileWikiGraph.mockRejectedValue(new Error('No wiki found for this user yet.'))
    renderProfile()
    expect(await screen.findByText(/вики ещё нет/i)).toBeInTheDocument()
  })

  it('shows generic failure message for non-wiki errors', async () => {
    getProfileWikiGraph.mockRejectedValue(new Error('500'))
    renderProfile()
    expect(await screen.findByText(/не удалось загрузить/i)).toBeInTheDocument()
  })

  it('clicking a node opens the content panel', async () => {
    getProfileWikiGraph.mockResolvedValue(GRAPH)
    renderProfile()
    await userEvent.click(await screen.findByRole('button', { name: 'избегание' }))
    expect(await screen.findByRole('heading', { name: 'Избегание конфликта' })).toBeInTheDocument()
    expect(screen.getByText(/Описание/)).toBeInTheDocument()
  })

  it('wikilink inside the panel focuses the target node', async () => {
    getProfileWikiGraph.mockResolvedValue(GRAPH)
    renderProfile()
    await userEvent.click(await screen.findByRole('button', { name: 'избегание' }))
    await userEvent.click(await screen.findByRole('link', { name: 'покой' }))
    expect(await screen.findByRole('heading', { name: 'Покой' })).toBeInTheDocument()
  })
})
