import { useEffect, useId, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type InstrumentType, type SearchResult } from './api'

type Sort = 'relevance' | 'symbol' | 'name' | 'type'

const sorters: Record<Sort, ((a: SearchResult, b: SearchResult) => number) | null> = {
  relevance: null,
  symbol: (a, b) => a.symbol.localeCompare(b.symbol),
  name: (a, b) => a.name.localeCompare(b.name),
  type: (a, b) => a.type.localeCompare(b.type) || a.symbol.localeCompare(b.symbol),
}

type Selection =
  | { mode?: 'account'; onChange: (instrumentId: string, label: string) => void }
  | { mode: 'public'; onSelect: (result: SearchResult) => void }

type Props = Selection & {
  value: string
  label: string
  fieldName?: string
}

export default function InstrumentPicker({ value, label, fieldName = 'Instrument', ...selection }: Props) {
  const [open, setOpen] = useState(false)
  const trigger = useRef<HTMLButtonElement>(null)
  const display = label || (value ? `Instrument #${value}` : 'Choose instrument')
  const dismiss = () => {
    setOpen(false)
    trigger.current?.focus()
  }

  return (
    <div>
      <button ref={trigger} type="button" className="secondary w-full text-left"
        aria-label={`${fieldName}: ${display}`} aria-haspopup="dialog" aria-expanded={open} onClick={() => setOpen(true)}>
        {display}
      </button>
      {open && createPortal(
        <SearchDialog value={value} title={`${fieldName} search`} onDismiss={dismiss} selection={selection} />,
        document.body,
      )}
    </div>
  )
}

function SearchDialog({ value, title, onDismiss, selection }: {
  value: string; title: string; onDismiss: () => void; selection: Selection
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const results = useRef<HTMLUListElement>(null)
  const titleId = useId()
  const qc = useQueryClient()
  const [text, setText] = useState('')
  const [debounced, setDebounced] = useState('')
  const [type, setType] = useState<InstrumentType | ''>('')
  const [sort, setSort] = useState<Sort>('relevance')

  useEffect(() => {
    const element = dialog.current!
    element.showModal()
    search.current?.focus()
    return () => { if (element.open) element.close() }
  }, [])

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(text.trim()), 250)
    return () => clearTimeout(timer)
  }, [text])

  const isPublic = selection.mode === 'public'
  const needsSearch = isPublic && !text.trim()
  const query = useQuery({
    queryKey: [isPublic ? 'public-gem-instrument-search' : 'instrument-search', debounced],
    queryFn: () => isPublic ? api.searchPublicGemInstruments(debounced) : api.searchInstruments(debounced),
    enabled: !isPublic || debounced.length > 0,
    retry: false,
  })

  const waiting = text.trim() !== debounced || query.isPending
  const filtered = (query.data ?? []).filter((r) => !type || r.type === type)
  const compare = sorters[sort]
  const options = !needsSearch && !waiting && !query.isError ? (compare ? filtered.sort(compare) : filtered) : []

  useEffect(() => {
    if (results.current) results.current.scrollTop = 0
  }, [debounced, type, sort])

  const close = () => {
    dialog.current?.close()
    onDismiss()
  }
  const select = (id: number, symbol: string, name: string) => {
    if (selection.mode === 'public') return
    selection.onChange(String(id), `${symbol} — ${name}`)
    close()
  }
  const importHit = useMutation({
    mutationFn: (r: SearchResult) => api.importInstrument({
      providerSymbol: r.providerSymbol, symbol: r.symbol, name: r.name, market: r.market,
      type: r.type, currency: r.currency, watch: true,
    }),
    onSuccess: (instrument, hit) => {
      void qc.invalidateQueries({ queryKey: ['instrument-search'] })
      void qc.invalidateQueries({ queryKey: ['watchlist'] })
      select(instrument.id, instrument.symbol, hit.name)
    },
  })
  const pick = (hit: SearchResult) => {
    if (selection.mode === 'public') {
      selection.onSelect(hit)
      close()
    } else if (hit.instrumentId == null) {
      importHit.mutate(hit)
    } else {
      select(hit.instrumentId, hit.symbol, hit.name)
    }
  }

  return (
    <dialog ref={dialog} aria-labelledby={titleId}
      onCancel={(event) => { event.preventDefault(); if (!importHit.isPending) close() }}
      className="box-border w-[calc(100%_-_2rem)] max-w-2xl rounded-lg border border-line bg-surface p-0 text-inherit shadow-xl backdrop:bg-black/65">
      <div className="flex max-h-[85dvh] flex-col gap-3 p-4">
        <div className="flex items-center justify-between gap-2">
          <h3 id={titleId} className="m-0">{title}</h3>
          <button type="button" className="secondary" disabled={importHit.isPending} onClick={close}>Close</button>
        </div>
        <label>
          Search instruments
          <input ref={search} type="search" placeholder="Name, ticker or ISIN" disabled={importHit.isPending}
            value={text} onChange={(e) => { setText(e.target.value); importHit.reset() }}
            onKeyDown={(e) => {
              if (e.key === 'ArrowDown' || e.key === 'Enter') {
                e.preventDefault()
                results.current?.querySelector('button')?.focus()
              }
            }} />
        </label>
        <div className="flex flex-wrap gap-2">
          <select aria-label="Type filter" disabled={importHit.isPending} value={type} onChange={(e) => setType(e.target.value as InstrumentType | '')}>
            <option value="">All types</option><option>Stock</option><option>ETF</option><option>Bond</option>
          </select>
          <select aria-label="Sort" disabled={importHit.isPending} value={sort} onChange={(e) => setSort(e.target.value as Sort)}>
            <option value="relevance">{isPublic ? 'Relevance' : 'Watchlist first'}</option><option value="symbol">Symbol A–Z</option>
            <option value="name">Name A–Z</option><option value="type">Type</option>
          </select>
        </div>
        {importHit.isPending ? <p role="status" className="m-0">Importing instrument…</p>
          : needsSearch ? <p role="status" className="muted m-0">Enter a name, ticker or ISIN to find an instrument.</p>
          : waiting ? <p role="status" className="m-0">Searching…</p>
          : query.isError ? <div className="flex items-center gap-2">
            <p role="alert" className="error">Search failed: {query.error.message}</p>
            <button type="button" className="secondary" onClick={() => void query.refetch()}>Retry</button>
          </div>
          : <p role="status" className="muted m-0">{options.length
            ? `${options.length} shown. Use a ticker or ISIN to narrow the results.`
            : 'No matches. Try another ticker, name, or type filter.'}</p>}
        {importHit.isError && <p role="alert" className="error">Could not import instrument: {importHit.error.message}</p>}
        <ul ref={results} aria-label="Instrument results"
          className="m-0 min-h-0 list-none overflow-y-auto overscroll-contain p-1"
          onKeyDown={(e) => {
            if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return
            const buttons = Array.from(e.currentTarget.querySelectorAll('button'))
            const index = buttons.findIndex((button) => button === e.target)
            if (index < 0) return
            e.preventDefault()
            const next = index + (e.key === 'ArrowDown' ? 1 : -1)
            if (next < 0) search.current?.focus()
            else buttons[next]?.focus()
          }}>
          {options.map((r) => (
            <li key={`${r.instrumentId ?? 'external'}:${r.providerSymbol}`} className="border-b border-line">
              <button type="button" className="secondary my-1 w-full text-left"
                disabled={importHit.isPending}
                onClick={() => pick(r)}>
                <span className="block"><strong>{r.symbol}</strong> — {r.name}</span>
                <span className="muted block">{r.type} · {r.currency || '?'} · {r.exchange ?? r.market} · {r.providerSymbol}
                  {!isPublic && (r.instrumentId == null ? ' · Import from Yahoo' : r.inWatchlist ? ' · Watchlist' : '')}
                  {(isPublic ? r.providerSymbol : String(r.instrumentId)) === value ? ' · Selected' : ''}
                </span>
              </button>
            </li>
          ))}
        </ul>
      </div>
    </dialog>
  )
}
