import { useEffect, useState } from 'react'
import { useNavigate, Link } from 'react-router-dom'
import { api } from '../api/client'
import { AppLayout } from '../components/AppLayout'

interface ActiveSession {
  sessionStatus: string
  myToken: string
  roundNumber: number
}

interface Relationship {
  relationshipId: string
  status: string
  roundCount: number
  inviteToken: string | null
  activeSession: ActiveSession | null
}

function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  return (
    <button
      onClick={() => { navigator.clipboard.writeText(text); setCopied(true); setTimeout(() => setCopied(false), 2000) }}
      className={`text-xs px-3 py-1.5 rounded-lg font-medium transition-all ${copied ? 'bg-green-100 text-green-700' : 'bg-slate-100 hover:bg-slate-200 text-slate-600'}`}
    >
      {copied ? '✓ Скопировано' : 'Копировать'}
    </button>
  )
}

export function Dashboard() {
  const [rel, setRel] = useState<Relationship | null | undefined>(undefined)
  const [loading, setLoading] = useState(false)
  const navigate = useNavigate()

  function refresh() { api.getActiveRelationship().then(setRel) }
  useEffect(refresh, [])

  async function handleCreateInvite() {
    await api.createRelationship()
    refresh()
  }

  async function handleCancel() {
    await api.archiveRelationship()
    refresh()
  }

  async function handleStartSession() {
    setLoading(true)
    try {
      const { tokenA } = await api.createSession()
      navigate(`/session/${tokenA}`)
    } finally {
      setLoading(false)
    }
  }

  if (rel === undefined) {
    return (
      <AppLayout>
        <div className="flex items-center justify-center py-20">
          <div className="w-6 h-6 border-2 border-blue-600 border-t-transparent rounded-full animate-spin" />
        </div>
      </AppLayout>
    )
  }

  const inviteUrl = rel?.inviteToken
    ? `${window.location.origin}/invite/${rel.inviteToken}`
    : null

  return (
    <AppLayout>
      <div className="space-y-6">
        <div>
          <h1 className="text-2xl font-bold text-slate-800">Личный кабинет</h1>
          <p className="text-slate-500 text-sm mt-1">Ваше пространство для медиации</p>
        </div>

        {/* Relationship card */}
        <div className="bg-white rounded-3xl shadow-sm border border-slate-100 p-6 space-y-4">

          {/* No relationship */}
          {!rel && (
            <>
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 bg-blue-50 rounded-2xl flex items-center justify-center">
                  <svg className="w-5 h-5 text-blue-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                    <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                      d="M17 20h5v-2a3 3 0 00-5.356-1.857M17 20H7m10 0v-2c0-.656-.126-1.283-.356-1.857M7 20H2v-2a3 3 0 015.356-1.857M7 20v-2c0-.656.126-1.283.356-1.857m0 0a5.002 5.002 0 019.288 0M15 7a3 3 0 11-6 0 3 3 0 016 0z" />
                  </svg>
                </div>
                <div>
                  <h2 className="font-semibold text-slate-800">Пригласите партнёра</h2>
                  <p className="text-slate-500 text-sm">Для начала медиации нужны двое</p>
                </div>
              </div>
              <button
                onClick={handleCreateInvite}
                className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all shadow-sm shadow-blue-200"
              >
                Создать ссылку-приглашение
              </button>
            </>
          )}

          {/* Pending invite */}
          {rel?.status === 'Pending' && (
            <>
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 bg-amber-50 rounded-2xl flex items-center justify-center">
                  <svg className="w-5 h-5 text-amber-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                    <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                      d="M12 8v4l3 3m6-3a9 9 0 11-18 0 9 9 0 0118 0z" />
                  </svg>
                </div>
                <div>
                  <h2 className="font-semibold text-slate-800">Ожидаем партнёра</h2>
                  <p className="text-slate-500 text-sm">Ссылка действует 72 часа</p>
                </div>
              </div>
              {inviteUrl && (
                <div className="bg-slate-50 rounded-2xl px-4 py-3 flex items-center justify-between gap-3">
                  <span className="font-mono text-xs text-slate-500 break-all">{inviteUrl}</span>
                  <CopyButton text={inviteUrl} />
                </div>
              )}
              <button
                onClick={handleCancel}
                className="w-full border border-red-100 hover:bg-red-50 text-red-500 py-2.5 rounded-2xl font-medium text-sm transition-all"
              >
                Отменить приглашение
              </button>
            </>
          )}

          {/* Active relationship */}
          {rel?.status === 'Active' && (
            <>
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 bg-green-50 rounded-2xl flex items-center justify-center">
                  <svg className="w-5 h-5 text-green-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                    <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                      d="M9 12l2 2 4-4m6 2a9 9 0 11-18 0 9 9 0 0118 0z" />
                  </svg>
                </div>
                <div>
                  <h2 className="font-semibold text-slate-800">Партнёр подключён</h2>
                  <p className="text-slate-500 text-sm">
                    {rel.roundCount === 0 ? 'Завершённых раундов нет' : `Завершено раундов: ${rel.roundCount}`}
                  </p>
                </div>
              </div>

              {/* In-progress session */}
              {rel.activeSession ? (
                <div className="bg-blue-50 rounded-2xl p-4 space-y-3">
                  <div className="flex items-center justify-between">
                    <div>
                      <p className="text-sm font-medium text-blue-800">
                        Раунд {rel.activeSession.roundNumber} — в процессе
                      </p>
                      <p className="text-xs text-blue-500 mt-0.5">
                        {rel.activeSession.sessionStatus === 'Waiting' ? 'Коучинг' :
                         rel.activeSession.sessionStatus === 'Synthesizing' ? 'Синтез...' :
                         rel.activeSession.sessionStatus === 'ReportsReady' ? 'Готов к совместной сессии' :
                         rel.activeSession.sessionStatus === 'JointSession' ? 'Совместная сессия' : ''}
                      </p>
                    </div>
                    <Link
                      to={
                        rel.activeSession.sessionStatus === 'JointSession'
                          ? `/session/${rel.activeSession.myToken}/joint`
                          : rel.activeSession.sessionStatus === 'ReportsReady'
                          ? `/session/${rel.activeSession.myToken}/reports`
                          : `/session/${rel.activeSession.myToken}`
                      }
                      className="bg-blue-600 hover:bg-blue-700 text-white px-4 py-2 rounded-xl text-sm font-medium transition-all"
                    >
                      Продолжить →
                    </Link>
                  </div>
                </div>
              ) : (
                <button
                  onClick={handleStartSession}
                  disabled={loading}
                  className="w-full bg-blue-600 hover:bg-blue-700 text-white py-3 rounded-2xl font-medium text-sm transition-all disabled:opacity-50 shadow-sm shadow-blue-200"
                >
                  {loading ? 'Запускаем…' : rel.roundCount === 0 ? 'Начать первый раунд' : 'Начать новый раунд'}
                </button>
              )}

              <button
                onClick={handleCancel}
                className="w-full border border-slate-200 hover:bg-slate-50 text-slate-400 py-2 rounded-2xl font-medium text-xs transition-all"
              >
                Завершить проект
              </button>
            </>
          )}
        </div>

        {/* Quick links */}
        <div className="grid grid-cols-2 gap-4">
          <Link to="/project" className="bg-white rounded-3xl border border-slate-100 shadow-sm p-5 hover:shadow-md transition-shadow group">
            <div className="w-9 h-9 bg-purple-50 rounded-xl flex items-center justify-center mb-3">
              <svg className="w-5 h-5 text-purple-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
              </svg>
            </div>
            <h3 className="font-medium text-slate-800 text-sm group-hover:text-blue-600 transition-colors">История проекта</h3>
            <p className="text-slate-400 text-xs mt-0.5">
              {rel?.status === 'Active' && rel.roundCount > 0 ? `${rel.roundCount} раундов` : 'Раунды и соглашения'}
            </p>
          </Link>

          <Link to="/profile" className="bg-white rounded-3xl border border-slate-100 shadow-sm p-5 hover:shadow-md transition-shadow group">
            <div className="w-9 h-9 bg-blue-50 rounded-xl flex items-center justify-center mb-3">
              <svg className="w-5 h-5 text-blue-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                  d="M16 7a4 4 0 11-8 0 4 4 0 018 0zM12 14a7 7 0 00-7 7h14a7 7 0 00-7-7z" />
              </svg>
            </div>
            <h3 className="font-medium text-slate-800 text-sm group-hover:text-blue-600 transition-colors">Мой профиль</h3>
            <p className="text-slate-400 text-xs mt-0.5">Имя, пол, вики</p>
          </Link>
        </div>
      </div>
    </AppLayout>
  )
}
