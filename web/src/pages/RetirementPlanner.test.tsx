import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import { request } from '../api'
import RetirementPlanner from './RetirementPlanner'

vi.mock('../api', () => ({ request: vi.fn() }))

function setup() {
  render(<QueryClientProvider client={new QueryClient()}><RetirementPlanner /></QueryClientProvider>)
  return userEvent.setup()
}

it.each(['IKE', 'OKI'])('posts a deterministic %s scenario using its active year', async wrapper => {
  vi.mocked(request).mockResolvedValueOnce({
    id: 1, result: { years: [], net: 200, realNet: 150, brokerageNet: 180, firstYearRefund: 0, band: null },
  })
  const user = setup()
  await user.selectOptions(screen.getByLabelText('Account wrapper'), wrapper)
  await user.click(screen.getByRole('button', { name: 'Calculate projection' }))
  expect(await screen.findByText(`${wrapper} projection at retirement`)).toBeInTheDocument()
  const year = new Date().getFullYear()
  expect(request).toHaveBeenLastCalledWith('POST', `/api/retirement/planners/${wrapper}/project`, {
    year: wrapper === 'OKI' ? Math.max(year, 2027) : year,
    currentAge: 35, retirementAge: 65, annualContribution: 6000, expectedReturn: 0.05,
    inflation: 0.025, contributionGrowth: 0.02, annualGrossSalary: 0, selfEmployed: false,
    earlyPension: false, priorContributionYears: 0, seed: null, volatility: 0.15,
  })
  expect(screen.queryByText('Monte Carlo percentiles')).not.toBeInTheDocument()
})

it('preserves a zero seed and displays the IKZE refund and simulation band', async () => {
  vi.mocked(request).mockResolvedValueOnce({
    id: 2, result: { years: [], net: 200, realNet: 150, brokerageNet: 180, firstYearRefund: 50, band: { p10: 100, p50: 190, p90: 350 } },
  })
  const user = setup()
  await user.selectOptions(screen.getByLabelText('Account wrapper'), 'IKZE')
  await user.click(screen.getByLabelText(/self-employed/))
  await user.type(screen.getByLabelText(/Monte Carlo seed/), '0')
  await user.click(screen.getByRole('button', { name: 'Calculate projection' }))
  expect(await screen.findByText('First-year tax refund')).toBeInTheDocument()
  expect(screen.getByText('Median (50th percentile)')).toBeInTheDocument()
  expect(request).toHaveBeenLastCalledWith('POST', '/api/retirement/planners/IKZE/project', expect.objectContaining({
    year: new Date().getFullYear(), annualGrossSalary: 100000, selfEmployed: true, seed: 0,
  }))
  await user.selectOptions(screen.getByLabelText('Account wrapper'), 'IKE')
  expect(screen.queryByText('First-year tax refund')).not.toBeInTheDocument()
})
