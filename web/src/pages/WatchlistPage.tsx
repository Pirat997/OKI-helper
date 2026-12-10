import { useMemo, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type InstrumentType, type Market, type WatchlistItem } from '../api'
import InstrumentPicker from '../InstrumentPicker'

type SortKey = 'symbol' | 'name' | 'type' | 'price' | 'changePercent'

const fmt = (n: number | null, digits = 2) => (n == null ? '—' : n.toLocaleString('pl-PL', { minimumFractionDigits: digits, maximumFractionDigits: digits }))

export default function WatchlistPage() {
  const qc = useQueryClient()
  const { data = [], isLoading } = useQuery({ queryKey: ['watchlist'], queryFn: api.watchlist })
  const [filter, setFilter] = useState('')
  const [type, setType] = useState<InstrumentType | ''>('')
  const [sort, setSort] = useState<{ key: SortKey; dir: 1 | -1 }>({ key: 'symbol', dir: 1 })
  const [error, setError] = useState('')

  const invalidate = () => { qc.invalidateQueries({ queryKey: ['watchlist'] }); qc.invalidateQueries({ queryKey: ['instrument-search'] }) }
  const add = useMutation({ mutationFn: api.addToWatchlist, onSuccess: () => { setError(''); invalidate() }, onError: (e: Error) => setError(e.message) })
  const remove = useMutation({ mutationFn: api.removeFromWatchlist, onSuccess: invalidate, onError: (e: Error) => setError(e.message) })

  const rows = useMemo(() => {
    const f = filter.trim().toLowerCase()
    const list = data.filter((i) => (!type || i.type === type) && (!f || i.symbol.toLowerCase().includes(f) || i.name.toLowerCase().includes(f)))
    const value = (i: WatchlistItem) => i[sort.key]
    return [...list].sort((a, b) => {
      const x = value(a), y = value(b)
      if (x == null && y == null) return 0
      if (x == null) return 1 // missing prices always last
      if (y == null) return -1
      return (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y))) * sort.dir
    })
  }, [data, filter, type, sort])

  const header = (key: SortKey, text: string) => (
    <th>
      <button type="button" className="link" onClick={() => setSort((s) => ({ key, dir: s.key === key ? (s.dir === 1 ? -1 : 1) : 1 }))}>
        {text}{sort.key === key ? (sort.dir === 1 ? ' ▲' : ' ▼') : ''}
      </button>
    </th>
  )

  return (
    <>
      <h2>Watchlist</h2>
      <p className="muted">Search any stock or ETF by name, symbol or ISIN and add it to follow its price. Instruments in your watchlist are also quick to pick when adding transactions.</p>
      <div className="card">
        <h3>Add to watchlist</h3>
        <InstrumentPicker value="" label="" onChange={(id) => add.mutate(Number(id))} />
      </div>

      <div className="mt-6 flex flex-wrap gap-2">
        <input placeholder="Filter watchlist…" value={filter} onChange={(e) => setFilter(e.target.value)} />
        <select aria-label="Type filter" value={type} onChange={(e) => setType(e.target.value as InstrumentType | '')}>
          <option value="">All types</option><option>Stock</option><option>ETF</option><option>Bond</option>
        </select>
      </div>
      {isLoading ? <p>Loading…</p> : (
        <table>
          <thead>
            <tr>{header('symbol', 'Symbol')}{header('name', 'Name')}{header('type', 'Type')}<th>Market</th>{header('price', 'Price')}{header('changePercent', 'Change %')}<th /></tr>
          </thead>
          <tbody>
            {rows.map((i) => (
              <tr key={i.instrumentId}>
                <td>{i.symbol}</td><td>{i.name}</td><td>{i.type}</td><td>{i.market}</td>
                <td>{i.price == null ? '—' : `${fmt(i.price)} ${i.currency}`}</td>
                <td className={i.changePercent == null ? '' : i.changePercent >= 0 ? 'text-green-400' : 'text-red-400'}>
                  {i.changePercent == null ? '—' : `${i.changePercent >= 0 ? '+' : ''}${fmt(i.changePercent)}%`}
                </td>
                <td><button className="secondary" onClick={() => remove.mutate(i.instrumentId)}>Remove</button></td>
              </tr>
            ))}
            {rows.length === 0 && <tr><td colSpan={7}>{data.length === 0 ? 'Your watchlist is empty. Search above to add instruments.' : 'No matches.'}</td></tr>}
          </tbody>
        </table>
      )}
      {error && <p className="error">{error}</p>}
      <ManualInstrumentForm onAdded={(id) => add.mutate(id)} />
    </>
  )
}

// Fallback for instruments the search cannot find (e.g. unlisted bonds).
function ManualInstrumentForm({ onAdded }: { onAdded: (id: number) => void }) {
  const empty = { symbol: '', name: '', isin: '', market: 'GPW' as Market, type: 'Stock' as InstrumentType, currency: 'PLN', providerSymbol: '' }
  const [form, setForm] = useState(empty)
  const [error, setError] = useState('')
  const create = useMutation({
    mutationFn: api.createInstrument,
    onSuccess: (i) => { setForm(empty); setError(''); onAdded(i.id) },
    onError: (e: Error) => setError(e.message),
  })
  const submit = (e: FormEvent) => {
    e.preventDefault()
    create.mutate({ ...form, isin: form.isin || null, providerSymbol: form.providerSymbol || null })
  }
  return (
    <details className="mt-6">
      <summary className="cursor-pointer text-muted">Can't find it? Add manually</summary>
      <form className="card" onSubmit={submit}>
        <label>Symbol<input required value={form.symbol} onChange={(e) => setForm({ ...form, symbol: e.target.value })} /></label>
        <label>Name<input required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
        <label>ISIN<input value={form.isin} onChange={(e) => setForm({ ...form, isin: e.target.value })} /></label>
        <label>Market
          <select value={form.market} onChange={(e) => setForm({ ...form, market: e.target.value as Market })}>
            <option>GPW</option><option>US</option><option>Other</option>
          </select>
        </label>
        <label>Type
          <select value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as InstrumentType })}>
            <option>Stock</option><option>ETF</option><option>Bond</option>
          </select>
        </label>
        <label>Currency<input required maxLength={3} value={form.currency} onChange={(e) => setForm({ ...form, currency: e.target.value })} /></label>
        <label>Provider symbol <span className="muted">(for quotes; blank = derived from market, e.g. VWCE.DE)</span>
          <input value={form.providerSymbol} onChange={(e) => setForm({ ...form, providerSymbol: e.target.value })} />
        </label>
        {error && <p className="error">{error}</p>}
        <button type="submit">Add</button>
      </form>
    </details>
  )
}
