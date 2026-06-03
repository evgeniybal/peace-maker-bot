import { api } from '../api/client'

export function ProfilePage() {
  function handleDownload() {
    window.open(api.downloadProfileWiki(), '_blank')
  }

  return (
    <div className="max-w-lg mx-auto mt-16 p-6">
      <h1 className="text-2xl font-semibold mb-4">My profile</h1>
      <p className="text-slate-600 mb-6">
        Your personal wiki grows after each session — capturing your emotional patterns,
        needs, and values as the AI understands them.
      </p>
      <button
        onClick={handleDownload}
        className="border rounded px-4 py-2 hover:bg-slate-100 text-sm mb-6"
      >
        Download my profile wiki (Obsidian)
      </button>
      <p className="text-slate-500 text-sm">
        <em>Import conversation history</em> — coming soon (
        <a
          href="https://github.com/evgeniybal/peace-maker-bot/issues/22"
          target="_blank"
          rel="noreferrer"
          className="underline"
        >
          issue #22
        </a>
        ).
      </p>
      <a href="/dashboard" className="mt-6 inline-block text-sm text-slate-500 hover:underline">
        ← Back to dashboard
      </a>
    </div>
  )
}
