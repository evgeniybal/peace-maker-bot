# Dark Theme Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Тёмная тема в mediator-web с трёхпозиционным переключателем Светлая/Тёмная/Системная, сохраняемым в localStorage, без FOUC.

**Architecture:** Tailwind `darkMode: 'class'` + класс `dark` на `<html>`. `ThemeContext` управляет режимом (light/dark/system, system следит за `prefers-color-scheme` вживую). Инлайн-скрипт в `index.html` ставит класс до первого рендера. Все цветовые классы получают парные `dark:` варианты по детерминированной таблице маппинга.

**Tech Stack:** React 19, Tailwind CSS 3.4, vitest + @testing-library/react (jsdom).

**Spec:** `docs/superpowers/specs/2026-06-05-dark-theme-design.md`

**Worktree:** выполнять в ветке `feat/dark-theme` в отдельном git worktree (правило проекта: фичи никогда не делаются в основном checkout).

**Рабочая директория всех команд:** `mediator-web/` внутри worktree.

---

## Таблица маппинга (единый источник для Task 5–8)

Применяется механически ко всем `className` в указанных файлах. К каждому классу из левой колонки добавить класс из правой (не заменять).

| Светлый класс | Добавить |
|---|---|
| `bg-white` | `dark:bg-slate-800` |
| `bg-slate-50` | `dark:bg-slate-900` |
| `bg-slate-100` | `dark:bg-slate-700` |
| `bg-slate-200` | `dark:bg-slate-600` |
| `bg-slate-300` | `dark:bg-slate-600` |
| `from-slate-50 to-blue-50` (градиент фона) | `dark:from-slate-950 dark:to-slate-900` |
| `text-slate-800` | `dark:text-slate-100` |
| `text-slate-700` | `dark:text-slate-300` |
| `text-slate-600` | `dark:text-slate-300` |
| `text-slate-500` | `dark:text-slate-400` |
| `text-slate-400` | — (без изменений) |
| `border-slate-100` | `dark:border-slate-700` |
| `border-slate-200` | `dark:border-slate-700` |
| `border-slate-300` | `dark:border-slate-600` |
| `bg-blue-600`, `bg-blue-700`, `hover:bg-blue-700` | — (кнопки, без изменений) |
| `bg-blue-50` | `dark:bg-blue-950` |
| `bg-blue-100` | `dark:bg-blue-900` |
| `text-blue-600` | `dark:text-blue-400` |
| `text-blue-500` | `dark:text-blue-400` |
| `bg-green-50` | `dark:bg-green-950` |
| `bg-green-100` | `dark:bg-green-900` |
| `text-green-700` | `dark:text-green-300` |
| `text-green-600` | `dark:text-green-400` |
| `bg-green-400`, `bg-green-600` (индикаторы/кнопки) | — (без изменений) |
| `bg-amber-50` | `dark:bg-amber-950` |
| `text-amber-*` (700 и темнее) | `dark:text-amber-300` |
| `bg-red-50` | `dark:bg-red-950` |
| `text-red-500`, `text-red-600` | `dark:text-red-400` |
| `hover:text-slate-800` | `dark:hover:text-slate-100` |
| `hover:bg-slate-50` | `dark:hover:bg-slate-700` |
| `hover:bg-slate-100` | `dark:hover:bg-slate-700` |
| `placeholder-slate-400` | — (без изменений) |
| `divide-slate-100`, `divide-slate-200` | `dark:divide-slate-700` |
| `ring-*`, `focus:ring-*` (blue) | — (без изменений) |
| `shadow-*` | — (без изменений; на тёмном тени малозаметны, это ок) |

Правила-исключения:

- `text-white` на цветных кнопках/бейджах — не трогать.
- Если у элемента уже есть `dark:` класс той же группы — не дублировать.
- Inputs/textarea: убедиться, что у поля есть и фон, и текст: `bg-white dark:bg-slate-900 dark:text-slate-100` (если текстового цвета не было — добавить `dark:text-slate-100`).
- Чат-пузыри: пузырь пользователя (`bg-blue-600 text-white`) — не трогать; пузырь ассистента (`bg-white` или `bg-slate-*`) — по таблице.
- Отклонения от таблицы допустимы только ради контраста, фиксировать комментарием не нужно — просто выбрать соседний оттенок.

---

### Task 0: Worktree

**Files:** нет (инфраструктура).

- [ ] **Step 1: Создать ветку и worktree**

```bash
cd /home/yevhenbal/github/mediator
git worktree add ../mediator-dark-theme -b feat/dark-theme
cd ../mediator-dark-theme/mediator-web
npm ci
```

- [ ] **Step 2: Проверить, что базовые тесты проходят**

Run: `npx vitest run`
Expected: все существующие тесты PASS (17).

---

### Task 1: ThemeContext (TDD)

**Files:**
- Modify: `mediator-web/tailwind.config.js`
- Create: `mediator-web/src/context/ThemeContext.tsx`
- Test: `mediator-web/src/context/ThemeContext.test.tsx`

- [ ] **Step 1: Включить darkMode в Tailwind**

`tailwind.config.js`:

```js
/** @type {import('tailwindcss').Config} */
export default {
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  darkMode: 'class',
  theme: { extend: {} },
  plugins: [],
}
```

- [ ] **Step 2: Написать падающие тесты**

`src/context/ThemeContext.test.tsx` (jsdom не имеет `matchMedia` — мокаем; паттерн `renderHook` как в `AuthContext.test.tsx`):

```tsx
import { describe, it, expect, beforeEach, vi } from 'vitest'
import { renderHook, act } from '@testing-library/react'
import { ThemeProvider, useTheme } from './ThemeContext'

let listeners: Array<(e: { matches: boolean }) => void> = []
let systemDark = false

beforeEach(() => {
  listeners = []
  systemDark = false
  localStorage.clear()
  document.documentElement.classList.remove('dark')
  vi.stubGlobal('matchMedia', vi.fn().mockImplementation((query: string) => ({
    matches: systemDark,
    media: query,
    addEventListener: (_event: string, cb: (e: { matches: boolean }) => void) => {
      listeners.push(cb)
    },
    removeEventListener: (_event: string, cb: (e: { matches: boolean }) => void) => {
      listeners = listeners.filter((l) => l !== cb)
    },
  })))
})

describe('ThemeContext', () => {
  it('defaults to system', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('system')
  })

  it('restores theme from localStorage', () => {
    localStorage.setItem('theme', 'dark')
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('ignores invalid localStorage value', () => {
    localStorage.setItem('theme', 'banana')
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('system')
  })

  it('setTheme(dark) adds class and persists', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('dark'))
    expect(document.documentElement.classList.contains('dark')).toBe(true)
    expect(localStorage.getItem('theme')).toBe('dark')
  })

  it('setTheme(light) removes class and persists', () => {
    document.documentElement.classList.add('dark')
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('light'))
    expect(document.documentElement.classList.contains('dark')).toBe(false)
    expect(localStorage.getItem('theme')).toBe('light')
  })

  it('system mode follows OS preference', () => {
    systemDark = true
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('system'))
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('system mode reacts to OS theme change', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('system'))
    expect(document.documentElement.classList.contains('dark')).toBe(false)
    act(() => listeners.forEach((cb) => cb({ matches: true })))
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('explicit theme does not react to OS change', () => {
    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    act(() => result.current.setTheme('light'))
    act(() => listeners.forEach((cb) => cb({ matches: true })))
    expect(document.documentElement.classList.contains('dark')).toBe(false)
  })
})
```

- [ ] **Step 3: Убедиться, что тесты падают**

Run: `npx vitest run src/context/ThemeContext.test.tsx`
Expected: FAIL — `Cannot find module './ThemeContext'` (или эквивалент).

- [ ] **Step 4: Реализовать ThemeContext**

`src/context/ThemeContext.tsx`:

```tsx
import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'

export type Theme = 'light' | 'dark' | 'system'

const STORAGE_KEY = 'theme'

interface ThemeContextValue {
  theme: Theme
  setTheme: (theme: Theme) => void
}

const ThemeContext = createContext<ThemeContextValue | undefined>(undefined)

function readStoredTheme(): Theme {
  const stored = localStorage.getItem(STORAGE_KEY)
  return stored === 'light' || stored === 'dark' || stored === 'system' ? stored : 'system'
}

function applyDarkClass(dark: boolean) {
  document.documentElement.classList.toggle('dark', dark)
}

export function ThemeProvider({ children }: { children: ReactNode }) {
  const [theme, setThemeState] = useState<Theme>(readStoredTheme)

  useEffect(() => {
    const mq = window.matchMedia('(prefers-color-scheme: dark)')
    applyDarkClass(theme === 'dark' || (theme === 'system' && mq.matches))
    if (theme !== 'system') return
    const onChange = (e: MediaQueryListEvent) => applyDarkClass(e.matches)
    mq.addEventListener('change', onChange)
    return () => mq.removeEventListener('change', onChange)
  }, [theme])

  function setTheme(next: Theme) {
    localStorage.setItem(STORAGE_KEY, next)
    setThemeState(next)
  }

  return <ThemeContext.Provider value={{ theme, setTheme }}>{children}</ThemeContext.Provider>
}

export function useTheme() {
  const ctx = useContext(ThemeContext)
  if (!ctx) throw new Error('useTheme must be used within ThemeProvider')
  return ctx
}
```

Примечание: в моке тип колбэка `(e: { matches: boolean }) => void` совместим с `MediaQueryListEvent` структурно — тесты проверяют поведение, не типы.

- [ ] **Step 5: Убедиться, что тесты проходят**

Run: `npx vitest run src/context/ThemeContext.test.tsx`
Expected: PASS, 8 тестов.

- [ ] **Step 6: Полный прогон + коммит**

```bash
npx vitest run
git add tailwind.config.js src/context/ThemeContext.tsx src/context/ThemeContext.test.tsx
git commit -m "feat(web): ThemeContext — light/dark/system with localStorage persistence"
```

---

### Task 2: FOUC-скрипт + подключение провайдера

**Files:**
- Modify: `mediator-web/index.html`
- Modify: `mediator-web/src/App.tsx:41-46` (обёртка App)

- [ ] **Step 1: Инлайн-скрипт в index.html**

В `<head>`, сразу после `<title>`:

```html
    <script>
      ;(function () {
        var t = localStorage.getItem('theme')
        var dark =
          t === 'dark' ||
          ((t === 'system' || !t) && window.matchMedia('(prefers-color-scheme: dark)').matches)
        if (dark) document.documentElement.classList.add('dark')
      })()
    </script>
```

- [ ] **Step 2: ThemeProvider в App.tsx**

В `src/App.tsx` добавить импорт и обернуть внутри `AuthProvider`, плюс тёмный вариант фоновой обёртки:

```tsx
import { ThemeProvider } from './context/ThemeContext'
```

```tsx
    <BrowserRouter>
      <AuthProvider>
        <ThemeProvider>
          <div className="min-h-screen bg-slate-50 dark:bg-slate-950">
            <Routes>
              {/* ...маршруты без изменений... */}
            </Routes>
          </div>
        </ThemeProvider>
      </AuthProvider>
    </BrowserRouter>
```

- [ ] **Step 3: Проверка — тесты и сборка**

Run: `npx vitest run && npm run build`
Expected: тесты PASS, сборка успешна.

- [ ] **Step 4: Commit**

```bash
git add index.html src/App.tsx
git commit -m "feat(web): apply theme before first paint + ThemeProvider wiring"
```

---

### Task 3: Переключатель темы + тёмный AppLayout

**Files:**
- Create: `mediator-web/src/components/ThemeToggle.tsx`
- Modify: `mediator-web/src/components/AppLayout.tsx`

- [ ] **Step 1: Компонент ThemeToggle**

`src/components/ThemeToggle.tsx`:

```tsx
import { useTheme, type Theme } from '../context/ThemeContext'

const NEXT: Record<Theme, Theme> = { light: 'dark', dark: 'system', system: 'light' }
const TITLE: Record<Theme, string> = {
  light: 'Светлая тема',
  dark: 'Тёмная тема',
  system: 'Системная тема',
}

export function ThemeToggle() {
  const { theme, setTheme } = useTheme()
  return (
    <button
      onClick={() => setTheme(NEXT[theme])}
      title={TITLE[theme]}
      aria-label={TITLE[theme]}
      className="text-slate-400 hover:text-slate-800 dark:hover:text-slate-100 transition-colors"
    >
      {theme === 'light' && (
        <svg className="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24">
          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2}
            d="M12 3v1m0 16v1m9-9h-1M4 12H3m15.364 6.364l-.707-.707M6.343 6.343l-.707-.707m12.728 0l-.707.707M6.343 17.657l-.707.707M16 12a4 4 0 11-8 0 4 4 0 018 0z" />
        </svg>
      )}
      {theme === 'dark' && (
        <svg className="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24">
          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2}
            d="M20.354 15.354A9 9 0 018.646 3.646 9.003 9.003 0 0012 21a9.003 9.003 0 008.354-5.646z" />
        </svg>
      )}
      {theme === 'system' && (
        <svg className="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24">
          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2}
            d="M9.75 17L9 20l-1 1h8l-1-1-.75-3M3 13h18M5 17h14a2 2 0 002-2V5a2 2 0 00-2-2H5a2 2 0 00-2 2v10a2 2 0 002 2z" />
        </svg>
      )}
    </button>
  )
}
```

Иконка отражает выбранный режим (не эффективную тему). Цикл: светлая → тёмная → системная → светлая.

- [ ] **Step 2: Встроить в AppLayout + тёмные варианты**

`src/components/AppLayout.tsx` — итоговый вид:

```tsx
import { type ReactNode } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'
import { ThemeToggle } from './ThemeToggle'

export function AppLayout({ children }: { children: ReactNode }) {
  const { logout } = useAuth()
  const navigate = useNavigate()

  async function handleLogout() {
    await logout()
    navigate('/login')
  }

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900">
      <header className="bg-white dark:bg-slate-800 border-b border-slate-100 dark:border-slate-700 px-6 py-4 flex items-center justify-between">
        <Link to="/" className="flex items-center gap-2">
          <div className="w-8 h-8 bg-blue-600 rounded-xl flex items-center justify-center">
            <svg className="w-4 h-4 text-white" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2}
                d="M8 12h.01M12 12h.01M16 12h.01M21 12c0 4.418-4.03 8-9 8a9.863 9.863 0 01-4.255-.949L3 20l1.395-3.72C3.512 15.042 3 13.574 3 12c0-4.418 4.03-8 9-8s9 3.582 9 8z" />
            </svg>
          </div>
          <span className="font-semibold text-slate-800 dark:text-slate-100">AI Mediator</span>
        </Link>
        <nav className="flex items-center gap-6">
          <Link to="/" className="text-sm text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-100 transition-colors">
            Главная
          </Link>
          <Link to="/profile" className="text-sm text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-100 transition-colors">
            Профиль
          </Link>
          <ThemeToggle />
          <button
            onClick={handleLogout}
            className="text-sm text-slate-400 hover:text-red-500 transition-colors"
          >
            Выйти
          </button>
        </nav>
      </header>
      <main className="max-w-2xl mx-auto px-4 py-10">
        {children}
      </main>
    </div>
  )
}
```

- [ ] **Step 3: Проверка**

Run: `npx vitest run && npm run build`
Expected: PASS / сборка успешна. Тесты страниц, рендерящих AppLayout, не должны упасть: ThemeToggle требует ThemeProvider — если какой-то тест страницы рендерит AppLayout без провайдера и падает с «useTheme must be used within ThemeProvider», обернуть рендер этого теста в `ThemeProvider` (mock matchMedia уже не нужен, если тест не дёргает setTheme — но jsdom требует matchMedia при монтировании: добавить тот же `vi.stubGlobal('matchMedia', ...)` мок из Task 1 в setup этого теста, либо в `src/test-setup.ts` глобально — предпочтительно глобально:)

`src/test-setup.ts`:

```ts
import '@testing-library/jest-dom'
import { vi } from 'vitest'

vi.stubGlobal('matchMedia', vi.fn().mockImplementation((query: string) => ({
  matches: false,
  media: query,
  addEventListener: () => {},
  removeEventListener: () => {},
})))
```

Примечание: глобальный мок в test-setup.ts не мешает тестам ThemeContext — они переопределяют `matchMedia` своим `vi.stubGlobal` в `beforeEach`.

- [ ] **Step 4: Commit**

```bash
git add src/components/ThemeToggle.tsx src/components/AppLayout.tsx src/test-setup.ts
git commit -m "feat(web): theme toggle in header — light/dark/system cycle"
```

---

### Task 4: Удалить мёртвый App.css

**Files:**
- Delete: `mediator-web/src/App.css`

- [ ] **Step 1: Подтвердить, что App.css не импортируется**

Run: `grep -rn "App.css" src/ index.html`
Expected: пусто (на 2026-06-05 это Vite-шаблонные стили `.counter`/`.hero`, не подключены).

- [ ] **Step 2: Удалить и проверить сборку**

```bash
git rm src/App.css
npm run build
```

Expected: сборка успешна.

- [ ] **Step 3: Commit**

```bash
git commit -m "chore(web): remove dead Vite template App.css"
```

---

### Task 5: Тёмные варианты — auth-поток

**Files:**
- Modify: `mediator-web/src/pages/Login.tsx`
- Modify: `mediator-web/src/pages/AuthMagic.tsx`
- Modify: `mediator-web/src/pages/InvitePage.tsx`
- Modify: `mediator-web/src/components/RequireAuth.tsx`

- [ ] **Step 1: Применить таблицу маппинга ко всем className в 4 файлах**

Механически, по таблице из шапки плана. Пример (фрагмент Login.tsx):

```tsx
// было
<div className="bg-white rounded-2xl shadow-sm p-8">
  <h1 className="text-xl font-semibold text-slate-800">Вход</h1>
  <p className="text-sm text-slate-500">Введите email — пришлём ссылку</p>

// стало
<div className="bg-white dark:bg-slate-800 rounded-2xl shadow-sm p-8">
  <h1 className="text-xl font-semibold text-slate-800 dark:text-slate-100">Вход</h1>
  <p className="text-sm text-slate-500 dark:text-slate-400">Введите email — пришлём ссылку</p>
```

Особое внимание: `<input>` email на Login — добавить `dark:bg-slate-900 dark:text-slate-100 dark:border-slate-600`.

- [ ] **Step 2: Проверка**

Run: `npx vitest run && npm run build`
Expected: PASS / успешно.

- [ ] **Step 3: Аудит покрытия**

Run: `grep -nE 'bg-white|bg-slate-50|text-slate-800' src/pages/Login.tsx src/pages/AuthMagic.tsx src/pages/InvitePage.tsx src/components/RequireAuth.tsx | grep -v 'dark:'`
Expected: пусто (каждое вхождение получило dark-пару в той же строке).

- [ ] **Step 4: Commit**

```bash
git add src/pages/Login.tsx src/pages/AuthMagic.tsx src/pages/InvitePage.tsx src/components/RequireAuth.tsx
git commit -m "feat(web): dark variants — auth flow pages"
```

---

### Task 6: Тёмные варианты — контакты, профиль, создание сессии

**Files:**
- Modify: `mediator-web/src/pages/ContactsPage.tsx`
- Modify: `mediator-web/src/pages/ContactPage.tsx`
- Modify: `mediator-web/src/pages/ProfilePage.tsx`
- Modify: `mediator-web/src/pages/CreateSession.tsx`

- [ ] **Step 1: Применить таблицу маппинга ко всем className в 4 файлах**

По таблице из шапки. Особое внимание:
- Статусные бейджи сессий (`bg-green-100 text-green-700`, `bg-amber-50` и т.п.) — по статусным строкам таблицы.
- Формы профиля (inputs/selects) — правило inputs из исключений: `dark:bg-slate-900 dark:text-slate-100 dark:border-slate-600`.
- Карточки контактов с `hover:bg-slate-50` → `dark:hover:bg-slate-700`.

- [ ] **Step 2: Проверка**

Run: `npx vitest run && npm run build`
Expected: PASS / успешно.

- [ ] **Step 3: Аудит покрытия**

Run: `grep -nE 'bg-white|bg-slate-50|text-slate-800' src/pages/ContactsPage.tsx src/pages/ContactPage.tsx src/pages/ProfilePage.tsx src/pages/CreateSession.tsx | grep -v 'dark:'`
Expected: пусто.

- [ ] **Step 4: Commit**

```bash
git add src/pages/ContactsPage.tsx src/pages/ContactPage.tsx src/pages/ProfilePage.tsx src/pages/CreateSession.tsx
git commit -m "feat(web): dark variants — contacts, profile, create session"
```

---

### Task 7: Тёмные варианты — чаты и ожидание

**Files:**
- Modify: `mediator-web/src/pages/CoachingChat.tsx`
- Modify: `mediator-web/src/pages/JointChat.tsx`
- Modify: `mediator-web/src/pages/WaitingRoom.tsx`

- [ ] **Step 1: Применить таблицу маппинга ко всем className в 3 файлах**

Особое внимание:
- Пузыри сообщений: пользовательский (`bg-blue-600 text-white`) не трогать; ассистентский/чужой (`bg-white` / `bg-slate-100`) — по таблице.
- Поле ввода сообщения — правило inputs.
- Индикаторы присутствия/набора текста (`bg-green-400`, анимированные точки) — не трогать.
- Системные сообщения/разделители (`text-slate-400`) — не трогать.

- [ ] **Step 2: Проверка**

Run: `npx vitest run && npm run build`
Expected: PASS / успешно.

- [ ] **Step 3: Аудит покрытия**

Run: `grep -nE 'bg-white|bg-slate-50|text-slate-800' src/pages/CoachingChat.tsx src/pages/JointChat.tsx src/pages/WaitingRoom.tsx | grep -v 'dark:'`
Expected: пусто.

- [ ] **Step 4: Commit**

```bash
git add src/pages/CoachingChat.tsx src/pages/JointChat.tsx src/pages/WaitingRoom.tsx
git commit -m "feat(web): dark variants — chat and waiting room"
```

---

### Task 8: Тёмные варианты — отчёты и Markdown

**Files:**
- Modify: `mediator-web/src/pages/Reports.tsx`
- Modify: `mediator-web/src/pages/RoundResults.tsx`
- Modify: `mediator-web/src/components/Markdown.tsx`

- [ ] **Step 1: Применить таблицу маппинга ко всем className в 3 файлах**

Особое внимание:
- `Markdown.tsx` маппит markdown-элементы на классы (заголовки/списки/strong) — каждый текстовый класс получает dark-пару, иначе отчёты будут нечитаемы на тёмном.
- Блок «Итог темы» и секции финального отчёта в RoundResults — статусные цвета по таблице.

- [ ] **Step 2: Проверка**

Run: `npx vitest run && npm run build`
Expected: PASS / успешно.

- [ ] **Step 3: Аудит покрытия**

Run: `grep -nE 'bg-white|bg-slate-50|text-slate-800' src/pages/Reports.tsx src/pages/RoundResults.tsx src/components/Markdown.tsx | grep -v 'dark:'`
Expected: пусто.

- [ ] **Step 4: Commit**

```bash
git add src/pages/Reports.tsx src/pages/RoundResults.tsx src/components/Markdown.tsx
git commit -m "feat(web): dark variants — reports, round results, markdown renderer"
```

---

### Task 9: Финальная верификация

**Files:** нет новых.

- [ ] **Step 1: Полный аудит по всем файлам**

```bash
grep -rnE 'bg-white|bg-slate-50|bg-slate-100|text-slate-800|text-slate-700|border-slate-200' src --include="*.tsx" | grep -v 'dark:' | grep -v test
```

Expected: пусто, либо только осознанные исключения (перечислить их в выводе задачи с объяснением).

- [ ] **Step 2: Полный прогон тестов и сборка**

Run: `npx vitest run && npm run build && npm run lint`
Expected: все тесты PASS (17 старых + 8 новых ThemeContext = 25), сборка и линт чистые.

- [ ] **Step 3: Ручная визуальная проверка (dev-сервер)**

```bash
npm run dev
```

Чек-лист (в браузере):
- Переключатель в хедере циклирует ☀️→🌙→🖥️, title меняется.
- Тёмный режим: Login, Контакты, Контакт, Профиль, CreateSession читабельны.
- Перезагрузка страницы в тёмном режиме — нет белой вспышки.
- Системный режим + смена темы ОС — страница меняется без перезагрузки.
- localStorage `theme` хранит выбранное значение.

- [ ] **Step 4: Commit оставшихся правок (если были)**

```bash
git add -A && git commit -m "polish(web): dark theme contrast fixes after visual pass"
```

(пропустить, если правок не было)
