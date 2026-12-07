import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { api, type TransactionType } from '../api'

const TYPES: TransactionType[] = ['Deposit', 'Withdrawal', 'Buy', 'Sell', 'Dividend', 'Fee']
const fmt = (n: number, d = 2) => n.toLocaleString('pl-PL', { minimumFractionDigits: d, maximumFractionDigits: d })
const today = () => new Date().toISOString().slice(0, 10)

export default function AccountDetailPage() {
  const id = Number(useParams().id)
  const qc = useQueryClient()
  const refresh = () => { qc.invalidateQueries({ queryKey: ['summary', id] }); qc.invalidateQueries({ queryKey: ['transactions', id] }) }

  const { data: account } = useQuery({ queryKey: ['accounts'], queryFn: api.accounts, select: (l) => l.find((a) => a.id === id) })
  const { data: summary } = useQuery({ queryKey: ['summary', id], queryFn: () => api.summary(id) })
  const { data: txs = [] } = useQuery({ queryKey: ['transactions', id], queryFn: () => api.transactions(id) })
  const { data: instruments = [] } = useQuery({ queryKey: ['instruments', ''], queryFn: () => api.instruments('') })

  const [type, setType] = useState<TransactionType>('Deposit')
  const [date, setDate] = useState(today())
  const [instrumentId, setInstrumentId] = useState('')
  const [quantity, setQuantity] = useState('')
  const [price, setPrice] = useState('')
  const [commission, setCommission] = useState('')
  const [amount, setAmount] = useState('')
  const [note, setNote] = useState('')
  const [error, setError] = useState('')

  const isTrade = type === 'Buy' || type === 'Sell'
  const needsInstrument = isTrade || type === 'Dividend'

  const add = useMutation({
    mutationFn: () => api.addTransaction(id, {
      type, date, note: note || null,
      instrumentId: needsInstrument ? Number(instrumentId) || null : null,
      quantity: isTrade ? Number(quantity) : null,
      price: isTrade ? Number(price) : null,
      commission: isTrade ? Number(commission) || 0 : null,
      amount: isTrade ? null : Number(amount),
    }),
    onSuccess: () => { setQuantity(''); setPrice(''); setCommission(''); setAmount(''); setNote(''); setError(''); refresh() },
    onError: (e: Error) => setError(e.message),
  })
  const remove = useMutation({
    mutationFn: (txId: number) => api.deleteTransaction(id, txId),
    onSuccess: refresh,
    onError: (e: Error) => alert(e.message),
  })

  const submit = (e: FormEvent) => { e.preventDefault(); add.mutate() }

  return (
    <>
      <p><Link to="/accounts">← Accounts</Link></p>
      <h2>{account ? `${account.type} · ${account.name}` : 'Account'}</h2>

      {summary && (
        <div className="stats">
          <div><span className="muted">Cash</span><strong className={summary.cash < 0 ? 'down' : ''}>{fmt(summary.cash)}</strong></div>
          <div><span className="muted">Deposits</span><strong>{fmt(summary.totalDeposits - summary.totalWithdrawals)}</strong></div>
          <div><span className="muted">Dividends</span><strong>{fmt(summary.dividends)}</strong></div>
          <div><span className="muted">Fees</span><strong>{fmt(summary.fees)}</strong></div>
          <div><span className="muted">Realized P/L</span><strong className={summary.realizedPnl >= 0 ? 'up' : 'down'}>{fmt(summary.realizedPnl)}</strong></div>
        </div>
      )}

      <h3>Positions</h3>
      <table>
        <thead><tr><th>Symbol</th><th>Name</th><th className="num">Quantity</th><th className="num">Avg cost</th><th className="num">Cost basis</th></tr></thead>
        <tbody>
          {summary?.positions.map((p) => (
            <tr key={p.instrumentId}>
              <td><strong>{p.symbol}</strong></td><td>{p.name}</td>
              <td className="num">{fmt(p.quantity, 4)}</td>
              <td className="num">{fmt(p.averageCost)} <span className="muted">{p.currency}</span></td>
              <td className="num">{fmt(p.costBasis)}</td>
            </tr>
          ))}
          {summary?.positions.length === 0 && <tr><td colSpan={5}>No open positions.</td></tr>}
        </tbody>
      </table>
      <p className="muted">All amounts are treated as account currency (PLN); cost basis includes buy commissions.</p>

      <form className="card" onSubmit={submit}>
        <h3>Add transaction</h3>
        <label>Type
          <select value={type} onChange={(e) => setType(e.target.value as TransactionType)}>
            {TYPES.map((t) => <option key={t}>{t}</option>)}
          </select>
        </label>
        <label>Date<input type="date" required value={date} onChange={(e) => setDate(e.target.value)} /></label>
        {needsInstrument && (
          <label>Instrument
            <select required value={instrumentId} onChange={(e) => setInstrumentId(e.target.value)}>
              <option value="">Select…</option>
              {instruments.map((i) => <option key={i.id} value={i.id}>{i.symbol} — {i.name}</option>)}
            </select>
          </label>
        )}
        {isTrade ? (
          <>
            <label>Quantity<input type="number" step="any" min="0" required value={quantity} onChange={(e) => setQuantity(e.target.value)} /></label>
            <label>Price per unit<input type="number" step="any" min="0" required value={price} onChange={(e) => setPrice(e.target.value)} /></label>
            <label>Commission<input type="number" step="any" min="0" value={commission} onChange={(e) => setCommission(e.target.value)} /></label>
          </>
        ) : (
          <label>Amount<input type="number" step="any" min="0" required value={amount} onChange={(e) => setAmount(e.target.value)} /></label>
        )}
        <label>Note<input value={note} onChange={(e) => setNote(e.target.value)} /></label>
        {error && <p className="error">{error}</p>}
        <button type="submit">Add</button>
      </form>

      <h3>Transactions</h3>
      <table>
        <thead><tr><th>Date</th><th>Type</th><th>Symbol</th><th className="num">Qty</th><th className="num">Price</th><th className="num">Commission</th><th className="num">Amount</th><th /></tr></thead>
        <tbody>
          {txs.map((t) => (
            <tr key={t.id}>
              <td>{t.date}</td><td>{t.type}</td><td>{t.symbol}</td>
              <td className="num">{t.quantity ?? ''}</td><td className="num">{t.price ?? ''}</td>
              <td className="num">{t.commission ? fmt(t.commission) : ''}</td><td className="num">{fmt(t.amount)}</td>
              <td><button className="secondary" onClick={() => confirm('Delete transaction?') && remove.mutate(t.id)}>Delete</button></td>
            </tr>
          ))}
          {txs.length === 0 && <tr><td colSpan={8}>No transactions yet.</td></tr>}
        </tbody>
      </table>
    </>
  )
}
