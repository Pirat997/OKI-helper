import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { cloneElement, type ReactElement } from 'react'
import { afterEach, expect, it, vi } from 'vitest'
import type { ComparisonOption, ComparisonRecommendation, ComparisonResult } from '../../api'
import CompareCharts, { OutcomeChart } from './CompareCharts'
import { OPTION_IDS, pln } from './format'

vi.mock('recharts', async importOriginal => ({
  ...await importOriginal<typeof import('recharts')>(),
  ResponsiveContainer: ({ children }: { children: ReactElement<{ width?: number; height?: number }> }) =>
    cloneElement(children, { width: 290, height: 230 }),
}))

afterEach(cleanup)

const yearlySplit = { ike: 100, ikze: 100, brokerage: 0 }
const recommendation: ComparisonRecommendation = {
  id: 'Both', refundMode: 'Brokerage', yearlySplit, net: 1750, vsBrokerage: 850, headline: '', factors: [],
}
const modes = ['Brokerage', 'Spent'] as const
const options: ComparisonOption[] = modes.flatMap(refundMode => OPTION_IDS.map((id, i) => ({
  id, refundMode, yearlySplit: id === 'IKE' ? { ike: 100, ikze: 0, brokerage: 100 }
    : id === 'IKZE' ? { ike: 0, ikze: 100, brokerage: 100 } : yearlySplit,
  label: id, fillOrder: null, contributions: 1000, totalRefunds: 0,
  net: (refundMode === 'Brokerage' ? [-125.75, 1200, 1750] : [1600, 1000, 1250])[i],
  vsBrokerage: 0, vsBrokeragePercent: null, effectiveReturn: null, years: [],
})))
const result: ComparisonResult = {
  engineVersion: 'test',
  assumptions: {
    taxYear: 2026, employmentType: 'Employment', youngRelief: false, yearlyBudget: 200, ikeLimit: 100, ikzeLimit: 100,
    firstYearTaxableIncome: 0, pitAllowance: 0, pitThreshold: 0, pitLowerRate: 0, pitUpperRate: 0,
    pitLinearRate: 0, belkaRate: 0, ikzeExitRate: 0, notes: [], verifyNotes: [],
  },
  brokerageNet: 900, brokerageEffectiveReturn: null, options, recommendation,
  recommendations: [recommendation, { ...recommendation, id: 'IKE', refundMode: 'Spent', net: 1600 }],
  earlyExit: [10, 5].flatMap(years => options.map(({ id, refundMode, net }) => ({
    id, refundMode, years, age: 38 + years, net: net / 2, brokerageNet: 450, fillOrder: null,
    ikeQualified: false, ikzeQualified: false, ikeExitTax: 0, ikzeExitTax: 0,
  }))),
  returnSensitivity: [],
  salarySensitivity: { incomeKind: 'MonthlyGrossSalary', inputIncome: 0, minIncome: 0, maxIncome: 0, modes: [], thresholds: [] },
}

it('marks the selected refund mode’s projected leader and keeps signed, exact values', () => {
  const { rerender } = render(<OutcomeChart result={result} refundMode="Brokerage" />)
  expect(screen.getByText('IKE + IKZE ★')).toBeInTheDocument()
  const values = () => within(screen.getByRole('list', { name: 'Net retirement values in PLN' }))
  expect(values().getByText(`IKE: ${pln(-125.75)}`)).toBeInTheDocument()
  expect(values().getByText(`Brokerage: ${pln(900)}`)).toBeInTheDocument()
  fireEvent.focus(screen.getByRole('application'))
  expect(screen.getByText(pln(-125.75))).toBeInTheDocument()

  rerender(<OutcomeChart result={result} refundMode="Spent" />)
  expect(screen.getByText('IKE ★')).toBeInTheDocument()
  expect(screen.queryByText('IKE + IKZE ★')).not.toBeInTheDocument()
  expect(values().getByText(`IKE: ${pln(1600)} (projected leader)`)).toBeInTheDocument()

  rerender(<OutcomeChart result={{ ...result, brokerageNet: 1900 }} refundMode="Spent" />)
  expect(screen.getByText('Brokerage ★')).toBeInTheDocument()
  rerender(<OutcomeChart result={{ ...result, brokerageNet: 1600 }} refundMode="Spent" />)
  expect(screen.queryByText(/★/)).not.toBeInTheDocument()
})

it('uses selected-mode after-tax values and short horizons with exact tooltip amounts', () => {
  render(<CompareCharts result={result} refundMode="Spent" showIkzeThreshold={false} />)
  const chart = within(screen.getByRole('region', { name: 'How much could you withdraw early?' }))
  expect(chart.getByText('5 yr')).toBeInTheDocument()
  expect(chart.getByText('10 yr')).toBeInTheDocument()
  expect(chart.getByRole('link', { name: 'the withdrawal table' })).toHaveAttribute('href', '#early-withdrawal-title')
  fireEvent.focus(chart.getByRole('application'))
  expect(chart.getByText('After 5 years (age 43)')).toBeInTheDocument()
  expect(chart.getByText(pln(800))).toBeInTheDocument()
  expect(chart.getByText(pln(450))).toBeInTheDocument()
  expect(chart.queryByText(pln(-62.875))).not.toBeInTheDocument()
})
