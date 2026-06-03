import { BrowserRouter, Routes, Route, useParams } from 'react-router-dom'
import { AuthProvider } from './context/AuthContext'
import { RequireAuth } from './components/RequireAuth'
import CreateSession from './pages/CreateSession'
import CoachingChat from './pages/CoachingChat'
import WaitingRoom from './pages/WaitingRoom'
import Reports from './pages/Reports'
import JointChat from './pages/JointChat'
import { Login } from './pages/Login'
import { AuthMagic } from './pages/AuthMagic'
import { Dashboard } from './pages/Dashboard'
import { InvitePage } from './pages/InvitePage'
import { ProjectPage } from './pages/ProjectPage'
import { ProfilePage } from './pages/ProfilePage'

function SessionPage() {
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

export default function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <div className="min-h-screen bg-slate-50">
          <Routes>
            {/* Public */}
            <Route path="/" element={<CreateSession />} />
            <Route path="/login" element={<Login />} />
            <Route path="/auth/magic" element={<AuthMagic />} />

            {/* Session flow (token-based, no auth required) */}
            <Route path="/session/:token" element={<SessionPage />} />
            <Route path="/session/:token/waiting" element={<WaitingPage />} />
            <Route path="/session/:token/reports" element={<ReportsPage />} />
            <Route path="/session/:token/joint" element={<JointPage />} />

            {/* Authenticated */}
            <Route path="/dashboard" element={<RequireAuth><Dashboard /></RequireAuth>} />
            <Route path="/invite/:token" element={<RequireAuth><InvitePage /></RequireAuth>} />
            <Route path="/project" element={<RequireAuth><ProjectPage /></RequireAuth>} />
            <Route path="/profile" element={<RequireAuth><ProfilePage /></RequireAuth>} />
          </Routes>
        </div>
      </AuthProvider>
    </BrowserRouter>
  )
}
