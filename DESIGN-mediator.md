# AI Mediator — Design Language

> still water between two voices — a calm, neutral ground where two people are heard and one agreement surfaces

**Theme:** light + dark (both first-class)
**Inherits from:** [`DESIGN.md`](./DESIGN.md) (the "Drepute" cinematic style reference)
**Status:** target design language. The current app diverges (see [Current State vs. Target](#current-state-vs-target)). This document describes where the UI is going, not where it is today.

---

## 1. Philosophy

The mediator sits *between* two people in conflict. The interface must never feel like it is taking a side, raising its voice, or adding noise to an already-charged moment. Drepute's cinematic restraint — flat surfaces, near-absent color, a single quiet accent, disciplined geometry — is the right emotional register for that job. We inherit its **discipline** and re-point it from "movie title card" to "neutral ground."

What we keep from Drepute:

- **Restraint as the default.** No decoration that doesn't carry meaning. Flat surfaces, no gradients, no glows.
- **Achromatic base + a single accent** (with one scoped exception). Color is information, not atmosphere. Teal is the system's only accent everywhere except the joint-chat transcript, which uses a small color-coded voice palette (see §1). Outside chat: one calm accent, full stop.
- **Editorial serif for the human moments, quiet sans for everything functional.** Playfair Display speaks; Source Sans Pro works.
- **Radius discipline.** One radius, applied everywhere, no exceptions (except the human face — see [Radius Discipline](#9-radius-discipline)).
- **AAA contrast over decoration.** Text is always backed by a solid surface, never floated over imagery.

What we adapt for mediation:

- **Warmth over cinema.** Drepute is cold and photographic. Mediation is human and warm. We soften the single radius (8px, not 4px), keep generous breathing room, and use a calm teal rather than a clinical one.
- **Three voices, deliberately color-coded.** Conflict involves at least three speakers (Person A, Person B, the AI mediator). Knowing *who said what* at a glance is core to the product, so here we **consciously override** Drepute's one-accent rule with a small, harmonious three-voice palette (calm blue / warm amber / teal mediator). The override is **scoped to the chat transcript only** — nav, buttons, links, and every other surface stay teal-only and achromatic. Color is never the sole cue: it always rides with alignment and a sender label (see [Chat Message](#chat-message--the-core-surface) and [Accessibility](#13-accessibility)).
- **Light and dark are equal.** Drepute is a dark teaser. The mediator is a tool people return to; both themes are designed to AAA, not one as an afterthought.
- **Functional surfaces exist.** Drepute has almost no UI. We have lists, cards, forms, chat threads, and a knowledge graph. We give them the *minimum* chrome that legibility requires — hairline borders, never shadows.

The feeling: **a quiet room with good light, where it's safe to say a hard thing.**

---

## 2. Tokens — Colors

A five-step achromatic scale carries the entire interface. Teal is the only chromatic accent, and it appears only on the mediator's voice and on interactive edges. Two semantic colors (assent / caution) are reserved strictly for state feedback — never for decoration.

### Neutrals (the whole interface)

| Name | Value | Token | Role |
|------|-------|-------|------|
| Pure White | `#ffffff` | `--color-pure-white` | Light page canvas, dark-theme text, input fills |
| Paper | `#f7f7f6` | `--color-paper` | Light raised surface (cards, message backings) — barely off-white |
| Obsidian | `#161616` | `--color-obsidian` | Dark canvas; deepest ink in light theme |
| Ink | `#1d1d1d` | `--color-ink` | Primary text on light surfaces |
| Ash Gray | `#bfbfbf` | `--color-ash-gray` | Input borders, hairline dividers, disabled hairlines |
| Fog | `#a9a9a9` | `--color-fog` | Secondary body text, muted borders |
| Steel | `#7f8080` | `--color-steel` | Tertiary text, link borders, low-emphasis labels |

### Accent (the mediator's voice + interactive edges)

| Name | Value | Token | Role |
|------|-------|-------|------|
| Lagoon Teal | `#00a4a6` | `--color-lagoon-teal` | The system accent (everywhere outside the chat transcript): link hover border, focus ring, primary action border, mediator voice |
| Teal Deep | `#007e80` | `--color-lagoon-teal-strong` | AAA-safe teal text/border on light surfaces |

### Chat voices (transcript identity only — see §1 override)

These three hues identify speakers **inside the joint-chat transcript and nowhere else**. They are muted and used as edges + labels, never as fills. Blue + amber is the most distinguishable pairing across color-vision deficiencies; teal sits between as the impartial system voice.

| Voice | Base | Token | Light-theme edge/label | Dark-theme edge/label |
|-------|------|-------|------------------------|------------------------|
| Person A — Harbor | `#5f7099` | `--voice-a` | `#4a5980` | `#93a3c9` |
| Person B — Amber | `#b08a4e` | `--voice-b` | `#8a6a36` | `#d4b078` |
| AI Mediator — Teal | `#00a4a6` | `--voice-mediator` | `#007e80` | `#2bb8ba` |

### Semantic (state only — never decoration)

| Name | Value | Token | Role |
|------|-------|-------|------|
| Assent | `#3f7d5b` | `--color-assent` | Agreement reached, message sent, positive confirmation |
| Caution | `#9a5b3b` | `--color-caution` | Errors, declined rounds, destructive confirmations (replaces hard red — softer, less alarming in a charged context) |

> **Why a muted "caution" instead of red?** In a conflict-resolution product, a bright alarm-red reads as escalation. A warm clay tone communicates "something needs attention" without raising the emotional temperature.

### Theme mapping

| Token | Light theme | Dark theme |
|-------|-------------|------------|
| `--surface-canvas` | `#ffffff` | `#161616` |
| `--surface-raised` | `#f7f7f6` | `#1f1f1f` |
| `--text-primary` | `#1d1d1d` | `#ffffff` |
| `--text-secondary` | `#7f8080` | `#a9a9a9` |
| `--border-hairline` | `#bfbfbf` | `#2c2c2c` |
| `--accent` | `#007e80` (deep, for contrast) | `#00a4a6` |

---

## 3. Tokens — Typography

Three font families, three jobs, never crossed. **All three support Cyrillic** — required, since the product UI is Russian. Load the `latin` + `cyrillic` subsets.

### Playfair Display — the human voice
`--font-playfair-display`
- **Weights:** 400 only
- **Sizes:** 28px, 44px, 62px
- **Role:** Display headlines, the brand name in hero contexts, the single emotional sentence (e.g. a closing agreement, a section title like «Ваш отчёт»). Never below 28px. Never above weight 400 — the lightness is the calm.
- **Substitute:** Cormorant Garamond, Libre Baskerville

### Source Sans Pro (Source Sans 3) — the working voice
`--font-source-sans-pro`
- **Weights:** 400, 600 (semibold for emphasis — softer than 700 in a Cyrillic-heavy UI), 700 (reserved, rare)
- **Sizes:** 13px, 14px, 16px
- **Line height:** 1.5 body, 1.35 dense
- **Letter spacing:** 0 (normal) for Cyrillic body — do **not** carry Drepute's 0.071em latin tracking into Russian text; it harms legibility
- **Role:** All body text, chat messages, buttons, nav, inputs, labels, microcopy
- **Substitute:** IBM Plex Sans, system-ui

### Montserrat — the identity voice
`--font-montserrat`
- **Weights:** 700
- **Sizes:** 18px (header lockup), 26px (hero lockup)
- **Letter spacing:** 0.154em — the wordmark signature, do not reduce
- **Role:** The "AI MEDIATOR" wordmark only. Never body, never headings.
- **Substitute:** Oswald, Archivo

### Type scale

| Role | Family | Size | Line height | Tracking | Token |
|------|--------|------|-------------|----------|-------|
| micro | Source Sans Pro | 13px | 1.4 | 0 | `--text-micro` |
| caption | Source Sans Pro | 14px | 1.5 | 0 | `--text-caption` |
| body | Source Sans Pro | 16px | 1.5 | 0 | `--text-body` |
| wordmark-sm | Montserrat 700 | 18px | 1.2 | 0.154em | `--text-wordmark-sm` |
| heading-sm | Playfair Display 400 | 28px | 1.25 | 0 | `--text-heading-sm` |
| heading | Playfair Display 400 | 44px | 1.25 | 0 | `--text-heading` |
| display | Playfair Display 400 | 62px | 1.2 | 0 | `--text-display` |

> **Pairing rule (inherited, hardened for Cyrillic):** Playfair owns display (28px+). Source Sans owns function (13–16px). Montserrat owns the wordmark only. Never cross them.

---

## 4. Tokens — Spacing & Shape

**Base unit:** 8px. **Density:** comfortable — mediation needs room to breathe.

### Spacing scale

| Token | Value |
|-------|-------|
| `--spacing-4` | 4px |
| `--spacing-8` | 8px |
| `--spacing-16` | 16px |
| `--spacing-24` | 24px |
| `--spacing-32` | 32px |
| `--spacing-56` | 56px |

### Radius

| Token | Value | Applies to |
|-------|-------|-----------|
| `--radius` | 8px | **Everything** — cards, inputs, buttons, message bubbles |
| `--radius-full` | 9999px | **Avatars only** (the single intentional exception — see §9) |

### Layout

- **Reading column:** 672px (`max-w-2xl`) — chat, forms, reports
- **Wide column:** 1200px — contacts grid, wiki graph
- **Section gap:** 56px
- **Card padding:** 24px
- **Element gap:** 16–24px

---

## 5. Components

Mapped to the mediator's real surfaces (not Drepute's teaser). Every component is **flat**: hairline borders carry structure, never shadows.

### App Shell / Header
Full-width bar, `--surface-canvas`, 1px `--border-hairline` bottom. Left: the **wordmark lockup**. Right: minimal text nav («Главная», «Профиль», «О сервисе»), the theme toggle, and a quiet «Выйти». Nav links are [Minimal Links](#minimal-link). 24px horizontal padding, 16px vertical. No gradient, no shadow.

### Wordmark Lockup
`AI MEDIATOR` in Montserrat 700, 18px in the header / 26px in hero contexts, uppercase, `--text-primary`, letter-spacing 0.154em. A single 24px line-icon (the speech-bubble mark) may sit to its left at 1px stroke — but type is the mark. No filled logo chip, no rounded blue square.

### Buttons

| Variant | Treatment |
|---------|-----------|
| **Primary (ghost-teal)** | Transparent fill, 1px `--accent` border, Source Sans Pro 14px/600, accent text, 8px radius, 10px×24px padding. Hover: border + text darken to `--color-lagoon-teal-strong`. Focus: 2px accent outline offset. This is the system's strongest call to action — **no filled buttons.** |
| **Secondary (ghost-ink)** | Same geometry, 1px `--border-hairline` border, `--text-primary` text. Hover: border → `--text-primary`. |
| **Destructive** | Ghost, 1px `--color-caution` border + text. Confirmation-gated. |

> Inherited rule: actions are border-only. We never fill a button with color — a filled accent button shouts, and the mediator never shouts.

### Minimal Link
Source Sans Pro 14px, no underline by default, `--text-secondary`. On hover: 1px bottom border in `--accent`. The teal underline is the single chromatic moment in navigation.

### Text Input Field
`--surface-canvas` fill, 1px `--border-hairline`, 8px radius, Source Sans Pro 16px `--text-primary`. Label above in 14px `--text-secondary` (we keep labels — forms in a trust-sensitive product should not rely on placeholders alone). Focus: border → `--accent`, no glow, no ring shadow.

### Auth Card
Centered, max 400px, `--surface-raised`, 1px `--border-hairline`, 8px radius, 32px padding. Wordmark or 28px Playfair heading at top, email input, primary ghost-teal button, quiet helper microcopy. **No shadow-xl, no gradient backing.** The page behind it is a flat `--surface-canvas`.

### Chat Message — the core surface

Three voices, distinguished by **three redundant cues at once**: a colored side-edge, a colored sender label, and alignment. Message bodies always sit on a neutral surface — color lives on the **2px edge and the label only**, never as a fill, so the transcript stays calm and AAA-legible.

| Voice | Alignment | Edge | Label | Fill |
|-------|-----------|------|-------|------|
| **Person A** | left | 2px left, `--voice-a` | name in `--voice-a` | `--surface-canvas` |
| **Person B** | right | 2px right, `--voice-b` | name in `--voice-b` | `--surface-raised` |
| **AI Mediator** | full-width / inset | 2px left, `--voice-mediator` | «Медиатор» in `--voice-mediator` | `--surface-canvas` |
| **You** (1:1 coaching, no second party) | right | 2px right, `--accent` | — | `--surface-raised` |

Sender label 13px Source Sans Pro 600 above each turn. Body 16px `--text-primary`. Timestamps `--text-micro` `--color-steel`. No bubble tails, no shadows, no hue fills.

> **In a 1:1 coaching round** there is only you + the mediator, so no party palette is needed — you are right-aligned with the teal edge, the mediator is left/full-width with the teal edge. The party palette (blue/amber) appears **only** in the joint session where both people are present.

> **The key adaptation (override of Drepute's one-accent rule).** A mediation transcript's first job is to make "who said what" instantaneous. Tonal value + alignment alone is too subtle for that, so we add a small, muted, color-vision-safe palette — *scoped to the transcript*. Everywhere else the system stays teal-only and achromatic, which keeps the override from leaking into the rest of the aesthetic. See [Accessibility](#13-accessibility).

### Session / Round Card
List item for a coaching round or joint session. `--surface-raised`, 1px `--border-hairline`, 8px radius, 24px padding. Title in Source Sans 16px/600, status in 14px `--text-secondary`. Status is communicated by a **text label + hairline**, optionally a 6px `--color-assent` / `--color-caution` dot — never a filled colored banner.

### Contact List & Contact Card
Single-column list (reading column) or quiet grid (wide column). Each row: round avatar, name in 16px, last-activity in 14px `--text-secondary`, separated by 1px `--border-hairline` rules rather than boxed cards where possible. Whitespace and hairlines do the work shadows used to.

### Avatar
Circular (`--radius-full`), 1px `--border-hairline`. Initials fallback: `--surface-raised` fill, `--text-secondary` Source Sans 600. The **only** round element in the system — justified because it represents a human face. See §9.

### Theme Toggle
Icon-only, 1px line icons at `--text-secondary`, hover → `--text-primary`. Cycles light → dark → system. No background, no border — it lives inline in the nav.

### Section Divider
1px `--border-hairline` rule, full-width or inset. The primary tool for separating regions — used instead of cards/shadows wherever grouping alone is needed.

### Report / Agreement Block
The emotional payoff surface. A 28–44px Playfair Display heading («Ваш отчёт», «Договорённость»), generous 56px top margin, body in 16px Source Sans at 1.5 line height, max reading width 672px. This is the one place the interface is allowed to feel composed and a little ceremonial — it's where a person reads how they were heard.

### Wiki Graph
Force-directed graph on `--surface-canvas`. Nodes: `--text-secondary` circles, active/selected node ringed in `--accent`. Links: 1px `--border-hairline`. Labels in 13px Source Sans. The accent marks focus; everything else stays achromatic so the structure reads clearly.

### Empty States & Alerts
Empty state: centered 16px `--text-secondary` line + one ghost-teal action. Error/alert: inline text in `--color-caution`, 14px, optionally prefixed by a 1px line icon — never a filled red banner or a toast with a shadow.

---

## 6. Surfaces & Elevation

Elevation is expressed by **value and hairlines, not shadows.**

| Level | Light | Dark | Means |
|-------|-------|------|-------|
| Canvas | `#ffffff` | `#161616` | The page |
| Raised | `#f7f7f6` | `#1f1f1f` | Cards, your own messages, inputs |
| Edge | 1px `#bfbfbf` | 1px `#2c2c2c` | The only separator — replaces all `box-shadow` |

**No `box-shadow`. No `linear-gradient` backgrounds. No `blur`/glow.** A surface is distinguished by being a slightly different flat value with a hairline edge.

---

## 7. Do's

- Keep teal as the **only** accent everywhere outside the chat transcript (links, focus, primary action, mediator voice).
- Inside the joint transcript, distinguish the three voices with **all three cues together** — colored edge, colored label, and alignment — never color alone.
- Keep the party palette (blue/amber) **contained to the transcript**; it must not appear in nav, buttons, or marketing.
- Use Playfair Display weight 400 for display only (28px+) — the lightness is the calm.
- Set the wordmark in Montserrat 700 at 0.154em tracking — do not reduce.
- Keep both themes AAA: `#161616` dark canvas, `#ffffff` light canvas, full-contrast text.
- Replace every shadow and gradient from the legacy app with a **flat surface + 1px hairline**.
- Use one radius (8px) on everything except avatars.
- Use the muted clay `--color-caution` for errors — calm, not alarming.
- Keep Cyrillic body text at normal tracking and 1.5 line height for legibility.

## 8. Don'ts

- Don't add shadows, gradients, glows, or blurs to any surface.
- Don't fill buttons with color — every action is ghost/outlined.
- Don't let the chat party palette (blue/amber) escape the transcript — outside chat, teal is the only accent.
- Don't rely on color alone to identify a speaker — always pair it with the sender label and alignment.
- Don't use bright alarm-red; use `--color-caution`.
- Don't use Playfair below 28px, or above weight 400.
- Don't use pills or radii other than 8px (avatars excepted).
- Don't carry Drepute's latin letter-spacing into Russian body text.
- Don't float body text over imagery without a solid backing surface.
- Don't reintroduce the legacy blue (`blue-600`), `rounded-3xl`, or gradient canvases.

---

## 9. Radius Discipline

One radius: **8px**, everywhere — buttons, inputs, cards, message bubbles, the graph panel. This is the mediator's deliberate softening of Drepute's cold 4px and a sharp tightening of the legacy app's chaotic `rounded-3xl` (24px). 8px reads as approachable without reading as toy-like, and it equals the base spacing unit, so it's systematic.

**The one exception:** avatars are fully round (`--radius-full`). A human face is round; a person is not a card. This is the single sanctioned break, and it must not spread to buttons, chips, or status dots (status dots are small filled circles, which is geometry, not a radius decision).

---

## 10. Current State vs. Target

This document is aspirational. Today's app diverges in known ways. Migrating is **opt-in and incremental** — nothing here forces an immediate refactor.

| Aspect | Current app | Target (this doc) |
|--------|-------------|-------------------|
| Accent | `blue-600` | `--accent` teal |
| Radius | `rounded-3xl` / `2xl` / `xl` (24/16/12px) | single 8px (avatars round) |
| Elevation | `shadow-xl`, `shadow-md` | flat + 1px hairline |
| Backgrounds | `bg-gradient-to-br from-slate-50 to-blue-50` | flat `--surface-canvas` |
| Headings | bold sans (`font-bold`) | Playfair Display 400 |
| Dark canvas | `slate-950` / `slate-900` | `#161616` |
| Error color | `red-600` | `--color-caution` clay |

**Suggested migration order** (highest visual return first):
1. Tokens in place — extend `tailwind.config.js`, load fonts (no visual change yet).
2. Auth + header (Login, AppLayout) — the first impression.
3. Buttons + inputs globally — ghost-teal, 8px, flat.
4. Chat surfaces (CoachingChat, JointChat) — the three-voice system.
5. Reports / agreement blocks — Playfair display moment.
6. Contacts, sessions, wiki graph.

---

## 11. Implementation — Tailwind v3

The app uses **Tailwind v3** (`tailwind.config.js` + `@tailwind` directives in `src/index.css`), not v4. Translate the tokens into `theme.extend` plus a thin layer of CSS variables for theme-switching.

### `src/index.css`

```css
/* Fonts — latin + cyrillic subsets (UI is Russian) */
@import url('https://fonts.googleapis.com/css2?family=Playfair+Display:ital@0;1&family=Source+Sans+3:wght@400;600;700&family=Montserrat:wght@700&display=swap&subset=latin,cyrillic');

@tailwind base;
@tailwind components;
@tailwind utilities;

:root {
  --surface-canvas: #ffffff;
  --surface-raised: #f7f7f6;
  --text-primary: #1d1d1d;
  --text-secondary: #7f8080;
  --border-hairline: #bfbfbf;
  --accent: #007e80;        /* deep teal for AAA on light */
  --accent-bright: #00a4a6; /* mediator edge */
  --caution: #9a5b3b;
  --assent: #3f7d5b;
  /* chat voices — transcript only */
  --voice-a: #4a5980;
  --voice-b: #8a6a36;
  --voice-mediator: #007e80;
}

.dark {
  --surface-canvas: #161616;
  --surface-raised: #1f1f1f;
  --text-primary: #ffffff;
  --text-secondary: #a9a9a9;
  --border-hairline: #2c2c2c;
  --accent: #00a4a6;
  --accent-bright: #00a4a6;
  --voice-a: #93a3c9;
  --voice-b: #d4b078;
  --voice-mediator: #2bb8ba;
}
```

### `tailwind.config.js`

```js
/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  darkMode: 'class',
  theme: {
    extend: {
      colors: {
        canvas: 'var(--surface-canvas)',
        raised: 'var(--surface-raised)',
        ink: 'var(--text-primary)',
        muted: 'var(--text-secondary)',
        hairline: 'var(--border-hairline)',
        accent: 'var(--accent)',
        'accent-bright': 'var(--accent-bright)',
        caution: 'var(--caution)',
        assent: 'var(--assent)',
        'voice-a': 'var(--voice-a)',
        'voice-b': 'var(--voice-b)',
        'voice-mediator': 'var(--voice-mediator)',
        // raw scale (theme-agnostic)
        obsidian: '#161616',
        fog: '#a9a9a9',
        steel: '#7f8080',
        ash: '#bfbfbf',
      },
      fontFamily: {
        display: ['"Playfair Display"', 'Georgia', 'serif'],
        sans: ['"Source Sans 3"', 'ui-sans-serif', 'system-ui', 'sans-serif'],
        wordmark: ['Montserrat', 'ui-sans-serif', 'sans-serif'],
      },
      fontSize: {
        micro: ['13px', { lineHeight: '1.4' }],
        caption: ['14px', { lineHeight: '1.5' }],
        body: ['16px', { lineHeight: '1.5' }],
        'heading-sm': ['28px', { lineHeight: '1.25' }],
        heading: ['44px', { lineHeight: '1.25' }],
        display: ['62px', { lineHeight: '1.2' }],
      },
      letterSpacing: { wordmark: '0.154em' },
      borderRadius: { DEFAULT: '8px', md: '8px' }, // single radius
      maxWidth: { read: '672px', wide: '1200px' },
    },
  },
  plugins: [],
}
```

> After tokens land, components migrate to e.g. `bg-canvas text-ink border border-hairline rounded-md`, ghost buttons to `border border-accent text-accent rounded-md`, and the mediator message to `border-l-2 border-accent-bright`. No `shadow-*`, no `bg-gradient-*`, no `blue-*`.

---

## 12. Similar Brands (kept from the reference)

- **Aesop** — serif display + restrained sans, deep neutral palette, editorial calm. The closest spiritual match for a mediation tool.
- **Mubi** — achromatic, white serif on near-black, monospace-feel restraint.
- **Apple (teasers)** — single accentless surface, type as the only persistent UI.

The mediator's own note: where those brands are *cool*, we are *warm but quiet* — the difference between a gallery and a good therapist's room.

---

## 13. Accessibility

A conflict-resolution tool must be legible to everyone, including under stress. Non-negotiables:

- **Color is never the only signal.** The three chat voices are identified by colored edge **and** sender label **and** alignment simultaneously. Remove color entirely and the transcript still parses. The blue/amber party pairing is chosen as the most distinguishable combination across protanopia, deuteranopia, and tritanopia; teal is separated from both by alignment and the always-present label.
- **AAA text contrast.** Body text targets WCAG AAA (7:1) on its surface in both themes — hence the deeper `--accent` (`#007e80`) and `--voice-*` light-theme values for any colored *text*. Colored *edges* are decorative redundancy and need only be perceivable, not AAA.
- **Focus is always visible.** 2px `--accent` outline with offset on every interactive element — never removed, never replaced by a color-only state.
- **Targets ≥ 44px.** Buttons, nav links, and the theme toggle meet a 44px minimum touch target even when visually smaller, via padding.
- **Motion restraint.** Transitions are short and limited to color/opacity; respect `prefers-reduced-motion` by disabling non-essential transitions.
- **Real labels on inputs.** We keep visible labels (not placeholder-only) on form fields, per §5 — important for screen readers and for users re-checking a charged form.
