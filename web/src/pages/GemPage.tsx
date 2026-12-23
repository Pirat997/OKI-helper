import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Area, AreaChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { ApiError, api, type GemConfigInput } from '../api'
import InstrumentPicker from '../InstrumentPicker'

const fmt = (n: number, digits = 2) => n.toLocaleString('pl-PL', { minimumFractionDigits: digits, maximumFractionDigits: digits })
const pct = (n: number, digits = 2) => `${n >= 0 ? '+' : ''}${fmt(n, digits)}%`

export default function GemPage() {
  const qc = useQueryClient()
  const config = useQuery({ queryKey: ['gem-config'], queryFn: api.gemConfig, retry: false })
  const hasConfig = config.isSuccess
  const status = useQuery({ queryKey: ['gem-status'], queryFn: api.gemStatus, enabled: hasConfig, retry: false })
  const history = useQuery({ queryKey: ['gem-history'], queryFn: () => api.gemHistory(60), enabled: hasConfig, retry: false })

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: ['gem-config'] })
    qc.invalidateQueries({ queryKey: ['gem-status'] })
    qc.invalidateQueries({ queryKey: ['gem-history'] })
  }

  const configMissing = config.isError && config.error instanceof ApiError && config.error.status === 404

  return (
    <div className="p-6">
      <h2>GEM strategy</h2>
      <p className="muted">
        Global Equities Momentum: each month, hold whichever of US or ex-US equities had the stronger trailing total
        return (relative momentum), but only if it also beat the bonds/T-bill/cash proxy (absolute momentum) —
        otherwise hold the safe asset. This is an educational signal, not financial advice; verify your instrument
        choices and review the suggestion yourself before trading.
      </p>

      <ConfigForm current={hasConfig ? config.data : null} missing={configMissing} onSaved={invalidate} />

      {hasConfig && (
        <>
          <StatusCard loading={status.isLoading} data={status.data} />
          <HistoryTable loading={history.isLoading} signals={history.data} />
          <BacktestCard />
        </>
      )}
    </div>
  )
}

function ConfigForm({ current, missing, onSaved }: { current: { equityUsInstrumentId: number; equityExUsInstrumentId: number; bondsInstrumentId: number; lookbackMonths: number; skipMostRecentMonth: boolean; rebalanceDay: number } | null; missing: boolean; onSaved: () => void }) {
  const empty: GemConfigInput = { equityUsInstrumentId: 0, equityExUsInstrumentId: 0, bondsInstrumentId: 0, lookbackMonths: 12, skipMostRecentMonth: false, rebalanceDay: 1 }
  const [form, setForm] = useState<GemConfigInput>(current ?? empty)
  const [error, setError] = useState('')
  const save = useMutation({
    mutationFn: api.saveGemConfig,
    onSuccess: () => { setError(''); onSaved() },
    onError: (e: Error) => setError(e.message),
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (!form.equityUsInstrumentId || !form.equityExUsInstrumentId || !form.bondsInstrumentId) {
      setError('Choose an instrument for each of the three slots.')
      return
    }
    save.mutate(form)
  }

  return (
    <details className="card mt-4" open={missing || !current}>
      <summary className="cursor-pointer font-semibold">Configuration {current ? '(saved)' : '(not set up yet)'}</summary>
      <form className="mt-3 flex flex-col gap-3" onSubmit={submit}>
        <label>US equities (e.g. CSPX/SXR8)
          <InstrumentPicker value={form.equityUsInstrumentId ? String(form.equityUsInstrumentId) : ''} label=""
            onChange={(id) => setForm((f) => ({ ...f, equityUsInstrumentId: Number(id) }))} />
        </label>
        <label>Ex-US equities (e.g. EXUS/IWDA-ex)
          <InstrumentPicker value={form.equityExUsInstrumentId ? String(form.equityExUsInstrumentId) : ''} label=""
            onChange={(id) => setForm((f) => ({ ...f, equityExUsInstrumentId: Number(id) }))} />
        </label>
        <label>Bonds / T-bill / cash proxy (e.g. IBTA/EUNH)
          <InstrumentPicker value={form.bondsInstrumentId ? String(form.bondsInstrumentId) : ''} label=""
            onChange={(id) => setForm((f) => ({ ...f, bondsInstrumentId: Number(id) }))} />
        </label>
        <label>Lookback months
          <input type="number" min={1} max={36} required value={form.lookbackMonths}
            onChange={(e) => setForm((f) => ({ ...f, lookbackMonths: Number(e.target.value) }))} />
        </label>
        <label className="flex items-center gap-2">
          <input type="checkbox" checked={form.skipMostRecentMonth}
            onChange={(e) => setForm((f) => ({ ...f, skipMostRecentMonth: e.target.checked }))} />
          Use 12-1 momentum (skip the most recent month)
        </label>
        <label>Rebalance day of month
          <input type="number" min={1} max={28} required value={form.rebalanceDay}
            onChange={(e) => setForm((f) => ({ ...f, rebalanceDay: Number(e.target.value) }))} />
        </label>
        {error && <p className="error">{error}</p>}
        <button type="submit" disabled={save.isPending}>Save configuration</button>
      </form>
    </details>
  )
}

function StatusCard({ loading, data }: { loading: boolean; data?: { currentSignal: { date: string; equityUsReturn: number; equityExUsReturn: number; bondsReturn: number; signal: string } | null; rebalance: { signalSymbol: string; alreadyAligned: boolean; note: string; currentHoldings: { symbol: string; quantity: number }[] } | null } }) {
  if (loading) return <p className="mt-4">Loading current signal…</p>
  if (!data?.currentSignal) return <p className="mt-4 muted">Not enough persisted monthly price history yet. Refresh market data and check back once a few months of bars have accumulated.</p>
  const s = data.currentSignal
  const r = data.rebalance
  return (
    <div className="card mt-4">
      <h3>Current signal — {s.date}</h3>
      <p className="text-lg font-semibold">Hold: {r?.signalSymbol ?? s.signal}</p>
      <ul className="muted">
        <li>US equities trailing return: {pct(s.equityUsReturn * 100)}</li>
        <li>Ex-US equities trailing return: {pct(s.equityExUsReturn * 100)}</li>
        <li>Bonds/cash trailing return: {pct(s.bondsReturn * 100)}</li>
      </ul>
      {r && (
        <p className={r.alreadyAligned ? 'text-green-400' : 'text-amber-400'}>
          {r.note}
          {r.currentHoldings.length > 0 && (
            <> Currently held: {r.currentHoldings.map((h) => `${h.symbol} (${fmt(h.quantity, 4)})`).join(', ')}.</>
          )}
        </p>
      )}
    </div>
  )
}

function HistoryTable({ loading, signals }: { loading: boolean; signals?: { date: string; signal: string; equityUsReturn: number; equityExUsReturn: number; bondsReturn: number }[] }) {
  if (loading) return null
  if (!signals || signals.length === 0) return null
  return (
    <div className="card mt-4">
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

function BacktestCard() {
  const [months, setMonths] = useState('')
  const [costBps, setCostBps] = useState('10')
  const backtest = useMutation({ mutationFn: api.gemBacktest })
  const [error, setError] = useState('')

  const run = () => {
    setError('')
    backtest.mutate(
      { months: months ? Number(months) : null, costBps: Number(costBps) || 0 },
      { onError: (e: Error) => setError(e.message) },
    )
  }

  return (
    <div className="card mt-4">
      <h3>Backtest</h3>
      <p className="muted">
        Monthly-rebalanced, no-lookahead replay of the signal over persisted monthly closes. The benchmark is a
        monthly-rebalanced 50/50 US/ex-US equities blend. Past performance (including this backtest) is not indicative
        of future results.
      </p>
      <div className="flex flex-wrap items-end gap-3">
        <label>Months of history <span className="muted">(blank = all)</span>
          <input type="number" min={1} value={months} onChange={(e) => setMonths(e.target.value)} />
        </label>
        <label>Round-trip cost (bps)
          <input type="number" min={0} value={costBps} onChange={(e) => setCostBps(e.target.value)} />
        </label>
        <button onClick={run} disabled={backtest.isPending}>Run backtest</button>
      </div>
      {error && <p className="error">{error}</p>}
      {backtest.data && (
        <>
          <div className="mt-3 grid grid-cols-2 gap-4 sm:grid-cols-4">
            <Stat label="Strategy CAGR" value={pct(backtest.data.strategy.cagrPercent)} />
            <Stat label="Strategy max drawdown" value={pct(backtest.data.strategy.maxDrawdownPercent)} />
            <Stat label="Strategy volatility" value={pct(backtest.data.strategy.volatilityPercent)} />
            <Stat label="Strategy Sharpe" value={fmt(backtest.data.strategy.sharpeRatio)} />
            <Stat label="Benchmark CAGR" value={pct(backtest.data.benchmark.cagrPercent)} />
            <Stat label="Benchmark max drawdown" value={pct(backtest.data.benchmark.maxDrawdownPercent)} />
            <Stat label="Benchmark volatility" value={pct(backtest.data.benchmark.volatilityPercent)} />
            <Stat label="Benchmark Sharpe" value={fmt(backtest.data.benchmark.sharpeRatio)} />
          </div>
          <div className="chart mt-4">
            <ResponsiveContainer width="100%" height={340}>
              <AreaChart data={backtest.data.curve}>
                <CartesianGrid stroke="#272d3a" vertical={false} />
                <XAxis dataKey="date" stroke="#8b93a5" minTickGap={50} />
                <YAxis stroke="#8b93a5" domain={['auto', 'auto']} width={60} />
                <Tooltip contentStyle={{ background: '#171b24', border: '1px solid #272d3a' }} />
                <Legend />
                <Area type="monotone" dataKey="strategyValue" name="GEM strategy" stroke="#8ea2ff" fill="#8ea2ff" fillOpacity={0.15} dot={false} />
                <Area type="monotone" dataKey="benchmarkValue" name="50/50 buy-and-hold" stroke="#8b93a5" fill="#8b93a5" fillOpacity={0.05} dot={false} />
              </AreaChart>
            </ResponsiveContainer>
          </div>
        </>
      )}
    </div>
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
