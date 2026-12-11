import type { FormEvent } from 'react'
import type { CompareAssumptions, CompareEmploymentType } from '../../api'
import type { CompareErrors, CompareField, CompareFormValues } from './validation'
import { EMPLOYMENT_LABELS, pln } from './format'

interface Props {
  values: CompareFormValues
  errors: CompareErrors
  pending: boolean
  assumptions: CompareAssumptions | null
  onChange: (field: CompareField, value: string) => void
  onTouch: (field: CompareField) => void
  onSubmit: () => void
}

interface FieldProps {
  id: CompareField
  label: string
  hint?: string
  value: string
  error?: string
  placeholder?: string
  disabled: boolean
  onChange: Props['onChange']
  onTouch: Props['onTouch']
}

function NumberField({ id, label, hint, value, error, placeholder, disabled, onChange, onTouch }: FieldProps) {
  const describedBy = [hint ? `${id}-hint` : '', error ? `${id}-error` : ''].filter(Boolean).join(' ') || undefined
  return (
    <div className="grid min-w-0 content-start gap-1">
      <label htmlFor={id}>{label}</label>
      <input
        id={id}
        type="text"
        inputMode="decimal"
        disabled={disabled}
        placeholder={placeholder}
        value={value}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy}
        onChange={e => onChange(id, e.target.value)}
        onBlur={() => onTouch(id)}
      />
      {hint && <small id={`${id}-hint`} className="muted">{hint}</small>}
      {error && <small id={`${id}-error`} role="alert" className="error">{error}</small>}
    </div>
  )
}

export default function CompareForm({ values, errors, pending, assumptions, onChange, onTouch, onSubmit }: Props) {
  const submit = (e: FormEvent) => {
    e.preventDefault()
    onSubmit()
  }
  // The IKZE limit depends on the employment type, so only show it for the type it was computed for.
  const ikzeLimit = assumptions && assumptions.employmentType === values.employmentType ? assumptions.ikzeLimit : null
  const ikeLimit = assumptions?.ikeLimit ?? null
  const common = { onChange, onTouch, disabled: pending }

  return (
    <form className="card no-print grid grid-cols-[minmax(0,1fr)] gap-4" onSubmit={submit} noValidate aria-label="Comparison inputs">
      <div className="compare-fields grid gap-3">
        <NumberField {...common} id="monthlyGrossSalary" label="Monthly gross salary (PLN)" value={values.monthlyGrossSalary} error={errors.monthlyGrossSalary} />
        <NumberField {...common} id="monthlyContribution" label="Monthly amount to invest (PLN)" value={values.monthlyContribution} error={errors.monthlyContribution} />
        <div className="grid min-w-0 content-start gap-1">
          <label htmlFor="employmentType">Employment type</label>
          <select
            id="employmentType"
            value={values.employmentType}
            disabled={pending}
            onChange={e => onChange('employmentType', e.target.value as CompareEmploymentType)}
          >
            {(Object.keys(EMPLOYMENT_LABELS) as CompareEmploymentType[]).map(k => (
              <option key={k} value={k}>{EMPLOYMENT_LABELS[k]}</option>
            ))}
          </select>
        </div>
      </div>
      <div className="compare-fields grid gap-3">
        <NumberField {...common} id="currentAge" label="Current age" value={values.currentAge} error={errors.currentAge} />
        <NumberField {...common} id="retirementAge" label="Retirement age" value={values.retirementAge} error={errors.retirementAge} />
        <NumberField {...common} id="expectedReturnPercent" label="Expected annual return (%)" value={values.expectedReturnPercent} error={errors.expectedReturnPercent} />
      </div>
      <details open={Boolean(errors.ikeYearlyCap || errors.ikzeYearlyCap) || undefined}>
        <summary>Advanced: yearly IKE / IKZE deposits</summary>
        <p className="muted">
          Leave a field empty to use the legal limit. Enter a lower amount to model how much you will really put in each year;
          the rest of your yearly total goes to OKI or a taxable brokerage account.
        </p>
        <div className="compare-fields grid gap-3">
          <NumberField
            {...common}
            id="ikeYearlyCap"
            label="IKE yearly cap (PLN)"
            placeholder={ikeLimit != null ? String(ikeLimit) : 'Legal limit'}
            hint={ikeLimit != null ? `Legal limit: ${pln(ikeLimit)}` : 'Defaults to the legal limit (shown after the first comparison).'}
            value={values.ikeYearlyCap}
            error={errors.ikeYearlyCap}
          />
          <NumberField
            {...common}
            id="ikzeYearlyCap"
            label="IKZE yearly cap (PLN)"
            placeholder={ikzeLimit != null ? String(ikzeLimit) : 'Legal limit'}
            hint={ikzeLimit != null ? `Legal limit: ${pln(ikzeLimit)}` : 'Defaults to the legal limit for your employment type (shown after the first comparison).'}
            value={values.ikzeYearlyCap}
            error={errors.ikzeYearlyCap}
          />
        </div>
      </details>
      <div>
        <button type="submit" disabled={pending}>{pending ? 'Comparing…' : 'Compare accounts'}</button>
      </div>
    </form>
  )
}
