import type { ReactNode } from 'react'
import {
  Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis,
} from 'recharts'
import type { RetirementCompareResult } from '../../api'
import { plnCompact, pln, STACK_COLORS, strategyColor } from './format'
import { displayName, headlineStrategies, horizonLabel, isEarlyTaxed, retirementHorizon } from './model'

const axis = { stroke: '#64748b', tick: { fill: '#94a3b8', fontSize: 12 } }
const tooltipStyle = { contentStyle: { background: '#0f172a', border: '1px solid #334155' }, labelStyle: { color: '#e2e8f0' } }
const tooltipFmt = (v: unknown) => pln(typeof v === 'number' ? v : Number(v))

function ChartCard({ title, caption, children }: { title: string; caption?: string; children: ReactNode }) {
  return (
    <section className="card compare-chart">
      <h4>{title}</h4>
      <div className="h-72 w-full">{children}</div>
      {caption && <p className="muted">{caption}</p>}
    </section>
  )
}

export default function CompareCharts({ result }: { result: RetirementCompareResult }) {
  const strategies = headlineStrategies(result)
  const lastIndex = result.horizons.length - 1

  const growth = new Map<number, Record<string, number>>()
  for (const s of strategies) {
    for (const p of s.series) {
      const row = growth.get(p.age) ?? { age: p.age }
      row[s.id] = p.net
      growth.set(p.age, row)
    }
  }
  const growthData = [...growth.values()].sort((a, b) => a.age - b.age)

  const earlyAges = new Set<number>()
  result.horizons.forEach((_, i) => {
    const early = strategies.some(s => isEarlyTaxed(s.horizons[i]))
    if (early && i < lastIndex) earlyAges.add(strategies[0].horizons[i].exitAge)
  })

  const horizonData = result.horizons.map((years, i) => {
    const h0 = strategies[0].horizons[i]
    const early = strategies.some(s => isEarlyTaxed(s.horizons[i]))
    const row: Record<string, number | string> = {
      label: `${horizonLabel(years, h0.exitAge, i === lastIndex)}${early ? ' – early, taxed' : ''}`,
    }
    for (const s of strategies) row[s.id] = s.horizons[i].finalNet
    return row
  })

  const stackData = strategies.map(s => {
    const h = retirementHorizon(s)
    return { name: displayName(result, s.id), contributions: h.contributions, taxBenefit: h.taxBenefit, growth: h.growth }
  })

  return (
    <div className="grid gap-4 lg:grid-cols-2" aria-label="Charts">
      <ChartCard
        title="Value if withdrawn at each age"
        caption="Net value after tax if you withdrew in that year. Dashed lines mark early exits where at least one account is taxed as an early withdrawal."
      >
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={growthData} margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
            <CartesianGrid stroke="#334155" strokeDasharray="3 3" />
            <XAxis dataKey="age" {...axis} />
            <YAxis {...axis} tickFormatter={plnCompact} width={56} />
            <Tooltip {...tooltipStyle} formatter={tooltipFmt} labelFormatter={a => `Age ${a}`} />
            <Legend />
            {[...earlyAges].map(age => (
              <ReferenceLine key={age} x={age} stroke="#ef4444" strokeDasharray="4 4" />
            ))}
            {strategies.map(s => (
              <Line key={s.id} type="monotone" dataKey={s.id} name={displayName(result, s.id)} stroke={strategyColor(s.id)} strokeWidth={2} dot={false} isAnimationActive={false} />
            ))}
          </LineChart>
        </ResponsiveContainer>
      </ChartCard>

      <ChartCard title="Final wealth by horizon" caption="Net value after all taxes. Early exits are labelled “early, taxed”.">
        <ResponsiveContainer width="100%" height="100%">
          <BarChart data={horizonData} margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
            <CartesianGrid stroke="#334155" strokeDasharray="3 3" />
            <XAxis dataKey="label" {...axis} interval={0} />
            <YAxis {...axis} tickFormatter={plnCompact} width={56} />
            <Tooltip {...tooltipStyle} formatter={tooltipFmt} />
            <Legend />
            {strategies.map(s => (
              <Bar key={s.id} dataKey={s.id} name={displayName(result, s.id)} fill={strategyColor(s.id)} isAnimationActive={false} />
            ))}
          </BarChart>
        </ResponsiveContainer>
      </ChartCard>

      <div className="lg:col-span-2">
        <ChartCard
          title="At retirement: contributions, tax benefit and growth"
          caption="Taxes paid at exit and during the period are deducted from this total to reach the final net value."
        >
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={stackData} margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
              <CartesianGrid stroke="#334155" strokeDasharray="3 3" />
              <XAxis dataKey="name" {...axis} interval={0} />
              <YAxis {...axis} tickFormatter={plnCompact} width={56} />
              <Tooltip {...tooltipStyle} formatter={tooltipFmt} />
              <Legend />
              <Bar dataKey="contributions" name="Contributions" stackId="a" fill={STACK_COLORS.contributions} isAnimationActive={false} />
              <Bar dataKey="taxBenefit" name="Tax benefit" stackId="a" fill={STACK_COLORS.taxBenefit} isAnimationActive={false} />
              <Bar dataKey="growth" name="Growth" stackId="a" fill={STACK_COLORS.growth} isAnimationActive={false} />
            </BarChart>
          </ResponsiveContainer>
        </ChartCard>
      </div>
    </div>
  )
}
