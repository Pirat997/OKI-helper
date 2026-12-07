import { Navigate, NavLink, Outlet, Route, Routes, useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { getAuth, setAuth } from './api'
import HomePage from './pages/HomePage'
import StockPage from './pages/StockPage'
import LoginPage from './pages/LoginPage'
import AccountsPage from './pages/AccountsPage'
import AccountDetailPage from './pages/AccountDetailPage'
import InstrumentsPage from './pages/InstrumentsPage'

function Layout({ requireAuth = false }: { requireAuth?: boolean }) {
  const auth = getAuth()
  const navigate = useNavigate()
  const qc = useQueryClient()
  if (requireAuth && !auth) return <Navigate to="/login" replace />
  const logout = () => {
    setAuth(null)
    qc.clear()
    navigate('/login')
  }
  return (
    <>
      <header className="nav">
        <strong>OKI Investments</strong>
        <NavLink to="/" end>Market</NavLink>
        {auth && <NavLink to="/accounts">Accounts</NavLink>}
        {auth && <NavLink to="/instruments">Instruments</NavLink>}
        <span className="spacer" />
        {auth ? (
          <>
            <span>{auth.displayName || auth.email}</span>
            <button onClick={logout}>Log out</button>
          </>
        ) : (
          <NavLink to="/login">Log in</NavLink>
        )}
      </header>
      <main><Outlet /></main>
    </>
  )
}

export default function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route path="/" element={<HomePage />} />
        <Route path="/market/:symbol" element={<StockPage />} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
      <Route element={<Layout requireAuth />}>
        <Route path="/accounts" element={<AccountsPage />} />
        <Route path="/accounts/:id" element={<AccountDetailPage />} />
        <Route path="/instruments" element={<InstrumentsPage />} />
      </Route>
    </Routes>
  )
}



