import { BrowserRouter, Routes, Route, Navigate, useParams } from 'react-router-dom'
import { AuthProvider } from './context/AuthContext'
import { ThemeProvider } from './context/ThemeContext'
import { RequireAuth } from './components/RequireAuth'
import CoachingChat from './pages/CoachingChat'
import WaitingRoom from './pages/WaitingRoom'
import Reports from './pages/Reports'
import JointChat from './pages/JointChat'
import { Login } from './pages/Login'
import { AuthMagic } from './pages/AuthMagic'
import { InvitePage } from './pages/InvitePage'
import { ProfilePage } from './pages/ProfilePage'
import { ContactsPage } from './pages/ContactsPage'
import { ContactPage } from './pages/ContactPage'
import { RoundResults } from './pages/RoundResults'
import { WikiGraphPage } from './pages/WikiGraphPage'
import { AboutPage } from './pages/AboutPage'
import { AdminPage } from './pages/AdminPage'
import { RequireAdmin } from './components/RequireAdmin'
import CreateSession from './pages/CreateSession'

function RoundPage() {
  const { token } = useParams<{ token: string }>()
  return <CoachingChat token={token!} />
}

function WaitingPage() {
  const { token } = useParams<{ token: string }>()
  return <WaitingRoom token={token!} groupId={token!} />
}

function ReportsPage() {
  const { token } = useParams<{ token: string }>()
  return <Reports token={token!} />
}

function JointPage() {
  const { token } = useParams<{ token: string }>()
  return <JointChat token={token!} />
}

function RoundResultsPage() {
  return <RoundResults />
}

export default function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <ThemeProvider>
          <div className="min-h-screen bg-slate-50 dark:bg-slate-950">
            <Routes>
              {/* Public */}
              <Route path="/login" element={<Login />} />
              <Route path="/auth/magic" element={<AuthMagic />} />
              <Route path="/invite/:token" element={<InvitePage />} />
              <Route path="/about" element={<AboutPage />} />

              {/* Round flow (token-based, no auth required) */}
              <Route path="/round/:token" element={<RoundPage />} />
              <Route path="/round/:token/waiting" element={<WaitingPage />} />
              <Route path="/round/:token/reports" element={<ReportsPage />} />
              <Route path="/round/:token/joint" element={<JointPage />} />
              <Route path="/round/:token/results" element={<RoundResultsPage />} />

              {/* Authenticated */}
              <Route path="/" element={<RequireAuth><ContactsPage /></RequireAuth>} />
              <Route path="/contacts/:id" element={<RequireAuth><ContactPage /></RequireAuth>} />
              <Route path="/profile" element={<RequireAuth><ProfilePage /></RequireAuth>} />
              <Route path="/profile/wiki" element={<RequireAuth><WikiGraphPage /></RequireAuth>} />
              <Route path="/contacts/:id/wiki" element={<RequireAuth><WikiGraphPage /></RequireAuth>} />
              <Route path="/start" element={<CreateSession />} />

              {/* Admin */}
              <Route path="/admin" element={<RequireAdmin><AdminPage /></RequireAdmin>} />

              {/* Aliases */}
              <Route path="/dashboard" element={<Navigate to="/" replace />} />
            </Routes>
          </div>
        </ThemeProvider>
      </AuthProvider>
    </BrowserRouter>
  )
}
