import { describe, expect, it } from 'vitest'
import { defaultFormValues, validateCompareForm, type CompareFormValues } from './validation'

const form = (over: Partial<CompareFormValues> = {}): CompareFormValues => ({ ...defaultFormValues, ...over })

describe('validateCompareForm', () => {
  it('accepts the defaults and builds the API request with a fractional return and null caps', () => {
    const { errors, request } = validateCompareForm(form())
    expect(errors).toEqual({})
    expect(request).toEqual({
      currentAge: 35,
      retirementAge: 65,
      monthlyGrossSalary: 10000,
      monthlyContribution: 1500,
      expectedReturn: 0.06,
      employmentType: 'Employment',
      ikeYearlyCap: null,
      ikzeYearlyCap: null,
    })
  })

  it.each([
    [{ currentAge: '17' }, 'currentAge'],
    [{ currentAge: '101', retirementAge: '102' }, 'currentAge'],
    [{ currentAge: '35.5' }, 'currentAge'],
    [{ retirementAge: '35' }, 'retirementAge'],
    [{ retirementAge: '101' }, 'retirementAge'],
    [{ monthlyGrossSalary: '-1' }, 'monthlyGrossSalary'],
    [{ monthlyGrossSalary: '' }, 'monthlyGrossSalary'],
    [{ monthlyContribution: '0' }, 'monthlyContribution'],
    [{ expectedReturnPercent: '20.5' }, 'expectedReturnPercent'],
    [{ expectedReturnPercent: '-10.5' }, 'expectedReturnPercent'],
    [{ ikeYearlyCap: '-5' }, 'ikeYearlyCap'],
  ] as [Partial<CompareFormValues>, keyof CompareFormValues][])('rejects %j', (over, field) => {
    const { errors, request } = validateCompareForm(form(over))
    expect(errors[field]).toBeTruthy()
    expect(request).toBeNull()
  })

  it('accepts the documented boundaries', () => {
    expect(validateCompareForm(form({ currentAge: '18', retirementAge: '100', monthlyGrossSalary: '0', expectedReturnPercent: '-10' })).request).not.toBeNull()
    expect(validateCompareForm(form({ expectedReturnPercent: '20' })).request?.expectedReturn).toBe(0.2)
    expect(validateCompareForm(form({ expectedReturnPercent: '6.12345' })).request?.expectedReturn).toBeCloseTo(0.0612345)
  })

  it('checks caps against the legal limits once they are known', () => {
    const limits = { ike: 1000, ikze: 500 }
    expect(validateCompareForm(form({ ikeYearlyCap: '1001' }), limits).errors.ikeYearlyCap).toMatch(/legal limit/)
    expect(validateCompareForm(form({ ikzeYearlyCap: '501' }), limits).errors.ikzeYearlyCap).toMatch(/legal limit/)
    expect(validateCompareForm(form({ ikeYearlyCap: '0', ikzeYearlyCap: '500' }), limits).request).toMatchObject({ ikeYearlyCap: 0, ikzeYearlyCap: 500 })
    expect(validateCompareForm(form({ ikeYearlyCap: '999999' })).errors.ikeYearlyCap).toBeUndefined()
  })
})
