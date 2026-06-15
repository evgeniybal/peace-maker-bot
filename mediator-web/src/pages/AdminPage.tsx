import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import {
  AreaChart, Area, XAxis, YAxis, CartesianGrid, Tooltip, ResponsiveContainer,
} from 'recharts'
import { api, type AdminStats, type AdminUser } from '../api/client'
import { useTheme } from '../context/ThemeContext'

function StatCard({ label, value }: { label: string; value: number }) {
  return (
    <div className="bg-raised rounded-md border border-hairline p-6 flex flex-col gap-1">
      <span className="text-3xl font-bold text-ink dark:text-white">{value}</span>
      <span className="text-sm text-muted">{label}</span>
    </div>
  )
}

function fmtDate(iso: string) {
  const d = new Date(iso)
  return `${String(d.getDate()).padStart(2, '0')}.${String(d.getMonth() + 1).padStart(2, '0')}.${d.getFullYear()}`
}

function fmtAxis(iso: string) {
  const [, month, day] = iso.split('-')
  return `${day}/${month}`
}

export function AdminPage() {
  const [stats, setStats] = useState<AdminStats | null>(null)
  const [users, setUsers] = useState<AdminUser[] | null>(null)
  const [error, setError] = useState(false)
  const { theme } = useTheme()
  const [osIsDark, setOsIsDark] = useState(() =>
    window.matchMedia('(prefers-color-scheme: dark)').matches
  )
  useEffect(() => {
    const mq = window.matchMedia('(prefers-color-scheme: dark)')
    const update = (e: MediaQueryListEvent) => setOsIsDark(e.matches)
    mq.addEventListener('change', update)
    return () => mq.removeEventListener('change', update)
  }, [])
  const isDark = theme === 'dark' || (theme === 'system' && osIsDark)

  useEffect(() => {
    Promise.all([api.getAdminStats(), api.getAdminUsers()])
      .then(([s, u]) => { setStats(s); setUsers(u) })
      .catch(() => setError(true))
  }, [])

  const chartColor = isDark ? '#60a5fa' : '#2563eb'
  const gridColor = isDark ? '#334155' : '#e2e8f0'
  const tickColor = isDark ? '#94a3b8' : '#64748b'

  return (
    <div className="min-h-screen bg-canvas">
      <header className="bg-raised border-b border-hairline px-6 py-4 flex items-center justify-between">
        <Link to="/" className="text-sm text-muted hover:text-ink dark:hover:text-ink transition-colors">
          ← Главная
        </Link>
        <span className="font-semibold text-ink">Admin Dashboard</span>
        <span />
      </header>

      <main className="max-w-5xl mx-auto px-4 py-10 space-y-10">
        {error && (
          <div className="bg-raised/20 text-caution dark:text-caution rounded-md p-4 text-sm">
            Не удалось загрузить данные. Попробуйте обновить страницу.
          </div>
        )}

        {/* Stat cards */}
        {!stats ? (
          <div className="grid grid-cols-2 md:grid-cols-5 gap-4">
            {Array.from({ length: 5 }).map((_, i) => (
              <div key={i} className="bg-raised rounded-md border border-hairline p-6 h-24 animate-pulse" />
            ))}
          </div>
        ) : (
          <div className="grid grid-cols-2 md:grid-cols-5 gap-4">
            <StatCard label="Пользователей" value={stats.totalUsers} />
            <StatCard label="Сессий всего" value={stats.totalSessions} />
            <StatCard label="Активных (7д)" value={stats.activeSessions} />
            <StatCard label="Завершённых" value={stats.resolvedSessions} />
            <StatCard label="Раундов всего" value={stats.totalRounds} />
          </div>
        )}

        {/* Charts */}
        {stats && (
          <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
            <div className="bg-raised rounded-md border border-hairline p-6">
              <h2 className="text-sm font-semibold text-ink mb-4">
                Регистрации (последние 30 дней)
              </h2>
              <ResponsiveContainer width="100%" height={180}>
                <AreaChart data={stats.registrationsByDay}>
                  <CartesianGrid strokeDasharray="3 3" stroke={gridColor} />
                  <XAxis
                    dataKey="date"
                    tickFormatter={fmtAxis}
                    tick={{ fontSize: 10, fill: tickColor }}
                    interval={6}
                  />
                  <YAxis allowDecimals={false} tick={{ fontSize: 10, fill: tickColor }} width={24} />
                  <Tooltip
                    labelFormatter={(v) => fmtDate(String(v))}
                    formatter={(v) => [v, 'Регистраций']}
                  />
                  <Area
                    type="monotone"
                    dataKey="count"
                    stroke={chartColor}
                    fill={chartColor}
                    fillOpacity={0.15}
                    strokeWidth={2}
                  />
                </AreaChart>
              </ResponsiveContainer>
            </div>

            <div className="bg-raised rounded-md border border-hairline p-6">
              <h2 className="text-sm font-semibold text-ink mb-4">
                Сессии начаты (последние 30 дней)
              </h2>
              <ResponsiveContainer width="100%" height={180}>
                <AreaChart data={stats.sessionsByDay}>
                  <CartesianGrid strokeDasharray="3 3" stroke={gridColor} />
                  <XAxis
                    dataKey="date"
                    tickFormatter={fmtAxis}
                    tick={{ fontSize: 10, fill: tickColor }}
                    interval={6}
                  />
                  <YAxis allowDecimals={false} tick={{ fontSize: 10, fill: tickColor }} width={24} />
                  <Tooltip
                    labelFormatter={(v) => fmtDate(String(v))}
                    formatter={(v) => [v, 'Сессий']}
                  />
                  <Area
                    type="monotone"
                    dataKey="count"
                    stroke={chartColor}
                    fill={chartColor}
                    fillOpacity={0.15}
                    strokeWidth={2}
                  />
                </AreaChart>
              </ResponsiveContainer>
            </div>
          </div>
        )}

        {/* Users table */}
        <div className="bg-raised rounded-md border border-hairline overflow-hidden">
          <div className="px-6 py-4 border-b border-hairline">
            <h2 className="text-sm font-semibold text-ink">
              Пользователи {users ? `(${users.length})` : ''}
            </h2>
          </div>
          {!users ? (
            <div className="p-6 space-y-3">
              {Array.from({ length: 3 }).map((_, i) => (
                <div key={i} className="h-8 bg-raised rounded animate-pulse" />
              ))}
            </div>
          ) : users.length === 0 ? (
            <div className="px-6 py-10 text-center text-muted text-sm">Пользователей пока нет</div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead>
                  <tr className="text-left text-muted border-b border-hairline">
                    <th className="px-6 py-3 font-medium">#</th>
                    <th className="px-6 py-3 font-medium">Имя</th>
                    <th className="px-6 py-3 font-medium">Регистрация</th>
                    <th className="px-6 py-3 font-medium">Сессий</th>
                    <th className="px-6 py-3 font-medium">Последняя активность</th>
                  </tr>
                </thead>
                <tbody>
                  {users.map((u, i) => (
                    <tr key={u.id} className="border-b border-hairline/50 hover:bg-raised dark:hover:bg-raised/30">
                      <td className="px-6 py-3 text-muted">{i + 1}</td>
                      <td className="px-6 py-3 text-ink">{u.name ?? '—'}</td>
                      <td className="px-6 py-3 text-muted">{fmtDate(u.createdAt)}</td>
                      <td className="px-6 py-3 text-ink">{u.sessionCount}</td>
                      <td className="px-6 py-3 text-muted">
                        {u.lastActivityAt ? fmtDate(u.lastActivityAt) : '—'}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </main>
    </div>
  )
}
