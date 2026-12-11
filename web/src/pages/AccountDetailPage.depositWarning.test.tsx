import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { api, type AccountType, type Transaction } from '../api'
import { contributionKey, contributionsQuery, type ContributionYear } from '../retirementLimitsApi'
import AccountDetailPage from './AccountDetailPage'

const warning = /This deposit would exceed the annual limit/i
const projection = /Projected contribution:/i
const deposit: Transaction = {
  id: 8, type: 'Deposit', date: '2026-03-15', currency: 'EUR', fxRate: 4.5, amount: 20, commission: 0,
}

function row(year: number, contributed: number, limit: number | null, accountType: AccountType = 'IKE'): ContributionYear {
  return { accountId: 1, accountName: 'Savings', accountType, year, contributed, limit }
}

function setup(rows: ContributionYear[], {
  type = 'IKE', transactions = [], selfEmployed = rows,
}: { type?: AccountType; transactions?: Transaction[]; selfEmployed?: ContributionYear[] } = {}) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })
  client.setQueryData(['accounts'], [{ id: 1, type, name: 'Savings', currency: 'PLN' }])
  client.setQueryData(['summary', 1], null)
  client.setQueryData(['valuation', 1], null)
  client.setQueryData(['snapshots', 1], [])
  client.setQueryData(['transactions', 1, 1, ''], { items: transactions, total: transactions.length, page: 1, pageSize: 20 })
  client.setQueryData(contributionsQuery(false).queryKey, rows)
  client.setQueryData(contributionsQuery(true).queryKey, selfEmployed)

  // Observe cache invalidation without letting active queries refetch from the network.
  const invalidate = client.invalidateQueries.bind(client)
  vi.spyOn(client, 'invalidateQueries').mockImplementation((filters, options) =>
    invalidate({ ...filters, refetchType: 'none' }, options))
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('Unexpected network request')))

  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/accounts/1']}>
        <Routes><Route path="/accounts/:id" element={<AccountDetailPage />} /></Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return client
}

function change(label: string, value: string) {
  fireEvent.change(screen.getByLabelText(label), { target: { value } })
}

function click(name: string) {
  fireEvent.click(screen.getByRole('button', { name }))
}

function form() {
  return screen.getByLabelText('Amount').closest('form')!
}

async function expectInvalidated(client: QueryClient) {
  await waitFor(() => {
    const variants = client.getQueryCache().findAll({ queryKey: contributionKey })
    expect(variants).toHaveLength(2)
    for (const variant of variants) expect(variant.state.isInvalidated).toBe(true)
  })
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('AccountDetailPage deposit warnings', () => {
  it('warns only above the cap for this account and allows the deposit to be added', async () => {
    const client = setup([{ ...row(2026, 90, 100), accountId: 2 }, row(2026, 75, 100)])
    vi.spyOn(api, 'addTransaction').mockResolvedValue({ id: 7 })
    change('Date', '2026-06-01')
    change('Amount', '25')
    expect(form()).toHaveTextContent('Projected contribution: 100,00 PLN of 100,00 PLN')
    expect(form()).not.toHaveTextContent(warning)
    change('Amount', '26')
    expect(form()).toHaveTextContent(warning)
    click('Add')
    await waitFor(() => expect(api.addTransaction).toHaveBeenCalledWith(1, expect.objectContaining({ type: 'Deposit', amount: 26 })))
    await expectInvalidated(client)
  })

  it('replaces the old PLN value in the original year, but adds the full FX deposit when moved', async () => {
    const client = setup([row(2026, 150, 200), row(2027, 100, 200)], { transactions: [deposit] })
    vi.spyOn(api, 'updateTransaction').mockResolvedValue(deposit)
    click('Edit')
    change('Amount', '30')
    // Same year: 150 - (20 × 4.5) + (30 × 4.5) = 195.
    expect(form()).toHaveTextContent('Projected contribution: 195,00 PLN of 200,00 PLN')
    expect(form()).not.toHaveTextContent(warning)
    change('Deposit FX rate (PLN per EUR)', '5')
    expect(form()).toHaveTextContent('Projected contribution: 210,00 PLN of 200,00 PLN')
    change('Deposit FX rate (PLN per EUR)', '4.5')
    change('Date', '2027-01-03')
    expect(form()).toHaveTextContent('Projected contribution: 235,00 PLN of 200,00 PLN')
    expect(form()).toHaveTextContent(warning)
    click('Save')
    await waitFor(() => expect(api.updateTransaction).toHaveBeenCalledWith(1, deposit.id, expect.objectContaining({
      type: 'Deposit', amount: 30, date: '2027-01-03', currency: 'EUR', fxRate: 4.5,
    })))
    await expectInvalidated(client)
  })

  it('does not subtract a withdrawal when converting it to a deposit', () => {
    setup([row(2026, 60, 100)], { transactions: [{ ...deposit, type: 'Withdrawal' }] })
    click('Edit')
    expect(form()).not.toHaveTextContent(projection)
    change('Type', 'Deposit')
    expect(form()).toHaveTextContent('Projected contribution: 150,00 PLN of 100,00 PLN')
    expect(form()).toHaveTextContent(warning)
    change('Type', 'TransferIn')
    expect(form()).not.toHaveTextContent(projection)
    expect(form()).not.toHaveTextContent(warning)
  })

  it('uses the face amount of PLN deposits even when a different FX rate was stored', () => {
    setup([row(2026, 90, 100)], { transactions: [{ ...deposit, currency: 'PLN' }] })
    click('Edit')
    change('Amount', '30')
    expect(form()).toHaveTextContent('Projected contribution: 100,00 PLN of 100,00 PLN')
    expect(form()).not.toHaveTextContent(warning)
  })

  it('uses the explicitly selected IKZE limit rather than silently assuming standard', () => {
    setup([row(2026, 80, 100, 'IKZE')], { type: 'IKZE', selfEmployed: [row(2026, 80, 160, 'IKZE')] })
    change('Date', '2026-10-10')
    change('Amount', '30')
    expect(screen.getByLabelText('IKZE limit')).toHaveValue('')
    expect(form()).not.toHaveTextContent(projection)
    change('IKZE limit', 'standard')
    expect(form()).toHaveTextContent('Projected contribution: 110,00 PLN of 100,00 PLN')
    expect(form()).toHaveTextContent(warning)
    change('IKZE limit', 'self-employed')
    expect(form()).toHaveTextContent('Projected contribution: 110,00 PLN of 160,00 PLN')
    expect(form()).not.toHaveTextContent(warning)
  })

  it('distinguishes an explicit zero OKI cap from an unconfigured year and flags 2027 as provisional', () => {
    setup([row(2026, 0, 0, 'OKI'), row(2027, 0, 500, 'OKI'), row(2028, 0, null, 'OKI')], { type: 'OKI' })
    change('Date', '2026-12-31')
    change('Amount', '1')
    expect(form()).toHaveTextContent('OKI starts in 2027')
    change('Date', '2027-01-01')
    change('Amount', '501')
    expect(form()).toHaveTextContent('500,00 PLN exemption applies to assets, not deposits')
    expect(form()).toHaveTextContent(/provisional/i)
    expect(form()).not.toHaveTextContent(warning)
    change('Date', '2028-01-01')
    expect(form()).toHaveTextContent(/No contribution limit configured/i)
    expect(form()).not.toHaveTextContent(projection)
    expect(form()).not.toHaveTextContent(warning)
    change('Date', '2029-01-01')
    expect(form()).toHaveTextContent(/No contribution limit configured for 2029/i)
  })

  it('does not borrow a limit from a different account for a brokerage deposit', () => {
    setup([{ ...row(2026, 99, 100), accountId: 2 }], { type: 'Brokerage' })
    change('Date', '2026-02-01')
    change('Amount', '10')
    expect(form()).not.toHaveTextContent(projection)
    expect(form()).not.toHaveTextContent(warning)
  })

  it('invalidates both contribution variants after deleting a deposit', async () => {
    const client = setup([row(2026, 90, 100)], { transactions: [deposit] })
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    vi.spyOn(api, 'deleteTransaction').mockResolvedValue(undefined)
    click('Delete')
    await waitFor(() => expect(api.deleteTransaction).toHaveBeenCalledWith(1, deposit.id))
    await expectInvalidated(client)
  })
})
