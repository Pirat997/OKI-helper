import { render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import Layout from './Layout'

function renderLayout(path: string, requireAuth = false) {
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route element={<Layout requireAuth={requireAuth} />}>
            <Route path="/" element={<p>home</p>} />
          </Route>
          <Route path="/login" element={<p>login page</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('Layout', () => {
  it('shows only public navigation to anonymous users', () => {
    renderLayout('/')
    expect(screen.getByRole('link', { name: 'Market' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'IKE vs IKZE' })).toHaveAttribute('href', '/compare')
    expect(screen.getByRole('link', { name: 'OKI' })).toHaveAttribute('href', '/oki')
    expect(screen.getByRole('link', { name: 'GEM strategy' })).toHaveAttribute('href', '/gem')
    expect(screen.queryByRole('link', { name: 'Accounts' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Retirement' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Log in' })).toBeInTheDocument()
  })

  it('shows the sidebar links for a logged-in user', () => {
    localStorage.setItem('oki.auth', JSON.stringify({ token: 't', email: 'a@b.pl', displayName: 'Ann' }))
    renderLayout('/')
    expect(screen.getByRole('link', { name: 'Accounts' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Retirement' })).toHaveAttribute('href', '/retirement')
    expect(screen.getByRole('link', { name: 'Watchlist' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Settings' })).toBeInTheDocument()
    expect(screen.getByText('Ann')).toBeInTheDocument()
  })

  it('redirects anonymous users from protected routes to login', () => {
    renderLayout('/', true)
    expect(screen.getByText('login page')).toBeInTheDocument()
  })
})
