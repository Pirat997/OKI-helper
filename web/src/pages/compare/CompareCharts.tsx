import { useState } from 'react'
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, Rectangle, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import type { CompareRefundMode, ComparisonBreakEven, ComparisonEarlyExit, ComparisonOption, ComparisonResult, ComparisonSalarySensitivity } from '../../api'
import { REFUND_LABELS, percentDelta, pln, plnCompact, sameMoney, signedPercent, signedPln } from './format'
import IkzeThreshold from './IkzeThreshold'
import { distinctOptions, usesIkeForRefunds } from './strategies'

const axis = { stroke: '#64748b', tick: { fill: '#94a3b8', fontSize: 12 } }
const tooltipStyle = { background: '#171b24', border: '1px solid #343b4c', color: '#f1f5f9' }
const optionColors = { IKE: '#60a5fa', IKZE: '#fbbf24', Both: '#34d399', Brokerage: '#a5b4fc' }
type ChartOption = keyof typeof optionColors
type ChartProps = { result: ComparisonResult; refundMode: CompareRefundMode }
type WithdrawalPoint = { years: number; age: number; Brokerage: number } & Partial<Record<ChartOption, number>>
type OutcomePoint = { id: ChartOption; net: number }
const moneyDomain = ([min, max]: readonly [number, number]): [number, number] => [Math.min(min, 0), Math.max(max, 0)]
const moneyTooltip = (value: unknown) => typeof value === 'number' ? pln(value) : '—'
const optionLabel = (id: ChartOption) => id === 'Both' ? 'IKE + IKZE' : id
const modeColors: Record<CompareRefundMode, string> = { Brokerage: '#60a5fa', IKE: '#34d399', IKZE: '#c4b5fd', Spent: '#fbbf24' }
const markerColors = { income: '#f472b6', bracket: '#c4b5fd', breakEven: '#fb923c' }
const thresholdLabels: Record<string, string> = {
  Allowance: 'Tax-free allowance', UpperBracket: 'Upper PIT bracket', ZusCap: 'ZUS contribution cap', YoungReliefLimit: 'Under-26 relief limit',
}
const breakEvenReasons: Record<string, string> = {
  IkzeAlwaysWins: 'IKZE wins throughout the tested range.',
  IkeAlwaysWins: 'IKE wins throughout the tested range.',
  AlwaysTied: 'IKE and IKZE tie throughout the tested range.',
  NoExactTie: 'The winner changes without an exact tie in the tested range.',
  Multiple: 'There are multiple break-even points or ranges.',
  TieRange: 'There is a range of incomes where IKE and IKZE tie.',
}

function describeBreakEven(value: ComparisonBreakEven) {
  if (value.income != null) return `Break-even: about ${pln(value.income)}.`
  const reason = breakEvenReasons[value.reason] ?? 'No single break-even income in the tested range.'
  if (value.reason === 'AlwaysTied' || value.tieBands.length === 0) return reason
  const bands = value.tieBands.map(({ fromIncome, toIncome }) =>
    fromIncome === toIncome ? pln(fromIncome) : `${pln(fromIncome)} to ${pln(toIncome)}`)
  return `${reason} Approximate ${bands.length === 1 ? 'income' : 'incomes'}: ${bands.join('; ')}.`
}

function SalaryChart({ sensitivity, refundMode, showIkzeThreshold }: {
  sensitivity: ComparisonSalarySensitivity; refundMode: CompareRefundMode; showIkzeThreshold: boolean
}) {
  const [asPercent, setAsPercent] = useState(false)
  const { inputIncome, thresholds, modes } = sensitivity
  const mode = modes.find(mode => mode.refundMode === refundMode)
  const incomeLabel = sensitivity.incomeKind === 'MonthlyGrossSalary' ? 'Monthly gross salary' : 'Yearly taxable income'
  const points = (mode?.points ?? []).map(point => ({
    income: point.income, advantage: asPercent ? point.advantagePercent : point.advantage,
  })).sort((a, b) => a.income - b.income)
  const breakEven = mode?.breakEven
  const breakEvens = !breakEven || breakEven.reason === 'AlwaysTied' ? []
    : breakEven.income != null ? [breakEven.income]
    : [...new Set(breakEven.tieBands.flatMap(band => [band.fromIncome, band.toIncome]))]
  const bracketIncomes = [...new Set(thresholds.map(t => t.income))]
  const inputPoint = mode?.points.find(point => point.income === inputIncome)
  const showChart = points.some(point => point.advantage != null)
  return (
    <section className="card" id="salary-sensitivity" aria-labelledby="salary-sensitivity-title">
      <h3 id="salary-sensitivity-title">Income sensitivity: IKZE minus IKE</h3>
      <p className="muted">
        {REFUND_LABELS[refundMode]}. Positive values favor IKZE; negative values favor IKE. Percentages are relative to IKE’s net retirement value.
        The horizontal axis is {incomeLabel.toLowerCase()} (PLN). The vertical axis is the advantage in {asPercent ? '%' : 'PLN'}.
      </p>
      <label className="compare-inline no-print">
        Show advantage in
        <select value={asPercent ? 'percent' : 'pln'} onChange={event => setAsPercent(event.target.value === 'percent')}>
          <option value="pln">PLN</option>
          <option value="percent">Percent</option>
        </select>
      </label>
      {showChart ? (
        <div className="compare-chart">
          <ResponsiveContainer width="100%" height={250} minWidth={0}>
            <LineChart data={points} margin={{ top: 10, right: 20, bottom: 4 }} aria-label="IKZE minus IKE across income levels">
              <CartesianGrid stroke="#272d3a" />
              <XAxis {...axis} type="number" dataKey="income" domain={[sensitivity.minIncome, sensitivity.maxIncome]} tickFormatter={plnCompact} />
              <YAxis {...axis} tickFormatter={asPercent ? percentDelta : plnCompact} />
              <Tooltip contentStyle={tooltipStyle} formatter={value => typeof value === 'number' ? (asPercent ? signedPercent(value) : signedPln(value)) : '—'}
                labelFormatter={value => typeof value === 'number' ? `${incomeLabel}: ${pln(value)}` : ''} />
              <Legend />
              <ReferenceLine y={0} stroke="#94a3b8" />
              {bracketIncomes.map(income => <ReferenceLine key={income} x={income} stroke={markerColors.bracket} strokeDasharray="2 4" />)}
              {breakEvens.map(income => <ReferenceLine key={income} x={income} stroke={markerColors.breakEven} strokeDasharray="5 3" />)}
              <ReferenceLine x={inputIncome} stroke={markerColors.income} strokeWidth={2} />
              <Line name={REFUND_LABELS[refundMode]} dataKey="advantage" stroke={modeColors[refundMode]}
                strokeWidth={2} dot={false} connectNulls isAnimationActive={false} />
            </LineChart>
          </ResponsiveContainer>
        </div>
      ) : <p className="muted">No {asPercent ? 'percentage ' : ''}advantage values are available in this range.</p>}
      <div className="grid gap-3 md:grid-cols-2">
        <div>
          <h4><span aria-hidden="true" className="compare-marker" style={{ color: markerColors.income }}>│</span> Your income: {pln(inputIncome)}</h4>
          {inputPoint && <p>{signedPln(inputPoint.advantage)} ({signedPercent(inputPoint.advantagePercent)})</p>}
          {thresholds.length > 0 && (
            <>
              <h4><span aria-hidden="true" className="compare-marker" style={{ color: markerColors.bracket }}>┊</span> Tax thresholds</h4>
              <ul className="list-disc pl-5">
                {thresholds.map((t, i) => <li key={`${t.kind}-${t.fromAge}-${i}`}>
                  {thresholdLabels[t.kind] ?? t.kind}: {pln(t.income)}
                  {' '}({t.fromAge === t.toAge ? `age ${t.fromAge}` : `ages ${t.fromAge}–${t.toAge}`})
                </li>)}
              </ul>
            </>
          )}
        </div>
        {breakEven && <div>
          <h4><span aria-hidden="true" className="compare-marker" style={{ color: markerColors.breakEven }}>╎</span> Break-even</h4>
          <p>{describeBreakEven(breakEven)}</p>
        </div>}
      </div>
      {showIkzeThreshold && <IkzeThreshold sensitivity={sensitivity} bands={mode?.ikzeRecommendationBands} />}
    </section>
  )
}

export function OutcomeChart({ result, refundMode }: ChartProps) {
  const options = distinctOptions(result, refundMode)
  const points: OutcomePoint[] = options.map(({ id, net }) => ({ id, net }))
  points.push({ id: 'Brokerage', net: result.brokerageNet })
  const maxNet = Math.max(...points.map(point => point.net))
  const leaders = points.filter(point => sameMoney(point.net, maxNet))
  const leadingId = leaders.length === 1 ? leaders[0].id : undefined

  return (
    <section className="card" aria-labelledby="outcome-chart-title">
      <h3 id="outcome-chart-title">How much could you have at retirement?</h3>
      <p className="muted" id="outcome-chart-caption">
        {REFUND_LABELS[refundMode]}. Projected value after taxes (PLN) using the same contribution budget.
        {options.some(usesIkeForRefunds) && ' The IKZE scenario uses IKE for eligible refunds only.'}
        {leadingId && ` ★ marks the highest projected value across all scenarios: ${optionLabel(leadingId)}.`}
      </p>
      <div className="compare-chart">
        <ResponsiveContainer width="100%" height={206} minWidth={0}>
          <BarChart data={points} layout="vertical" margin={{ top: 4, right: 16, bottom: 4, left: 0 }}
            aria-label="Net retirement value by option" aria-describedby="outcome-chart-caption">
            <CartesianGrid stroke="#272d3a" horizontal={false} />
            <XAxis {...axis} type="number" domain={moneyDomain} tickCount={4} minTickGap={16} tickFormatter={plnCompact} />
            <YAxis {...axis} type="category" dataKey="id" width={94} interval={0} tickLine={false}
              tickFormatter={(id: ChartOption) => `${optionLabel(id)}${id === leadingId ? ' ★' : ''}`} />
            <Tooltip formatter={moneyTooltip} labelFormatter={id => typeof id === 'string' && id === 'Both' ? optionLabel(id) : id}
              contentStyle={tooltipStyle} itemStyle={{ color: tooltipStyle.color }} cursor={{ fill: '#94a3b8', opacity: 0.1 }} />
            <ReferenceLine x={0} stroke="#94a3b8" />
            <Bar dataKey="net" name="After tax" maxBarSize={24} isAnimationActive={false}
              shape={({ x, y, width, height, payload }) => {
                const { id } = payload as OutcomePoint
                return <Rectangle x={x} y={y} width={width} height={height} fill={optionColors[id]}
                  stroke={id === leadingId ? '#f8fafc' : undefined} strokeWidth={id === leadingId ? 2 : undefined} />
              }} />
          </BarChart>
        </ResponsiveContainer>
      </div>
      <ul className="sr-only" aria-label="Net retirement values in PLN">
        {points.map(({ id, net }) => <li key={id}>{optionLabel(id)}: {pln(net)}{id === leadingId && ' (projected leader)'}</li>)}
      </ul>
    </section>
  )
}

function EarlyWithdrawalChart({ rows, refundMode, ids }: {
  rows: ComparisonEarlyExit[]; refundMode: CompareRefundMode; ids: ChartOption[]
}) {
  const byHorizon = new Map<number, WithdrawalPoint>()
  for (const row of rows) {
    if (row.refundMode !== refundMode || !ids.includes(row.id)) continue
    const point = byHorizon.get(row.years) ?? { years: row.years, age: row.age, Brokerage: row.brokerageNet }
    point[row.id] = row.net
    byHorizon.set(row.years, point)
  }
  const points = [...byHorizon.values()].sort((a, b) => a.years - b.years)
  if (points.length === 0) return null

  return (
    <section className="card" aria-labelledby="withdrawal-chart-title">
      <h3 id="withdrawal-chart-title">How much could you withdraw early?</h3>
      <p className="muted" id="withdrawal-chart-caption">
        {REFUND_LABELS[refundMode]}. Amount left in PLN if you cash out everything after the indicated number of years,
        including any taxes due. See <a href="#early-withdrawal-title">the withdrawal table</a> for exact values and exit taxes.
      </p>
      <div className="compare-chart">
        <ResponsiveContainer width="100%" height={230} minWidth={0}>
          <BarChart data={points} margin={{ top: 8, right: 12, bottom: 0, left: 0 }}
            aria-label="After-tax withdrawal amounts by years invested" aria-describedby="withdrawal-chart-caption">
            <CartesianGrid stroke="#272d3a" vertical={false} />
            <XAxis {...axis} dataKey="years" interval={0} tickFormatter={years => `${years} yr`} />
            <YAxis {...axis} width={52} domain={moneyDomain} tickCount={5} tickFormatter={plnCompact} />
            <Tooltip formatter={moneyTooltip} contentStyle={tooltipStyle} cursor={{ fill: '#94a3b8', opacity: 0.1 }}
              labelFormatter={years => {
                const point = points.find(point => point.years === Number(years))
                return point ? `After ${point.years} years (age ${point.age})` : ''
              }} />
            <Legend wrapperStyle={{ fontSize: 12 }} />
            <ReferenceLine y={0} stroke="#94a3b8" />
            {ids.map(id => (
              <Bar key={id} dataKey={id} name={optionLabel(id)} fill={optionColors[id]} maxBarSize={26} isAnimationActive={false} />
            ))}
          </BarChart>
        </ResponsiveContainer>
      </div>
    </section>
  )
}

function GrowthChart({ options, refundMode, ids }: {
  options: ComparisonOption[]; refundMode: CompareRefundMode; ids: ChartOption[]
}) {
  const pointsByAge = new Map<number, { age: number; Brokerage: number } & Partial<Record<ChartOption, number>>>()
  for (const option of options) {
    for (const year of option.years) {
      const point = pointsByAge.get(year.age) ?? { age: year.age, Brokerage: year.brokerageNet }
      point[option.id] = year.net
      pointsByAge.set(year.age, point)
    }
  }
  const points = [...pointsByAge.values()].sort((a, b) => a.age - b.age)
  if (points.length === 0) return null
  return (
    <section className="card" aria-labelledby="growth-title">
      <h3 id="growth-title">Growth over time</h3>
      <p className="muted">{REFUND_LABELS[refundMode]}. Net in PLN if you liquidate at each age, including any early-exit tax.</p>
      <div className="compare-chart">
        <ResponsiveContainer width="100%" height={220} minWidth={0}>
          <LineChart data={points} margin={{ top: 10, right: 20, bottom: 4 }} aria-label="Net account values by age">
            <CartesianGrid stroke="#272d3a" />
            <XAxis {...axis} dataKey="age" />
            <YAxis {...axis} tickFormatter={plnCompact} />
            <Tooltip formatter={value => typeof value === 'number' ? pln(value) : '—'} labelFormatter={age => `Age ${age}`} contentStyle={tooltipStyle} />
            <Legend />
            {ids.map(id => (
              <Line key={id} dataKey={id} name={optionLabel(id)} stroke={optionColors[id]} strokeWidth={2}
                strokeDasharray={id === 'Brokerage' ? '4 3' : undefined} dot={points.length === 1} isAnimationActive={false} />
            ))}
          </LineChart>
        </ResponsiveContainer>
      </div>
    </section>
  )
}

export default function CompareCharts({ result, refundMode, showIkzeThreshold }: ChartProps & { showIkzeThreshold: boolean }) {
  const options = distinctOptions(result, refundMode)
  const ids: ChartOption[] = [...options.map(option => option.id), 'Brokerage']
  return <>
    <SalaryChart sensitivity={result.salarySensitivity} refundMode={refundMode} showIkzeThreshold={showIkzeThreshold} />
    <GrowthChart options={options} refundMode={refundMode} ids={ids} />
    <EarlyWithdrawalChart rows={result.earlyExit} refundMode={refundMode} ids={ids} />
  </>
}
