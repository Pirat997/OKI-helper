import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { api, getAuth, setAuth } from '../api'
import ComparePage from './ComparePage'

const expiredAuth = { token: 'expired-token', email: 'previous@example.com' }
const newAuth = { token: 'new-token', email: 'signed-in@example.com' }
const unauthorized = () => new Response(null, { status: 401 })

afterEach(() => {
  vi.unstubAllGlobals()
  cleanup()
  localStorage.clear()
})

describe('/compare profile prefill 401', () => {
  it.each([
    { scenario: 'the original session is still stored', logInAgain: false },
    { scenario: 'a new session was established while prefill was pending', logInAgain: true },
  ])('does not redirect or clear auth when $scenario', async ({ logInAgain }) => {
    setAuth(expiredAuth)
    let respondToProfile!: (response: Response) => void
    const profileResponse = new Promise<Response>(resolve => { respondToProfile = resolve })
    const fetchMock = vi.fn((url: string) => {
      if (url === '/api/profile') return profileResponse
      if (url === '/api/auth/login') return Promise.resolve(Response.json(newAuth))
      throw new Error(`Unexpected request: ${url}`)
    })
    vi.stubGlobal('fetch', fetchMock)
    const client = new QueryClient()
    render(
      <QueryClientProvider client={client}>
        <MemoryRouter initialEntries={['/compare']}><ComparePage /></MemoryRouter>
      </QueryClientProvider>,
    )
    expect(fetchMock).toHaveBeenCalledExactlyOnceWith('/api/profile', expect.objectContaining({
      method: 'GET', headers: { Authorization: `Bearer ${expiredAuth.token}` },
    }))

    if (logInAgain) setAuth(await api.login(newAuth.email, 'test-password'))
    // Observe hard redirects directly; jsdom does not follow them.
    const location = { href: '/compare' }
    vi.stubGlobal('location', location)
    await act(() => respondToProfile(unauthorized()))

    expect(location.href).toBe('/compare')
    expect(getAuth()).toEqual(logInAgain ? newAuth : expiredAuth)
    expect(screen.getByLabelText('Monthly gross salary (PLN)')).toHaveValue('')
    expect(screen.getByRole('button', { name: 'Compare accounts' })).toBeEnabled()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('still redirects and clears auth for the regular protected profile request', async () => {
    setAuth(expiredAuth)
    const location = { href: '/settings' }
    vi.stubGlobal('location', location)
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(unauthorized()))

    await expect(api.profile()).rejects.toMatchObject({ status: 401 })

    expect(location.href).toBe('/login')
    expect(getAuth()).toBeNull()
  })
})
