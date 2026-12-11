import { afterEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cloneElement, type ReactElement } from 'react'
import {
  api, type CompareAssumptions, type CompareStrategy, type RetirementCompareResult,
} from '../api'
import { pln as plnRaw } from './compare/format'
import ComparePage from './ComparePage'

// toHaveTextContent collapses all whitespace (including the non-breaking spaces pl-PL uses).
const pln = (n: number) => plnRaw(n).replace(/\s/g, ' ')

// Recharts renders nothing in jsdom without a measured container.
vi.mock('recharts', async importOriginal => {
  const actual = await importOriginal<typeof import('recharts')>()
  return {
    ...actual,
    ResponsiveContainer: ({ children }: { children: ReactElement<{ width?: number; height?: number }> }) => (
      <div style={{ width: 800, height: 300 }}>{cloneElement(children, { width: 800, height: 300 })}</div>
    ),
  }
})
const IDS = ['IKE', 'IKZE', 'OKI', 'IKE+OKI', 'IKZE+OKI', 'IKE+IKZE', 'IKE+IKZE+OKI']
const FACTOR: Record<string, number> = {
  'IKZE+OKI': 1.3, IKZE: 1.2, 'IKE+IKZE': 1.15, 'IKE+IKZE+OKI': 1.12, IKE: 1.1, 'IKE+OKI': 1.05, OKI: 1,
}
const HORIZONS = [5, 10, 20]
const net = (id: string, i: number) => Math.round(FACTOR[id] * 100000 * (i + 1))

const assumptions: CompareAssumptions = {
  taxYear: 2027, employmentType: 'Employment', yearlyTotal: 18000, ikeYearlyCap: 28260, ikzeYearlyCap: 11304,
  ikeLimit: 28260, ikzeLimit: 11304, okiLimit: 100000, okiTaxRate: 0.0085, pitAllowance: 30000, pitThreshold: 120000,
  pitLowerRate: 0.12, pitUpperRate: 0.32, pitLinearRate: 0.19, belkaRate: 0.19, ikzeExitRate: 0.1,
  notes: ['Limits and rates may be carried forward; verify them.', 'This is an illustration, not financial advice.'],
}

function strategy(id: string): CompareStrategy {
  const accounts = id.split('+')
  return {
    id,
    accounts,
    yearlySplit: id === 'IKZE+OKI'
      ? [{ account: 'IKZE', yearlyAmount: 11304 }, { account: 'OKI', yearlyAmount: 6696 }]
      : [{ account: accounts[0], yearlyAmount: 18000 }],
    fillOrder: null,
    horizons: HORIZONS.map((years, i) => ({
      years, exitAge: 35 + years, contributions: 18000 * years, taxBenefit: id.includes('IKZE') ? 2000 * years : 0,
      taxSavedVsBrokerage: 0, growth: 50000 * (i + 1), taxes: 1000, finalNet: net(id, i),
      effectiveReturn: id === 'IKZE+OKI' ? 0.071 : 0.05, rank: 1,
      components: accounts.map(account => ({
        account, yearlyAmount: 18000, contributions: 18000 * years, taxBenefit: 0, taxSavedVsBrokerage: 0, growth: 0, taxes: 0,
        finalNet: net(id, i), effectiveReturn: 0.05, qualified: i === 2 || account === 'OKI', qualifiesAtAge: account === 'IKE' ? 60 : null,
        exitTax: 0, exitTaxIfQualified: 0, earlyExitPenalty: 0,
      })),
    })),
    series: HORIZONS.flatMap(y => [y]).map(y => ({ year: 2026 + y, age: 35 + y, contributions: 18000 * y, net: net(id, 0) * y })),
  }
}

const result: RetirementCompareResult = {
  engineVersion: 'retirement-comparison-v1',
  assumptions,
  horizons: HORIZONS,
  recommendedId: 'IKZE+OKI',
  bestSingleId: 'IKZE',
  strategies: IDS.map(strategy),
  rankings: HORIZONS.map((years, i) => ({
    years, exitAge: 35 + years, bestId: 'IKZE+OKI', bestSingleId: 'IKZE', brokerageFinalNet: 90000 * (i + 1),
    ranking: [...IDS].sort((a, b) => FACTOR[b] - FACTOR[a]).map((id, r) => ({ id, rank: r + 1, finalNet: net(id, i) })),
    explanation: {
      headline: `IKZE+OKI ranks first after ${years} years.`,
      yearlySplit: [],
      deltas: [
        { versus: 'second', strategyId: 'IKZE', difference: net('IKZE+OKI', i) - net('IKZE', i), differencePercent: 8.3 },
        { versus: 'brokerage', strategyId: 'Brokerage', difference: 45678, differencePercent: null },
      ],
      factors: ['A higher marginal rate makes the IKZE refund larger.'],
      earlyWithdrawalNotes: i < 2 ? [`At ${years} years an early IKZE withdrawal costs 5,000 PLN.`] : [],
      lines: [`IKZE+OKI ranks first after ${years} years.`, 'Yearly split: IKZE 11,304 PLN/year + OKI 6,696 PLN/year.'],
    },
  })),
  earlyExit: ['IKE', 'IKZE', 'OKI'].flatMap(account => HORIZONS.map((years, i) => ({
    account, years, exitAge: 35 + years, yearlyAmount: 18000, qualified: i === 2 || account === 'OKI',
    qualifiesAtAge: account === 'IKE' ? 60 : null, exitTax: 1234, exitTaxIfQualified: 100,
    earlyExitPenalty: i === 2 || account === 'OKI' ? 0 : 7777,
  }))),
  sensitivity: [0.04, 0.06, 0.1].map(rate => ({
    rate, isRequested: rate === 0.06, winnerId: 'IKZE+OKI', values: IDS.map(id => ({ id, finalNet: net(id, 2) })),
  })),
}

function renderPage() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(
    <QueryClientProvider client={qc}>
      <MemoryRouter><ComparePage /></MemoryRouter>
    </QueryClientProvider>,
  )
}

afterEach(() => vi.restoreAllMocks())

describe('ComparePage', () => {
  it('shows an empty state and the guide before any comparison', () => {
    renderPage()
    expect(screen.getByText(/No results yet/)).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: /Account guide/ })).toBeInTheDocument()
    expect(screen.getByText('Qualified withdrawal')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Export PDF' })).not.toBeInTheDocument()
  })

  it('blocks submission and shows inline errors for invalid input', async () => {
    const spy = vi.spyOn(api, 'retirementCompare')
    renderPage()
    const user = userEvent.setup()
    await user.clear(screen.getByLabelText('Current age'))
    await user.type(screen.getByLabelText('Current age'), '10')
    await user.clear(screen.getByLabelText('Monthly amount to invest (PLN)'))
    await user.type(screen.getByLabelText('Monthly amount to invest (PLN)'), '0')
    await user.click(screen.getByRole('button', { name: 'Compare accounts' }))
    expect(await screen.findByText('Current age must be between 18 and 100.')).toBeInTheDocument()
    expect(screen.getByText('The monthly contribution must be above 0.')).toBeInTheDocument()
    expect(screen.getByLabelText('Current age')).toHaveAttribute('aria-invalid', 'true')
    expect(spy).not.toHaveBeenCalled()
  })

  it('sends the request and renders the mocked results', async () => {
    const spy = vi.spyOn(api, 'retirementCompare').mockResolvedValue(result)
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    renderPage()
    const user = userEvent.setup()
    await user.click(screen.getByRole('button', { name: 'Compare accounts' }))

    expect(await screen.findByRole('heading', { name: /IKZE \+ OKI/ })).toBeInTheDocument()
    expect(spy).toHaveBeenCalledWith({
      currentAge: 35, retirementAge: 65, monthlyGrossSalary: 10000, monthlyContribution: 1500,
      expectedReturn: 0.06, employmentType: 'Employment', ikeYearlyCap: null, ikzeYearlyCap: null,
    })

    // Hero: split, extra vs #2 and vs best single.
    const hero = screen.getByRole('region', { name: /IKZE \+ OKI/ })
    expect(hero).toHaveTextContent(`IKZE ${pln(11304)} + OKI ${pln(6696)} per year`)
    expect(hero).toHaveTextContent(`+${pln(net('IKZE+OKI', 2) - net('IKZE', 2))}`)
    expect(hero).toHaveTextContent(`+${pln(45678)}`)
    expect(hero).not.toHaveTextContent('NaN%')
    expect(screen.getByLabelText('IKE yearly cap (PLN)')).toHaveValue('28260')
    expect(screen.getByLabelText('IKZE yearly cap (PLN)')).toHaveValue('11304')

    // Table: 3 singles + recommendation, best value highlighted, early exits labelled.
    const table = screen.getByRole('table', { name: 'Strategy comparison' })
    expect(within(table).getAllByRole('columnheader')).toHaveLength(5)
    const retirementRow = within(table).getByRole('row', { name: /Value at retirement/ })
    const best = retirementRow.querySelector('.compare-best')
    expect(best).toHaveTextContent(pln(net('IKZE+OKI', 2)))
    expect(within(table).getByRole('row', { name: /Value after 5 years/ })).toHaveTextContent('early – taxed')
    expect(within(table).getByRole('row', { name: /Value at retirement/ })).not.toHaveTextContent('early – taxed')
    expect(within(table).getByRole('row', { name: /Effective return/ })).toHaveTextContent('7,1%')

    await user.click(screen.getByLabelText('Show all 7 strategies'))
    expect(within(table).getAllByRole('columnheader')).toHaveLength(8)

    // Ranked list, explanation, sensitivity, early withdrawal and assumptions.
    expect(within(screen.getByRole('list', { name: 'Ranking' })).getAllByRole('listitem')).toHaveLength(7)
    expect(screen.getByText('A higher marginal rate makes the IKZE refund larger.')).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Return sensitivity' })).getAllByRole('row')).toHaveLength(4)
    expect(screen.getByRole('heading', { name: /withdraw early/ })).toBeInTheDocument()
    expect(screen.getByText('IKE — Qualifies from age 60')).toBeInTheDocument()
    expect(screen.getAllByText('Early – taxed').length).toBeGreaterThan(0)
    expect(screen.getByText(/Limits and rates may be carried forward; verify them\./)).toBeInTheDocument()
    expect(screen.getByRole('note')).toHaveTextContent(/Not financial or tax advice/)

    // Limits and rates in the guide and caps hints come from the API assumptions.
    const guide = document.getElementById('guide')!
    expect(guide).toHaveTextContent(pln(28260))
    expect(guide).toHaveTextContent(pln(11304))
    expect(guide).not.toHaveTextContent('[run a comparison')
    expect(screen.getByText(`Legal limit: ${pln(28260)}`)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Export PDF' }))
    expect(print).toHaveBeenCalledOnce()

    await user.clear(screen.getByLabelText('Monthly gross salary (PLN)'))
    expect(screen.queryByRole('heading', { name: /IKZE \+ OKI/ })).not.toBeInTheDocument()
    expect(screen.getByText(/No results yet/)).toBeInTheDocument()
  })

  it('validates caps against the legal limit returned by the API', async () => {
    vi.spyOn(api, 'retirementCompare').mockResolvedValue(result)
    renderPage()
    const user = userEvent.setup()
    await user.click(screen.getByRole('button', { name: 'Compare accounts' }))
    await screen.findByRole('heading', { name: /IKZE \+ OKI/ })
    await user.clear(screen.getByLabelText('IKE yearly cap (PLN)'))
    await user.type(screen.getByLabelText('IKE yearly cap (PLN)'), '30000')
    await user.click(screen.getByRole('button', { name: 'Compare accounts' }))
    expect(await screen.findByText(/IKE cap cannot exceed the legal limit/)).toBeInTheDocument()
  })

  it('shows the server error message when the API fails', async () => {
    vi.spyOn(api, 'retirementCompare').mockRejectedValue(new Error('Tax configuration for 2027 is missing.'))
    renderPage()
    await userEvent.setup().click(screen.getByRole('button', { name: 'Compare accounts' }))
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Tax configuration for 2027 is missing.'))
    expect(screen.queryByText(/No results yet/)).not.toBeInTheDocument()
  })
})
