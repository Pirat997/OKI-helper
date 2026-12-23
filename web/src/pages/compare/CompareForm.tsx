import type { CompareEmploymentType } from '../../api'
import { offersYoungRelief, type CompareErrors, type CompareField, type CompareFormValues } from './validation'
import { EMPLOYMENT_LABELS } from './format'

type NumberFieldId = Exclude<CompareField, 'employmentType' | 'youngRelief'>
interface Props {
  values: CompareFormValues
  errors: CompareErrors
  pending: boolean
  onChange: <K extends CompareField>(field: K, value: CompareFormValues[K]) => void
  onTouch: (field: CompareField) => void
  onSubmit: () => void
}

export default function CompareForm({ values, errors, pending, onChange, onTouch, onSubmit }: Props) {
  const numberField = (id: NumberFieldId, label: string, hint?: string, inputMode: 'numeric' | 'decimal' = 'decimal') => (
    <div key={id} className="grid min-w-0 content-start gap-1">
      <label htmlFor={id}>{label}</label>
      <input
        id={id}
        type="text"
        inputMode={inputMode}
        autoComplete="off"
        disabled={pending}
        value={values[id]}
        aria-invalid={errors[id] ? true : undefined}
        aria-describedby={[hint && `${id}-hint`, errors[id] && `${id}-error`].filter(Boolean).join(' ') || undefined}
        onChange={e => onChange(id, e.target.value)}
        onBlur={() => onTouch(id)}
      />
      {hint && <small id={`${id}-hint`} className="muted">{hint}</small>}
      {errors[id] && <small id={`${id}-error`} role="alert" className="error">{errors[id]}</small>}
    </div>
  )

  return (
    <form
      className="card no-print grid gap-4"
      onSubmit={e => { e.preventDefault(); onSubmit() }}
      noValidate
      aria-label="Comparison inputs"
    >
      <div className="compare-fields grid gap-3">
        <div className="grid min-w-0 content-start gap-1">
          <label htmlFor="employmentType">Employment type</label>
          <select
            id="employmentType"
            value={values.employmentType}
            disabled={pending}
            onChange={e => onChange('employmentType', e.target.value as CompareEmploymentType)}
          >
            {(Object.keys(EMPLOYMENT_LABELS) as CompareEmploymentType[]).map(type => (
              <option key={type} value={type}>{EMPLOYMENT_LABELS[type]}</option>
            ))}
          </select>
        </div>
        {values.employmentType === 'Employment'
          ? numberField('monthlyGrossSalary', 'Monthly gross salary (PLN)', 'Before tax and ZUS. We estimate your taxable income.')
          : numberField('yearlyTaxableIncome', 'Yearly taxable income (PLN)', 'Enter your taxable business income (dochód) before the IKZE deduction, not gross revenue.')}
        {numberField('monthlyBudget', 'Monthly budget (PLN)', 'The same out-of-pocket investment for every option.')}
      </div>
      <div className="compare-fields grid gap-3">
        {numberField('currentAge', 'Current age', undefined, 'numeric')}
        {numberField('retirementAge', 'Retirement age', undefined, 'numeric')}
        {numberField('expectedReturnPercent', 'Expected annual return (%)')}
      </div>
      {offersYoungRelief(values) && (
        <label className="compare-inline">
          <input type="checkbox" checked={values.youngRelief ?? true} disabled={pending} onChange={e => onChange('youngRelief', e.target.checked)} />
          Apply under-26 PIT relief while eligible
        </label>
      )}
      <div>
        <button type="submit" disabled={pending}>{pending ? 'Comparing…' : 'Compare accounts'}</button>
      </div>
    </form>
  )
}
