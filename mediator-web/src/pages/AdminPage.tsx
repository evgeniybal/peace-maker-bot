import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import {
  AreaChart, Area, XAxis, YAxis, CartesianGrid, Tooltip, ResponsiveContainer,
} from 'recharts'
import { api, type AdminStats, type AdminUser } from '../api/client'
import { useTheme } from '../context/ThemeContext'

function StatCard({ label, value }: { label: string; value: number }) {
  return (
    <div className="bg-white dark:bg-slate-800 rounded-2xl border border-slate-100 dark:border-slate-700 p-6 flex flex-col gap-1">
      <span className="text-3xl font-bold text-slate-900 dark:text-white">{value}</span>
      <span className="text-sm text-slate-500 dark:text-slate-400">{label}</span>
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
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900">
      <header className="bg-white dark:bg-slate-800 border-b border-slate-100 dark:border-slate-700 px-6 py-4 flex items-center justify-between">
        <Link to="/" className="text-sm text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-100 transition-colors">
          ← Главная
        </Link>
        <span className="font-semibold text-slate-800 dark:text-slate-100">Admin Dashboard</span>
        <span />
      </header>

      <main className="max-w-5xl mx-auto px-4 py-10 space-y-10">
        {error && (
          <div className="bg-red-50 dark:bg-red-900/20 text-red-700 dark:text-red-400 rounded-xl p-4 text-sm">
            Не удалось загрузить данные. Попробуйте обновить страницу.
          </div>
        )}

        {/* Stat cards */}
        {!stats ? (
          <div className="grid grid-cols-2 md:grid-cols-5 gap-4">
            {Array.from({ length: 5 }).map((_, i) => (
              <div key={i} className="bg-white dark:bg-slate-800 rounded-2xl border border-slate-100 dark:border-slate-700 p-6 h-24 animate-pulse" />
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
            <div className="bg-white dark:bg-slate-800 rounded-2xl border border-slate-100 dark:border-slate-700 p-6">
              <h2 className="text-sm font-semibold text-slate-700 dark:text-slate-300 mb-4">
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

            <div className="bg-white dark:bg-slate-800 rounded-2xl border border-slate-100 dark:border-slate-700 p-6">
              <h2 className="text-sm font-semibold text-slate-700 dark:text-slate-300 mb-4">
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
        <div className="bg-white dark:bg-slate-800 rounded-2xl border border-slate-100 dark:border-slate-700 overflow-hidden">
          <div className="px-6 py-4 border-b border-slate-100 dark:border-slate-700">
            <h2 className="text-sm font-semibold text-slate-700 dark:text-slate-300">
              Пользователи {users ? `(${users.length})` : ''}
            </h2>
          </div>
          {!users ? (
            <div className="p-6 space-y-3">
              {Array.from({ length: 3 }).map((_, i) => (
                <div key={i} className="h-8 bg-slate-100 dark:bg-slate-700 rounded animate-pulse" />
              ))}
            </div>
          ) : users.length === 0 ? (
            <div className="px-6 py-10 text-center text-slate-400 text-sm">Пользователей пока нет</div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead>
                  <tr className="text-left text-slate-500 dark:text-slate-400 border-b border-slate-100 dark:border-slate-700">
                    <th className="px-6 py-3 font-medium">#</th>
                    <th className="px-6 py-3 font-medium">Имя</th>
                    <th className="px-6 py-3 font-medium">Регистрация</th>
                    <th className="px-6 py-3 font-medium">Сессий</th>
                    <th className="px-6 py-3 font-medium">Последняя активность</th>
                  </tr>
                </thead>
                <tbody>
                  {users.map((u, i) => (
                    <tr key={u.id} className="border-b border-slate-50 dark:border-slate-700/50 hover:bg-slate-50 dark:hover:bg-slate-700/30">
                      <td className="px-6 py-3 text-slate-400">{i + 1}</td>
                      <td className="px-6 py-3 text-slate-800 dark:text-slate-200">{u.name ?? '—'}</td>
                      <td className="px-6 py-3 text-slate-500 dark:text-slate-400">{fmtDate(u.createdAt)}</td>
                      <td className="px-6 py-3 text-slate-800 dark:text-slate-200">{u.sessionCount}</td>
                      <td className="px-6 py-3 text-slate-500 dark:text-slate-400">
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
