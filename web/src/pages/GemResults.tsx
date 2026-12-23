import { useState, type FormEvent } from 'react'
import { useMutation } from '@tanstack/react-query'
import { Area, AreaChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import type { GemBacktestInput, GemBacktestResult, GemSignal } from '../api'

export const fmt = (n: number, digits = 2) => n.toLocaleString('pl-PL', { minimumFractionDigits: digits, maximumFractionDigits: digits })
export const pct = (n: number, digits = 2) => `${n >= 0 ? '+' : ''}${fmt(n, digits)}%`

export function HistoryTable({ signals }: { signals?: GemSignal[] }) {
  if (!signals?.length) return null
  return (
    <div className="card mt-4 overflow-x-auto">
      <h3>Signal history</h3>
      <table>
        <thead><tr><th>Month</th><th>US return</th><th>Ex-US return</th><th>Bonds return</th><th>Signal</th></tr></thead>
        <tbody>
          {[...signals].reverse().map((s) => (
            <tr key={s.date}>
              <td>{s.date}</td><td>{pct(s.equityUsReturn * 100)}</td><td>{pct(s.equityExUsReturn * 100)}</td>
              <td>{pct(s.bondsReturn * 100)}</td><td>{s.signal}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

export function BacktestCard({ runBacktest, publicMode = false }: {
  runBacktest: (input: GemBacktestInput) => Promise<GemBacktestResult>
  publicMode?: boolean
}) {
  const [months, setMonths] = useState('')
  const [costBps, setCostBps] = useState('10')
  const backtest = useMutation({ mutationFn: runBacktest })

  const run = (event: FormEvent) => {
    event.preventDefault()
    backtest.mutate({ months: months ? Number(months) : null, costBps: Number(costBps) })
  }

  return (
    <div className="card mt-4">
      <h3>Backtest</h3>
      <p className="muted">
        See how the strategy would have performed over the available monthly history. Each month uses only the
        signal known at the previous close, and costs are applied when the holding changes. The benchmark is a
        monthly-rebalanced 50/50 US/ex-US equity blend. Past performance does not predict future results.
      </p>
      <form className="flex flex-wrap items-end gap-3" onSubmit={run}>
        <label>Months of history <span className="muted">(blank = all available)</span>
          <input type="number" min={1} max={publicMode ? 60 : undefined} value={months}
            disabled={backtest.isPending} onChange={(e) => { setMonths(e.target.value); backtest.reset() }} />
        </label>
        <label>Round-trip cost (bps)
          <input type="number" min={0} max={publicMode ? 1000 : undefined} step="any" value={costBps}
            disabled={backtest.isPending} onChange={(e) => { setCostBps(e.target.value); backtest.reset() }} />
        </label>
        <button type="submit" disabled={backtest.isPending}>Run backtest</button>
      </form>
      {backtest.isPending && <p role="status">Running backtest…</p>}
      {backtest.isError && <p role="alert" className="error">Could not run backtest: {backtest.error.message}</p>}
      {backtest.data && <BacktestResults result={backtest.data} />}
    </div>
  )
}

function BacktestResults({ result: { strategy, benchmark, curve } }: { result: GemBacktestResult }) {
  return (
    <>
      <div className="mt-3 grid grid-cols-2 gap-4 sm:grid-cols-4">
        <Stat label="Strategy CAGR" value={pct(strategy.cagrPercent)} />
        <Stat label="Strategy max drawdown" value={pct(strategy.maxDrawdownPercent)} />
        <Stat label="Strategy volatility" value={pct(strategy.volatilityPercent)} />
        <Stat label="Strategy Sharpe" value={fmt(strategy.sharpeRatio)} />
        <Stat label="Benchmark CAGR" value={pct(benchmark.cagrPercent)} />
        <Stat label="Benchmark max drawdown" value={pct(benchmark.maxDrawdownPercent)} />
        <Stat label="Benchmark volatility" value={pct(benchmark.volatilityPercent)} />
        <Stat label="Benchmark Sharpe" value={fmt(benchmark.sharpeRatio)} />
      </div>
      <div className="chart mt-4">
        <ResponsiveContainer width="100%" height={340}>
          <AreaChart data={curve}>
            <CartesianGrid stroke="#272d3a" vertical={false} />
            <XAxis dataKey="date" stroke="#8b93a5" minTickGap={50} />
            <YAxis stroke="#8b93a5" domain={['auto', 'auto']} width={60} />
            <Tooltip contentStyle={{ background: '#171b24', border: '1px solid #272d3a' }} />
            <Legend />
            <Area type="monotone" dataKey="strategyValue" name="GEM strategy" stroke="#8ea2ff" fill="#8ea2ff" fillOpacity={0.15} dot={false} />
            <Area type="monotone" dataKey="benchmarkValue" name="50/50 equity benchmark" stroke="#8b93a5" fill="#8b93a5" fillOpacity={0.05} dot={false} />
          </AreaChart>
        </ResponsiveContainer>
      </div>
    </>
  )
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <div className="muted text-sm">{label}</div>
      <div className="text-lg font-semibold">{value}</div>
    </div>
  )
}
