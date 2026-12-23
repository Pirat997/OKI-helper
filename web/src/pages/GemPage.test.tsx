import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { expect, it, vi } from 'vitest'
import { ApiError, api, type GemConfig, type SearchResult } from '../api'
import GemPage from './GemPage'

const saved: GemConfig = {
  equityUsInstrumentId: 1, equityUsSymbol: 'SXR8',
  equityExUsInstrumentId: 2, equityExUsSymbol: 'EXUS',
  bondsInstrumentId: 3, bondsSymbol: 'IBTA',
  lookbackMonths: 10, skipMostRecentMonth: true, rebalanceDay: 5,
}

function renderGem() {
  vi.spyOn(api, 'gemStatus').mockResolvedValue({ config: saved, currentSignal: null, rebalance: null })
  vi.spyOn(api, 'gemHistory').mockResolvedValue([])
  return render(<QueryClientProvider client={new QueryClient()}><GemPage /></QueryClientProvider>)
}

it('shows a selection in its own GEM slot and saves the instrument IDs, not the labels', async () => {
  vi.spyOn(api, 'gemConfig').mockRejectedValue(new ApiError(404, 'Not found'))
  const hits: SearchResult[] = [
    { instrumentId: 1, symbol: 'SXR8', name: 'S&P 500', market: 'Other', type: 'ETF', currency: 'EUR', providerSymbol: 'SXR8.DE', inWatchlist: false },
    { instrumentId: 2, symbol: 'EXUS', name: 'World ex USA', market: 'Other', type: 'ETF', currency: 'EUR', providerSymbol: 'EXUS.DE', inWatchlist: false },
    { instrumentId: 3, symbol: 'IBTA', name: 'Treasury Bonds', market: 'Other', type: 'ETF', currency: 'EUR', providerSymbol: 'IBTA.DE', inWatchlist: false },
  ]
  vi.spyOn(api, 'searchInstruments').mockResolvedValue(hits)
  const save = vi.spyOn(api, 'saveGemConfig').mockResolvedValue(saved)
  renderGem()
  const user = userEvent.setup()

  for (const [slot, hit] of [['US equities', hits[0]], ['Ex-US equities', hits[1]], ['Bonds / T-bill / cash proxy', hits[2]]] as const) {
    await user.click(await screen.findByRole('button', { name: `${slot}: Choose instrument` }))
    await user.click(await screen.findByRole('button', { name: new RegExp(hit.symbol) }))
    expect(screen.getByRole('button', { name: `${slot}: ${hit.symbol} — ${hit.name}` })).toBeVisible()
  }
  await user.click(screen.getByRole('button', { name: 'Save configuration' }))
  await waitFor(() => expect(save.mock.calls[0]?.[0]).toEqual({
    equityUsInstrumentId: 1, equityExUsInstrumentId: 2, bondsInstrumentId: 3,
    lookbackMonths: 12, skipMostRecentMonth: false, rebalanceDay: 1,
  }))
})

it('hydrates saved instruments and settings when the GEM page loads', async () => {
  vi.spyOn(api, 'gemConfig').mockResolvedValue(saved)
  renderGem()
  await userEvent.click(await screen.findByText('Configuration (saved)'))
  expect(screen.getByRole('button', { name: 'US equities: SXR8' })).toBeVisible()
  expect(screen.getByRole('button', { name: 'Ex-US equities: EXUS' })).toBeVisible()
  expect(screen.getByRole('button', { name: 'Bonds / T-bill / cash proxy: IBTA' })).toBeVisible()
  expect(screen.getByLabelText('Lookback months')).toHaveValue(10)
  expect(screen.getByLabelText(/skip the most recent month/)).toBeChecked()
  expect(screen.getByLabelText('Rebalance day of month')).toHaveValue(5)
})
