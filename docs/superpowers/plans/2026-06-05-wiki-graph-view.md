# Wiki Graph View Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Obsidian-style force-directed graph visualization of wiki vaults, opened via «Просмотр» buttons next to the existing «Скачать» buttons.

**Architecture:** A static `WikiGraphBuilder` (.NET) parses markdown wiki files (frontmatter `type:`, first `#` heading, `[[wikilinks]]`) into `{nodes, links}` JSON served by two new `WikiController` endpoints. A single React page `WikiGraphPage` renders the graph with `react-force-graph-2d` and shows node content in a side panel on click.

**Tech Stack:** ASP.NET Core (existing), xunit, React 19 + TypeScript + Vite, react-force-graph-2d (new dep), react-markdown (existing), vitest.

**Spec:** `docs/superpowers/specs/2026-06-05-wiki-graph-view-design.md`

---

### Task 0: Worktree and branch

**Files:** none (git only)

- [ ] **Step 1: Create worktree with feature branch off main**

```bash
cd /home/yevhenbal/github/mediator
git fetch origin
git worktree add /home/yevhenbal/github/mediator-wiki-graph -b feat/wiki-graph-view origin/main
```

Expected: `Preparing worktree (new branch 'feat/wiki-graph-view')`

- [ ] **Step 2: Move spec + plan into the worktree (they were drafted in the main checkout, which sits on an unrelated branch)**

```bash
mkdir -p /home/yevhenbal/github/mediator-wiki-graph/docs/superpowers/specs /home/yevhenbal/github/mediator-wiki-graph/docs/superpowers/plans
mv /home/yevhenbal/github/mediator/docs/superpowers/specs/2026-06-05-wiki-graph-view-design.md /home/yevhenbal/github/mediator-wiki-graph/docs/superpowers/specs/
mv /home/yevhenbal/github/mediator/docs/superpowers/plans/2026-06-05-wiki-graph-view.md /home/yevhenbal/github/mediator-wiki-graph/docs/superpowers/plans/
```

- [ ] **Step 3: Commit docs**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git add docs/superpowers
git commit -m "docs: spec + plan for wiki graph view"
```

**All subsequent tasks run inside `/home/yevhenbal/github/mediator-wiki-graph`.**

---

### Task 1: WikiGraphBuilder (.NET, TDD)

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/WikiGraphBuilder.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/WikiGraphBuilderTests.cs`

- [ ] **Step 1: Write the failing tests**

```csharp
using Mediator.Api.Services;

namespace Mediator.Api.Tests;

public class WikiGraphBuilderTests : IDisposable
{
    private readonly string _root;

    public WikiGraphBuilderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"graph-test-{Guid.NewGuid()}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string MakeDir(string name, params (string relPath, string content)[] files)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        foreach (var (relPath, content) in files)
        {
            var full = Path.Combine(dir, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        return dir;
    }

    private static string Node(string type, string title, string body, params string[] links)
    {
        var content = $"---\ntype: {type}\ntags:\n  - t\nconfidence: high\n---\n# {title}\n{body}\n";
        if (links.Length > 0)
            content += string.Join(" ", links.Select(l => $"[[{l}]]")) + "\n";
        return content;
    }

    [Fact]
    public void Build_ParsesNodeMetadata()
    {
        var persona = MakeDir("u1",
            ("паттерны/избегание.md", Node("паттерн", "Избегание конфликта", "Тело.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        var node = Assert.Single(graph.Nodes);
        Assert.Equal("избегание", node.Id);
        Assert.Equal("Избегание конфликта", node.Title);
        Assert.Equal("паттерн", node.Type);
        Assert.Equal("персона", node.Group);
    }

    [Fact]
    public void Build_FallsBackToFolderType_AndIdTitle_WithoutFrontmatterAndHeading()
    {
        var persona = MakeDir("u2", ("потребности/покой.md", "Просто текст без шапки.\n"));
        var graph = WikiGraphBuilder.Build(persona, null);
        var node = Assert.Single(graph.Nodes);
        Assert.Equal("потребности", node.Type);
        Assert.Equal("покой", node.Title);
    }

    [Fact]
    public void Build_StripsFrontmatterAndTrailingLinksFromContent()
    {
        var persona = MakeDir("u3",
            ("паттерны/x.md", Node("паттерн", "X", "Абзац с [[инлайн]] ссылкой.", "цель")),
            ("паттерны/цель.md", Node("паттерн", "Цель", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        var node = graph.Nodes.Single(n => n.Id == "x");
        Assert.DoesNotContain("type:", node.Content);
        Assert.DoesNotContain("---", node.Content);
        Assert.StartsWith("# X", node.Content);
        Assert.Contains("[[инлайн]]", node.Content);          // inline links stay in body
        Assert.DoesNotContain("\n[[цель]]", node.Content);    // trailing link line stripped
    }

    [Fact]
    public void Build_ExtractsLinks_AndDropsBrokenAndDuplicates()
    {
        var persona = MakeDir("u4",
            ("паттерны/a.md", Node("паттерн", "A", "Тоже [[b]] в теле.", "b", "b", "несуществует")),
            ("паттерны/b.md", Node("паттерн", "B", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        var link = Assert.Single(graph.Links);
        Assert.Equal("a", link.Source);
        Assert.Equal("b", link.Target);
    }

    [Fact]
    public void Build_ExcludesArchived()
    {
        var persona = MakeDir("u5",
            ("паттерны/keep.md", Node("паттерн", "Keep", "Т.")),
            ("archived/old.md", Node("паттерн", "Old", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        Assert.Single(graph.Nodes);
        Assert.Equal("keep", graph.Nodes[0].Id);
    }

    [Fact]
    public void Build_MergesPersonaAndProject_WithCrossLinks()
    {
        var persona = MakeDir("u6", ("паттерны/избегание.md", Node("паттерн", "Избегание", "Т.")));
        var project = MakeDir("p6",
            ("сессии/уборка/уборка-раунд-01.md", Node("раунд", "Раунд 1", "Т.", "избегание")));
        var graph = WikiGraphBuilder.Build(persona, project);
        Assert.Equal(2, graph.Nodes.Count);
        Assert.Equal("персона", graph.Nodes.Single(n => n.Id == "избегание").Group);
        Assert.Equal("пара", graph.Nodes.Single(n => n.Id == "уборка-раунд-01").Group);
        var link = Assert.Single(graph.Links);
        Assert.Equal("уборка-раунд-01", link.Source);
        Assert.Equal("избегание", link.Target);
    }

    [Fact]
    public void Build_DuplicateFilenameAcrossWikis_FirstWins()
    {
        var persona = MakeDir("u7", ("паттерны/тема.md", Node("паттерн", "Из персоны", "Т.")));
        var project = MakeDir("p7", ("темы/тема.md", Node("тема", "Из пары", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, project);
        var node = Assert.Single(graph.Nodes);
        Assert.Equal("персона", node.Group);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-api && dotnet test --filter WikiGraphBuilderTests`
Expected: compilation error — `WikiGraphBuilder` does not exist.

- [ ] **Step 3: Implement WikiGraphBuilder**

```csharp
using System.Text.RegularExpressions;

namespace Mediator.Api.Services;

public sealed record WikiGraphNode(string Id, string Title, string Type, string Group, string Content);
public sealed record WikiGraphLink(string Source, string Target);
public sealed record WikiGraph(IReadOnlyList<WikiGraphNode> Nodes, IReadOnlyList<WikiGraphLink> Links);

/// <summary>
/// Parses wiki markdown directories into a graph for the web graph view.
/// Mirrors WikiVaultBuilder's composition: persona dir → group "персона",
/// project dir → group "пара", archived/ excluded. Node id = filename without
/// extension (the target of [[wikilinks]]). Links to ids that don't exist in
/// the vault are dropped — the graph never shows dangling edges.
/// </summary>
public static partial class WikiGraphBuilder
{
    [GeneratedRegex(@"\[\[([^\]]+)\]\]")]
    private static partial Regex WikiLink();

    // A line consisting only of [[link]] tokens — the trailing links block
    // wiki_writer.py appends; hidden from the content panel (edges are drawn).
    [GeneratedRegex(@"^\s*(\[\[[^\]]+\]\]\s*)+$")]
    private static partial Regex LinkOnlyLine();

    [GeneratedRegex(@"^type:\s*(.+)$", RegexOptions.Multiline)]
    private static partial Regex FrontmatterType();

    public static WikiGraph Build(string? personaDir, string? projectDir)
    {
        var nodes = new List<WikiGraphNode>();
        var rawById = new Dictionary<string, string>();
        if (personaDir is not null) Collect(personaDir, "персона", nodes, rawById);
        if (projectDir is not null) Collect(projectDir, "пара", nodes, rawById);

        var ids = nodes.Select(n => n.Id).ToHashSet();
        var links = new List<WikiGraphLink>();
        var seen = new HashSet<(string, string)>();
        foreach (var node in nodes)
            foreach (Match m in WikiLink().Matches(rawById[node.Id]))
            {
                var target = m.Groups[1].Value.Trim();
                if (target == node.Id || !ids.Contains(target)) continue;
                if (seen.Add((node.Id, target)))
                    links.Add(new WikiGraphLink(node.Id, target));
            }

        return new WikiGraph(nodes, links);
    }

    private static void Collect(string dir, string group,
        List<WikiGraphNode> nodes, Dictionary<string, string> rawById)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*.md", SearchOption.AllDirectories)
                     .OrderBy(f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(dir, file).Replace('\\', '/');
            if (rel.StartsWith("archived/") || rel.Contains("/archived/"))
                continue;

            var id = Path.GetFileNameWithoutExtension(file);
            if (!rawById.TryAdd(id, ""))
                continue; // same filename in both wikis — first (persona) wins
            var raw = File.ReadAllText(file);
            rawById[id] = raw;

            var (body, type) = StripFrontmatter(raw);
            var folder = rel.Contains('/') ? rel[..rel.IndexOf('/')] : group;
            var title = body.Split('\n')
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("# "))?[2..].Trim() ?? id;

            nodes.Add(new WikiGraphNode(id, title, type ?? folder, group, StripTrailingLinks(body)));
        }
    }

    private static (string Body, string? Type) StripFrontmatter(string raw)
    {
        if (!raw.StartsWith("---"))
            return (raw.Trim(), null);
        var end = raw.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (end < 0)
            return (raw.Trim(), null);
        var frontmatter = raw[..end];
        var body = raw[(end + 4)..].TrimStart('\n');
        var type = FrontmatterType().Match(frontmatter) is { Success: true } m
            ? m.Groups[1].Value.Trim() : null;
        return (body.Trim(), type);
    }

    private static string StripTrailingLinks(string body)
    {
        var lines = body.Split('\n').ToList();
        while (lines.Count > 0 &&
               (string.IsNullOrWhiteSpace(lines[^1]) || LinkOnlyLine().IsMatch(lines[^1])))
            lines.RemoveAt(lines.Count - 1);
        return string.Join('\n', lines);
    }
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-api && dotnet test --filter WikiGraphBuilderTests`
Expected: 7 passed.

- [ ] **Step 5: Run the full .NET suite (no regressions)**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-api && dotnet test`
Expected: all tests pass.

- [ ] **Step 6: Commit**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git add mediator-api
git commit -m "feat(api): WikiGraphBuilder — parse wiki markdown into graph nodes/links"
```

---

### Task 2: Graph endpoints in WikiController

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Controllers/WikiController.cs` (insert after `DownloadProfileWiki`, lines 34–41, and after `DownloadUnifiedVault`, lines 81–99)

No new unit tests: controller methods here are thin wrappers over tested builders, matching the existing convention (`DownloadUnifiedVault` has no controller test either). Manual verification in Task 6.

- [ ] **Step 1: Add profile graph endpoint after `DownloadProfileWiki` (after line 41)**

```csharp
    [HttpGet("profile/graph")]
    public IActionResult ProfileGraph()
    {
        var userDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        if (!Directory.Exists(userDir))
            return NotFound(new { error = "No wiki found for this user yet." });
        return Ok(WikiGraphBuilder.Build(userDir, null));
    }
```

- [ ] **Step 2: Add contact graph endpoint after `DownloadUnifiedVault` (after line 99)**

```csharp
    // Same composition and guards as DownloadUnifiedVault, JSON instead of zip.
    [HttpGet("/api/contacts/{contactId}/wiki/graph")]
    public async Task<IActionResult> ContactGraph(Guid contactId)
    {
        if (!await IsMemberAsync(contactId)) return NotFound();
        if (GetRebuildState().Active)
            return Conflict(new { error = "rebuild_in_progress" });

        var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
        var hasPersona = Directory.Exists(personaDir);
        var projectDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
        var hasProject = Directory.Exists(projectDir);

        if (!hasPersona && !hasProject)
            return NotFound(new { error = "No wiki yet — complete a round first." });

        return Ok(WikiGraphBuilder.Build(hasPersona ? personaDir : null,
                                         hasProject ? projectDir : null));
    }
```

- [ ] **Step 3: Build and run the suite**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-api && dotnet test`
Expected: build OK, all tests pass. (ASP.NET serializes the records camelCase by default: `id`, `title`, `type`, `group`, `content`, `source`, `target`.)

- [ ] **Step 4: Commit**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git add mediator-api
git commit -m "feat(api): wiki graph endpoints — profile and contact unified vault"
```

---

### Task 3: Web API client + dependency

**Files:**
- Modify: `mediator-web/src/api/client.ts` (types near other interfaces ~line 80; methods in the `// Wiki` section ~line 187)
- Modify: `mediator-web/package.json` (via npm install)

- [ ] **Step 1: Install react-force-graph-2d**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-web && npm install react-force-graph-2d`
Expected: added to `dependencies` (ships its own TypeScript types; pure 2D package, no three.js).

- [ ] **Step 2: Add types to client.ts (after the `ContactDetail` interface, line 86)**

```ts
export interface WikiGraphNode {
  id: string
  title: string
  type: string
  group: string
  content: string
}

export interface WikiGraphLink {
  source: string
  target: string
}

export interface WikiGraph {
  nodes: WikiGraphNode[]
  links: WikiGraphLink[]
}
```

- [ ] **Step 3: Add methods to the `api` object (in the Wiki sections, lines 187–203)**

After `rebuildWiki` add:

```ts
  getContactWikiGraph: (contactId: string) =>
    req<WikiGraph>(`/api/contacts/${contactId}/wiki/graph`),
```

After `downloadProfileWiki` add:

```ts
  getProfileWikiGraph: () => req<WikiGraph>('/api/wiki/profile/graph'),
```

- [ ] **Step 4: Typecheck + existing tests**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-web && npx tsc -b && npx vitest run`
Expected: no type errors, existing tests pass.

- [ ] **Step 5: Commit**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git add mediator-web/package.json mediator-web/package-lock.json mediator-web/src/api/client.ts
git commit -m "feat(web): wiki graph api client + react-force-graph-2d dependency"
```

---

### Task 4: Markdown wikilink support (TDD-light) + WikiGraphPage (TDD)

**Files:**
- Modify: `mediator-web/src/components/Markdown.tsx`
- Create: `mediator-web/src/pages/WikiGraphPage.tsx`
- Test: `mediator-web/src/pages/WikiGraphPage.test.tsx`
- Modify: `mediator-web/src/App.tsx` (imports + 2 routes)

- [ ] **Step 1: Write the failing page test**

```tsx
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

  it('shows rebuild message on 409', async () => {
    getContactWikiGraph.mockRejectedValue(new Error('rebuild_in_progress'))
    renderContact()
    expect(await screen.findByText(/пересоздаётся/i)).toBeInTheDocument()
  })

  it('shows empty-wiki message on other errors', async () => {
    getProfileWikiGraph.mockRejectedValue(new Error('No wiki found for this user yet.'))
    renderProfile()
    expect(await screen.findByText(/вики ещё нет/i)).toBeInTheDocument()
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
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-web && npx vitest run src/pages/WikiGraphPage.test.tsx`
Expected: FAIL — `WikiGraphPage` not found.

- [ ] **Step 3: Add optional wikilink handling to Markdown.tsx**

Replace the component signature and the `a` renderer (rest stays unchanged):

```tsx
import ReactMarkdown from 'react-markdown'

// Renders AI-generated Markdown (headings, **bold**, lists, paragraphs) with
// light Tailwind styling. Intentionally inherits text color/size/alignment from
// the parent so it works both in the report card and the mediator chat bubble.
// onWikiLink: optional handler for internal `#wiki=<id>` links (the graph view
// pre-encodes [[wikilinks]] into that form); regular links keep opening in a
// new tab.
export default function Markdown({ children, onWikiLink }: {
  children: string
  onWikiLink?: (id: string) => void
}) {
```

and the `a` component:

```tsx
        a: ({ children, href }) => {
          if (onWikiLink && href?.startsWith('#wiki=')) {
            const target = decodeURIComponent(href.slice('#wiki='.length))
            return (
              <a
                href={href}
                className="underline"
                onClick={e => { e.preventDefault(); onWikiLink(target) }}
              >
                {children}
              </a>
            )
          }
          return (
            <a href={href} className="underline" target="_blank" rel="noopener noreferrer">{children}</a>
          )
        },
```

(`#`-fragment hrefs pass react-markdown's URL sanitizer; a custom `wiki:` scheme would be stripped.)

- [ ] **Step 4: Create WikiGraphPage.tsx**

```tsx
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

export function WikiGraphPage() {
  const { id } = useParams<{ id: string }>()
  const [graph, setGraph] = useState<WikiGraph | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [selected, setSelected] = useState<WikiGraphNode | null>(null)
  const [hoverId, setHoverId] = useState<string | null>(null)
  const containerRef = useRef<HTMLDivElement>(null)
  const graphRef = useRef<ForceGraphMethods | undefined>(undefined)
  const [dims, setDims] = useState({ width: 800, height: 600 })

  useEffect(() => {
    const load = id ? api.getContactWikiGraph(id) : api.getProfileWikiGraph()
    load.then(setGraph).catch((e: Error) => setError(e.message))
  }, [id])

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
      : 'Вики ещё нет — завершите хотя бы один раунд'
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
            ref={graphRef}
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
              const r = 2 + Math.sqrt(n.val) * 2
              ctx.globalAlpha = dimmed ? 0.25 : 1
              ctx.beginPath()
              ctx.arc(n.x!, n.y!, r, 0, 2 * Math.PI)
              ctx.fillStyle = n.color
              ctx.fill()
              if (scale > 1.1 || n.id === hoverId || n.id === selected?.id) {
                ctx.font = `${11 / scale}px sans-serif`
                ctx.textAlign = 'center'
                ctx.fillStyle = 'rgba(226,232,240,0.85)'
                ctx.fillText(n.title, n.x!, n.y! + r + 11 / scale)
              }
              ctx.globalAlpha = 1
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
```

Note: the panel heading is the only element with role `heading` and the node's title — the leading `# Title` line is stripped from `panelContent` before rendering, so the test's `findByRole('heading', { name })` matches exactly one element.

- [ ] **Step 5: Add routes to App.tsx**

Import (after the `ContactPage` import, line 13):

```tsx
import { WikiGraphPage } from './pages/WikiGraphPage'
```

Routes (in the Authenticated block, after the `/profile` route, line 62):

```tsx
            <Route path="/profile/wiki" element={<RequireAuth><WikiGraphPage /></RequireAuth>} />
            <Route path="/contacts/:id/wiki" element={<RequireAuth><WikiGraphPage /></RequireAuth>} />
```

- [ ] **Step 6: Run the page test, then everything**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-web && npx vitest run src/pages/WikiGraphPage.test.tsx`
Expected: 6 passed.

Run: `npx tsc -b && npx vitest run`
Expected: no type errors, full suite passes. If `tsc` complains about the `ref` type of `ForceGraph2D`, use `ref={graphRef as React.MutableRefObject<ForceGraphMethods>}`.

- [ ] **Step 7: Commit**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git add mediator-web/src
git commit -m "feat(web): WikiGraphPage — Obsidian-style force graph with content panel"
```

---

### Task 5: «Просмотр» buttons

**Files:**
- Modify: `mediator-web/src/pages/ContactPage.tsx` (wiki card, lines 229–249)
- Modify: `mediator-web/src/pages/ProfilePage.tsx` (persona wiki card, lines 105–127)

- [ ] **Step 1: ContactPage — add view button to the wiki card**

In the wiki card's `<div className="flex gap-2">` (line 233), insert as the FIRST button (before «Скачать вики»):

```tsx
            <button
              onClick={() => navigate(`/contacts/${id}/wiki`)}
              disabled={rebuilding || !hasWiki}
              className="flex-1 bg-blue-600 hover:bg-blue-700 text-white py-2.5 rounded-2xl text-sm font-medium transition-all disabled:opacity-50"
            >
              Просмотр
            </button>
```

(`navigate` and `id` already exist in the component.)

- [ ] **Step 2: ProfilePage — add view button next to download**

Add the import at the top:

```tsx
import { Link } from 'react-router-dom'
```

Replace the single download button (lines 119–124) with a flex row:

```tsx
          <div className="flex gap-2">
            <Link
              to="/profile/wiki"
              className="flex-1 bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all text-center"
            >
              Просмотр графа
            </Link>
            <button
              onClick={handleDownloadPersona}
              className="flex-1 border border-slate-200 hover:bg-slate-50 text-slate-700 py-3 rounded-2xl font-medium text-sm transition-all"
            >
              Скачать (Obsidian)
            </button>
          </div>
```

(The label shortens from «Скачать персональную вики (Obsidian)» — the card heading already says «Персональная вики», and two buttons don't fit with the long label.)

- [ ] **Step 3: Typecheck + tests**

Run: `cd /home/yevhenbal/github/mediator-wiki-graph/mediator-web && npx tsc -b && npx vitest run`
Expected: clean.

- [ ] **Step 4: Commit**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git add mediator-web/src/pages
git commit -m "feat(web): view buttons opening wiki graph on profile and contact pages"
```

---

### Task 6: Verification + PR

- [ ] **Step 1: Full test suites**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph/mediator-api && dotnet test
cd /home/yevhenbal/github/mediator-wiki-graph/mediator-web && npx tsc -b && npx vitest run && npm run build
```

Expected: everything green, production build succeeds.

- [ ] **Step 2: Manual smoke test (real wiki data)**

Run API + web dev servers per `RUNNING.md` in the worktree. Log in, open a contact with completed rounds → «Просмотр» → verify: graph renders, nodes colored by type, click opens panel, wikilink in panel jumps to node, «Назад» returns. Repeat from /profile.

If no local wiki data exists, create a fixture under the configured `WikiBasePath` (`users/<your-user-guid>/паттерны/тест.md`) with the frontmatter format from Task 1's `Node()` helper.

- [ ] **Step 3: Push and open PR**

```bash
cd /home/yevhenbal/github/mediator-wiki-graph
git push -u origin feat/wiki-graph-view
gh pr create --title "feat: Obsidian-style wiki graph view" --body "..."
```

PR body: link the spec, screenshots from the smoke test, note the two new endpoints and the new `react-force-graph-2d` dependency.
