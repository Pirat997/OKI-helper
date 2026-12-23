import type { CompareEmploymentType, ComparisonInput } from '../../api'

export interface CompareFormValues {
  monthlyGrossSalary: string
  yearlyTaxableIncome: string
  monthlyBudget: string
  employmentType: CompareEmploymentType
  currentAge: string
  retirementAge: string
  expectedReturnPercent: string
  youngRelief: boolean | null
}

export type CompareField = keyof CompareFormValues
export type CompareErrors = Partial<Record<CompareField, string>>

export const defaultFormValues: CompareFormValues = {
  monthlyGrossSalary: '',
  yearlyTaxableIncome: '',
  monthlyBudget: '1500',
  employmentType: 'Employment',
  currentAge: '35',
  retirementAge: '65',
  expectedReturnPercent: '7',
  youngRelief: null,
}

const parse = (s: string) => {
  const normalized = s.trim().replace(',', '.')
  return /^-?(?:\d+(?:\.\d*)?|\.\d+)$/.test(normalized) ? Number(normalized) : NaN
}

export const offersYoungRelief = (v: CompareFormValues) => {
  const age = parse(v.currentAge)
  return v.employmentType === 'Employment' && Number.isInteger(age) && age >= 18 && age < 26
}

// Keep these bounds in sync with IkeIkzeComparison.Validate.
export function validateCompareForm(v: CompareFormValues) {
  const errors: CompareErrors = {}
  const employment = v.employmentType === 'Employment'
  const salary = employment ? parse(v.monthlyGrossSalary) : null
  const income = employment ? null : parse(v.yearlyTaxableIncome)

  if (salary !== null) {
    if (!Number.isFinite(salary)) errors.monthlyGrossSalary = 'Enter your monthly gross salary.'
    else if (salary < 0 || salary > 1_000_000) errors.monthlyGrossSalary = 'Monthly gross salary must be between 0 and 1,000,000 PLN.'
  }
  if (income !== null) {
    if (!Number.isFinite(income)) errors.yearlyTaxableIncome = 'Enter your yearly taxable income.'
    else if (income < 0 || income > 12_000_000) errors.yearlyTaxableIncome = 'Yearly taxable income must be between 0 and 12,000,000 PLN.'
  }

  const budget = parse(v.monthlyBudget)
  if (!Number.isFinite(budget)) errors.monthlyBudget = 'Enter the monthly amount you want to invest.'
  else if (budget <= 0 || budget > 1_000_000) errors.monthlyBudget = 'Monthly budget must be above 0 and at most 1,000,000 PLN.'

  const age = parse(v.currentAge)
  if (!Number.isInteger(age) || age < 18 || age >= 100) errors.currentAge = 'Current age must be a whole number between 18 and 99.'

  const retirement = parse(v.retirementAge)
  if (!Number.isInteger(retirement) || retirement > 100 || retirement < 19 || retirement <= age) {
    errors.retirementAge = 'Retirement age must be a whole number above your current age and at most 100.'
  }

  const ret = parse(v.expectedReturnPercent)
  if (!Number.isFinite(ret) || ret < -10 || ret > 20) errors.expectedReturnPercent = 'Expected return must be between -10% and 20%.'

  if (Object.keys(errors).length > 0) return { errors, request: null }

  const request: ComparisonInput = {
    currentAge: age,
    retirementAge: retirement,
    employmentType: v.employmentType,
    monthlyGrossSalary: salary,
    yearlyTaxableIncome: income,
    monthlyBudget: budget,
    expectedReturn: ret / 100,
    youngRelief: offersYoungRelief(v) ? v.youngRelief ?? true : null,
  }
  return { errors, request }
}
