import { useEffect, useMemo, useState, type KeyboardEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type InstrumentType, type SearchResult } from './api'

type Sort = 'relevance' | 'symbol' | 'name' | 'type'

const sorters: Record<Sort, ((a: SearchResult, b: SearchResult) => number) | null> = {
  relevance: null,
  symbol: (a, b) => a.symbol.localeCompare(b.symbol),
  name: (a, b) => a.name.localeCompare(b.name),
  type: (a, b) => a.type.localeCompare(b.type) || a.symbol.localeCompare(b.symbol),
}

interface Props {
  value: string
  label: string
  onChange: (instrumentId: string, label: string) => void
}

// Searchable instrument picker: catalog (watchlist first) plus external symbol search. Choosing an external hit
// imports it into the catalog and the watchlist, so it can be used straight away.
export default function InstrumentPicker({ value, label, onChange }: Props) {
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const [text, setText] = useState('')
  const [debounced, setDebounced] = useState('')
  const [type, setType] = useState<InstrumentType | ''>('')
  const [sort, setSort] = useState<Sort>('relevance')
  const [active, setActive] = useState(0)
  const [error, setError] = useState('')

  useEffect(() => {
    const t = setTimeout(() => setDebounced(text.trim()), 250)
    return () => clearTimeout(t)
  }, [text])

  const { data = [], isFetching } = useQuery({
    queryKey: ['instrument-search', debounced],
    queryFn: () => api.searchInstruments(debounced),
    enabled: open,
  })

  const options = useMemo(() => {
    const filtered = type ? data.filter((r) => r.type === type) : data
    const cmp = sorters[sort]
    return cmp ? [...filtered].sort(cmp) : filtered
  }, [data, type, sort])

  useEffect(() => setActive(0), [debounced, type, sort])

  const choose = async (r: SearchResult) => {
    setError('')
    try {
      const inst = r.instrumentId
        ? { id: r.instrumentId, symbol: r.symbol }
        : await api.importInstrument({ providerSymbol: r.providerSymbol, symbol: r.symbol, name: r.name, market: r.market, type: r.type, currency: r.currency, watch: true })
      if (!r.instrumentId) {
        qc.invalidateQueries({ queryKey: ['instrument-search'] })
        qc.invalidateQueries({ queryKey: ['watchlist'] })
      }
      onChange(String(inst.id), `${inst.symbol} — ${r.name}`)
      setOpen(false)
      setText('')
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === 'ArrowDown') { e.preventDefault(); setOpen(true); setActive((a) => Math.min(a + 1, options.length - 1)) }
    else if (e.key === 'ArrowUp') { e.preventDefault(); setActive((a) => Math.max(a - 1, 0)) }
    else if (e.key === 'Enter' && open) { e.preventDefault(); if (options[active]) void choose(options[active]) }
    else if (e.key === 'Escape') setOpen(false)
  }

  return (
    <div className="relative">
      <input
        role="combobox"
        aria-expanded={open}
        aria-label="Instrument"
        placeholder="Search by name, symbol or ISIN…"
        value={open ? text : label}
        onFocus={() => setOpen(true)}
        onChange={(e) => { setText(e.target.value); setOpen(true) }}
        onKeyDown={onKeyDown}
        className="w-full"
      />
      <input tabIndex={-1} aria-hidden required value={value} onChange={() => {}} className="sr-only" />
      {open && (
        <div className="absolute z-10 mt-1 w-full rounded border border-[#343b4c] bg-[#0f1218] shadow-lg">
          <div className="flex gap-2 border-b border-[#343b4c] p-2 text-sm">
            <select aria-label="Type filter" value={type} onChange={(e) => setType(e.target.value as InstrumentType | '')}>
              <option value="">All types</option><option>Stock</option><option>ETF</option><option>Bond</option>
            </select>
            <select aria-label="Sort" value={sort} onChange={(e) => setSort(e.target.value as Sort)}>
              <option value="relevance">Watchlist first</option><option value="symbol">Symbol A–Z</option>
              <option value="name">Name A–Z</option><option value="type">Type</option>
            </select>
            <button type="button" className="secondary ml-auto" onClick={() => setOpen(false)}>Close</button>
          </div>
          <ul role="listbox" className="max-h-64 overflow-y-auto">
            {options.map((r, n) => (
              <li
                key={r.providerSymbol}
                role="option"
                aria-selected={n === active}
                onMouseDown={(e) => { e.preventDefault(); void choose(r) }}
                onMouseEnter={() => setActive(n)}
                className={`flex cursor-pointer items-center gap-2 px-3 py-1.5 text-sm ${n === active ? 'bg-[#272d3a]' : ''}`}
              >
                <strong className="w-24 shrink-0 truncate">{r.symbol}</strong>
                <span className="truncate">{r.name}</span>
                <span className="ml-auto shrink-0 text-muted">
                  {r.type} · {r.currency || '?'}{r.exchange ? ` · ${r.exchange}` : ''}
                  {r.instrumentId == null ? ' · new' : r.inWatchlist ? ' ★' : ''}
                </span>
              </li>
            ))}
            {options.length === 0 && <li className="px-3 py-2 text-sm text-muted">{isFetching ? 'Searching…' : 'No matches.'}</li>}
          </ul>
          {error && <p className="error px-3 pb-2">{error}</p>}
        </div>
      )}
    </div>
  )
}
