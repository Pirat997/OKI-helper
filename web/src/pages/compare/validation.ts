import type { CompareEmploymentType, RetirementCompareRequest } from '../../api'

export interface CompareFormValues {
  monthlyGrossSalary: string
  monthlyContribution: string
  employmentType: CompareEmploymentType
  currentAge: string
  retirementAge: string
  expectedReturnPercent: string
  ikeYearlyCap: string
  ikzeYearlyCap: string
}

export type CompareField = keyof CompareFormValues
export type CompareErrors = Partial<Record<CompareField, string>>

export interface LegalLimits { ike?: number | null; ikze?: number | null }

export const defaultFormValues: CompareFormValues = {
  monthlyGrossSalary: '10000',
  monthlyContribution: '1500',
  employmentType: 'Employment',
  currentAge: '35',
  retirementAge: '65',
  expectedReturnPercent: '6',
  ikeYearlyCap: '',
  ikzeYearlyCap: '',
}

const parse = (s: string) => (s.trim() === '' ? Number.NaN : Number(s.replace(',', '.')))
const plnText = (n: number) => `${new Intl.NumberFormat('pl-PL', { maximumFractionDigits: 0 }).format(n)} PLN`

function validateCap(raw: string, limit: number | null | undefined, name: string): string | undefined {
  if (raw.trim() === '') return undefined
  const n = parse(raw)
  if (!Number.isFinite(n)) return `${name} cap must be a number.`
  if (n < 0) return `${name} cap cannot be negative.`
  if (limit != null && n > limit) return `${name} cap cannot exceed the legal limit of ${plnText(limit)}.`
  return undefined
}

// Mirrors the server bounds of POST /api/public/retirement-compare; the server stays authoritative.
export function validateCompareForm(v: CompareFormValues, limits: LegalLimits = {}) {
  const errors: CompareErrors = {}

  const salary = parse(v.monthlyGrossSalary)
  if (!Number.isFinite(salary)) errors.monthlyGrossSalary = 'Enter your monthly gross salary.'
  else if (salary < 0) errors.monthlyGrossSalary = 'Salary cannot be negative.'

  const contribution = parse(v.monthlyContribution)
  if (!Number.isFinite(contribution)) errors.monthlyContribution = 'Enter the monthly amount you want to invest.'
  else if (contribution <= 0) errors.monthlyContribution = 'The monthly contribution must be above 0.'

  const age = parse(v.currentAge)
  if (!Number.isInteger(age)) errors.currentAge = 'Enter your age as a whole number.'
  else if (age < 18 || age > 100) errors.currentAge = 'Current age must be between 18 and 100.'

  const retirement = parse(v.retirementAge)
  if (!Number.isInteger(retirement)) errors.retirementAge = 'Enter the retirement age as a whole number.'
  else if (retirement > 100) errors.retirementAge = 'Retirement age cannot be above 100.'
  else if (Number.isFinite(age) && retirement <= age) errors.retirementAge = 'Retirement age must be above your current age.'

  const ret = parse(v.expectedReturnPercent)
  if (!Number.isFinite(ret)) errors.expectedReturnPercent = 'Enter the expected annual return.'
  else if (ret < -10 || ret > 20) errors.expectedReturnPercent = 'Expected return must be between -10% and 20%.'

  const ikeError = validateCap(v.ikeYearlyCap, limits.ike, 'IKE')
  if (ikeError) errors.ikeYearlyCap = ikeError
  const ikzeError = validateCap(v.ikzeYearlyCap, limits.ikze, 'IKZE')
  if (ikzeError) errors.ikzeYearlyCap = ikzeError

  if (Object.keys(errors).length > 0) return { errors, request: null }

  const request: RetirementCompareRequest = {
    currentAge: age,
    retirementAge: retirement,
    monthlyGrossSalary: salary,
    monthlyContribution: contribution,
    expectedReturn: ret / 100,
    employmentType: v.employmentType,
    ikeYearlyCap: v.ikeYearlyCap.trim() === '' ? null : parse(v.ikeYearlyCap),
    ikzeYearlyCap: v.ikzeYearlyCap.trim() === '' ? null : parse(v.ikzeYearlyCap),
  }
  return { errors, request }
}
