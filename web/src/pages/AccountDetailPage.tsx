import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import InstrumentPicker from '../InstrumentPicker'
import { api, type Account, type Transaction, type TransactionType } from '../api'
import { contributionKey, contributionsQuery } from '../retirementLimitsApi'

const TYPES: TransactionType[] = ['Deposit', 'Withdrawal', 'Buy', 'Sell', 'Dividend', 'Fee', 'Interest', 'Tax', 'TransferIn', 'TransferOut', 'Split']
const fmt = (n: number, d = 2) => n.toLocaleString('pl-PL', { minimumFractionDigits: d, maximumFractionDigits: d })
const today = () => new Date().toISOString().slice(0, 10)
const PAGE_SIZE = 20

const emptyForm = { type: 'Deposit' as TransactionType, date: today(), instrumentId: '', instrumentLabel: '', quantity: '', price: '', commission: '', amount: '', fxRate: '', note: '' }

function DepositLimit({ account, date, amount, rate, original }: {
  account: Account; date: string; amount: number; rate: number; original: Transaction | null
}) {
  const [basis, setBasis] = useState('')
  const needsChoice = account.type === 'IKZE' && !basis
  const query = useQuery({ ...contributionsQuery(basis === 'self-employed'), enabled: !needsChoice })
  const year = Number(date.split('-')[0])
  const row = query.data?.find(r => r.accountId === account.id && r.year === year)
  const replaced = original?.type === 'Deposit' && Number(original.date.split('-')[0]) === year
    ? original.amount * (original.currency === 'PLN' ? 1 : original.fxRate) : 0
  const projected = (row?.contributed ?? 0) - replaced + amount * rate

  return (
    <>
      {account.type === 'IKZE' && <label>IKZE limit
        <select value={basis} onChange={e => setBasis(e.target.value)}>
          <option value="">Choose a limit to check</option>
          <option value="standard">Standard</option>
          <option value="self-employed">Self-employed</option>
        </select>
      </label>}
      {!needsChoice && year > 0 && amount > 0 && rate > 0 && <div role="status">
        {query.isError ? <p>Could not check the contribution limit.</p>
          : query.isPending ? <p>Checking contribution limit…</p>
          : row?.limit == null ? <p>No contribution limit configured for {year}.</p>
          : account.type === 'OKI' ? <p>{year < 2027 ? 'OKI starts in 2027.' :
              `Projected contributions: ${fmt(projected)} PLN. The provisional ${fmt(row.limit)} PLN exemption applies to assets, not deposits.`}</p>
          : <>
            <p>Projected contribution: {fmt(projected)} PLN of {fmt(row.limit)} PLN for {year}.</p>
            {year === 2027 && <p className="muted">The 2027 limit is provisional.</p>}
            {projected - row.limit > Number.EPSILON * Math.max(1, projected) && (
              <p className="down">This deposit would exceed the annual limit.</p>
            )}
          </>}
      </div>}
    </>
  )
}

export default function AccountDetailPage() {
  const id = Number(useParams().id)
  const qc = useQueryClient()
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['summary', id] })
    qc.invalidateQueries({ queryKey: ['transactions', id] })
    qc.invalidateQueries({ queryKey: ['valuation', id] })
    qc.invalidateQueries({ queryKey: contributionKey })
  }

  const { data: account } = useQuery({ queryKey: ['accounts'], queryFn: api.accounts, select: (l) => l.find((a) => a.id === id) })
  const { data: summary } = useQuery({ queryKey: ['summary', id], queryFn: () => api.summary(id) })
  const { data: valuation } = useQuery({ queryKey: ['valuation', id], queryFn: () => api.accountValuation(id) })
  const { data: snapshots = [] } = useQuery({ queryKey: ['snapshots', id], queryFn: () => api.snapshots(id, 365) })
  const refreshMarket = useMutation({ mutationFn: () => api.refreshMarketData(), onSuccess: () => {
    qc.invalidateQueries({ queryKey: ['snapshots', id] })
    qc.invalidateQueries({ queryKey: ['valuation', id] })
  } })

  const [page, setPage] = useState(1)
  const [typeFilter, setTypeFilter] = useState<TransactionType | ''>('')
  const { data: txPage } = useQuery({
    queryKey: ['transactions', id, page, typeFilter],
    queryFn: () => api.transactions(id, { page, pageSize: PAGE_SIZE, type: typeFilter || undefined }),
  })
  const txs = txPage?.items ?? []
  const totalPages = txPage ? Math.max(1, Math.ceil(txPage.total / PAGE_SIZE)) : 1

  const [original, setOriginal] = useState<Transaction | null>(null)
  const editingId = original?.id
  const [form, setForm] = useState(emptyForm)
  const [error, setError] = useState('')

  const isTrade = form.type === 'Buy' || form.type === 'Sell'
  const isSplit = form.type === 'Split'
  const needsInstrument = isTrade || isSplit || form.type === 'Dividend'
  const retirementDeposit = form.type === 'Deposit' && account && ['IKE', 'IKZE', 'OKI'].includes(account.type)
  const depositCurrency = original?.currency ?? account?.currency
  const needsDepositFx = retirementDeposit && depositCurrency !== 'PLN'

  const buildInput = () => ({
    type: form.type, date: form.date, note: form.note || null,
    instrumentId: needsInstrument ? Number(form.instrumentId) || null : null,
    quantity: isTrade || isSplit ? Number(form.quantity) : null,
    price: isTrade ? Number(form.price) : null,
    commission: isTrade ? Number(form.commission) || 0 : null,
    amount: isTrade || isSplit ? null : Number(form.amount),
    ...(original && { currency: original.currency, fxRate: original.fxRate }),
    ...(needsDepositFx && { currency: depositCurrency, fxRate: Number(form.fxRate) }),
  })

  const resetForm = () => { setForm(emptyForm); setOriginal(null) }

  const add = useMutation({
    mutationFn: () => api.addTransaction(id, buildInput()),
    onSuccess: () => { resetForm(); setError(''); refresh() },
    onError: (e: Error) => setError(e.message),
  })
  const update = useMutation({
    mutationFn: (txId: number) => api.updateTransaction(id, txId, buildInput()),
    onSuccess: () => { resetForm(); setError(''); refresh() },
    onError: (e: Error) => setError(e.message),
  })
  const remove = useMutation({
    mutationFn: (txId: number) => api.deleteTransaction(id, txId),
    onSuccess: refresh,
    onError: (e: Error) => alert(e.message),
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (needsInstrument && !form.instrumentId) {
      setError('Choose an instrument for this transaction.')
      return
    }
    editingId ? update.mutate(editingId) : add.mutate()
  }

  const startEdit = (t: typeof txs[number]) => {
    setOriginal(t)
    setForm({
      type: t.type, date: t.date, instrumentId: t.instrumentId ? String(t.instrumentId) : '', instrumentLabel: t.symbol ?? '',
      fxRate: String(t.fxRate),
      quantity: t.quantity != null ? String(t.quantity) : '', price: t.price != null ? String(t.price) : '',
      commission: t.commission ? String(t.commission) : '', amount: t.amount ? String(t.amount) : '', note: t.note ?? '',
    })
  }

  return (
    <>
      <p><Link to="/accounts">← Accounts</Link></p>
      <h2>{account ? `${account.type} · ${account.name}` : 'Account'}</h2>

      {summary && (
        <div className="stats">
          <div><span className="muted">Cash</span><strong className={summary.cash < 0 ? 'down' : ''}>{fmt(summary.cash)}</strong></div>
          <div><span className="muted">Deposits</span><strong>{fmt(summary.totalDeposits - summary.totalWithdrawals)}</strong></div>
          <div><span className="muted">Dividends + interest</span><strong>{fmt(summary.dividends + summary.interest)}</strong></div>
          <div><span className="muted">Fees + tax</span><strong>{fmt(summary.fees + summary.taxPaid)}</strong></div>
          <div><span className="muted">Realized P/L</span><strong className={summary.realizedPnl >= 0 ? 'up' : 'down'}>{fmt(summary.realizedPnl)}</strong></div>
          {valuation?.marketValue != null && (
            <div><span className="muted">Unrealized P/L</span><strong className={(valuation.unrealizedPnl ?? 0) >= 0 ? 'up' : 'down'}>{fmt(valuation.unrealizedPnl ?? 0)}</strong></div>
          )}
          {valuation?.xirr != null && (
            <div><span className="muted">XIRR</span><strong className={valuation.xirr >= 0 ? 'up' : 'down'}>{(valuation.xirr * 100).toFixed(1)}%</strong></div>
          )}
        </div>
      )}

      <div className="ranges">
        <button className="secondary" type="button" onClick={() => refreshMarket.mutate()} disabled={refreshMarket.isPending}>
          {refreshMarket.isPending ? 'Refreshing…' : 'Refresh prices & snapshot'}
        </button>
        {refreshMarket.data && <span className="muted">{refreshMarket.data.priceBars} bars · {refreshMarket.data.fxRates} FX rates · {refreshMarket.data.snapshots} snapshots</span>}
      </div>
      {snapshots.length > 0 && (
        <div className="card">
          <h3>Portfolio value history</h3>
          <ResponsiveContainer width="100%" height={220}>
            <LineChart data={snapshots}>
              <CartesianGrid stroke="#272d3a" strokeDasharray="3 3" />
              <XAxis dataKey="date" tick={{ fontSize: 12 }} />
              <YAxis tick={{ fontSize: 12 }} />
              <Tooltip contentStyle={{ background: '#171b24', border: '1px solid #272d3a' }} />
              <Line type="monotone" dataKey="value" name="Value" stroke="#4c6ef5" dot={false} />
              <Line type="monotone" dataKey="cost" name="Cost" stroke="#63e6be" dot={false} />
            </LineChart>
          </ResponsiveContainer>
        </div>
      )}

      <h3>Positions</h3>
      <table>
        <thead><tr><th>Symbol</th><th>Name</th><th className="num">Quantity</th><th className="num">Avg cost</th><th className="num">Cost basis</th><th className="num">Price</th><th className="num">Market value</th><th className="num">Unrealized P/L</th></tr></thead>
        <tbody>
          {(valuation?.positions ?? summary?.positions ?? []).map((p) => {
            const pv = valuation?.positions.find((x) => x.instrumentId === p.instrumentId)
            return (
              <tr key={p.instrumentId}>
                <td><strong>{p.symbol}</strong></td><td>{p.name}</td>
                <td className="num">{fmt(p.quantity, 4)}</td>
                <td className="num">{fmt(p.averageCost)} <span className="muted">{p.currency}</span></td>
                <td className="num">{fmt(p.costBasis)}</td>
                <td className="num">{pv?.price != null ? fmt(pv.price) : '—'}</td>
                <td className="num">{pv?.marketValue != null ? fmt(pv.marketValue) : '—'}</td>
                <td className={`num ${(pv?.unrealizedPnl ?? 0) >= 0 ? 'up' : 'down'}`}>
                  {pv?.unrealizedPnl != null ? `${fmt(pv.unrealizedPnl)} (${fmt(pv.unrealizedPnlPercent ?? 0, 1)}%)` : '—'}
                </td>
              </tr>
            )
          })}
          {(summary?.positions.length ?? 0) === 0 && <tr><td colSpan={8}>No open positions.</td></tr>}
        </tbody>
      </table>
      <p className="muted">Amounts are shown at face value per currency (no FX conversion yet); cost basis includes buy commissions.</p>

      <form className="card" onSubmit={submit}>
        <h3>{editingId ? `Edit transaction #${editingId}` : 'Add transaction'}</h3>
        <label>Type
          <select value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as TransactionType })}>
            {TYPES.map((t) => <option key={t}>{t}</option>)}
          </select>
        </label>
        <label>Date<input type="date" required value={form.date} onChange={(e) => setForm({ ...form, date: e.target.value })} /></label>
        {needsInstrument && (
          <div className="grid gap-1 text-sm">
            Instrument
            <InstrumentPicker value={form.instrumentId} label={form.instrumentLabel} onChange={(id, label) => setForm({ ...form, instrumentId: id, instrumentLabel: label })} />
          </div>
        )}
        {isTrade ? (
          <>
            <label>Quantity<input type="number" step="any" min="0" required value={form.quantity} onChange={(e) => setForm({ ...form, quantity: e.target.value })} /></label>
            <label>Price per unit<input type="number" step="any" min="0" required value={form.price} onChange={(e) => setForm({ ...form, price: e.target.value })} /></label>
            <label>Commission<input type="number" step="any" min="0" value={form.commission} onChange={(e) => setForm({ ...form, commission: e.target.value })} /></label>
          </>
        ) : isSplit ? (
          <label>Split ratio <span className="muted">(e.g. 2 for a 2-for-1 split)</span>
            <input type="number" step="any" min="0" required value={form.quantity} onChange={(e) => setForm({ ...form, quantity: e.target.value })} />
          </label>
        ) : (
          <label>Amount<input type="number" step="any" min="0" required value={form.amount} onChange={(e) => setForm({ ...form, amount: e.target.value })} /></label>
        )}
        {needsDepositFx && <label>Deposit FX rate (PLN per {depositCurrency})
          <input type="number" step="any" min="0.00000001" required value={form.fxRate}
            onChange={e => setForm({ ...form, fxRate: e.target.value })} /></label>}
        {retirementDeposit && (
          <DepositLimit key={account.id} account={account} date={form.date} amount={Number(form.amount)}
            rate={needsDepositFx ? Number(form.fxRate) : 1} original={original} />
        )}
        <label>Note<input value={form.note} onChange={(e) => setForm({ ...form, note: e.target.value })} /></label>
        {error && <p className="error">{error}</p>}
        <button type="submit">{editingId ? 'Save' : 'Add'}</button>
        {editingId && <button type="button" className="secondary" onClick={resetForm}>Cancel</button>}
      </form>

      <h3>Transactions</h3>
      <label>Filter by type
        <select value={typeFilter} onChange={(e) => { setTypeFilter(e.target.value as TransactionType | ''); setPage(1) }}>
          <option value="">All</option>
          {TYPES.map((t) => <option key={t}>{t}</option>)}
        </select>
      </label>
      <table>
        <thead><tr><th>Date</th><th>Type</th><th>Symbol</th><th className="num">Qty</th><th className="num">Price</th><th className="num">Commission</th><th className="num">Amount</th><th /></tr></thead>
        <tbody>
          {txs.map((t) => (
            <tr key={t.id}>
              <td>{t.date}</td><td>{t.type}</td><td>{t.symbol}</td>
              <td className="num">{t.quantity ?? ''}</td><td className="num">{t.price ?? ''}</td>
              <td className="num">{t.commission ? fmt(t.commission) : ''}</td><td className="num">{fmt(t.amount)}</td>
              <td>
                <button className="secondary" onClick={() => startEdit(t)}>Edit</button>{' '}
                <button className="secondary" onClick={() => confirm('Delete transaction?') && remove.mutate(t.id)}>Delete</button>
              </td>
            </tr>
          ))}
          {txs.length === 0 && <tr><td colSpan={8}>No transactions yet.</td></tr>}
        </tbody>
      </table>
      {totalPages > 1 && (
        <div className="ranges">
          <button className="secondary" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>← Prev</button>
          <span className="muted">Page {page} / {totalPages}</span>
          <button className="secondary" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>Next →</button>
        </div>
      )}
    </>
  )
}
