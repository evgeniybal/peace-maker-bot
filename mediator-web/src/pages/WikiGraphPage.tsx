import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import ForceGraph2D from 'react-force-graph-2d'
import type { ForceGraphMethods, NodeObject } from 'react-force-graph-2d'
import { api } from '../api/client'
import type { WikiGraph, WikiGraphNode } from '../api/client'
import Markdown from '../components/Markdown'

// Obsidian-style palette: node color by frontmatter type. Unknown types get a
// stable hash-derived hue so new AI-emitted types stay distinguishable.
const TYPE_COLORS: Record<string, string> = {
  'паттерн': '#60a5fa', 'паттерны': '#60a5fa',
  'потребность': '#34d399', 'потребности': '#34d399',
  'ценность': '#fbbf24', 'ценности': '#fbbf24',
  'тема': '#f472b6', 'темы': '#f472b6',
  'раунд': '#a78bfa', 'сессии': '#a78bfa',
  'соглашение': '#4ade80', 'соглашения': '#4ade80',
  'персона': '#f87171',
}

function colorFor(type: string): string {
  if (TYPE_COLORS[type]) return TYPE_COLORS[type]
  let h = 0
  for (const c of type) h = (h * 31 + c.charCodeAt(0)) % 360
  return `hsl(${h}, 60%, 65%)`
}

type GraphNode = WikiGraphNode & NodeObject & { val: number; color: string }

// Constant on-screen dot size: world radius divided by zoom, so circles
// neither balloon when zooming in nor vanish when zooming out. Degree adds
// only a subtle bump (val = 1 + degree).
function nodeRadius(n: GraphNode, scale: number): number {
  return (1.5 + Math.sqrt(n.val)) / scale
}

export function WikiGraphPage() {
  const { id } = useParams<{ id: string }>()
  const [graph, setGraph] = useState<WikiGraph | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [selected, setSelected] = useState<WikiGraphNode | null>(null)
  const [hoverId, setHoverId] = useState<string | null>(null)
  const containerRef = useRef<HTMLDivElement>(null)
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const graphRef = useRef<ForceGraphMethods<any, any> | undefined>(undefined)
  const [dims, setDims] = useState({ width: 800, height: 600 })
  // The lib auto-zooms small graphs in (~4× for 9 nodes); label size must
  // grow relative to that initial view, not the absolute zoom — otherwise
  // labels open huge. Captured after the auto-zoom settles; null until then.
  const initialScaleRef = useRef<number | null>(null)

  useEffect(() => {
    let ignore = false
    const load = id ? api.getContactWikiGraph(id) : api.getProfileWikiGraph()
    load.then(g => { if (!ignore) setGraph(g) })
      .catch((e: Error) => { if (!ignore) setError(e.message) })
    return () => { ignore = true }
  }, [id])

  useEffect(() => {
    if (!graph) return
    initialScaleRef.current = null
    const t = setTimeout(() => {
      initialScaleRef.current = graphRef.current?.zoom() ?? null
    }, 500)
    return () => clearTimeout(t)
  }, [graph])

  useEffect(() => {
    const el = containerRef.current
    if (!el || typeof ResizeObserver === 'undefined') return
    const measure = () => setDims({ width: el.clientWidth, height: el.clientHeight })
    measure()
    const ro = new ResizeObserver(measure)
    ro.observe(el)
    return () => ro.disconnect()
  }, [graph])

  // The lib mutates node objects (adds x/y) — build fresh copies once per load.
  const data = useMemo(() => {
    if (!graph) return { nodes: [] as GraphNode[], links: [] }
    const degree = new Map<string, number>()
    for (const l of graph.links) {
      degree.set(l.source, (degree.get(l.source) ?? 0) + 1)
      degree.set(l.target, (degree.get(l.target) ?? 0) + 1)
    }
    return {
      nodes: graph.nodes.map(n => ({
        ...n, val: 1 + (degree.get(n.id) ?? 0), color: colorFor(n.type),
      })) as GraphNode[],
      links: graph.links.map(l => ({ ...l })),
    }
  }, [graph])

  const neighbors = useMemo(() => {
    const map = new Map<string, Set<string>>()
    if (!graph) return map
    for (const l of graph.links) {
      if (!map.has(l.source)) map.set(l.source, new Set())
      if (!map.has(l.target)) map.set(l.target, new Set())
      map.get(l.source)!.add(l.target)
      map.get(l.target)!.add(l.source)
    }
    return map
  }, [graph])

  function focusNode(targetId: string) {
    const node = data.nodes.find(n => n.id === targetId)
    if (!node) return
    setSelected(node)
    if (node.x != null && node.y != null) graphRef.current?.centerAt(node.x, node.y, 600)
  }

  const back = id ? `/contacts/${id}` : '/profile'
  const title = id ? 'Граф вики пары' : 'Граф персональной вики'

  if (error) {
    const msg = error === 'rebuild_in_progress'
      ? 'Вики пересоздаётся — попробуйте позже'
      : error.includes('No wiki') || error === '404'
        ? 'Вики ещё нет — завершите хотя бы один раунд'
        : 'Не удалось загрузить граф — попробуйте обновить страницу'
    return (
      <div className="min-h-screen bg-slate-900 text-slate-300 flex flex-col items-center justify-center gap-4">
        <p>{msg}</p>
        <Link to={back} className="text-blue-400 hover:underline text-sm">← Назад</Link>
      </div>
    )
  }

  if (!graph) {
    return (
      <div className="min-h-screen bg-slate-900 flex items-center justify-center">
        <div className="w-6 h-6 border-2 border-blue-400 border-t-transparent rounded-full animate-spin" />
      </div>
    )
  }

  // Drop the leading `# Title` line (the panel header already shows it) and
  // turn [[wikilinks]] into #wiki= links that focusNode handles.
  const panelContent = selected
    ? selected.content
        .replace(/^#\s.*\n?/, '')
        .replace(/\[\[([^\]]+)\]\]/g,
          (_, t: string) => `[${t}](#wiki=${encodeURIComponent(t)})`)
    : ''

  return (
    <div className="h-screen bg-slate-900 flex flex-col overflow-hidden">
      <div className="flex items-center justify-between px-4 py-3 border-b border-slate-800">
        <div>
          <Link to={back} className="text-xs text-slate-500 hover:text-slate-300">← Назад</Link>
          <h1 className="text-slate-200 font-semibold text-sm">{title}</h1>
        </div>
        <p className="text-xs text-slate-500">{graph.nodes.length} заметок · {graph.links.length} связей</p>
      </div>

      <div className="flex-1 flex min-h-0">
        <div ref={containerRef} className="flex-1 min-w-0">
          <ForceGraph2D
            ref={graphRef as React.MutableRefObject<ForceGraphMethods<any, any>>}
            width={dims.width}
            height={dims.height}
            graphData={data}
            backgroundColor="#0f172a"
            nodeLabel={node => (node as GraphNode).title}
            linkColor={link => {
              const s = typeof link.source === 'object' ? (link.source as GraphNode).id : link.source
              const t = typeof link.target === 'object' ? (link.target as GraphNode).id : link.target
              const active = hoverId && (s === hoverId || t === hoverId)
              return active ? 'rgba(148,163,184,0.9)' : 'rgba(100,116,139,0.25)'
            }}
            onNodeHover={node => setHoverId(node ? (node as GraphNode).id : null)}
            onNodeClick={node => focusNode((node as GraphNode).id)}
            nodeCanvasObject={(node, ctx, scale) => {
              const n = node as GraphNode
              const dimmed = hoverId && n.id !== hoverId && !neighbors.get(hoverId)?.has(n.id)
              // Obsidian-style zoom: dots keep a constant on-screen size
              // (world radius shrinks as zoom grows), while labels grow with
              // zoom (sub-linearly, √scale) so zooming in reads the text.
              const r = nodeRadius(n, scale)
              ctx.globalAlpha = dimmed ? 0.25 : 1
              ctx.beginPath()
              ctx.arc(n.x!, n.y!, r, 0, 2 * Math.PI)
              ctx.fillStyle = n.color
              ctx.fill()
              if (scale > 1.1 || n.id === hoverId || n.id === selected?.id) {
                // ~11px on the initial view; grows √ with zoom-in beyond it.
                const rel = initialScaleRef.current ? scale / initialScaleRef.current : 1
                const screenPx = Math.min(Math.max(11 * Math.sqrt(rel), 8), 24)
                const font = screenPx / scale
                ctx.font = `${font}px sans-serif`
                ctx.textAlign = 'center'
                ctx.fillStyle = 'rgba(226,232,240,0.85)'
                ctx.fillText(n.title, n.x!, n.y! + r + font)
              }
              ctx.globalAlpha = 1
            }}
            nodePointerAreaPaint={(node, color, ctx, scale) => {
              const n = node as GraphNode
              // Hit area matches the drawn dot plus ~4px of click padding.
              ctx.beginPath()
              ctx.arc(n.x!, n.y!, nodeRadius(n, scale) + 4 / scale, 0, 2 * Math.PI)
              ctx.fillStyle = color
              ctx.fill()
            }}
          />
        </div>

        {selected && (
          <div className="w-96 max-w-[45vw] border-l border-slate-800 bg-slate-950 overflow-y-auto p-5 text-slate-300 text-sm">
            <div className="flex items-start justify-between gap-2 mb-3">
              <h2 className="text-slate-100 font-semibold text-base">{selected.title}</h2>
              <button
                onClick={() => setSelected(null)}
                aria-label="Закрыть"
                className="text-slate-500 hover:text-slate-300"
              >
                ✕
              </button>
            </div>
            <p className="text-xs text-slate-500 mb-4">{selected.group} · {selected.type}</p>
            <Markdown onWikiLink={focusNode}>{panelContent}</Markdown>
          </div>
        )}
      </div>
    </div>
  )
}
