import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type InstrumentType, type Market } from '../api'

export default function InstrumentsPage() {
  const qc = useQueryClient()
  const [q, setQ] = useState('')
  const { data = [], isLoading } = useQuery({ queryKey: ['instruments', q], queryFn: () => api.instruments(q) })
  const [form, setForm] = useState({ symbol: '', name: '', isin: '', market: 'GPW' as Market, type: 'Stock' as InstrumentType, currency: 'PLN', providerSymbol: '' })
  const [error, setError] = useState('')

  const create = useMutation({
    mutationFn: api.createInstrument,
    onSuccess: () => { setForm({ ...form, symbol: '', name: '', isin: '', providerSymbol: '' }); setError(''); qc.invalidateQueries({ queryKey: ['instruments'] }) },
    onError: (e: Error) => setError(e.message),
  })
  const remove = useMutation({
    mutationFn: api.deleteInstrument,
    onSuccess: () => { setError(''); qc.invalidateQueries({ queryKey: ['instruments'] }) },
    onError: (e: Error) => setError(e.message),
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    create.mutate({ ...form, isin: form.isin || null, providerSymbol: form.providerSymbol || null })
  }

  return (
    <>
      <h2>Instruments</h2>
      <input placeholder="Search symbol or name…" value={q} onChange={(e) => setQ(e.target.value)} />
      {isLoading ? <p>Loading…</p> : (
        <table>
          <thead><tr><th>Symbol</th><th>Name</th><th>ISIN</th><th>Market</th><th>Type</th><th>Currency</th><th>Provider symbol</th><th /></tr></thead>
          <tbody>
            {data.map((i) => (
              <tr key={i.id}>
                <td>{i.symbol}</td><td>{i.name}</td><td>{i.isin}</td><td>{i.market}</td><td>{i.type}</td><td>{i.currency}</td>
                <td className="muted">{i.providerSymbol}</td>
                <td>{i.canEdit && <button onClick={() => confirm(`Delete ${i.symbol}?`) && remove.mutate(i.id)}>Delete</button>}</td>
              </tr>
            ))}
            {data.length === 0 && <tr><td colSpan={8}>No instruments.</td></tr>}
          </tbody>
        </table>
      )}
      {error && <p className="error">{error}</p>}
      <p className="muted">Only the creator of an instrument or an admin can delete it.</p>
      <form className="card" onSubmit={submit}>
        <h3>Add instrument</h3>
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
        <label>Provider symbol <span className="muted">(for quotes; leave blank to derive from market, e.g. VWCE.DE for Xetra UCITS)</span>
          <input value={form.providerSymbol} onChange={(e) => setForm({ ...form, providerSymbol: e.target.value })} />
        </label>
        {error && <p className="error">{error}</p>}
        <button type="submit">Add</button>
      </form>
    </>
  )
}
