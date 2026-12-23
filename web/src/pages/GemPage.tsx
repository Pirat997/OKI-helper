import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, api, type GemConfig, type GemConfigInput, type GemStatus } from '../api'
import InstrumentPicker from '../InstrumentPicker'
import { BacktestCard, HistoryTable, fmt, pct } from './GemResults'

export default function GemPage() {
  const qc = useQueryClient()
  const config = useQuery({ queryKey: ['gem-config'], queryFn: api.gemConfig, retry: false })
  const hasConfig = config.isSuccess
  const status = useQuery({ queryKey: ['gem-status'], queryFn: api.gemStatus, enabled: hasConfig, retry: false })
  const history = useQuery({ queryKey: ['gem-history'], queryFn: () => api.gemHistory(60), enabled: hasConfig, retry: false })

  const onSaved = (saved: GemConfig) => {
    qc.setQueryData(['gem-config'], saved)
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

      {config.isPending && <p>Loading configuration…</p>}
      {config.isError && !configMissing && (
        <p role="alert" className="error">Could not load configuration: {config.error.message}</p>
      )}
      {(config.data || configMissing) && <ConfigForm current={config.data ?? null} onSaved={onSaved} />}

      {hasConfig && (
        <>
          {status.isError
            ? <p role="alert" className="error">Could not load current signal: {status.error.message}</p>
            : <StatusCard loading={status.isLoading} data={status.data} />}
          <HistoryTable signals={history.data} />
          <BacktestCard runBacktest={api.gemBacktest} />
        </>
      )}
    </div>
  )
}

const instrumentSlots = [
  { field: 'equityUsInstrumentId', symbol: 'equityUsSymbol', name: 'US equities', example: 'CSPX/SXR8' },
  { field: 'equityExUsInstrumentId', symbol: 'equityExUsSymbol', name: 'Ex-US equities', example: 'EXUS/IWDA-ex' },
  { field: 'bondsInstrumentId', symbol: 'bondsSymbol', name: 'Bonds / T-bill / cash proxy', example: 'IBTA/EUNH' },
] as const

function ConfigForm({ current, onSaved }: { current: GemConfig | null; onSaved: (saved: GemConfig) => void }) {
  const [form, setForm] = useState<GemConfigInput>(() => ({
    equityUsInstrumentId: current?.equityUsInstrumentId ?? 0,
    equityExUsInstrumentId: current?.equityExUsInstrumentId ?? 0,
    bondsInstrumentId: current?.bondsInstrumentId ?? 0,
    lookbackMonths: current?.lookbackMonths ?? 12,
    skipMostRecentMonth: current?.skipMostRecentMonth ?? false,
    rebalanceDay: current?.rebalanceDay ?? 1,
  }))
  const [labels, setLabels] = useState(() => ({
    equityUsSymbol: current?.equityUsSymbol ?? '',
    equityExUsSymbol: current?.equityExUsSymbol ?? '',
    bondsSymbol: current?.bondsSymbol ?? '',
  }))
  const [error, setError] = useState('')
  const save = useMutation({
    mutationFn: api.saveGemConfig,
    onSuccess: (saved) => { setError(''); onSaved(saved) },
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
    <details className="card mt-4" open={!current}>
      <summary className="cursor-pointer font-semibold">Configuration {current ? '(saved)' : '(not set up yet)'}</summary>
      <form className="mt-3 flex flex-col gap-3" onSubmit={submit}>
        {instrumentSlots.map(({ field, symbol, name, example }) => (
          <div className="grid gap-1 text-sm" key={field}>
            <span>{name} <span className="muted">(e.g. {example})</span></span>
            <InstrumentPicker fieldName={name} value={form[field] ? String(form[field]) : ''} label={labels[symbol]}
              onChange={(id, label) => {
                setForm((f) => ({ ...f, [field]: Number(id) }))
                setLabels((selected) => ({ ...selected, [symbol]: label }))
              }} />
          </div>
        ))}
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

function StatusCard({ loading, data }: { loading: boolean; data?: GemStatus }) {
  if (loading) return <p className="mt-4">Loading current signal…</p>
  if (!data?.currentSignal) return <p className="mt-4 muted">No signal is available. The selected instruments may not have enough shared monthly history for this lookback.</p>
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
