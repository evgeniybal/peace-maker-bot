# Тёмная тема для mediator-web

**Дата:** 2026-06-05
**Статус:** утверждено

## Цель

Добавить тёмную тему в веб-интерфейс mediator-web с трёхпозиционным переключателем: Светлая / Тёмная / Системная. Выбор пользователя сохраняется между сессиями. Подход — Tailwind `dark:` варианты (`darkMode: 'class'`), без введения системы семантических токенов.

## Контекст

- mediator-web: React 19 + Tailwind CSS 3.4, стили — utility-классы в JSX.
- ~300 захардкоженных светлых цветовых классов в 15 файлах (11 страниц, AppLayout, Markdown, RequireAuth, AuthMagic).
- Палитра узкая: slate (фоны/текст), blue (акцент/кнопки), green/amber/red (статусы).
- Никакой инфраструктуры темизации нет.

## Решение

### 1. Инфраструктура темы

**`tailwind.config.js`** — включить `darkMode: 'class'`.

**`src/context/ThemeContext.tsx`** — новый контекст:

- Тип: `type Theme = 'light' | 'dark' | 'system'`.
- Состояние читается из `localStorage('theme')`, дефолт — `system`.
- `setTheme(theme)` — сохраняет в localStorage и применяет.
- Эффект применения: ставит/снимает класс `dark` на `document.documentElement`.
  - При `light`/`dark` — напрямую.
  - При `system` — по `matchMedia('(prefers-color-scheme: dark)')`, с подпиской на `change`: смена темы ОС применяется вживую без перезагрузки.
- Провайдер оборачивает приложение в `main.tsx` (рядом с AuthProvider).

**`index.html`** — инлайн-скрипт в `<head>` до загрузки бандла: читает `localStorage('theme')`, вычисляет эффективную тему (учитывая `prefers-color-scheme` для `system`/отсутствующего значения) и сразу ставит класс `dark` на `<html>`. Это устраняет белую вспышку (FOUC) при загрузке в тёмном режиме.

### 2. Переключатель в хедере

В `AppLayout`, в `nav` рядом с кнопкой «Выйти»: иконка-кнопка, циклически переключающая режимы:

- ☀️ (солнце) — светлая → клик → 🌙 (луна) — тёмная → клик → 🖥️ (монитор) — системная → клик → светлая.
- Иконка отражает **выбранный режим** (не эффективную тему).
- `title`-атрибут с названием текущего режима («Светлая тема», «Тёмная тема», «Системная тема»).
- SVG-иконки инлайн, в стиле существующего логотипа (stroke, w-4/w-5).

### 3. Палитра: маппинг светлое → тёмное

| Светлое | Тёмный вариант |
|---|---|
| `bg-white` (карточки, хедер) | `dark:bg-slate-800` |
| `bg-gradient-to-br from-slate-50 to-blue-50` (фон страниц) | `dark:from-slate-950 dark:to-slate-900` |
| `bg-slate-50` (вставки, поля) | `dark:bg-slate-900` |
| `bg-slate-100` / `bg-slate-200` / `bg-slate-300` | `dark:bg-slate-700` / `dark:bg-slate-600` |
| `text-slate-800` (заголовки) | `dark:text-slate-100` |
| `text-slate-600` / `text-slate-700` | `dark:text-slate-300` |
| `text-slate-400` (приглушённый) | без изменений — читается на тёмном |
| `text-slate-500` | `dark:text-slate-400` |
| `border-slate-100` / `border-slate-200` | `dark:border-slate-700` |
| `bg-blue-600`, `bg-blue-700`, `text-white` (кнопки) | без изменений |
| `bg-blue-50`, `text-blue-600` (акцентные вставки) | `dark:bg-blue-950`, `dark:text-blue-400` |
| `bg-green-50/100`, `text-green-600/700` (статусы) | `dark:bg-green-950`, `dark:text-green-300/400` |
| `bg-amber-50`, тексты amber | `dark:bg-amber-950`, `dark:text-amber-300` |
| `bg-red-50`, `text-red-500/600` | `dark:bg-red-950`, `dark:text-red-400` |

Маппинг — ориентир, не догма: при правке конкретного компонента допускается отклонение ради контраста/читабельности (WCAG AA по возможности).

### 4. Объём правок

Все файлы с цветовыми классами:

- `src/components/AppLayout.tsx`, `Markdown.tsx`, `RequireAuth.tsx`
- `src/pages/` — все 11 страниц (JointChat, ContactPage, CoachingChat, CreateSession, WaitingRoom, InvitePage, ProfilePage, ContactsPage, Reports, Login, RoundResults, AuthMagic)
- `src/App.css` (184 строки) — проверить, какие правила реально используются; затемнить только живые (через `.dark` селектор), мёртвые — не трогать (или удалить, если очевидно мёртвые).

### 5. Тестирование

- Unit-тесты `ThemeContext`: переключение режимов, persistence в localStorage, применение класса `dark`, system-режим через mock `matchMedia` (включая реакцию на событие `change`).
- Существующие web-тесты (17) проходят без изменений.
- Ручная проверка: все страницы в обоих режимах, переключение вживую, отсутствие FOUC при перезагрузке в тёмном режиме.

## Вне скоупа

- Семантическая система токенов (CSS-переменные) — осознанно отклонена в пользу идиоматичных `dark:` вариантов.
- Синхронизация выбора темы с сервером/профилем пользователя — только localStorage.
- Темизация писем (magic link) и wiki-экспортов.
