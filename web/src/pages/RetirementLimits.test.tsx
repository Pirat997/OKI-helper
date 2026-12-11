import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, expect, it, vi } from 'vitest'
import { setAuth } from '../api'
import { contributionKey, contributionsQuery, taxYearsQuery, type ContributionYear, type TaxYearConfig } from '../retirementLimitsApi'
import RetirementLimits from './RetirementLimits'

const config: TaxYearConfig = {
  year: 2026, ikeLimit: 1000, ikzeLimit: 800, ikzeSelfEmployedLimit: 1200, okiLimit: 0,
  pitAllowance: 30000, pitThreshold: 120000, pitLowerRate: 0.12, pitUpperRate: 0.32,
  belkaRate: 0.19, ikzeExitRate: 0.1, okiTaxRate: 0.0085,
}

function setup(rows: ContributionYear[], admin = false) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })
  setAuth({ token: 'test', email: 'test@example.com', roles: [admin ? 'Admin' : 'User'] })
  client.setQueryData(taxYearsQuery.queryKey, [config])
  client.setQueryData(contributionsQuery(false).queryKey, rows)
  return client
}

function show(client: QueryClient) {
  render(<QueryClientProvider client={client}><RetirementLimits /></QueryClientProvider>)
}

afterEach(() => vi.unstubAllGlobals())

it('groups every year by account and distinguishes unknown, zero and exceeded limits', () => {
  const oki = { accountId: 1, accountName: 'Growth', accountType: 'OKI' } as const
  const client = setup([
    { ...oki, year: 2025, contributed: 10, limit: null },
    { ...oki, year: 2026, contributed: 0, limit: 0 },
    { ...oki, year: 2027, contributed: 121, limit: 100 },
    { accountId: 2, accountName: 'Nest egg', accountType: 'IKE', year: 2026, contributed: 50, limit: 200 },
  ])
  show(client)
  const table = within(screen.getByRole('table', { name: 'Growth (OKI)' }))
  const unknown = table.getByRole('row', { name: /2025/ })
  expect(unknown).toHaveTextContent(/PLN 10.00.*Limit unavailable/)
  const zero = table.getByRole('row', { name: /2026/ })
  expect(within(zero).getAllByRole('cell')[1]).toHaveTextContent('PLN 0.00')
  expect(zero).toHaveTextContent('OKI starts in 2027')
  expect(table.getByRole('row', { name: /2027 \(provisional\)/ })).toHaveTextContent('not an annual deposit limit')
  expect(table.queryByRole('progressbar')).not.toBeInTheDocument()
  const ike = within(screen.getByRole('table', { name: 'Nest egg (IKE)' }))
  expect(ike.getByRole('progressbar')).toHaveValue(50)
  expect(ike.getByRole('progressbar')).toHaveAttribute('max', '200')
  expect(screen.queryByRole('button', { name: /save/i })).not.toBeInTheDocument()
})

it('uses the standard IKZE limit until the user chooses the self-employed limit', async () => {
  const row: ContributionYear = { accountId: 3, accountType: 'IKZE', accountName: 'Pension', year: 2026, contributed: 200, limit: 800 }
  const client = setup([row])
  client.setQueryData(contributionsQuery(true).queryKey, [{ ...row, limit: 1200 }])
  show(client)
  const toggle = screen.getByRole('checkbox', { name: /self-employed IKZE/i })
  expect(toggle).not.toBeChecked()
  expect(screen.getByRole('progressbar')).toHaveAttribute('max', '800')
  await userEvent.click(toggle)
  expect(screen.getByRole('progressbar')).toHaveAttribute('max', '1200')
  await userEvent.click(toggle)
  expect(screen.getByRole('progressbar')).toHaveAttribute('max', '800')
})

it('lets admins edit and add full configurations by PUT and refreshes both query families', async () => {
  const client = setup([], true)
  const invalidate = vi.spyOn(client, 'invalidateQueries')
  const years = new Map([[config.year, config]])
  const put = vi.fn()
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit) => {
    if (init.method === 'PUT') {
      const saved = JSON.parse(String(init.body)) as TaxYearConfig
      put(url, saved)
      years.set(saved.year, saved)
      return Response.json(saved)
    }
    return Response.json(url.includes('tax-years') ? [...years.values()] : [])
  }))
  show(client)
  fireEvent.change(screen.getByLabelText('IKE limit (PLN)'), { target: { value: '1001.25' } })
  await userEvent.click(screen.getByRole('button', { name: 'Save tax year' }))
  await screen.findByText('Saved tax year 2026.')
  expect(put).toHaveBeenCalledWith(expect.stringMatching(/\/2026$/), { ...config, ikeLimit: 1001.25 })
  expect(invalidate).toHaveBeenCalledWith({ queryKey: taxYearsQuery.queryKey })
  expect(invalidate).toHaveBeenCalledWith({ queryKey: contributionKey })

  await userEvent.selectOptions(screen.getByLabelText('Configuration to edit'), 'new')
  const next = { ...config, year: 2028, okiLimit: 50000, okiTaxRate: 0.009 }
  for (const input of screen.getAllByRole<HTMLInputElement>('spinbutton')) {
    fireEvent.change(input, { target: { value: String(next[input.name as keyof TaxYearConfig]) } })
  }
  await userEvent.click(screen.getByRole('button', { name: 'Save tax year' }))
  await screen.findByText('Saved tax year 2028.')
  expect(put).toHaveBeenCalledWith(expect.stringMatching(/\/2028$/), next)
  expect(screen.getByLabelText('Configuration to edit')).toHaveValue('2028')
})
