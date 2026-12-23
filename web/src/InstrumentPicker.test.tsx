import { fireEvent, render, screen, waitFor } from '@testing-library/react'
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
    const trigger = screen.getByRole('button', { name: /choose instrument/i })
    await userEvent.click(trigger)
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(screen.getByRole('searchbox')).toHaveFocus()
    await screen.findByRole('button', { name: /Orlen/ })
    await userEvent.keyboard('{ArrowDown}{Enter}')
    expect(onChange).toHaveBeenCalledWith('1', 'PKN — Orlen')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(trigger).toHaveFocus()
  })

  it('imports an external hit before selecting it', async () => {
    vi.spyOn(api, 'importInstrument').mockResolvedValue({ id: 7, symbol: 'VWCE' } as Awaited<ReturnType<typeof api.importInstrument>>)
    const onChange = setup()
    await userEvent.click(screen.getByRole('button', { name: /choose instrument/i }))
    await userEvent.click(await screen.findByRole('button', { name: /Vanguard FTSE All-World/ }))
    await waitFor(() => expect(onChange).toHaveBeenCalledWith('7', 'VWCE — Vanguard FTSE All-World'))
    expect(api.importInstrument).toHaveBeenCalledWith(expect.objectContaining({ providerSymbol: 'VWCE.DE', watch: true }))
  })

  it('filters by type', async () => {
    setup()
    await userEvent.click(screen.getByRole('button', { name: /choose instrument/i }))
    await screen.findByRole('button', { name: /Orlen/ })
    await userEvent.selectOptions(screen.getByLabelText('Type filter'), 'ETF')
    expect(screen.queryByRole('button', { name: /Orlen/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Vanguard FTSE All-World/ })).toBeInTheDocument()
  })

  it('hides old results during a new search and allows cancel without selecting', async () => {
    const onChange = setup()
    vi.mocked(api.searchInstruments).mockImplementation(async (q) => q ? results.slice(1) : results)
    const trigger = screen.getByRole('button', { name: /choose instrument/i })
    await userEvent.click(trigger)
    await screen.findByRole('button', { name: /Orlen/ })
    await userEvent.type(screen.getByRole('searchbox'), 'VWCE')
    expect(screen.queryByRole('button', { name: /Orlen/ })).not.toBeInTheDocument()
    await screen.findByRole('button', { name: /Vanguard FTSE All-World/ })
    expect(api.searchInstruments).toHaveBeenLastCalledWith('VWCE')
    fireEvent(screen.getByRole('dialog'), new Event('cancel', { cancelable: true }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(trigger).toHaveFocus()
    expect(onChange).not.toHaveBeenCalled()
  })
})
