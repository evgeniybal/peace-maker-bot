import { type ReactNode } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'
import { ThemeToggle } from './ThemeToggle'

const navLink =
  'text-caption text-muted hover:text-ink border-b border-transparent hover:border-accent pb-0.5 transition-colors'

export function AppLayout({ children }: { children: ReactNode }) {
  const { logout, isAdmin } = useAuth()
  const navigate = useNavigate()

  async function handleLogout() {
    await logout()
    navigate('/login')
  }

  return (
    <div className="min-h-screen bg-canvas">
      <header className="bg-canvas border-b border-hairline px-6 py-4 flex items-center justify-between">
        <Link to="/" className="flex items-center gap-2.5 group">
          <svg className="w-6 h-6 text-ink" fill="none" stroke="currentColor" strokeWidth={1.5} viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round"
              d="M21 12c0 4.418-4.03 8-9 8a9.863 9.863 0 01-4.255-.949L3 20l1.395-3.72C3.512 15.042 3 13.574 3 12c0-4.418 4.03-8 9-8s9 3.582 9 8z" />
          </svg>
          <span className="font-wordmark font-bold uppercase tracking-wordmark text-ink text-[15px]">
            AI&nbsp;Mediator
          </span>
        </Link>
        <nav className="flex items-center gap-6">
          <Link to="/" className={navLink}>Главная</Link>
          <Link to="/profile" className={navLink}>Профиль</Link>
          <Link to="/about" className={navLink}>О сервисе</Link>
          {isAdmin && <Link to="/admin" className={navLink}>Админ</Link>}
          <ThemeToggle />
          <button
            onClick={handleLogout}
            className="text-caption text-muted hover:text-caution transition-colors"
          >
            Выйти
          </button>
        </nav>
      </header>
      <main className="max-w-read mx-auto px-4 py-10">
        {children}
      </main>
    </div>
  )
}
