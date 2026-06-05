import { Link } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'

const STEPS = [
  {
    title: 'Войдите по почте',
    text: 'Без пароля: вводите email — ссылка для входа приходит письмом.',
  },
  {
    title: 'Пригласите собеседника',
    text: 'Создайте ссылку-приглашение и отправьте её одному человеку. Кто принял ссылку — тот и стал вашим контактом. Для следующего человека создаётся новая ссылка.',
  },
  {
    title: 'Назовите ситуацию',
    text: 'Сессия — это одна ситуация, в которой вы не смогли услышать друг друга. По ней может пройти несколько раундов, пока вопрос не решится.',
  },
  {
    title: 'Расскажите свою сторону — наедине',
    text: 'AI-коуч выслушает каждого по отдельности. Этот разговор приватный: партнёр его никогда не увидит.',
  },
  {
    title: 'Получите отчёты и совместную сессию',
    text: 'AI готовит каждому личный отчёт и общий взгляд на ситуацию, затем модерирует совместный диалог и помогает зафиксировать договорённость.',
  },
  {
    title: 'Накапливайте вики отношений',
    text: 'После раундов собирается ваша личная вики (паттерны, потребности, ценности) и вики пары (темы, договорённости) — с графом связей, как в Obsidian.',
  },
]

export function AboutPage() {
  const { isAuthenticated } = useAuth()

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50 dark:from-slate-950 dark:to-slate-900 px-4 py-10">
      <div className="max-w-2xl mx-auto space-y-6">
        <div className="text-center space-y-3">
          <div className="w-14 h-14 bg-blue-600 rounded-2xl flex items-center justify-center mx-auto">
            <svg className="w-7 h-7 text-white" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={1.5}
                d="M8 12h.01M12 12h.01M16 12h.01M21 12c0 4.418-4.03 8-9 8a9.863 9.863 0 01-4.255-.949L3 20l1.395-3.72C3.512 15.042 3 13.574 3 12c0-4.418 4.03-8 9-8s9 3.582 9 8z" />
            </svg>
          </div>
          <h1 className="text-3xl font-bold text-slate-800 dark:text-slate-100">AI Mediator</h1>
          <p className="text-slate-500 dark:text-slate-400 leading-relaxed max-w-lg mx-auto">
            Помогает двум близким людям спокойно разобрать конфликт.
            AI-медиатор сначала выслушивает каждого наедине, потом помогает
            услышать друг друга и прийти к договорённости.
          </p>
        </div>

        <div className="bg-white dark:bg-slate-800 rounded-3xl shadow-sm border border-slate-100 dark:border-slate-700 p-6 space-y-5">
          <h2 className="font-semibold text-slate-800 dark:text-slate-100">Как проходит медиация</h2>
          <ol className="space-y-4">
            {STEPS.map((s, i) => (
              <li key={s.title} className="flex gap-4">
                <div className="w-7 h-7 shrink-0 bg-blue-50 dark:bg-blue-950 text-blue-600 dark:text-blue-400 rounded-full flex items-center justify-center text-sm font-semibold">
                  {i + 1}
                </div>
                <div>
                  <p className="font-medium text-slate-800 dark:text-slate-100 text-sm">{s.title}</p>
                  <p className="text-sm text-slate-500 dark:text-slate-400 mt-0.5 leading-relaxed">{s.text}</p>
                </div>
              </li>
            ))}
          </ol>
        </div>

        <div className="bg-white dark:bg-slate-800 rounded-3xl shadow-sm border border-slate-100 dark:border-slate-700 p-6 space-y-3">
          <h2 className="font-semibold text-slate-800 dark:text-slate-100">Приватность</h2>
          <ul className="space-y-2 text-sm text-slate-500 dark:text-slate-400 leading-relaxed">
            <li>• Личный разговор с коучем не показывается партнёру — никогда.</li>
            <li>• В совместную часть попадают только итоговые отчёты и договорённости.</li>
            <li>• Диалоги хранятся в зашифрованном виде.</li>
          </ul>
        </div>

        <div className="text-center space-y-3 pb-6">
          {isAuthenticated ? (
            <Link
              to="/"
              className="inline-block bg-blue-600 hover:bg-blue-700 text-white px-8 py-3 rounded-2xl font-semibold text-sm transition-all shadow-md shadow-blue-200 dark:shadow-blue-900"
            >
              К контактам →
            </Link>
          ) : (
            <Link
              to="/login"
              className="inline-block bg-blue-600 hover:bg-blue-700 text-white px-8 py-3 rounded-2xl font-semibold text-sm transition-all shadow-md shadow-blue-200 dark:shadow-blue-900"
            >
              Попробовать →
            </Link>
          )}
        </div>
      </div>
    </div>
  )
}
