import { request } from './api'

export const series = ['EDO', 'COI', 'ROR', 'DOR', 'TOS', 'OTS'] as const
export type BondSeries = typeof series[number]

export interface BondTerms {
  series: BondSeries
  purchaseDate: string
  quantity: number
  firstRatePercent: number
  marginPercent: number
  indexRatePercent: number
  feePerBond: number
}

export interface BondValuation {
  maturityDate: string
  asOf: string
  principal: number
  currentValue: number
  paidCoupons: number
  earlyRedemptionValue: number
  calendar: { date: string; kind: 'Coupon' | 'Maturity'; amount: number }[]
}

export interface HoldingInput extends BondTerms { accountId: number }
export interface BondHolding extends HoldingInput { id: number; valuation: BondValuation }

const root = '/api/treasury-bonds'
const holdings = `${root}/holdings`
export const treasuryApi = {
  holdings: () => request<BondHolding[]>('GET', holdings),
  create: (input: HoldingInput) => request<BondHolding>('POST', holdings, input),
  update: (id: number, input: HoldingInput) => request<BondHolding>('PUT', `${holdings}/${id}`, input),
  remove: (id: number) => request<void>('DELETE', `${holdings}/${id}`),
  calculate: (input: BondTerms & { asOf?: string }) => request<BondValuation>('POST', `${root}/calculate`, input),
}
