import { BrowserRouter, Routes, Route, useParams } from 'react-router-dom'
import CreateSession from './pages/CreateSession'
import CoachingChat from './pages/CoachingChat'
import WaitingRoom from './pages/WaitingRoom'
import Reports from './pages/Reports'
import JointChat from './pages/JointChat'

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
      <div className="min-h-screen bg-slate-50">
        <Routes>
          <Route path="/" element={<CreateSession />} />
          <Route path="/session/:token" element={<SessionPage />} />
          <Route path="/session/:token/waiting" element={<WaitingPage />} />
          <Route path="/session/:token/reports" element={<ReportsPage />} />
          <Route path="/session/:token/joint" element={<JointPage />} />
        </Routes>
      </div>
    </BrowserRouter>
  )
}
