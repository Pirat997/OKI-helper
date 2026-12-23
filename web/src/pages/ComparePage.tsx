import { Fragment, useEffect, useRef, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { useMutation } from '@tanstack/react-query'
import { api, getAuth, type CompareRefundMode, type ComparisonInput } from '../api'
import AccountGuide from './compare/AccountGuide'
import CompareCharts, { OutcomeChart } from './compare/CompareCharts'
import CompareForm from './compare/CompareForm'
import { Assumptions, ComparisonTable, Hero, NumbersBreakdown, SensitivityTable } from './compare/CompareResults'
import EarlyWithdrawalPanel from './compare/EarlyWithdrawalPanel'
import HorizonExplorer from './compare/HorizonExplorer'
import { EMPLOYMENT_LABELS, REFUND_LABELS, REFUND_MODES, percent, pln } from './compare/format'
import { compareDecision } from './compare/strategies'
import { defaultFormValues, validateCompareForm, type CompareField, type CompareFormValues } from './compare/validation'
import './compare/compare.css'

function InputsSummary({ input }: { input: ComparisonInput }) {
  const rows: [string, string][] = [
    input.monthlyGrossSalary != null
      ? ['Monthly gross salary', pln(input.monthlyGrossSalary)]
      : ['Yearly taxable income', input.yearlyTaxableIncome == null ? '—' : pln(input.yearlyTaxableIncome)],
    ['Monthly budget', pln(input.monthlyBudget)],
    ['Employment type', EMPLOYMENT_LABELS[input.employmentType]],
    ['Current age / retirement age', `${input.currentAge} / ${input.retirementAge}`],
    ['Expected annual return', percent(input.expectedReturn)],
  ]
  if (input.youngRelief != null) rows.push(['Under-26 PIT relief', input.youngRelief ? 'Yes, while eligible' : 'No'])
  return (
    <section className="card print-only" aria-labelledby="inputs-title">
      <h3 id="inputs-title">Your inputs</h3>
      <dl className="grid gap-x-4 gap-y-1 sm:grid-cols-[auto_1fr]">
        {rows.map(([label, value]) => (<Fragment key={label}><dt>{label}</dt><dd>{value}</dd></Fragment>))}
      </dl>
    </section>
  )
}

export default function ComparePage() {
  const [values, setValues] = useState<CompareFormValues>(defaultFormValues)
  const [touched, setTouched] = useState<Set<CompareField>>(new Set())
  const [submitted, setSubmitted] = useState(false)
  const [refundMode, setRefundMode] = useState<CompareRefundMode>('Brokerage')
  const edited = useRef(new Set<CompareField>())
  const submittedOnce = useRef(false)
  const resultsHeading = useRef<HTMLHeadingElement>(null)
  const { hash } = useLocation()
  const authToken = getAuth()?.token

  const compare = useMutation({ mutationFn: api.ikeIkzeCompare, gcTime: 0 })
  const result = compare.data
  const decision = result && compareDecision(result, refundMode)
  const modelRecommendation = result?.recommendations.find(rec => rec.refundMode === refundMode)

  useEffect(() => {
    if (result) resultsHeading.current?.focus()
  }, [result])

  useEffect(() => {
    if (!authToken) return
    let active = true
    // Keep this optional personal prefill local to the page, not in a shared query cache.
    void api.profile({ redirectOnUnauthorized: false }).then(profile => {
      if (!active || submittedOnce.current || getAuth()?.token !== authToken) return
      setValues(current => ({
        ...current,
        employmentType: edited.current.has('employmentType') || edited.current.has('monthlyGrossSalary') || edited.current.has('yearlyTaxableIncome')
          ? current.employmentType : profile.taxScale === 'Linear' ? 'SelfEmployedLinear' : 'Employment',
        // The profile stores gross salary, never business taxable income.
        monthlyGrossSalary: edited.current.has('monthlyGrossSalary') || profile.grossSalary == null
          ? current.monthlyGrossSalary : (profile.grossSalary / 12).toFixed(2),
      }))
    }).catch(() => { /* An unavailable profile does not block a public comparison. */ })
    return () => { active = false }
  }, [authToken])

  useEffect(() => {
    if (hash === '#guide') document.getElementById('guide')?.scrollIntoView?.()
  }, [hash])

  const { errors, request } = validateCompareForm(values)
  const visibleErrors = Object.fromEntries(
    Object.entries(errors).filter(([field]) => submitted || touched.has(field as CompareField)),
  )

  return (
    <div className="compare-page mx-auto grid max-w-6xl grid-cols-[minmax(0,1fr)] gap-4 p-4">
      <header className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2>IKE vs IKZE: which should you open?</h2>
          <p className="muted">
            Compare IKE, IKZE or both using the same monthly investment budget.{' '}
            <a href="#guide" className="no-print">Read the account guide</a>
          </p>
        </div>
        {result && <button type="button" className="no-print" onClick={() => window.print()}>Print / Save PDF</button>}
      </header>

      <CompareForm
        values={values}
        errors={visibleErrors}
        pending={compare.isPending}
        onChange={(field, value) => {
          edited.current.add(field)
          setValues(current => ({ ...current, [field]: value }))
          compare.reset()
        }}
        onTouch={field => setTouched(current => new Set(current).add(field))}
        onSubmit={() => {
          setSubmitted(true)
          if (!request || compare.isPending) return
          submittedOnce.current = true
          compare.mutate(request)
        }}
      />

      {compare.isPending && <p role="status">Comparing accounts…</p>}
      {compare.isError && <p role="alert" className="error">{compare.error.message}</p>}
      {result ? (
        <>
          {decision && compare.variables && (
            <Hero result={result} decision={decision} exitAge={compare.variables.retirementAge}
              headingRef={resultsHeading} refundControl={
                <label className="compare-refund-control no-print">
                  What will you do with your IKZE tax refund?
                  <select value={refundMode} onChange={event => {
                    const mode = REFUND_MODES.find(mode => mode === event.target.value)
                    if (mode) setRefundMode(mode)
                  }}>
                    {REFUND_MODES.map(mode => <option key={mode} value={mode}>{REFUND_LABELS[mode]}</option>)}
                  </select>
                </label>
              } />
          )}
          {compare.variables && <InputsSummary input={compare.variables} />}
          {compare.variables && <HorizonExplorer result={result} refundMode={refundMode} modelRecommendation={modelRecommendation}
            currentAge={compare.variables.currentAge} retirementAge={compare.variables.retirementAge} />}
          <OutcomeChart result={result} refundMode={refundMode} />
          <CompareCharts result={result} refundMode={refundMode}
            showIkzeThreshold={decision != null && (decision.single.id !== 'IKZE' || decision.brokerage !== 'behind')} />
          <section id="comparison-details" className="grid gap-4" aria-labelledby="comparison-details-title">
            <h3 id="comparison-details-title">Detailed comparison</h3>
            <NumbersBreakdown result={result} refundMode={refundMode} modelRecommendation={modelRecommendation} />
            <ComparisonTable result={result} />
            <EarlyWithdrawalPanel rows={result.earlyExit} refundMode={refundMode} />
            <SensitivityTable result={result} refundMode={refundMode} />
            <Assumptions assumptions={result.assumptions} engineVersion={result.engineVersion} />
          </section>
        </>
      ) : !compare.isPending && !compare.isError && (
        <p className="card muted no-print">Enter your income and choose “Compare accounts” to see the results.</p>
      )}

      <AccountGuide assumptions={result?.assumptions ?? null} />
      <p className="muted" role="note">
        Not financial or tax advice. This illustration uses nominal PLN. Actual returns, tax rules and limits can change.
        Verify them before deciding.
      </p>
    </div>
  )
}
