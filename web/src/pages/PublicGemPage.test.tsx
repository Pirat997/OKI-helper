import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, expect, it, vi } from 'vitest'
import App from '../App'
import { setAuth, type GemBacktestResult, type GemSignal, type SearchResult } from '../api'

const instruments = [
  ['US equities', 'SXR8', 'S&P 500', 'SXR8.DE'],
  ['Ex-US equities', 'EXUS', 'World ex USA', 'EXUS.DE'],
  ['Bonds / T-bill / cash proxy', 'IBTA', 'Treasury Bonds', 'IBTA.L'],
] as const
const currentSignal: GemSignal = {
  date: '2026-11-30', signal: 'EquityUs', equityUsReturn: 0.1, equityExUsReturn: 0.08,
  bondsReturn: 0.03, engineVersion: '1',
}
const stats = { totalReturnPercent: 12, cagrPercent: 10, maxDrawdownPercent: -3, volatilityPercent: 8, sharpeRatio: 1.25 }
const backtest: GemBacktestResult = {
  strategy: stats, benchmark: stats,
  curve: [{ date: '2026-11-30', holding: 'EquityUs', strategyValue: 112, benchmarkValue: 108 }],
}

function renderApp(path: string) {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[path]}><App /></MemoryRouter>
    </QueryClientProvider>,
  )
}

afterEach(() => vi.unstubAllGlobals())

it('lets a guest search, calculate using provider tickers, and backtest without importing instruments', async () => {
  let signalRequests = 0
  let backtestRequests = 0
  const fetchMock = vi.fn(async (url: string, _init: RequestInit) => {
    if (url.startsWith('/api/public/gem/instruments?q=')) {
      const q = new URL(url, 'http://localhost').searchParams.get('q')
      const hits: SearchResult[] = instruments.filter(([, symbol]) => symbol === q).map(([, symbol, name, providerSymbol]) => ({
        instrumentId: null, symbol, name, providerSymbol, market: 'Other', type: 'ETF', currency: 'EUR', inWatchlist: false,
      }))
      return Response.json(hits)
    }
    if (url === '/api/public/gem/signal') {
      if (++signalRequests === 1) {
        return Response.json({ errors: { history: ['The listings do not have enough shared monthly closes.'] } }, { status: 400 })
      }
      return Response.json({ currentSignal, history: [{ ...currentSignal, date: '2026-10-31' }, currentSignal] })
    }
    if (url === '/api/public/gem/backtest') {
      if (++backtestRequests === 1) {
        return Response.json({ errors: { history: ['One more monthly close is required.'] } }, { status: 400 })
      }
      return Response.json(backtest)
    }
    throw new Error(`Unexpected request: ${url}`)
  })
  vi.stubGlobal('fetch', fetchMock)
  renderApp('/gem')
  const user = userEvent.setup()
  expect(screen.getByRole('link', { name: 'GEM strategy' })).toHaveAttribute('href', '/gem')
  const calculate = await screen.findByRole('button', { name: 'Calculate signal' })
  expect(screen.queryByRole('link', { name: /Saved GEM/ })).not.toBeInTheDocument()
  await user.click(calculate)
  expect(screen.getByRole('alert')).toHaveTextContent('Choose an instrument for each of the three slots.')
  expect(fetchMock).not.toHaveBeenCalled()

  for (const [slot, symbol, name, providerSymbol] of instruments) {
    await user.click(screen.getByRole('button', { name: `${slot}: Choose instrument` }))
    const dialog = screen.getByRole('dialog', { name: `${slot} search` })
    await user.type(within(dialog).getByRole('searchbox'), symbol)
    const hit = await within(dialog).findByRole('button', { name: new RegExp(providerSymbol.replace('.', '\\.')) })
    expect(hit).not.toHaveTextContent('Import')
    await user.click(hit)
    expect(screen.getByRole('button', { name: `${slot}: ${providerSymbol} — ${name}` })).toHaveFocus()
  }
  await user.click(screen.getByRole('checkbox', { name: /skip the most recent/i }))
  const lookback = screen.getByRole('spinbutton', { name: 'Lookback months' })
  await user.clear(lookback)
  await user.type(lookback, '6')

  await user.click(calculate)
  expect(await screen.findByRole('alert')).toHaveTextContent('The listings do not have enough shared monthly closes.')
  await user.click(calculate)
  expect(await screen.findByRole('heading', { name: 'Current signal — 2026-11-30' })).toBeVisible()
  expect(screen.getByText('Hold: SXR8.DE — S&P 500')).toBeVisible()
  expect(within(screen.getByRole('table')).getByText('2026-10-31')).toBeVisible()

  const config = {
    equityUsSymbol: 'SXR8.DE', equityExUsSymbol: 'EXUS.DE', bondsSymbol: 'IBTA.L',
    lookbackMonths: 6, skipMostRecentMonth: true,
  }
  const run = screen.getByRole('button', { name: 'Run backtest' })
  await user.click(run)
  expect(await screen.findByRole('alert')).toHaveTextContent('One more monthly close is required.')
  await user.type(screen.getByRole('spinbutton', { name: /Months of history/ }), '14')
  await user.click(run)
  expect(await screen.findByText('Strategy CAGR')).toBeVisible()
  expect(fetchMock.mock.calls.map(([url, init]) => [url, init.method, init.body ? JSON.parse(String(init.body)) : null])).toEqual([
    ...instruments.map(([, symbol]) => [`/api/public/gem/instruments?q=${symbol}`, 'GET', null]),
    ['/api/public/gem/signal', 'POST', config],
    ['/api/public/gem/signal', 'POST', config],
    ['/api/public/gem/backtest', 'POST', { ...config, months: null, costBps: 10 }],
    ['/api/public/gem/backtest', 'POST', { ...config, months: 14, costBps: 10 }],
  ])
  expect(fetchMock.mock.calls.every(([, init]) => !new Headers(init.headers).has('Authorization'))).toBe(true)
  await user.click(screen.getByRole('checkbox', { name: /skip the most recent/i }))
  expect(screen.queryByRole('heading', { name: /Current signal/ })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Run backtest' })).not.toBeInTheDocument()
})

it('redirects guests from the saved GEM route to login without fetching private configuration', async () => {
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  renderApp('/gem/account')
  expect(await screen.findByRole('heading', { name: 'Log in' })).toBeVisible()
  expect(fetchMock).not.toHaveBeenCalled()
})

it('links signed-in users from public GEM to the existing saved settings workflow', async () => {
  setAuth({ token: 'test-token', email: 'ann@example.com', displayName: 'Ann' })
  const fetchMock = vi.fn(async () => Response.json({ error: 'Not configured' }, { status: 404 }))
  vi.stubGlobal('fetch', fetchMock)
  renderApp('/gem')
  const link = await screen.findByRole('link', { name: 'Saved GEM settings and holdings' })
  expect(link).toHaveAttribute('href', '/gem/account')
  expect(fetchMock).not.toHaveBeenCalled()
  await userEvent.click(link)
  expect(await screen.findByText('Configuration (not set up yet)')).toBeVisible()
  expect(fetchMock).toHaveBeenCalledWith('/api/gem/config', expect.objectContaining({ method: 'GET' }))
})
