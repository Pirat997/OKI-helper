import { request } from './api'

export interface PublicTaxYear {
  year: number
  ikeLimit: number
  ikzeLimit: number
  ikzeSelfEmployedLimit: number
  okiLimit: number | null
  okiTaxRate: number | null
}

export const getPublicTaxYear = (year: number) => request<PublicTaxYear>('GET', `/api/public/tax-years/${year}`)
