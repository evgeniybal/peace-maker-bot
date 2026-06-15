/** @type {import('tailwindcss').Config} */
export default {
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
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
        // raw achromatic scale (theme-agnostic)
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
      borderRadius: { DEFAULT: '8px', md: '8px' },
      maxWidth: { read: '672px', wide: '1200px' },
    },
  },
  plugins: [],
}
