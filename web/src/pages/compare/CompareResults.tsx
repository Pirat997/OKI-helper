import { Fragment, type ReactNode, type Ref } from 'react'
import type { CompareOptionId, CompareRefundMode, ComparisonAssumptions, ComparisonOption, ComparisonRecommendation, ComparisonResult } from '../../api'
import { EarlyWithdrawalPreview } from './EarlyWithdrawalPanel'
import { OPTION_IDS, OPTION_NAMES as optionNames, REFUND_LABELS, REFUND_MODES, percent, pln, sameMoney, signedPercent, signedPln, splitLabel } from './format'
import { combinedAlias, compareDecision, strategyLabel, usesIkeForRefunds } from './strategies'

function strategyReasons(id: CompareOptionId, option: ComparisonOption, assumptions: ComparisonAssumptions) {
  const last = option.years.at(-1)
  const { ike, ikze, brokerage } = option.yearlySplit
  const reasons: string[] = []
  if (id === 'Both') {
    const capped = [ike > 0 && ike === assumptions.ikeLimit ? `IKE ${pln(ike)}` : '',
      ikze > 0 && ikze === assumptions.ikzeLimit ? `IKZE ${pln(ikze)}` : ''].filter(Boolean)
    const limits = capped.length > 0
      ? `This split fills the annual ${capped.length === 2 ? 'limits' : 'limit'} for ${new Intl.ListFormat('en').format(capped)}.`
      : 'This split uses room under both annual account limits.'
    reasons.push(`${limits} ${brokerage > 0
      ? `${pln(brokerage)} of your annual budget goes to taxable brokerage.`
      : 'None of your own deposits spill into taxable brokerage.'}`)
  }
  if (last && (ike > 0 || option.years.some(year => year.refundToIke > 0))) {
    reasons.push(last.ikeQualified
      ? 'IKE gives no up-front PIT deduction, but its gains are tax-free at this qualifying withdrawal.'
      : 'IKE gives no up-front PIT deduction, and its gains are still taxable at this modeled exit.')
  }
  if (ikze > 0 && last) {
    const refund = option.years[0].refund
    const refundText = refund > 0
      ? `IKZE generates ${pln(refund)} in first-year PIT savings${option.refundMode === 'Spent' ? ', excluded from the result when spent' : ''}.`
      : 'IKZE generates no first-year PIT savings in this projection.'
    const taxText = last.ikzeQualified
      ? `The qualifying IKZE withdrawal is taxed at ${percent(assumptions.ikzeExitRate)} on the full IKZE balance.`
      : 'The model applies PIT-scale tax to the early IKZE withdrawal.'
    reasons.push(`${refundText} ${taxText}`)
  }
  return reasons
}

function BudgetAllocation({ split }: { split: ComparisonOption['yearlySplit'] }) {
  const allocations = [
    { account: 'IKE', amount: split.ike }, { account: 'IKZE', amount: split.ikze },
    { account: 'Taxable brokerage', amount: split.brokerage },
  ].filter(({ amount }) => amount > 0)
  return <dl className="compare-allocation">
    {allocations.map(({ account, amount }) => <div key={account}>
      <dt>{account}</dt><dd><strong>{pln(amount / 12)}</strong> / month</dd>
      <dd className="muted">{pln(amount)} / year</dd>
    </div>)}
  </dl>
}

export function Hero({ result, decision, exitAge, refundControl, headingRef }: {
  result: ComparisonResult; decision: NonNullable<ReturnType<typeof compareDecision>>; exitAge: number; refundControl: ReactNode
  headingRef: Ref<HTMLHeadingElement>
}) {
  const { single, other, combined, funded, brokerage, noPlanBeatsBrokerage } = decision
  const name = strategyLabel(single)
  const tied = sameMoney(single.net, other.net)
  const { assumptions, brokerageNet } = result
  const limit = single.id === 'IKE' ? assumptions.ikeLimit : assumptions.ikzeLimit
  const overflow = single.yearlySplit.brokerage
  const otherHasRoom = other.yearlySplit.ike > 0 || other.yearlySplit.ikze > 0
  const title = !funded ? 'No contribution room in IKE or IKZE' : `Best account for your own deposits: ${name}`
  const reason = !funded ? 'Neither account accepts modeled deposits with these annual limits.'
    : !otherHasRoom ? `${other.id} has no modeled contribution room and projects ${pln(other.net)} after tax.`
    : tied ? `${name} and ${strategyLabel(other)} are effectively tied at this age (${pln(other.net)} for ${strategyLabel(other)}).`
    : `${name} is projected to leave you ${pln(single.net - other.net)} more after tax than ${strategyLabel(other)} (${pln(other.net)}).`
  return (
    <section className="card compare-answer" id="comparison-results" aria-labelledby="compare-answer">
      <div className="compare-answer-header">
        <div>
          <p className="compare-kicker" role="status">Recommendation · {REFUND_LABELS[single.refundMode]}</p>
          <h3 id="compare-answer" ref={headingRef} tabIndex={-1}>{title}</h3>
          <p className="muted">Based on your inputs and a withdrawal at age {exitAge}.</p>
        </div>
        {refundControl}
      </div>
      <dl className="compare-metrics">
        <div className="compare-metric compare-metric-primary">
          <dt>Projected after-tax value at age {exitAge}</dt>
          <dd>{pln(single.net)}</dd>
        </div>
        <div className="compare-metric">
          <dt>Same budget in taxable brokerage</dt>
          <dd>{pln(brokerageNet)}</dd>
        </div>
        <div className="compare-metric">
          <dt>Difference vs taxable brokerage</dt>
          <dd>{signedPln(brokerage === 'tie' ? 0 : single.net - brokerageNet)}</dd>
        </div>
      </dl>
      <div className="compare-plan">
        <div>
          <h4>Where your own budget goes</h4>
          <BudgetAllocation split={single.yearlySplit} />
          {funded && <p>The annual {single.id} limit is {pln(limit)}. {overflow > 0
            ? <>Your {pln(assumptions.yearlyBudget)} annual budget <strong>exceeds this limit</strong>; the remaining {pln(overflow)} per year goes to taxable brokerage.</>
            : 'Your own deposits fit within it, so none of your budget goes to taxable brokerage.'}</p>}
          {usesIkeForRefunds(single) && <p>Your own savings go to IKZE and any brokerage overflow. You would also need an IKE to invest eligible refunds there. If you want to open only one account, choose a different refund destination to compare that approach.</p>}
        </div>
        <div>
          <h4>Why this recommendation?</h4>
          <p>{reason}</p>
          {brokerage !== 'behind' && <p>{!funded ? 'The full budget goes to taxable brokerage.'
            : brokerage === 'ahead' ? `Taxable brokerage comes out ahead of this ${single.id} plan by ${pln(brokerageNet - single.net)}, without opening a retirement account.`
              : `Taxable brokerage effectively ties this ${single.id} plan after tax, without opening a retirement account.`}
            {combined ? ' The optional split below still beats brokerage.'
              : funded && noPlanBeatsBrokerage && ' No modeled account plan materially beats brokerage.'}</p>}
          {strategyReasons(single.id, single, assumptions).map(text => <p key={text}>{text}</p>)}
        </div>
      </div>
      {combined && <details className="compare-year-details" key={single.refundMode}>
        <summary>Optional: split your budget between IKE and IKZE</summary>
        <p>Projected after-tax value: <strong>{pln(combined.net)}</strong> at age {exitAge}. That is{' '}
          <strong>{pln(combined.net - single.net)} more than the {name} plan</strong> and {pln(combined.net - brokerageNet)} more than taxable brokerage.</p>
        <BudgetAllocation split={combined.yearlySplit} />
        <p>{overflow > 0
          ? `Using the other wrapper lets you invest ${pln(overflow - combined.yearlySplit.brokerage)} per year that would otherwise go to brokerage after reaching the ${pln(limit)} annual ${single.id} limit.`
          : `Your budget fits within the annual ${single.id} limit. The improvement comes from how the model combines IKE's tax treatment and IKZE's tax savings and withdrawal treatment, not from making room for more deposits.`}</p>
        {strategyReasons('Both', combined, assumptions).map(text => <p key={text}>{text}</p>)}
      </details>}
      {funded && <EarlyWithdrawalPreview rows={result.earlyExit} strategy={single} strategyName={name} exitAge={exitAge} />}
      <a className="no-print" href="#comparison-details">See the detailed numbers</a>
    </section>
  )
}

export function NumbersBreakdown({ result, refundMode, modelRecommendation }: {
  result: ComparisonResult; refundMode: CompareRefundMode; modelRecommendation?: ComparisonRecommendation
}) {
  const options = result.options.filter(option => option.refundMode === refundMode)
  const selected = options.find(option => option.id === modelRecommendation?.id)
  const rows: { label: string; value: (option: ComparisonOption) => ReactNode }[] = [
    { label: 'Your total deposits', value: option => pln(option.contributions) },
    { label: 'Your planned IKZE deposits per year (excluding refunds)', value: option => pln(option.yearlySplit.ikze) },
    { label: 'First-year estimated taxable income', value: option => option.years[0] ? pln(option.years[0].taxableIncome) : '—' },
    { label: 'First-year IKZE tax saving', value: option => option.years[0] ? pln(option.years[0].refund) : '—' },
    { label: 'Total IKZE tax saving', value: option => pln(option.totalRefunds) },
    { label: 'Refunds invested in IKE', value: option => pln(option.years.reduce((sum, year) => sum + year.refundToIke, 0)) },
    { label: 'Refunds invested in IKZE', value: option => pln(option.years.reduce((sum, year) => sum + year.refundToIkze, 0)) },
    { label: 'Total IKZE deposits (including refunds)', value: option => pln(option.years.reduce((sum, year) => sum + year.ikzeContribution, 0)) },
    { label: 'Refunds invested in brokerage', value: option => pln(option.years.reduce((sum, year) => sum + year.refundToBrokerage, 0)) },
    { label: 'Final refund still due', value: option => pln(option.years.at(-1)?.refundReceivable ?? 0) },
    { label: 'IKE withdrawal tax', value: option => pln(option.years.at(-1)?.ikeExitTax ?? 0) },
    { label: 'IKZE withdrawal tax', value: option => pln(option.years.at(-1)?.ikzeExitTax ?? 0) },
    { label: 'Brokerage tax within this option', value: option => pln(option.years.at(-1)?.brokerageExitTax ?? 0) },
    { label: 'After-tax value at retirement', value: option => pln(option.net) },
    { label: 'Difference vs all-brokerage baseline', value: option => <BrokerageDifference amount={option.vsBrokerage} /> },
    { label: 'Effective annual return (XIRR)', value: option => percent(option.effectiveReturn) },
  ]
  return (
    <section className="card" aria-labelledby="breakdown-title">
      <h4 id="breakdown-title">Taxes, refunds and final balances</h4>
      <p className="muted">
        {REFUND_LABELS[refundMode]}. The all-brokerage baseline ends at {pln(result.brokerageNet)} ({percent(result.brokerageEffectiveReturn)} effective annual return).
        Refund amounts invested are totals through retirement and exclude the final refund still due, which counts toward net value only if retained.
      </p>
      <div className="compare-table-wrap">
        <table aria-labelledby="breakdown-title">
          <thead><tr><th scope="col">At your selected retirement age</th>{options.map(option => {
            const alias = combinedAlias(option, options)
            return <th key={option.id} scope="col" className="num">{optionNames[option.id]}{option === selected ? ' · Best account option' : ''}
              {alias && ` · Same as ${alias.id}`}</th>
          })}</tr></thead>
          <tbody>{rows.map(({ label, value }) => <tr key={label}>
            <th scope="row">{label}</th>
            {options.map(option => <td className="num compare-number" key={option.id}>{value(option)}</td>)}
          </tr>)}</tbody>
        </table>
      </div>
      {selected && selected.years.length > 0 && <details className="compare-year-details">
        <summary>Year-by-year figures: {optionNames[selected.id]}</summary>
        <p className="muted">Each row shows total deposits to date, the estimated refund generated that year, and the after-tax value if you withdrew at that age.</p>
        <div className="compare-table-wrap">
          <table aria-label={`Year-by-year figures for ${optionNames[selected.id]}`}>
            <thead><tr>{['Contribution year', 'Exit age', 'Deposits to date', 'Yearly IKZE refund', 'After-tax value', 'All-brokerage value'].map(label =>
              <th key={label} scope="col" className="num">{label}</th>,
            )}</tr></thead>
            <tbody>{selected.years.map(year => <tr key={year.year}>
              <th className="num" scope="row">{year.year}</th><td className="num">{year.age}</td>
              {[year.contributions, year.refund, year.net, year.brokerageNet].map((amount, index) =>
                <td className="num compare-number" key={index}>{pln(amount)}</td>,
              )}
            </tr>)}</tbody>
          </table>
        </div>
      </details>}
      {selected && modelRecommendation && <details className="compare-year-details">
        <summary>Tax and withdrawal notes for the model-ranked account plan: {strategyLabel(selected)}</summary>
        <ul className="list-disc pl-5">{modelRecommendation.factors.map(factor => <li key={factor}>{factor}</li>)}</ul>
      </details>}
    </section>
  )
}
function BrokerageDifference({ amount, relative }: { amount: number; relative?: number | null }) {
  // Don't show a signed zero or assign it a gain/loss color when the change rounds to zero.
  if (Math.abs(amount) < 0.005) return <span className="compare-delta-neutral">No difference</span>
  return <span className={amount > 0 ? 'compare-delta-positive' : 'compare-delta-negative'}>
    {signedPln(amount)}{relative != null && ` (${signedPercent(Math.abs(relative) < 0.005 ? 0 : relative)})`}
  </span>
}

function OptionCell({ option, badge, alias }: { option?: ComparisonOption; badge?: string; alias?: CompareOptionId }) {
  if (!option) return <td>—</td>
  return (
    <td className={badge ? 'compare-best' : undefined}>
      <strong>{pln(option.net)}</strong>{badge && ` · ${badge}`}
      <div><BrokerageDifference amount={option.vsBrokerage} relative={option.vsBrokeragePercent} /> vs brokerage</div>
      <div className="muted">{splitLabel(option.yearlySplit)}</div>
      {option.fillOrder && <div className="muted">{option.fillOrder}</div>}
      {alias && <div className="muted">Same strategy as {alias}</div>}
      <div>Tax saving: {pln(option.totalRefunds)} · XIRR: {percent(option.effectiveReturn)}</div>
    </td>
  )
}

export function ComparisonTable({ result }: { result: ComparisonResult }) {
  const decisions = REFUND_MODES.map(mode => compareDecision(result, mode))
  return (
    <section className="card" aria-labelledby="options-title">
      <h3 id="options-title">Compare net retirement outcomes</h3>
      <p className="muted">
        Budget above account limits goes to taxable brokerage. The split shows your own deposits; refunds are separate.
        Refunds directed to IKE or IKZE use room left after your own deposits; any excess goes to brokerage.
        Spent refunds are reported as tax savings, but are not part of the net withdrawal amount or investment earnings.
      </p>
      <div className="compare-table-wrap">
        <table aria-labelledby="options-title">
          <thead><tr><th scope="col">Option</th>{REFUND_MODES.map(mode => <th key={mode} scope="col">{REFUND_LABELS[mode]}</th>)}</tr></thead>
          <tbody>{OPTION_IDS.map(id => (
            <tr key={id}>
              <th scope="row">{optionNames[id]}</th>
              {REFUND_MODES.map((mode, index) => {
                const option = result.options.find(option => option.id === id && option.refundMode === mode)
                const decision = decisions[index]
                return <OptionCell key={mode} option={option} alias={option && combinedAlias(option, result.options)?.id}
                  badge={decision?.funded && decision.single.id === id ? 'Best account for own deposits'
                    : decision?.combined?.id === id ? 'Optional split' : undefined} />
              })}
            </tr>
          ))}</tbody>
        </table>
      </div>
      <p className="muted">Tax saving is the total generated by IKZE, including any final refund still due. XIRR is the money-weighted effective annual return.</p>
    </section>
  )
}

export function SensitivityTable({ result, refundMode }: { result: ComparisonResult; refundMode: CompareRefundMode }) {
  return (
    <section className="card" aria-labelledby="return-sensitivity-title">
      <h3 id="return-sensitivity-title">Return sensitivity</h3>
      <p className="muted">{REFUND_LABELS[refundMode]}. Net at retirement under different annual returns.</p>
      <div className="compare-table-wrap">
        <table aria-labelledby="return-sensitivity-title">
          <thead><tr><th scope="col">Annual return</th>{OPTION_IDS.map(id => <th key={id} scope="col">{id}</th>)}<th scope="col">Brokerage</th></tr></thead>
          <tbody>{result.returnSensitivity.map(row => (
            <tr key={row.rate}>
              <th scope="row">{percent(row.rate)}{row.isRequested && ' (your rate)'}</th>
              {OPTION_IDS.map(id => {
                const value = row.values.find(value => value.id === id && value.refundMode === refundMode)
                return <td key={id}>{value ? pln(value.net) : '—'}</td>
              })}
              <td>{pln(row.brokerageNet)}</td>
            </tr>
          ))}</tbody>
        </table>
      </div>
    </section>
  )
}

export function Assumptions({ assumptions: a, engineVersion }: { assumptions: ComparisonAssumptions; engineVersion: string }) {
  const rows = [
    ['Tax year used', String(a.taxYear)], ['Annual budget', pln(a.yearlyBudget)],
    ['Annual IKE / IKZE limits', `${pln(a.ikeLimit)} / ${pln(a.ikzeLimit)}`],
    ['PIT scale', `${percent(a.pitLowerRate)} / ${percent(a.pitUpperRate)}; upper bracket from ${pln(a.pitThreshold)} taxable income`],
    ['Tax-free allowance', pln(a.pitAllowance)], ['Linear PIT', percent(a.pitLinearRate)],
    ['Belka tax', percent(a.belkaRate)], ['Qualified IKZE exit tax', percent(a.ikzeExitRate)],
  ]
  return (
    <section className="card" aria-labelledby="assumptions-title">
      <h3 id="assumptions-title">Assumptions and notes to verify</h3>
      <dl className="grid gap-x-4 gap-y-1 sm:grid-cols-[auto_1fr]">
        {rows.map(([label, value]) => (<Fragment key={label}><dt className="muted">{label}</dt><dd>{value}</dd></Fragment>))}
      </dl>
      {a.notes.length > 0 && <ul className="list-disc pl-5">{a.notes.map(note => <li key={note}>{note}</li>)}</ul>}
      {a.verifyNotes.length > 0 && <ul className="list-disc pl-5">{a.verifyNotes.map(note => <li key={note}>{note}</li>)}</ul>}
      <small className="muted">Calculation engine: {engineVersion}</small>
    </section>
  )
}
