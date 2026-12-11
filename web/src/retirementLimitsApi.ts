import { queryOptions } from '@tanstack/react-query'
import { request, type AccountType } from './api'

export interface TaxYearConfig {
  year: number
  ikeLimit: number
  ikzeLimit: number
  ikzeSelfEmployedLimit: number
  okiLimit: number
  pitAllowance: number
  pitThreshold: number
  pitLowerRate: number
  pitUpperRate: number
  belkaRate: number
  ikzeExitRate: number
  okiTaxRate: number
}

export interface ContributionYear {
  accountId: number
  accountName: string
  accountType: AccountType
  year: number
  contributed: number
  limit: number | null
}

export const taxYearsQuery = queryOptions({
  queryKey: ['retirement', 'tax-years'] as const,
  queryFn: () => request<TaxYearConfig[]>('GET', '/api/retirement/tax-years'),
})

export const contributionKey = ['retirement', 'contributions'] as const

export function contributionsQuery(selfEmployed: boolean) {
  return queryOptions({
    queryKey: [...contributionKey, selfEmployed] as const,
    queryFn: () => request<ContributionYear[]>('GET', `/api/retirement/contributions?selfEmployed=${selfEmployed}`),
  })
}

export function saveTaxYear(config: TaxYearConfig) {
  return request<TaxYearConfig>('PUT', `/api/admin/tax-years/${config.year}`, config)
}
