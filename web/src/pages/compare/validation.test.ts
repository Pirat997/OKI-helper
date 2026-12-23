import { describe, expect, it } from 'vitest'
import { defaultFormValues, validateCompareForm, type CompareFormValues } from './validation'

const form = (overrides: Partial<CompareFormValues> = {}) => ({ ...defaultFormValues, monthlyGrossSalary: '10000', ...overrides })

describe('compare form validation', () => {
  it('accepts Polish decimal separators and sends a fractional expected return', () => {
    expect(validateCompareForm(form({ monthlyGrossSalary: '10000,25', expectedReturnPercent: '6,5' })).request)
      .toEqual({
        currentAge: 35, retirementAge: 65, employmentType: 'Employment', monthlyGrossSalary: 10000.25,
        yearlyTaxableIncome: null, monthlyBudget: 1500, expectedReturn: 0.065, youngRelief: null,
      })
  })

  it.each(['SelfEmployedScale', 'SelfEmployedLinear'] as const)('uses only taxable income for %s', employmentType => {
    expect(validateCompareForm(form({ employmentType, yearlyTaxableIncome: '', monthlyGrossSalary: '12000' })).errors)
      .toHaveProperty('yearlyTaxableIncome')
    expect(validateCompareForm(form({
      employmentType, yearlyTaxableIncome: '90000', monthlyGrossSalary: 'bad input', currentAge: '20', youngRelief: true,
    })).request).toMatchObject({ employmentType, monthlyGrossSalary: null, yearlyTaxableIncome: 90000, youngRelief: null })
  })

  it('defaults relief on for eligible employees, accepts opting out, and otherwise omits it', () => {
    expect(validateCompareForm(form({ currentAge: '25' })).request?.youngRelief).toBe(true)
    expect(validateCompareForm(form({ currentAge: '25', youngRelief: false })).request?.youngRelief).toBe(false)
    expect(validateCompareForm(form({ currentAge: '26', youngRelief: true })).request?.youngRelief).toBeNull()
  })

  it('accepts zero income, negative return and the shortest valid horizon', () => {
    expect(validateCompareForm(form({
      monthlyGrossSalary: '0', expectedReturnPercent: '-10', currentAge: '99', retirementAge: '100',
    })).request).toMatchObject({ monthlyGrossSalary: 0, expectedReturn: -0.1, currentAge: 99, retirementAge: 100 })
  })

  it.each([
    ['monthlyGrossSalary', ''], ['monthlyGrossSalary', '0x10'], ['monthlyGrossSalary', '1000001'],
    ['monthlyBudget', '0'], ['monthlyBudget', 'Infinity'], ['monthlyBudget', '1000001'],
    ['currentAge', '17'], ['currentAge', '25.5'], ['currentAge', '100'],
    ['retirementAge', '35'], ['retirementAge', '101'],
    ['expectedReturnPercent', '-10.01'], ['expectedReturnPercent', '20.01'],
  ] as const)('rejects invalid %s: %s', (field, value) => {
    const result = validateCompareForm(form({ [field]: value }))
    expect(result.request).toBeNull()
    expect(result.errors).toHaveProperty(field)
  })
})
