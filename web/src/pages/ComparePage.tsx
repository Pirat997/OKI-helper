import { Fragment, useEffect, useRef, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { useMutation } from '@tanstack/react-query'
import { api, type CompareAssumptions, type RetirementCompareRequest } from '../api'
import AccountGuide from './compare/AccountGuide'
import CompareCharts from './compare/CompareCharts'
import CompareForm from './compare/CompareForm'
import { Assumptions, ComparisonTable, Hero, RankedStrategies, SensitivityTable } from './compare/CompareResults'
import EarlyWithdrawalPanel from './compare/EarlyWithdrawalPanel'
import { EMPLOYMENT_LABELS, pln } from './compare/format'
import { defaultFormValues, validateCompareForm, type CompareField, type CompareFormValues } from './compare/validation'
import './compare/compare.css'

function InputsSummary({ input }: { input: RetirementCompareRequest }) {
  const cap = (n: number | null | undefined) => (n != null ? pln(n) : 'legal limit')
  const rows: [string, string][] = [
    ['Monthly gross salary', pln(input.monthlyGrossSalary)],
    ['Monthly amount invested', pln(input.monthlyContribution)],
    ['Employment type', EMPLOYMENT_LABELS[input.employmentType]],
    ['Current age / retirement age', `${input.currentAge} / ${input.retirementAge}`],
    ['Expected annual return', `${(input.expectedReturn * 100).toLocaleString('pl-PL', { maximumFractionDigits: 2 })}%`],
    ['IKE / IKZE yearly cap', `${cap(input.ikeYearlyCap)} / ${cap(input.ikzeYearlyCap)}`],
  ]
  return (
    <section className="card" aria-labelledby="inputs-title">
      <h4 id="inputs-title">Your inputs</h4>
      <dl className="grid gap-x-4 gap-y-1 sm:grid-cols-[auto_1fr]">
        {rows.map(([k, v]) => (<Fragment key={k}><dt className="muted">{k}</dt><dd>{v}</dd></Fragment>))}
      </dl>
    </section>
  )
}

export default function ComparePage() {
  const [values, setValues] = useState<CompareFormValues>(defaultFormValues)
  const [touched, setTouched] = useState<Set<CompareField>>(new Set())
  const [submitted, setSubmitted] = useState(false)
  const [lastInput, setLastInput] = useState<RetirementCompareRequest | null>(null)
  const [assumptions, setAssumptions] = useState<CompareAssumptions | null>(null)
  const editedCaps = useRef({ ike: false, ikze: false })
  const { hash } = useLocation()

  const compare = useMutation({
    mutationFn: (input: RetirementCompareRequest) => api.retirementCompare(input),
    onSuccess: data => {
      setAssumptions(data.assumptions)
      setValues(current => ({
        ...current,
        ikeYearlyCap: editedCaps.current.ike ? current.ikeYearlyCap : String(data.assumptions.ikeYearlyCap),
        ikzeYearlyCap: editedCaps.current.ikze ? current.ikzeYearlyCap : String(data.assumptions.ikzeYearlyCap),
      }))
    },
  })
  const result = compare.data ?? null

  useEffect(() => {
    if (hash === '#guide') document.getElementById('guide')?.scrollIntoView?.()
  }, [hash])

  const limits = {
    ike: assumptions?.ikeLimit ?? null,
    ikze: assumptions && assumptions.employmentType === values.employmentType ? assumptions.ikzeLimit : null,
  }
  const validationValues = {
    ...values,
    ikeYearlyCap: editedCaps.current.ike ? values.ikeYearlyCap : '',
    ikzeYearlyCap: editedCaps.current.ikze ? values.ikzeYearlyCap : '',
  }
  const { errors, request } = validateCompareForm(validationValues, limits)
  const visibleErrors = Object.fromEntries(
    Object.entries(errors).filter(([field]) => submitted || touched.has(field as CompareField)),
  )

  const submit = () => {
    setSubmitted(true)
    if (!request) return
    setLastInput(request)
    compare.reset()
    compare.mutate(request)
  }

  return (
    <div className="compare-page mx-auto grid max-w-6xl grid-cols-[minmax(0,1fr)] gap-4 p-4">
      <header className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2>IKE, IKZE or OKI — which suits you best?</h2>
          <p className="muted">
            Enter your salary and how much you want to invest. We compare every account and combination after tax.{' '}
            <a href="#guide" className="no-print">Read the account guide</a>
          </p>
        </div>
        {result && <button type="button" className="no-print" onClick={() => window.print()}>Export PDF</button>}
      </header>

      <CompareForm
        values={values}
        errors={visibleErrors}
        pending={compare.isPending}
        assumptions={assumptions}
        onChange={(field, value) => {
          if (field === 'ikeYearlyCap') editedCaps.current.ike = true
          if (field === 'ikzeYearlyCap') editedCaps.current.ikze = true
          setValues(current => ({
            ...current,
            [field]: value,
            ...(field === 'employmentType' && !editedCaps.current.ikze ? { ikzeYearlyCap: '' } : {}),
          }))
          setSubmitted(false)
          setLastInput(null)
          compare.reset()
        }}
        onTouch={field => setTouched(t => new Set(t).add(field))}
        onSubmit={submit}
      />

      <div aria-live="polite" className="grid grid-cols-[minmax(0,1fr)] gap-4">
        {compare.isPending && <p role="status">Comparing accounts…</p>}
        {compare.isError && <p role="alert" className="error">{compare.error.message}</p>}
        {!result && !compare.isPending && !compare.isError && (
          <p className="card muted">No results yet. Fill in the form and press “Compare accounts”.</p>
        )}
        {result && (
          <>
            <Hero result={result} />
            {lastInput && <InputsSummary input={lastInput} />}
            <ComparisonTable result={result} />
            <CompareCharts result={result} />
            <RankedStrategies result={result} />
            <EarlyWithdrawalPanel earlyExit={result.earlyExit} assumptions={result.assumptions} />
            <SensitivityTable result={result} />
            <Assumptions assumptions={result.assumptions} engineVersion={result.engineVersion} />
          </>
        )}
      </div>

      <AccountGuide assumptions={result?.assumptions ?? null} />

      <p className="muted" role="note">
        Not financial or tax advice. This is a deterministic illustration in nominal PLN based on the assumptions above; real returns,
        tax rules and limits change, and OKI rules are provisional. Verify the figures and consult a licensed adviser before deciding.
      </p>
    </div>
  )
}
