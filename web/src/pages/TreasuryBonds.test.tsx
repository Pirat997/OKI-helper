import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, expect, it, vi } from 'vitest'
import { api } from '../api'
import { treasuryApi, type BondHolding, type BondValuation } from '../treasuryApi'
import TreasuryBonds from './TreasuryBonds'

const valuation: BondValuation = {
  maturityDate: '2027-01-15', asOf: '2024-01-15', principal: 200, currentValue: 200,
  paidCoupons: 10, earlyRedemptionValue: 200,
  calendar: [{ date: '2024-01-15', kind: 'Coupon', amount: 10 }, { date: '2027-01-15', kind: 'Maturity', amount: 210 }],
}

function renderPage() {
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
    <TreasuryBonds />
  </QueryClientProvider>)
}

afterEach(() => vi.restoreAllMocks())

it('projects coupon and maturity cash flows without an account or a saved holding', async () => {
  vi.spyOn(api, 'accounts').mockResolvedValue([])
  vi.spyOn(treasuryApi, 'holdings').mockResolvedValue([])
  const calculate = vi.spyOn(treasuryApi, 'calculate').mockResolvedValue(valuation)
  const create = vi.spyOn(treasuryApi, 'create')
  const user = userEvent.setup()
  renderPage()
  expect(await screen.findByText(/Create an IKE or IKZE/)).toBeInTheDocument()
  await user.selectOptions(screen.getByLabelText('Series'), 'COI')
  fireEvent.change(screen.getByLabelText('Purchase date'), { target: { value: '2023-01-15' } })
  fireEvent.change(screen.getByLabelText('Quantity'), { target: { value: '2' } })
  await user.type(screen.getByLabelText('First-period annual rate (%)'), '5')
  await user.type(screen.getByLabelText('Assumed inflation (%)'), '3')
  fireEvent.change(screen.getByLabelText(/Valuation date/), { target: { value: valuation.asOf } })
  await user.click(screen.getByRole('button', { name: 'Calculate' }))
  await user.click(await screen.findByText('Projected coupon and maturity calendar'))
  expect(screen.getByRole('row', { name: /2027-01-15 Maturity PLN\s*210.00/ })).toBeVisible()
  expect(screen.getByRole('row', { name: /2024-01-15 Coupon PLN\s*10.00/ })).toBeVisible()
  expect(calculate.mock.calls[0][0]).toEqual({
    series: 'COI', quantity: 2, purchaseDate: '2023-01-15', asOf: valuation.asOf,
    firstRatePercent: 5, marginPercent: 0, indexRatePercent: 3, feePerBond: 0,
  })
  expect(create).not.toHaveBeenCalled()
})

it('creates, edits and deletes a holding using eligible accounts only', async () => {
  vi.spyOn(api, 'accounts').mockResolvedValue([
    { id: 8, type: 'IKZE', name: 'Retirement', currency: 'PLN' },
    { id: 9, type: 'Cash', name: 'Cash wallet', currency: 'PLN' },
  ])
  let holdings: BondHolding[] = []
  vi.spyOn(treasuryApi, 'holdings').mockImplementation(async () => holdings)
  const create = vi.spyOn(treasuryApi, 'create').mockImplementation(async input => {
    holdings = [{ ...input, id: 7, valuation }]
    return holdings[0]
  })
  const update = vi.spyOn(treasuryApi, 'update').mockImplementation(async (id, input) => {
    holdings = [{ ...input, id, valuation }]
    return holdings[0]
  })
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  const remove = vi.spyOn(treasuryApi, 'remove').mockImplementation(async () => { holdings = [] })
  const user = userEvent.setup()
  renderPage()
  await user.click(await screen.findByRole('button', { name: 'Add holding' }))
  const form = within(screen.getByRole('form', { name: 'Holding details' }))
  expect(form.queryByRole('option', { name: /Cash wallet/ })).not.toBeInTheDocument()
  await user.selectOptions(form.getByLabelText('Account'), '8')
  await user.selectOptions(form.getByLabelText('Series'), 'OTS')
  await user.type(form.getByLabelText('Fixed annual rate (%)'), '4')
  await user.click(form.getByRole('button', { name: 'Save holding' }))
  await user.click(await screen.findByRole('button', { name: 'Edit' }))
  expect(create.mock.calls[0][0]).toMatchObject({ accountId: 8, series: 'OTS', firstRatePercent: 4, feePerBond: 0 })
  const edit = within(screen.getByRole('form', { name: 'Holding details' }))
  fireEvent.change(edit.getByLabelText('Quantity'), { target: { value: '2' } })
  await user.click(edit.getByRole('button', { name: 'Save holding' }))
  expect(await screen.findByText(/2 bonds · Purchased/)).toBeVisible()
  expect(update.mock.calls[0].slice(0, 2)).toEqual([7, { ...create.mock.calls[0][0], quantity: 2 }])
  await user.click(screen.getByRole('button', { name: 'Delete' }))
  expect(await screen.findByText('No bond holdings yet.')).toBeVisible()
  expect(remove.mock.calls[0][0]).toBe(7)
})
