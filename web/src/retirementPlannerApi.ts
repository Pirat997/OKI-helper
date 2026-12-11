import { request } from './api'

export type PlannerWrapper = 'IKE' | 'IKZE' | 'OKI'

export interface ProjectionInput {
  year: number
  currentAge: number
  retirementAge: number
  annualContribution: number
  expectedReturn: number
  inflation: number
  contributionGrowth: number
  annualGrossSalary: number
  selfEmployed: boolean
  earlyPension: boolean
  priorContributionYears: number
  seed: number | null
  volatility: number
}

interface ProjectionResponse {
  id: number
  result: {
    years: {
      year: number; age: number; contribution: number; refund: number; refundBalance: number
      assetTax: number; qualifiedExit: boolean; net: number; brokerageNet: number
    }[]
    net: number
    realNet: number
    brokerageNet: number
    firstYearRefund: number
    band: { p10: number; p50: number; p90: number } | null
  }
}

export function projectRetirement(wrapper: PlannerWrapper, input: ProjectionInput) {
  return request<ProjectionResponse>('POST', `/api/retirement/planners/${wrapper}/project`, input)
}
