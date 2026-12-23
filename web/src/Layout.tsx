import { Navigate, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { getAuth, setAuth } from './api'

const linkClass = ({ isActive }: { isActive: boolean }) =>
  `rounded px-3 py-2 text-sm ${isActive ? 'bg-surface-2 font-semibold text-white' : 'text-accent hover:bg-surface-2'}`

export default function Layout({ requireAuth = false }: { requireAuth?: boolean }) {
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
    <div className="flex min-h-screen">
      <aside className="flex w-52 shrink-0 flex-col gap-1 border-r border-line bg-surface p-3 print:hidden">
        <strong className="px-3 py-2 text-white">OKI Investments</strong>
        <nav aria-label="Main" className="flex flex-col gap-1">
          <NavLink to="/" end className={linkClass}>Market</NavLink>
          <NavLink to="/compare" className={linkClass}>IKE vs IKZE</NavLink>
          <NavLink to="/oki" className={linkClass}>OKI</NavLink>
          {auth && <NavLink to="/dashboard" className={linkClass}>Dashboard</NavLink>}
          {auth && <NavLink to="/accounts" className={linkClass}>Accounts</NavLink>}
          {auth && <NavLink to="/retirement" className={linkClass}>Retirement</NavLink>}
          {auth && <NavLink to="/gem" className={linkClass}>GEM strategy</NavLink>}
          {auth && <NavLink to="/watchlist" className={linkClass}>Watchlist</NavLink>}
          {auth && <NavLink to="/settings" className={linkClass}>Settings</NavLink>}
        </nav>
        <div className="mt-auto flex flex-col gap-2 px-3 py-2 text-sm">
          {auth ? (
            <>
              <span className="truncate text-muted">{auth.displayName || auth.email}</span>
              <button onClick={logout}>Log out</button>
            </>
          ) : (
            <NavLink to="/login" className={linkClass}>Log in</NavLink>
          )}
        </div>
      </aside>
      <main className="min-w-0 flex-1"><Outlet /></main>
    </div>
  )
}
