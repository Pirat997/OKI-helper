import { lazy, Suspense } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import Layout from './Layout'
import HomePage from './pages/HomePage'
import StockPage from './pages/StockPage'
import LoginPage from './pages/LoginPage'
import DashboardPage from './pages/DashboardPage'
import AccountsPage from './pages/AccountsPage'
import AccountDetailPage from './pages/AccountDetailPage'
import WatchlistPage from './pages/WatchlistPage'
import SettingsPage from './pages/SettingsPage'

const RetirementPage = lazy(() => import('./pages/RetirementPage'))
const ComparePage = lazy(() => import('./pages/ComparePage'))
const OkiPage = lazy(() => import('./pages/OkiPage'))
const GemPage = lazy(() => import('./pages/GemPage'))
const PublicGemPage = lazy(() => import('./pages/PublicGemPage'))

export default function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route path="/" element={<HomePage />} />
        <Route path="/market/:symbol" element={<StockPage />} />
        <Route path="/compare" element={<Suspense fallback={<p>Loading comparison…</p>}><ComparePage /></Suspense>} />
        <Route path="/oki" element={<Suspense fallback={<p>Loading OKI guide…</p>}><OkiPage /></Suspense>} />
        <Route path="/gem" element={<Suspense fallback={<p>Loading GEM strategy…</p>}><PublicGemPage /></Suspense>} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
      <Route element={<Layout requireAuth />}>
        <Route path="/dashboard" element={<DashboardPage />} />
        <Route path="/accounts" element={<AccountsPage />} />
        <Route path="/accounts/:id" element={<AccountDetailPage />} />
        <Route path="/watchlist" element={<WatchlistPage />} />
        <Route path="/instruments" element={<Navigate to="/watchlist" replace />} />
        <Route path="/settings" element={<SettingsPage />} />
        <Route path="/retirement/*" element={<Suspense fallback={<p>Loading retirement hub…</p>}><RetirementPage /></Suspense>} />
        <Route path="/gem/account" element={<Suspense fallback={<p>Loading saved GEM strategy…</p>}><GemPage /></Suspense>} />
      </Route>
    </Routes>
  )
}
