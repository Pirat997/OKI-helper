import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cloneElement, type ComponentProps, type ReactElement } from 'react'
import { LineChart } from 'recharts'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { api, setAuth, type ComparisonOption, type ComparisonResult, type Profile } from '../api'
import ComparePage from './ComparePage'
import { OPTION_IDS, REFUND_MODES } from './compare/format'

vi.mock('recharts', async importOriginal => {
  const charts = await importOriginal<typeof import('recharts')>()
  return {
    ...charts,
    LineChart: vi.fn((props: ComponentProps<typeof LineChart>) => <charts.LineChart {...props} />),
    ResponsiveContainer: ({ children }: { children: ReactElement<{ width?: number; height?: number }> }) =>
      cloneElement(children, { width: 800, height: 250 }),
  }
})

const chartData = (label: string) => vi.mocked(LineChart).mock.calls
  .filter(([props]) => 'aria-label' in props && props['aria-label'] === label).at(-1)?.[0].data

const splits = {
  IKE: { ike: 18000, ikze: 0, brokerage: 0 },
  IKZE: { ike: 0, ikze: 11304, brokerage: 6696 },
  Both: { ike: 6696, ikze: 11304, brokerage: 0 },
}
const nets = { IKE: 500000, IKZE: 560000, Both: 570000 }
const headline = (account: string) => `Best account for your own deposits: ${account}`
const optionalPanel = 'Optional: split your budget between IKE and IKZE'
const options: ComparisonOption[] = REFUND_MODES.flatMap(mode => OPTION_IDS.map(id => {
  const net = nets[id] - (id === 'IKE' ? 0
    : { Brokerage: 0, IKE: 10000, IKZE: 5000, Spent: id === 'Both' ? 100000 : 80000 }[mode])
  return {
    id, refundMode: mode, yearlySplit: splits[id], label: id, fillOrder: id === 'Both' ? 'IKZE first' : null,
    contributions: 540000, totalRefunds: id === 'IKE' ? 0 : 40700, net, vsBrokerage: net - 480000,
    vsBrokeragePercent: (net - 480000) / 4800, effectiveReturn: 0.065,
    years: [40, 45, 50, 65].map((age, index) => ({
      year: 2026 + age - 36, age, contributions: 18000 * (age - 35), taxableIncome: 124000,
      refund: id === 'IKE' ? 0 : 1356,
      refundToIke: id !== 'IKE' && mode === 'IKE' && index > 0 ? 1000 : 0,
      refundToIkze: id !== 'IKE' && mode === 'IKZE' && index > 0 ? 800 : 0,
      ikzeContribution: splits[id].ikze + (id !== 'IKE' && mode === 'IKZE' && index > 0 ? 800 : 0),
      refundToBrokerage: id !== 'IKE' && index > 0 ? { Brokerage: 1356, IKE: 356, IKZE: 556, Spent: 0 }[mode] : 0,
      refundReceivable: id !== 'IKE' && mode !== 'Spent' ? 1356 : 0,
      net: net * (age - 35) / 30, brokerageNet: 16000 * (age - 35), ikeQualified: age >= 60,
      ikzeQualified: age >= 65, ikeExitTax: id === 'IKE' && age < 60 ? 400 : 0, ikzeExitTax: id !== 'IKE' ? 2000 : 0,
      brokerageExitTax: 1000,
    })),
  }
}))
const recommendations = options.filter(option => option.id === (option.refundMode === 'Spent' ? 'IKE' : 'Both')).map(option => ({
  id: option.id, refundMode: option.refundMode, yearlySplit: option.yearlySplit, net: option.net,
  vsBrokerage: option.vsBrokerage, headline: option.id, factors: ['The marginal PIT rate affects the size of the IKZE refund.'],
}))
const result: ComparisonResult = {
  engineVersion: 'ike-ikze-comparison-v1',
  assumptions: {
    taxYear: 2026, employmentType: 'Employment', youngRelief: false, yearlyBudget: 18000,
    ikeLimit: 28260, ikzeLimit: 11304, firstYearTaxableIncome: 124000,
    pitAllowance: 30000, pitThreshold: 120000, pitLowerRate: 0.12, pitUpperRate: 0.32,
    pitLinearRate: 0.19, belkaRate: 0.19, ikzeExitRate: 0.10,
    notes: ['Nominal PLN; start-of-year deposits.'], verifyNotes: ['Verify eligibility before acting.'],
  },
  brokerageNet: 480000, brokerageEffectiveReturn: 0.052,
  recommendation: recommendations[0], recommendations, options,
  earlyExit: [5, 10, 15].flatMap((years, index) => options.map(({ id, refundMode, fillOrder, years: series }) => {
    const { age, net, brokerageNet, ikeQualified, ikzeQualified, ikeExitTax, ikzeExitTax } = series[index]
    return { years, age, id, refundMode, fillOrder, net, brokerageNet, ikeQualified, ikzeQualified, ikeExitTax, ikzeExitTax }
  })),
  returnSensitivity: [0.04, 0.06, 0.07, 0.10].map(rate => ({
    rate, isRequested: rate === 0.06, brokerageNet: 480000,
    values: options.map(({ id, refundMode, net }) => ({ id, refundMode, net })),
  })),
  salarySensitivity: {
    incomeKind: 'MonthlyGrossSalary', minIncome: 0, maxIncome: 30000, inputIncome: 12500,
    thresholds: [{ kind: 'UpperBracket', income: 11878, taxableIncome: 120000, fromAge: 35, toAge: 65 }],
    modes: REFUND_MODES.map(refundMode => ({
      refundMode, points: [0, 9000, 10000, 12500, 30000].map(income => {
        const advantage = refundMode === 'Spent' ? -20000
          : (income - { Brokerage: 9000, IKE: 10000, IKZE: 11000 }[refundMode]) * (refundMode === 'IKE' ? 1 : 2)
        return { income, advantage, advantagePercent: advantage / 5000, ikeNet: 500000, ikzeNet: 500000 + advantage }
      }),
      breakEven: { income: { Brokerage: 9000, IKE: 10000, IKZE: 11000, Spent: null }[refundMode],
        reason: refundMode === 'Spent' ? 'IkeAlwaysWins' : 'Unique', tieBands: [] },
      ikzeRecommendationBands: refundMode === 'Spent' ? [] : undefined,
    })),
  },
}

// Recorded from IkeIkzeComparison with the 2026 seed: ages 60–65, PLN 500/month,
// 7% annual return, self-employed PIT scale, refund to brokerage.
const belowLimitCases = [
  { income: 0, refund: 0, ikzeNet: [6420, 13289.4, 20639.658, 28504.43406, 33227.76999978],
    alias: 'IKE', winner: 'IKE', title: headline('IKE') },
  { income: 200000, refund: 1920, ikzeNet: [6285.6, 12985.656, 20129.17992, 27747.2145144, 43995.319308132],
    alias: 'IKZE', winner: 'IKZE', title: headline('IKZE') },
  { income: 35486.08, refund: 658.3296, ikzeNet: [6307.9296, 13048.65848832, 20252.4826151424, 27951.818647162368, 36919.74730662773],
    alias: 'IKZE', winner: 'IKE', title: headline('IKE') },
] as const

function belowLimitResult({ income, refund, ikzeNet, alias, winner }: (typeof belowLimitCases)[number]): ComparisonResult {
  const brokerageNets = [6340.2, 13044.414, 20138.12298, 27648.5915886, 35604.992999802]
  const brokerageNet = brokerageNets[4]
  const scenarios = options.slice(0, 2).map((option): ComparisonOption => {
    const isIkze = option.id === 'IKZE'
    const nets = isIkze ? ikzeNet : [...brokerageNets.slice(0, 4), 36919.7444442]
    return {
      ...option, yearlySplit: { ike: isIkze ? 0 : 6000, ikze: isIkze ? 6000 : 0, brokerage: 0 },
      net: nets[4], vsBrokerage: nets[4] - brokerageNet, contributions: 30000, totalRefunds: isIkze ? refund * 5 : 0,
      years: nets.map((net, i) => ({
        ...option.years[0], year: 2026 + i, age: 61 + i, net, brokerageNet: brokerageNets[i],
        taxableIncome: income, contributions: 6000 * (i + 1), refund: isIkze ? refund : 0,
        refundToBrokerage: isIkze && i > 0 ? refund : 0, refundReceivable: isIkze ? refund : 0,
        ikeQualified: !isIkze && i === 4, ikzeQualified: isIkze && i === 4,
      })),
    }
  })
  const equivalent = scenarios.find(option => option.id === alias)!
  scenarios.push({ ...equivalent, id: 'Both', fillOrder: `${alias} first` })
  const selected = scenarios.find(option => option.id === winner)!
  const recommendation = {
    ...result.recommendation, id: winner, net: selected.net, yearlySplit: selected.yearlySplit, vsBrokerage: selected.vsBrokerage,
  }
  return {
    ...result, brokerageNet, options: scenarios, recommendation, recommendations: [recommendation],
    assumptions: { ...result.assumptions, employmentType: 'SelfEmployedScale', yearlyBudget: 6000, ikzeLimit: 16956 },
    earlyExit: scenarios.map(option => ({
      ...result.earlyExit[0], id: option.id, fillOrder: option.fillOrder, net: option.net, brokerageNet, age: 65,
    })),
    returnSensitivity: [],
    salarySensitivity: { ...result.salarySensitivity, incomeKind: 'YearlyTaxableIncome', inputIncome: income,
      thresholds: [], modes: [] },
  }
}

function renderCompare() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={client}><MemoryRouter initialEntries={['/compare']}><ComparePage /></MemoryRouter></QueryClientProvider>)
  return { user: userEvent.setup(), client }
}

const submit = () => screen.getByRole('button', { name: 'Compare accounts' })
const salary = () => screen.getByLabelText('Monthly gross salary (PLN)')
const employment = () => screen.getByLabelText('Employment type')
const taxableIncome = () => screen.getByLabelText('Yearly taxable income (PLN)')
const profile = (taxScale: Profile['taxScale'], grossSalary: number): Profile => ({
  baseCurrency: 'PLN', locale: 'pl-PL', taxScale, grossSalary,
})
const login = () => setAuth({ token: 'test-token', email: 'test@example.com' })

afterEach(() => {
  cleanup()
  vi.mocked(LineChart).mockClear()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('/compare', () => {
  it('is usable anonymously and blocks invalid salary and budget', async () => {
    const fetchProfile = vi.spyOn(api, 'profile')
    const compare = vi.spyOn(api, 'ikeIkzeCompare')
    const { user } = renderCompare()

    await user.clear(screen.getByLabelText('Monthly budget (PLN)'))
    await user.type(screen.getByLabelText('Monthly budget (PLN)'), '0')
    await user.click(submit())

    expect(salary()).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('Enter your monthly gross salary.')).toBeInTheDocument()
    expect(screen.getByText(/monthly budget must be above 0/i)).toBeInTheDocument()
    expect(compare).not.toHaveBeenCalled()
    expect(fetchProfile).not.toHaveBeenCalled()
    expect(screen.getByRole('heading', { name: /account guide: ike and ikze/i })).toBeVisible()
  })

  it('posts the new input and renders the recommendation, full comparison table, and charts', async () => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json(result))
    vi.stubGlobal('fetch', fetchMock)
    const { user, client } = renderCompare()
    await user.type(salary(), '12500')
    const annualReturn = screen.getByLabelText('Expected annual return (%)')
    await user.clear(annualReturn)
    await user.type(annualReturn, '6')
    await user.click(submit())

    const answer = await screen.findByRole('heading', { name: headline('IKZE') })
    expect(answer).toHaveFocus()
    const summary = within(screen.getByRole('region', { name: headline('IKZE') }))
    expect(summary.getByText('Projected after-tax value at age 65')).toBeVisible()
    expect(summary.getByText('+80 000 PLN')).toBeVisible()
    expect(summary.getAllByText('942 PLN')[0]).toBeVisible()
    expect(summary.getAllByText('558 PLN')[0]).toBeVisible()
    expect(summary.getByText(/60 000 PLN more after tax than IKE \(500 000 PLN\)/)).toBeVisible()
    expect(summary.getByText(/annual IKZE limit is 11 304 PLN.*6696 PLN per year goes to taxable brokerage/)).toBeVisible()
    const disclosure = summary.getByText(optionalPanel)
    const panel = within(disclosure.closest('details')!)
    expect(disclosure.parentElement).not.toHaveAttribute('open')
    expect(panel.getByText(/10 000 PLN more than the IKZE plan/)).not.toBeVisible()
    await user.click(disclosure)
    expect(panel.getByText(/10 000 PLN more than the IKZE plan/)).toBeVisible()
    expect(panel.getByText(/90 000 PLN more than taxable brokerage/)).toBeVisible()
    expect(panel.getByText('942 PLN')).toBeVisible()
    expect(panel.getByText('558 PLN')).toBeVisible()
    expect(panel.getByText('11 304 PLN / year')).toBeVisible()
    expect(panel.getByText('6696 PLN / year')).toBeVisible()
    expect(panel.getByText(/fills the annual limit for IKZE 11 304 PLN.*None of your own deposits spill/)).toBeVisible()
    expect(panel.getByText(/IKE gives no up-front PIT deduction.*its gains are tax-free/)).toBeVisible()
    await user.click(disclosure)
    expect(summary.getAllByText(/1356 PLN in first-year PIT savings.*taxed at 10% on the full IKZE balance/)[0]).toBeVisible()
    expect(summary.getByRole('link', { name: 'See the detailed numbers' })).toHaveAttribute('href', '#comparison-details')
    expect(screen.getAllByRole('heading', { name: /^Why / })).toEqual([summary.getByRole('heading', { name: 'Why this recommendation?' })])
    expect(screen.queryByText(/When does the model’s overall ranking/)).not.toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledExactlyOnceWith('/api/public/ike-ikze-compare', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        currentAge: 35, retirementAge: 65, employmentType: 'Employment', monthlyGrossSalary: 12500,
        yearlyTaxableIncome: null, monthlyBudget: 1500, expectedReturn: 0.06, youngRelief: null,
      }),
    })
    expect(localStorage).toHaveLength(0)
    expect(sessionStorage).toHaveLength(0)
    expect(client.getQueryCache().getAll()).toHaveLength(0)
    const table = within(screen.getByRole('table', { name: 'Compare net retirement outcomes' }))
    expect(table.getAllByRole('cell')).toHaveLength(12)
    expect(table.getByRole('columnheader', { name: 'Refund to IKE' })).toBeVisible()
    expect(table.getByRole('columnheader', { name: 'Refund to IKZE' })).toBeVisible()
    expect(table.getByRole('columnheader', { name: 'Refund spent' })).toBeVisible()
    expect(table.getAllByText(/XIRR: 6,5%/)).toHaveLength(12)
    expect(table.getAllByText('+90 000 PLN (+18,75%)')[0]).toHaveClass('compare-delta-positive')
    expect(table.getByText(/^[−-]10 000 PLN \([−-]2,08%\)$/)).toHaveClass('compare-delta-negative')
    expect(table.getByText('No difference')).toHaveClass('compare-delta-neutral')
    const income = within(screen.getByRole('region', { name: /income sensitivity/i }))
    expect(income.getByText(/upper PIT bracket: 11/i)).toBeVisible()
    expect(income.getByText('Break-even: about 9000 PLN.')).toBeVisible()
    expect(income.getByText(/\+1,4%/)).toBeVisible()
    await user.selectOptions(income.getByLabelText('Show advantage in'), 'percent')
    expect(income.getByText(/advantage in %/)).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Growth over time' })).toBeVisible()
    const breakdown = within(screen.getByRole('table', { name: 'Taxes, refunds and final balances' }))
    expect(breakdown.getByRole('row', { name: /First-year estimated taxable income/ })).toHaveTextContent('124 000 PLN')
    expect(breakdown.getByRole('row', { name: /First-year IKZE tax saving/ })).toHaveTextContent('1356 PLN')
    expect(within(breakdown.getByRole('row', { name: /IKZE withdrawal tax/ })).getAllByText('2000 PLN')).toHaveLength(2)
    await user.click(screen.getByText('Year-by-year figures: IKE + IKZE'))
    expect(screen.getByRole('table', { name: 'Year-by-year figures for IKE + IKZE' })).toBeVisible()
    expect(within(screen.getByRole('table', { name: /withdraw sooner/i })).getAllByRole('rowheader')).toHaveLength(3)
    expect(screen.getByRole('rowheader', { name: '6% (your rate)' })).toBeVisible()
    expect(screen.getByText('Verify eligibility before acting.')).toBeVisible()

    await user.clear(salary())
    expect(answer).not.toBeInTheDocument()
  })

  it('switches the preview and details for all four refund modes without fetching or changing the comparison table', async () => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json(result))
    vi.stubGlobal('fetch', fetchMock)
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    const { user } = renderCompare()
    await user.type(salary(), '12500')
    await user.click(submit())

    const mode = await screen.findByRole('combobox', { name: 'What will you do with your IKZE tax refund?' })
    expect(mode).toHaveValue('Brokerage')
    const primary = screen.getByRole('table', { name: 'Compare net retirement outcomes' })
    const primaryRows = within(primary).getAllByRole('row').map(row => row.textContent)
    const early = within(screen.getByRole('table', { name: /withdraw sooner/i }))
    const sensitivity = within(screen.getByRole('table', { name: 'Return sensitivity' }))
    const income = within(screen.getByRole('region', { name: /income sensitivity/i }))
    const breakdown = within(screen.getByRole('table', { name: 'Taxes, refunds and final balances' }))

    for (const [value, label, account, net, previewNet, tableNet, both, advantage, breakEven] of [
      ['Brokerage', 'Refund to brokerage', 'IKZE', '560 000', '93 333,33', '95 000', 570000, 7000, 'Break-even: about 9000 PLN.'],
      ['IKE', 'Refund to IKE', 'IKZE (IKE for refunds only)', '550 000', '91 666,67', '93 333,33', 560000, 2500, 'Break-even: about 10 000 PLN.'],
      ['IKZE', 'Refund to IKZE', 'IKZE', '555 000', '92 500', '94 166,67', 565000, 3000, 'Break-even: about 11 000 PLN.'],
      ['Spent', 'Refund spent', 'IKE', '500 000', '83 333,33', '78 333,33', 470000, -20000, 'IKE wins throughout the tested range.'],
    ] as const) {
      if (value !== 'Brokerage') await user.selectOptions(mode, value)
      const hero = within(screen.getByRole('region', { name: headline(account) }))
      expect(hero.getByRole('status')).toHaveTextContent(`Recommendation · ${label}`)
      expect(hero.getByText(`${net} PLN`)).toBeVisible()
      if (value === 'Spent') {
        expect(hero.queryByText(optionalPanel)).not.toBeInTheDocument()
      } else {
        expect(hero.getByText(optionalPanel).parentElement).not.toHaveAttribute('open')
      }
      if (value === 'IKE') {
        expect(hero.getByText(/You would also need an IKE to invest eligible refunds/)).toBeVisible()
        expect(screen.getByRole('option', { name: account })).toBeVisible()
      }
      const preview = within(hero.getByRole('region', { name: 'Early withdrawal preview' }))
      expect(preview.getByText(text => text.startsWith(`${label} · ${account}.`))).toBeVisible()
      expect(preview.getAllByRole('listitem')).toHaveLength(2)
      expect(preview.getAllByRole('listitem')[0]).toHaveTextContent(
        `After 5 years (age 40): ${previewNet} PLN · Taxable brokerage: 80 000 PLN`)
      expect(preview.getAllByRole('listitem')[1]).toHaveTextContent('After 10 years (age 45)')
      expect(within(early.getByRole('row', { name: /^5 years/ })).getByText(`${tableNet} PLN`)).toBeVisible()
      const sensitivityRow = sensitivity.getByRole('row', { name: /^6%/ })
      expect(within(sensitivityRow).getByText(`${both.toLocaleString('pl-PL').replace(/\s/g, ' ')} PLN`)).toBeVisible()
      expect(income.getByText(breakEven)).toBeVisible()
      expect(income.getByText(label)).toBeVisible()
      expect(breakdown.getByRole('row', { name: /After-tax value at retirement/ })).toHaveTextContent(
        `${{ Brokerage: '560 000', IKE: '550 000', IKZE: '555 000', Spent: '480 000' }[value]} PLN`)
      if (value === 'IKE') {
        expect(breakdown.getByRole('row', { name: /Refunds invested in IKE/ })).toHaveTextContent('3000 PLN')
      }
      if (value === 'IKZE') {
        expect(breakdown.getByRole('row', { name: /Your planned IKZE deposits per year/ })).toHaveTextContent('11 304 PLN')
        const bothValue = (name: RegExp) => within(breakdown.getByRole('row', { name })).getAllByRole('cell')[2]
        expect(bothValue(/^Refunds invested in IKZE/)).toHaveTextContent('2400 PLN')
        expect(bothValue(/^Total IKZE deposits/)).toHaveTextContent('47 616 PLN')
        expect(bothValue(/^Refunds invested in brokerage/)).toHaveTextContent('1668 PLN')
        expect(bothValue(/^Final refund still due/)).toHaveTextContent('1356 PLN')
      }
      if (value === 'Spent') {
        expect(breakdown.getByRole('row', { name: /Total IKZE tax saving/ })).toHaveTextContent('40 700 PLN')
        expect(breakdown.getByRole('row', { name: /Final refund still due/ })).not.toHaveTextContent('1356 PLN')
        expect(income.getByText(/No IKZE recommendation threshold in this tested range/)).toBeVisible()
        await user.click(income.getByText('Tested income range and bands'))
        expect(income.getByText(/Tested monthly gross salary: 0 PLN to 30 000 PLN/)).toBeVisible()
      }
      expect(chartData('Net account values by age')).toContainEqual({ age: 65, IKE: 500000, IKZE: expect.any(Number), Both: both, Brokerage: 480000 })
      expect(chartData('IKZE minus IKE across income levels')).toContainEqual({ income: 12500, advantage })
      expect(within(primary).getAllByRole('row').map(row => row.textContent)).toEqual(primaryRows)
    }

    await user.click(screen.getByRole('button', { name: 'Print / Save PDF' }))
    expect(print).toHaveBeenCalledOnce()
    expect(fetchMock).toHaveBeenCalledOnce()
  })

  it('explores exact after-tax values and signed gains by horizon across all refund modes', async () => {
    const compare = vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue(result)
    const { user } = renderCompare()
    await user.type(salary(), '12500')
    await user.click(submit())

    const explorer = within(await screen.findByRole('region', { name: 'Explore withdrawal outcomes' }))
    const strategy = explorer.getByRole('combobox', { name: 'Strategy to explore' })
    const mode = screen.getByRole('combobox', { name: 'What will you do with your IKZE tax refund?' })
    const cells = (name: RegExp) => within(explorer.getByRole('row', { name })).getAllByRole('cell')
    const expectAmounts = (name: RegExp, net: string, deposits: string, gain: string) => {
      expect(cells(name).map(cell => cell.textContent?.replace(/\s/g, ' ')))
        .toEqual([net, deposits, gain].map(amount => `${amount} PLN`))
    }

    expect(strategy).toHaveValue('Both')
    expectAmounts(/^Retirement · 30 years \(age 65\)/, '570 000', '540 000', '+30 000')
    await user.selectOptions(strategy, 'IKE')
    expectAmounts(/^5 years \(age 40\)/, '83 333,33', '90 000', '-6666,67')
    await user.selectOptions(strategy, 'Brokerage')
    expectAmounts(/^5 years \(age 40\)/, '80 000', '90 000', '-10 000')
    await user.selectOptions(strategy, 'IKZE')
    expectAmounts(/^5 years \(age 40\)/, '93 333,33', '90 000', '+3333,33')
    expect(cells(/^5 years/)[2]).toHaveClass('compare-delta-positive')
    await user.selectOptions(mode, 'IKE')
    expectAmounts(/^5 years \(age 40\)/, '91 666,67', '90 000', '+1666,67')
    await user.selectOptions(mode, 'IKZE')
    expectAmounts(/^5 years \(age 40\)/, '92 500', '90 000', '+2500')
    await user.selectOptions(mode, 'Spent')
    // Tax savings are still reported, but must not be added back to either output.
    expect(strategy).toHaveValue('IKZE')
    expectAmounts(/^5 years \(age 40\)/, '80 000', '90 000', '-10 000')
    expectAmounts(/^10 years \(age 45\)/, '160 000', '180 000', '-20 000')
    expectAmounts(/^15 years \(age 50\)/, '240 000', '270 000', '-30 000')
    expectAmounts(/^Retirement · 30 years \(age 65\)/, '480 000', '540 000', '-60 000')
    expect(cells(/^5 years/)[2]).toHaveClass('compare-delta-negative')
    expect(explorer.getByText(/Retained IKZE refunds count toward that gain/)).toHaveTextContent(
      'Spent IKZE refunds are excluded from both the withdrawal value and the gain or loss.')
    expect(compare).toHaveBeenCalledOnce()
  })

  it('marks fixed horizons unavailable when retirement is less than five years away', async () => {
    const options = result.options.map(option => ({ ...option, years: [{
      ...option.years[0], age: 38, net: 54000, contributions: 54000,
    }] }))
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue({ ...result, options, earlyExit: [] })
    const { user } = renderCompare()
    fireEvent.change(screen.getByLabelText('Retirement age'), { target: { value: '38' } })
    await user.type(salary(), '12500')
    await user.click(submit())

    const explorer = within(await screen.findByRole('region', { name: 'Explore withdrawal outcomes' }))
    const retirement = within(explorer.getByRole('row', { name: /^Retirement · 3 years \(age 38\)/ }))
    expect(retirement.getAllByRole('cell').map(cell => cell.textContent?.replace(/\s/g, ' ')))
      .toEqual(['54 000 PLN', '54 000 PLN', '0 PLN'])
    expect(retirement.getByText('0 PLN')).toHaveClass('compare-delta-neutral')
    for (const years of [5, 10, 15]) {
      expect(explorer.getByRole('row', { name: new RegExp(`^${years} years`) })).toHaveTextContent(
        'Unavailable — beyond your selected retirement age')
    }
  })

  it('previews the next matching horizon without switching to another allocation', async () => {
    const earlyExit = result.earlyExit.filter(row => row.refundMode === 'Brokerage' && row.years <= 10)
      .filter(row => !(row.id === 'IKZE' && row.years === 5))
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue({ ...result, earlyExit })
    const { user } = renderCompare()
    await user.type(salary(), '12500')
    await user.click(submit())

    const preview = within(await screen.findByRole('region', { name: 'Early withdrawal preview' }))
    expect(preview.getByRole('listitem')).toHaveTextContent('After 10 years (age 45): 186 666,67 PLN · Taxable brokerage: 160 000 PLN')
    expect(preview.getByRole('link')).toHaveAttribute('href', '#early-withdrawal-title')
  })

  it.each([
    [600000, /comes out ahead of this IKZE plan by 40 000 PLN/, '-40 000 PLN', false],
    [570000, /comes out ahead of this IKZE plan by 10 000 PLN/, '-10 000 PLN', false],
    [560000, /effectively ties this IKZE plan/, '0 PLN', true],
  ] as const)('keeps the single choice when brokerage is %s', async (brokerageNet, explanation, lead, optional) => {
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue({ ...result, brokerageNet,
      recommendations: recommendations.map(rec => ({ ...rec, vsBrokerage: rec.net - brokerageNet })),
    })
    const { user } = renderCompare()
    await user.type(salary(), '12500')
    await user.click(submit())
    const summary = within(await screen.findByRole('region', { name: headline('IKZE') }))
    expect(summary.getByText(lead)).toBeVisible()
    expect(summary.getByText(/60 000 PLN more after tax than IKE/)).toBeVisible()
    const preview = within(summary.getByRole('region', { name: 'Early withdrawal preview' }))
    expect(preview.getByText(/Refund to brokerage · IKZE/)).toBeVisible()
    expect(preview.getAllByRole('listitem')[0]).toHaveTextContent('Taxable brokerage: 80 000 PLN')
    expect(screen.getByText('IKZE recommendation bands are unavailable for this result.')).toBeVisible()
    expect(summary.getByText(explanation)).toHaveTextContent(optional
      ? 'The optional split below still beats brokerage.'
      : 'No modeled account plan materially beats brokerage.')
    expect(Boolean(summary.queryByText(optionalPanel))).toBe(optional)
  })

  it.each(belowLimitCases)('deduplicates the actual below-limit allocation at $income PLN income', async example => {
    const scenario = belowLimitResult(example)
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue(scenario)
    const { user } = renderCompare()
    fireEvent.change(screen.getByLabelText('Current age'), { target: { value: '60' } })
    fireEvent.change(screen.getByLabelText('Monthly budget (PLN)'), { target: { value: '500' } })
    await user.selectOptions(employment(), 'SelfEmployedScale')
    await user.type(taxableIncome(), String(example.income))
    await user.click(submit())

    const hero = within(await screen.findByRole('region', { name: example.title }))
    expect(hero.getByText('500 PLN')).toBeVisible()
    expect(hero.getByText(/Your own deposits fit within it/)).toBeVisible()
    expect(hero.queryByText(optionalPanel)).not.toBeInTheDocument()
    expect(hero.getByText(/No modeled withdrawal horizon before age 65/)).toBeVisible()
    if (example.income === 35486.08) {
      expect(hero.getByText(/^IKE and IKZE are effectively tied at this age/)).toBeVisible()
      expect(hero.getByText(/^IKE gives no up-front PIT deduction/)).toBeVisible()
    } else if (example.winner === 'IKE') {
      expect(hero.getByText(/more after tax than IKZE/)).toBeVisible()
      expect(hero.getByText(/no up-front PIT deduction.*its gains are tax-free at this qualifying withdrawal/)).toBeVisible()
    } else {
      expect(hero.getByText(/more after tax than IKE/)).toBeVisible()
      expect(hero.getByText(/1920 PLN in first-year PIT savings.*taxed at 10% on the full IKZE balance/)).toBeVisible()
    }
    const explorer = within(screen.getByRole('region', { name: 'Explore withdrawal outcomes' }))
    expect(explorer.getByRole('combobox')).toHaveValue(example.winner)
    expect(explorer.queryByRole('option', { name: 'IKE + IKZE' })).not.toBeInTheDocument()
    expect(explorer.getAllByRole('rowheader')).toHaveLength(3)
    const retirement = within(explorer.getByRole('row', { name: /^Retirement · 5 years \(age 65\)/ }))
    expect(retirement.getByText('30 000 PLN')).toBeVisible()
    if (example.winner === 'IKZE') {
      expect(retirement.getByText('43 995,32 PLN')).toBeVisible()
      expect(retirement.getByText('+13 995,32 PLN')).toBeVisible()
    }
    expect(explorer.getAllByText('Unavailable — beyond your selected retirement age')).toHaveLength(2)
    const outcomes = screen.getByRole('list', { name: 'Net retirement values in PLN' })
    expect(within(outcomes).getAllByRole('listitem')).toHaveLength(3)
    expect(outcomes).not.toHaveTextContent('IKE + IKZE')
    expect(outcomes.textContent?.includes('(projected leader)')).toBe(example.income !== 35486.08)
    expect(chartData('Net account values by age')).toContainEqual({
      age: 65, IKE: scenario.options[0].net, IKZE: example.ikzeNet[4], Brokerage: scenario.brokerageNet,
    })
    const earlyChart = within(screen.getByRole('region', { name: 'How much could you withdraw early?' }))
    expect(earlyChart.getByText('IKZE')).toBeVisible()
    expect(earlyChart.queryByText('IKE + IKZE')).not.toBeInTheDocument()
    const table = within(screen.getByRole('table', { name: 'Compare net retirement outcomes' }))
    expect(table.getByText(`Same strategy as ${example.alias}`)).toBeVisible()
  })

  it('offers an improving split even when the headline account can take the whole budget', async () => {
    const options = result.options.map(option => option.id === 'IKZE' && option.refundMode === 'Brokerage'
      ? { ...option, net: 495000, vsBrokerage: 15000 }
      : option)
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue({ ...result, options })
    const { user } = renderCompare()
    await user.type(salary(), '12500')
    await user.click(submit())

    const summary = within(await screen.findByRole('region', { name: headline('IKE') }))
    expect(summary.getByText(/5000 PLN more after tax than IKZE/)).toBeVisible()
    expect(summary.getByText(/annual IKE limit is 28 260 PLN. Your own deposits fit within it/)).toBeVisible()
    expect(summary.queryByText('exceeds this limit')).not.toBeInTheDocument()
    await user.click(summary.getByText(optionalPanel))
    expect(summary.getByText(/70 000 PLN more than the IKE plan/)).toBeVisible()
    expect(summary.getByText(/not from making room for more deposits/)).toBeVisible()
    expect(screen.getByText(/not a threshold for the headline account choice or for showing the optional panel/)).toBeVisible()
  })

  it.each([[560000, false], [560000.009, false], [560000.01, true]] as const)(
    'does not promote a capped split unless %s is a material improvement', async (net, showOptional) => {
      const options = result.options.map(option => option.id === 'Both' && option.refundMode === 'Brokerage'
        ? { ...option, net, vsBrokerage: net - result.brokerageNet }
        : option)
      vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue({ ...result, options })
      const { user } = renderCompare()
      await user.type(salary(), '12500')
      await user.click(submit())

      const summary = within(await screen.findByRole('region', { name: headline('IKZE') }))
      expect(summary.getByText('exceeds this limit')).toBeVisible()
      expect(Boolean(summary.queryByText(optionalPanel))).toBe(showOptional)
    },
  )

  it.each(['refundToIke', 'refundToIkze'] as const)('keeps equally valued strategies with the same budget split but different %s', async destination => {
    const scenario = belowLimitResult(belowLimitCases[1])
    const combined = scenario.options[2]
    combined.years = combined.years.map((year, i) => i === 1
      ? { ...year, [destination]: year.refundToBrokerage } : year)
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue(scenario)
    const { user } = renderCompare()
    await user.type(salary(), '12500')
    await user.click(submit())

    const hero = within(await screen.findByRole('region', { name: headline('IKZE') }))
    expect(hero.getByText(/more after tax than IKE/)).toBeVisible()
    expect(hero.queryByText(optionalPanel)).not.toBeInTheDocument()
    const outcomes = within(screen.getByRole('list', { name: 'Net retirement values in PLN' }))
    expect(outcomes.getAllByRole('listitem')).toHaveLength(4)
    expect(outcomes.getByText(/^IKE \+ IKZE:/)).toBeInTheDocument()
    expect(screen.queryByText(/Same strategy as/)).not.toBeInTheDocument()
  })

  it('reports the selected mode’s first IKZE band, gaps, point bands and tested income cap', async () => {
    const testResult: ComparisonResult = {
      ...result,
      brokerageNet: 570000,
      salarySensitivity: {
        ...result.salarySensitivity,
        incomeKind: 'YearlyTaxableIncome', maxIncome: 360000,
        modes: result.salarySensitivity.modes.map(mode => mode.refundMode === 'Spent' ? mode : {
          ...mode,
          ikzeRecommendationBands: mode.refundMode === 'Brokerage' ? [
            { fromIncome: 250000, toIncome: 250000, fromInclusive: true, toInclusive: true },
            { fromIncome: 132500, toIncome: 170000, fromInclusive: false, toInclusive: false },
            { fromIncome: 280000, toIncome: 360000, fromInclusive: true, toInclusive: true },
          ] : [{ fromIncome: 150000, toIncome: 360000, fromInclusive: true, toInclusive: true }],
        }),
      },
    }
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue(testResult)
    const { user } = renderCompare()
    await user.selectOptions(employment(), 'SelfEmployedScale')
    await user.type(taxableIncome(), '124000')
    await user.click(submit())

    const card = within(await screen.findByRole('region', { name: /income sensitivity/i }))
    expect(card.getByText(/first band starts above/)).toHaveTextContent('The first band starts above 132 500 PLN yearly taxable income.')
    await user.click(card.getByText('Tested income range and bands'))
    expect(card.getByRole('list', { name: 'Tested IKZE recommendation bands' })).toHaveTextContent('Above 132 500 PLN to below 170 000 PLN')
    expect(card.getByText('At 250 000 PLN only')).toBeVisible()
    expect(card.getByText('From 280 000 PLN through 360 000 PLN')).toBeVisible()
    expect(card.getByText(/Tested yearly taxable income: 0 PLN to 360 000 PLN/)).toBeVisible()
    expect(card.getByText(/unlike the IKE vs IKZE break-even above/)).toBeVisible()

    await user.selectOptions(screen.getByLabelText('What will you do with your IKZE tax refund?'), 'IKE')
    expect(card.getByText(/first band starts at/)).toHaveTextContent('The first band starts at 150 000 PLN yearly taxable income.')
    expect(card.queryByText('At 250 000 PLN only')).not.toBeInTheDocument()
  })

  it('shows relief only for eligible employees and switches to taxable income without submitting gross salary', async () => {
    const compare = vi.spyOn(api, 'ikeIkzeCompare').mockRejectedValue(new Error('Tax-year config unavailable.'))
    const { user } = renderCompare()
    const age = screen.getByLabelText('Current age')
    await user.clear(age)
    await user.type(age, '25')
    const relief = screen.getByRole('checkbox', { name: /under-26 PIT relief/i })
    expect(relief).toBeChecked()
    await user.click(relief)
    await user.type(salary(), '9000')
    await user.click(submit())
    expect(await screen.findByRole('alert')).toHaveTextContent('Tax-year config unavailable.')
    expect(compare).toHaveBeenLastCalledWith(expect.objectContaining({ youngRelief: false }), expect.anything())

    await user.selectOptions(employment(), 'SelfEmployedScale')
    expect(screen.queryByLabelText('Monthly gross salary (PLN)')).not.toBeInTheDocument()
    expect(relief).not.toBeInTheDocument()
    await user.type(taxableIncome(), '90000')
    await user.click(submit())
    expect(await screen.findByRole('alert')).toHaveTextContent('Tax-year config unavailable.')
    expect(compare).toHaveBeenLastCalledWith(expect.objectContaining({
      employmentType: 'SelfEmployedScale', yearlyTaxableIncome: 90000, monthlyGrossSalary: null, youngRelief: null,
    }), expect.anything())
  })

  it('prefills monthly gross salary from an authenticated progressive profile', async () => {
    login()
    const fetchProfile = vi.spyOn(api, 'profile').mockResolvedValue(profile('Progressive', 144000))
    const { client } = renderCompare()
    expect(await screen.findByDisplayValue('12000.00')).toBe(salary())
    expect(employment()).toHaveValue('Employment')
    expect(client.getQueryCache().getAll()).toHaveLength(0)
    expect(fetchProfile).toHaveBeenCalledOnce()
  })

  it('selects linear self-employment without treating stored gross salary as taxable income', async () => {
    login()
    vi.spyOn(api, 'profile').mockResolvedValue(profile('Linear', 144000))
    const { user } = renderCompare()
    expect(await screen.findByLabelText('Yearly taxable income (PLN)')).toHaveValue('')
    expect(employment()).toHaveValue('SelfEmployedLinear')
    await user.selectOptions(employment(), 'Employment')
    expect(salary()).toHaveValue('12000.00')
  })

  it('does not replace salary or employment edits when a profile arrives late', async () => {
    login()
    let resolveProfile!: (value: Profile) => void
    vi.spyOn(api, 'profile').mockReturnValue(new Promise(resolve => { resolveProfile = resolve }))
    const { user } = renderCompare()
    await user.type(salary(), '8000')
    await user.selectOptions(employment(), 'SelfEmployedScale')
    await user.type(taxableIncome(), '75000')
    await act(() => resolveProfile(profile('Linear', 144000)))
    expect(employment()).toHaveValue('SelfEmployedScale')
    expect(taxableIncome()).toHaveValue('75000')
    await user.selectOptions(employment(), 'Employment')
    expect(salary()).toHaveValue('8000')
  })

  it('handles a shorter projection with no early-exit checkpoints or break-even', async () => {
    vi.spyOn(api, 'ikeIkzeCompare').mockResolvedValue({
      ...result, earlyExit: [], salarySensitivity: {
        ...result.salarySensitivity,
        modes: [{
          ...result.salarySensitivity.modes[0],
          breakEven: { income: null, reason: 'IkzeAlwaysWins', tieBands: [] },
        }],
      },
    })
    const { user } = renderCompare()
    await user.type(salary(), '0')
    await user.click(submit())
    expect(await screen.findByRole('heading', { name: headline('IKZE') })).toBeVisible()
    expect(screen.getByText(/no 5-, 10- or 15-year horizon/i)).toBeVisible()
    expect(screen.getByText(/IKZE wins throughout the tested range/)).toBeVisible()
  })
})
