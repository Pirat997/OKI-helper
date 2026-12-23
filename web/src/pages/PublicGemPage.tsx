import { useState, type FormEvent } from 'react'
import { useMutation } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api, getAuth, type GemAsset, type PublicGemConfig, type SearchResult } from '../api'
import InstrumentPicker from '../InstrumentPicker'
import { BacktestCard, HistoryTable, pct } from './GemResults'

const slots = [
  { field: 'equityUsSymbol', name: 'US equities', asset: 'EquityUs', returns: 'equityUsReturn' },
  { field: 'equityExUsSymbol', name: 'Ex-US equities', asset: 'EquityExUs', returns: 'equityExUsReturn' },
  { field: 'bondsSymbol', name: 'Bonds / T-bill / cash proxy', asset: 'Bonds', returns: 'bondsReturn' },
] as const

type Selection = Partial<Record<GemAsset, SearchResult>>

export default function PublicGemPage() {
  const [selected, setSelected] = useState<Selection>({})
  const [lookbackMonths, setLookbackMonths] = useState('12')
  const [skipMostRecentMonth, setSkipMostRecentMonth] = useState(false)
  const [error, setError] = useState('')
  const signal = useMutation({ mutationFn: api.publicGemSignal })

  const clearResult = () => {
    setError('')
    signal.reset()
  }

  const calculate = (event: FormEvent) => {
    event.preventDefault()
    const config: PublicGemConfig = {
      equityUsSymbol: selected.EquityUs?.providerSymbol ?? '',
      equityExUsSymbol: selected.EquityExUs?.providerSymbol ?? '',
      bondsSymbol: selected.Bonds?.providerSymbol ?? '',
      lookbackMonths: Number(lookbackMonths),
      skipMostRecentMonth,
    }
    if (!config.equityUsSymbol || !config.equityExUsSymbol || !config.bondsSymbol) {
      setError('Choose an instrument for each of the three slots.')
      return
    }
    signal.mutate(config)
  }

  const result = signal.data
  const config = signal.variables
  const current = result?.currentSignal
  const winner = current && selected[current.signal]

  return (
    <div className="p-6">
      <h2>GEM strategy</h2>
      <p className="muted">
        Global Equities Momentum compares the trailing returns of US and ex-US equities. The stronger equity
        instrument is the signal only if it beats the bonds or cash proxy; otherwise the proxy is the signal.
        This tool is for education, not financial advice.
      </p>
      {getAuth() && <p><Link to="/gem/account">Saved GEM settings and holdings</Link></p>}
      <div className="card mt-4">
        <h3>Calculate a GEM signal</h3>
        <p className="muted">
          Choose three instruments and a lookback period. Calculate signal fetches the quote history automatically
          and uses monthly closes through the last completed calendar month. No login or market refresh is needed.
        </p>
        <form onSubmit={calculate}>
          <fieldset disabled={signal.isPending} className="m-0 flex min-w-0 flex-col gap-3 border-0 p-0">
            {slots.map(({ asset, name }) => {
              const hit = selected[asset]
              return (
                <div className="grid gap-1 text-sm" key={asset}>
                  <span>{name}</span>
                  <InstrumentPicker mode="public" fieldName={name} value={hit?.providerSymbol ?? ''}
                    label={hit ? `${hit.providerSymbol} — ${hit.name}` : ''}
                    onSelect={(result) => {
                      setSelected((previous) => ({ ...previous, [asset]: result }))
                      clearResult()
                    }} />
                </div>
              )
            })}
            <label>Lookback months
              <input type="number" min={1} max={36} required value={lookbackMonths}
                onChange={(e) => { setLookbackMonths(e.target.value); clearResult() }} />
            </label>
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={skipMostRecentMonth}
                onChange={(e) => { setSkipMostRecentMonth(e.target.checked); clearResult() }} />
              Skip the most recent completed month when measuring returns
            </label>
            <button type="submit" disabled={signal.isPending}>Calculate signal</button>
          </fieldset>
        </form>
        {signal.isPending && <p role="status">Fetching quote history and calculating the signal…</p>}
        {error && <p role="alert" className="error">{error}</p>}
        {signal.isError && <p role="alert" className="error">Could not calculate signal: {signal.error.message}</p>}
      </div>
      {result && current && config && (
        <>
          <div className="card mt-4">
            <h3>Current signal — {current.date}</h3>
            <p className="muted">As of the last completed month, not based on live or partial-month prices.</p>
            <p className="text-lg font-semibold">Hold: {winner?.providerSymbol ?? current.signal}{winner && ` — ${winner.name}`}</p>
            <ul className="muted">
              {slots.map(({ asset, field, name, returns }) => (
                <li key={asset}>{name} ({config[field]}) trailing return: {pct(current[returns] * 100)}</li>
              ))}
            </ul>
          </div>
          <HistoryTable signals={result.history} />
          <BacktestCard publicMode runBacktest={(input) => api.publicGemBacktest({ ...config, ...input })} />
        </>
      )}
    </div>
  )
}
