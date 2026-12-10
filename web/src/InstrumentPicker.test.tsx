import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { describe, expect, it, vi } from 'vitest'
import InstrumentPicker from './InstrumentPicker'
import { api } from './api'

const results = [
  { instrumentId: 1, symbol: 'PKN', name: 'Orlen', market: 'GPW', type: 'Stock', currency: 'PLN', providerSymbol: 'PKN.WA', inWatchlist: true },
  { instrumentId: null, symbol: 'VWCE', name: 'Vanguard FTSE All-World', market: 'Other', type: 'ETF', currency: 'EUR', providerSymbol: 'VWCE.DE', exchange: 'XETRA', inWatchlist: false },
] as Awaited<ReturnType<typeof api.searchInstruments>>

function setup(onChange = vi.fn()) {
  vi.spyOn(api, 'searchInstruments').mockResolvedValue(results)
  render(
    <QueryClientProvider client={new QueryClient()}>
      <InstrumentPicker value="" label="" onChange={onChange} />
    </QueryClientProvider>,
  )
  return onChange
}

describe('InstrumentPicker', () => {
  it('picks a catalog instrument', async () => {
    const onChange = setup()
    await userEvent.click(screen.getByRole('combobox'))
    await userEvent.click(await screen.findByText('Orlen'))
    expect(onChange).toHaveBeenCalledWith('1', 'PKN — Orlen')
  })

  it('imports an external hit before selecting it', async () => {
    vi.spyOn(api, 'importInstrument').mockResolvedValue({ id: 7, symbol: 'VWCE' } as Awaited<ReturnType<typeof api.importInstrument>>)
    const onChange = setup()
    await userEvent.click(screen.getByRole('combobox'))
    await userEvent.click(await screen.findByText('Vanguard FTSE All-World'))
    await waitFor(() => expect(onChange).toHaveBeenCalledWith('7', 'VWCE — Vanguard FTSE All-World'))
    expect(api.importInstrument).toHaveBeenCalledWith(expect.objectContaining({ providerSymbol: 'VWCE.DE', watch: true }))
  })

  it('filters by type', async () => {
    setup()
    await userEvent.click(screen.getByRole('combobox'))
    await screen.findByText('Orlen')
    await userEvent.selectOptions(screen.getByLabelText('Type filter'), 'ETF')
    expect(screen.queryByText('Orlen')).not.toBeInTheDocument()
    expect(screen.getByText('Vanguard FTSE All-World')).toBeInTheDocument()
  })
})
