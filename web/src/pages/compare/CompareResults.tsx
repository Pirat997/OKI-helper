import { useState, type CSSProperties, type ReactNode } from 'react'
import type { CompareAssumptions, CompareStrategy, RetirementCompareResult } from '../../api'
import { displayName, findStrategy, headlineStrategies, horizonLabel, isEarlyTaxed, retirementHorizon } from './model'
import { pct, pct1, pln, splitText, strategyColor, strategyLabel } from './format'
import Term from './Term'

const TOL_MONEY = 0.5
const TOL_RATE = 1e-6

// Indexes holding the best (highest) value; none when every value is equal so ties don't look like wins.
function bestIndexes(values: (number | null)[], tol: number): Set<number> {
  const nums = values.filter((v): v is number => v != null)
  if (nums.length < 2) return new Set()
  const max = Math.max(...nums)
  if (nums.every(v => max - v <= tol)) return new Set()
  return new Set(values.flatMap((v, i) => (v != null && max - v <= tol ? [i] : [])))
}

const Dot = ({ id }: { id: string }) => (
  <span aria-hidden className="compare-dot mr-1 inline-block h-2.5 w-2.5 rounded-full align-baseline" style={{ '--dot': strategyColor(id) } as CSSProperties} />
)
const bestCell = 'bg-emerald-900/40 font-semibold text-emerald-300 compare-best'

export function Hero({ result }: { result: RetirementCompareResult }) {
  const rec = findStrategy(result, result.recommendedId)
  const best = findStrategy(result, result.bestSingleId)
  const ranking = result.rankings[result.rankings.length - 1]
  if (!rec || !ranking) return null
  const h = retirementHorizon(rec)
  const deltaOf = (versus: string) => ranking.explanation.deltas.find(d => d.versus === versus)
  const second = deltaOf('second')
  const brokerage = deltaOf('brokerage')
  const bestSingleDiff = best ? h.finalNet - retirementHorizon(best).finalNet : null
  const recIsSingle = rec.id === result.bestSingleId
  const extra = (d: number) => (Math.abs(d) < 1 ? 'No difference' : `${d > 0 ? '+' : ''}${pln(d)}`)

  return (
    <section className="card" aria-labelledby="hero-title">
      <p className="muted">Recommended for you</p>
      <h3 id="hero-title" className="flex items-center">
        <Dot id={rec.id} />{strategyLabel(rec.id)}
      </h3>
      <p>
        Yearly split: <strong>{splitText(rec.yearlySplit)}</strong>
        {rec.fillOrder ? <span className="muted"> ({rec.fillOrder})</span> : null}
      </p>
      <p>
        After {h.years} years (age {h.exitAge}) you would have <strong>{pln(h.finalNet)}</strong> after tax, from {pln(h.contributions)} of your own money.
      </p>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="rounded border border-line p-3">
          <div className="muted">Extra vs #2{second ? ` (${strategyLabel(second.strategyId)})` : ''}</div>
          <strong>{second ? extra(second.difference) : '—'}</strong>
          {second?.differencePercent != null && <small className="muted"> {pct1(second.differencePercent / 100)}</small>}
        </div>
        <div className="rounded border border-line p-3">
          <div className="muted">Extra vs best single account{best ? ` (${best.id})` : ''}</div>
          <strong>{recIsSingle ? 'It is the best single account' : bestSingleDiff != null ? extra(bestSingleDiff) : '—'}</strong>
        </div>
        <div className="rounded border border-line p-3">
          <div className="muted">Extra vs plain brokerage</div>
          <strong>{brokerage ? extra(brokerage.difference) : '—'}</strong>
          {brokerage?.differencePercent != null && <small className="muted"> {pct1(brokerage.differencePercent / 100)}</small>}
        </div>
      </div>
      {!recIsSingle && best && (
        <p className="muted">Best single account: {best.id} with {pln(retirementHorizon(best).finalNet)} at retirement.</p>
      )}
    </section>
  )
}

function Cell({ s, i, text, best }: { s: CompareStrategy; i?: number; text: string; best: boolean }) {
  const early = i != null && isEarlyTaxed(s.horizons[i])
  return (
    <td className={best ? bestCell : undefined}>
      {text}
      {early && <small className="ml-1 text-red-400" title="At least one account is taxed as an early withdrawal at this horizon">early – taxed</small>}
    </td>
  )
}

export function ComparisonTable({ result }: { result: RetirementCompareResult }) {
  const [showAll, setShowAll] = useState(false)
  const columns = showAll ? result.strategies : headlineStrategies(result)
  const last = result.horizons.length - 1
  const a = result.assumptions

  const rows: { key: string; label: ReactNode; values: (s: CompareStrategy) => number | null; fmt: (n: number | null) => string; tol: number; horizon?: number; highlight: boolean }[] = [
    { key: 'contributions', label: 'Contributions', values: s => retirementHorizon(s).contributions, fmt: pln, tol: TOL_MONEY, highlight: false },
    { key: 'tax-benefit', label: <Term id="refund" assumptions={a}>Tax benefits</Term>, values: s => retirementHorizon(s).taxBenefit, fmt: pln, tol: TOL_MONEY, highlight: true },
    ...result.horizons.map((years, i) => {
      const exitAge = columns[0].horizons[i].exitAge
      return {
        key: `value-${years}`,
        label: i === last ? `Value at retirement (age ${exitAge})` : `Value after ${years} years (age ${exitAge})`,
        values: (s: CompareStrategy) => s.horizons[i].finalNet,
        fmt: pln,
        tol: TOL_MONEY,
        horizon: i,
        highlight: true,
      }
    }),
    { key: 'effective-return', label: <Term id="effective-return" assumptions={a}>Effective return</Term>, values: s => retirementHorizon(s).effectiveReturn, fmt: pct, tol: TOL_RATE, highlight: true },
  ]

  return (
    <section className="card" aria-labelledby="table-title">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 id="table-title">Comparison</h4>
        <label className="no-print flex items-center gap-2">
          <input type="checkbox" checked={showAll} onChange={e => setShowAll(e.target.checked)} /> Show all 7 strategies
        </label>
      </div>
      <div className="overflow-x-auto">
        <table aria-label="Strategy comparison">
          <thead>
            <tr>
              <th scope="col"><span className="sr-only">Metric</span></th>
              {columns.map(s => <th scope="col" key={s.id}><Dot id={s.id} />{displayName(result, s.id)}</th>)}
            </tr>
          </thead>
          <tbody>
            {rows.map(row => {
              const vals = columns.map(row.values)
              const best = row.highlight ? bestIndexes(vals, row.tol) : new Set<number>()
              return (
                <tr key={row.key}>
                  <th scope="row">{row.label}</th>
                  {columns.map((s, i) => <Cell key={s.id} s={s} i={row.horizon} text={row.fmt(vals[i])} best={best.has(i)} />)}
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      <p className="muted">Best value in each row is highlighted. ★ marks the recommended strategy. All strategies invest the same yearly total.</p>
    </section>
  )
}

export function RankedStrategies({ result }: { result: RetirementCompareResult }) {
  const [index, setIndex] = useState(result.rankings.length - 1)
  const ranking = result.rankings[Math.min(index, result.rankings.length - 1)]
  const { explanation } = ranking
  const top = ranking.ranking[0]?.finalNet ?? 0
  const lines = [...new Set(explanation.lines.filter(l => l !== explanation.headline))]
  const extraFactors = explanation.factors.filter(f => !explanation.lines.includes(f))
  const extraNotes = explanation.earlyWithdrawalNotes.filter(n => !explanation.lines.includes(n))

  return (
    <section className="card" aria-labelledby="ranking-title">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 id="ranking-title">All 7 strategies, ranked</h4>
        <label className="no-print flex items-center gap-2">Horizon
          <select value={index} onChange={e => setIndex(Number(e.target.value))}>
            {result.rankings.map((r, i) => (
              <option key={r.years} value={i}>{horizonLabel(r.years, r.exitAge, i === result.rankings.length - 1)}</option>
            ))}
          </select>
        </label>
      </div>
      <p className="muted print-only">Horizon: {horizonLabel(ranking.years, ranking.exitAge, index === result.rankings.length - 1)}</p>
      <ol aria-label="Ranking">
        {ranking.ranking.map(r => (
          <li key={r.id} className="flex flex-wrap items-baseline justify-between gap-2 border-b border-line py-1">
            <span><strong>{r.rank}.</strong> <Dot id={r.id} />{strategyLabel(r.id)}{r.id === result.recommendedId ? ' ★' : ''}</span>
            <span>{pln(r.finalNet)} <small className="muted">{r.rank === 1 ? 'best' : pln(r.finalNet - top)}</small></span>
          </li>
        ))}
      </ol>
      <h5>Why</h5>
      <p><strong>{explanation.headline}</strong></p>
      <ul className="list-disc pl-5">{lines.map(l => <li key={l}>{l}</li>)}</ul>
      {extraFactors.length > 0 && (<><h5>Main factors</h5><ul className="list-disc pl-5">{extraFactors.map(f => <li key={f}>{f}</li>)}</ul></>)}
      {extraNotes.length > 0 && (<><h5>If you withdraw early</h5><ul className="list-disc pl-5">{extraNotes.map(f => <li key={f}>{f}</li>)}</ul></>)}
    </section>
  )
}

export function SensitivityTable({ result }: { result: RetirementCompareResult }) {
  const ids = result.strategies.map(s => s.id)
  return (
    <section className="card" aria-labelledby="sens-title">
      <h4 id="sens-title">Sensitivity to the expected return</h4>
      <p className="muted">Net value at retirement for other annual returns. The winner can change with the return.</p>
      <div className="overflow-x-auto">
        <table aria-label="Return sensitivity">
          <thead>
            <tr>
              <th scope="col">Return</th><th scope="col">Winner</th>
              {ids.map(id => <th scope="col" key={id}><Dot id={id} />{strategyLabel(id)}</th>)}
            </tr>
          </thead>
          <tbody>
            {result.sensitivity.map(row => {
              const vals = ids.map(id => row.values.find(v => v.id === id)?.finalNet ?? null)
              const best = bestIndexes(vals, TOL_MONEY)
              return (
                <tr key={row.rate}>
                  <th scope="row">{pct(row.rate)}{row.isRequested ? ' (yours)' : ''}</th>
                  <td><strong>{strategyLabel(row.winnerId)}</strong></td>
                  {vals.map((v, i) => <td key={ids[i]} className={best.has(i) ? bestCell : undefined}>{pln(v)}</td>)}
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
    </section>
  )
}

export function Assumptions({ assumptions: a, engineVersion }: { assumptions: CompareAssumptions; engineVersion: string }) {
  const item = (label: string, value: string) => (<><dt className="muted">{label}</dt><dd>{value}</dd></>)
  return (
    <section className="card" aria-labelledby="assumptions-title">
      <h4 id="assumptions-title">Assumptions used (tax year {a.taxYear})</h4>
      <dl className="grid gap-x-4 gap-y-1 sm:grid-cols-[auto_1fr]">
        {item('Yearly total invested', pln(a.yearlyTotal))}
        {item('IKE yearly cap used / limit', `${pln(a.ikeYearlyCap)} / ${pln(a.ikeLimit)}`)}
        {item('IKZE yearly cap used / limit', `${pln(a.ikzeYearlyCap)} / ${pln(a.ikzeLimit)}`)}
        {item('OKI asset tax', `${pct(a.okiTaxRate)} above ${pln(a.okiLimit)} (provisional)`)}
        {item('PIT scale', `${pct(a.pitLowerRate)} up to ${pln(a.pitThreshold)}, ${pct(a.pitUpperRate)} above; allowance ${pln(a.pitAllowance)}`)}
        {item('Linear tax', pct(a.pitLinearRate))}
        {item('Belka tax', pct(a.belkaRate))}
        {item('IKZE qualified exit tax', pct(a.ikzeExitRate))}
      </dl>
      <h5>Notes — please verify</h5>
      <ul className="list-disc pl-5">{a.notes.map(n => <li key={n}>{n}</li>)}</ul>
      <small className="muted">Engine {engineVersion}</small>
    </section>
  )
}
