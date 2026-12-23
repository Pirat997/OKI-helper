import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { expect, it, vi } from 'vitest'
import { ApiError } from '../api'
import { getPublicTaxYear } from '../publicTaxYearApi'
import OkiPage from './OkiPage'

vi.mock('../publicTaxYearApi', () => ({ getPublicTaxYear: vi.fn() }))
const year = Math.max(new Date().getFullYear(), 2027)

function renderPage() {
  render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><OkiPage /></MemoryRouter></QueryClientProvider>)
}

it('displays the configured OKI figures as provisional without a comparison form', async () => {
  vi.mocked(getPublicTaxYear).mockResolvedValueOnce({
    year, ikeLimit: 28_260, ikzeLimit: 11_304, ikzeSelfEmployedLimit: 16_956, okiLimit: 150_000, okiTaxRate: 0.0075,
  })
  renderPage()
  expect(screen.getByRole('note')).toHaveTextContent('Provisional rules')
  expect(await screen.findByText(/150\s000/)).toBeInTheDocument()
  expect(screen.getByText('0,75%')).toBeInTheDocument()
  expect(getPublicTaxYear).toHaveBeenLastCalledWith(year)
  expect(screen.getByRole('link')).toHaveAttribute('href', '/compare')
})

it('keeps the explanation readable when figures are unavailable', async () => {
  vi.mocked(getPublicTaxYear).mockRejectedValueOnce(new ApiError(404, 'Not found'))
  renderPage()
  expect(await screen.findByRole('alert')).toHaveTextContent(`No tax configuration is available for ${year}`)
  expect(screen.getByRole('heading', { name: 'What is OKI?' })).toBeVisible()
})
