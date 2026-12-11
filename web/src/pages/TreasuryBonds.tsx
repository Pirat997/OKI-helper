import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type Account } from '../api'
import { series, treasuryApi, type BondHolding, type BondSeries, type BondTerms, type BondValuation, type HoldingInput } from '../treasuryApi'

const holdingsKey = ['treasury-bonds', 'holdings'] as const
const pln = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'PLN' })
const grid = 'grid gap-3 sm:grid-cols-2'

function today() {
  const date = new Date()
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

function BondFields({ initial }: { initial?: BondTerms }) {
  const [selected, setSelected] = useState<BondSeries>(initial?.series ?? 'EDO')
  const inflation = selected === 'EDO' || selected === 'COI'
  const indexed = inflation || selected === 'ROR' || selected === 'DOR'
  return <div className={grid}>
    <label>Series<select name="series" value={selected} onChange={e => setSelected(e.target.value as BondSeries)}>
      {series.map(s => <option key={s}>{s}</option>)}
    </select></label>
    <label>Purchase date<input required type="date" name="purchaseDate" defaultValue={initial?.purchaseDate ?? today()} /></label>
    <label>Quantity<input required type="number" name="quantity" min="1" step="1" defaultValue={initial?.quantity ?? 1} /></label>
    <label>{indexed ? 'First-period annual rate (%)' : 'Fixed annual rate (%)'}
      <input required type="number" name="firstRatePercent" min="0" step="any" defaultValue={initial?.firstRatePercent} />
    </label>
    {indexed && <>
      <label>{inflation ? 'Assumed inflation (%)' : 'Assumed reference rate (%)'}
        <input required type="number" step="any" name="indexRatePercent" defaultValue={initial?.indexRatePercent} />
      </label>
      <label>Margin (percentage points)<input required type="number" step="any" name="marginPercent" defaultValue={initial?.marginPercent ?? 0} /></label>
    </>}
    {selected !== 'OTS' && <label>Early redemption fee per bond (PLN)
      <input required type="number" min="0" step="any" name="feePerBond" defaultValue={initial?.feePerBond ?? 0} />
    </label>}
  </div>
}

function readTerms(form: FormData): BondTerms {
  return {
    series: form.get('series') as BondSeries, purchaseDate: String(form.get('purchaseDate')),
    quantity: Number(form.get('quantity')), firstRatePercent: Number(form.get('firstRatePercent')),
    marginPercent: Number(form.get('marginPercent')), indexRatePercent: Number(form.get('indexRatePercent')),
    feePerBond: Number(form.get('feePerBond')),
  }
}

function Valuation({ value }: { value: BondValuation }) {
  return <>
    <p>As of {value.asOf} · Matures {value.maturityDate}</p>
    <div className="stats">
      <div>Principal<strong>{pln.format(value.principal)}</strong></div>
      <div>Current value<strong>{pln.format(value.currentValue)}</strong></div>
      <div>Paid coupons<strong>{pln.format(value.paidCoupons)}</strong></div>
      <div>Early redemption value<strong>{pln.format(value.earlyRedemptionValue)}</strong></div>
    </div>
    <details>
      <summary>Projected coupon and maturity calendar</summary>
      <p className="muted">Cash payments over the full issue life, not ledger transactions. Maturity includes the final coupon, if payable. Capitalized interest stays in the bond.</p>
      <table><thead><tr><th>Date</th><th>Payment</th><th className="num">Amount (PLN)</th></tr></thead>
        <tbody>{value.calendar.map(event => <tr key={`${event.date}-${event.kind}`}>
          <td>{event.date}</td><td>{event.kind}</td><td className="num">{pln.format(event.amount)}</td>
        </tr>)}</tbody>
      </table>
    </details>
  </>
}

function Calculator() {
  const calculate = useMutation({ mutationFn: treasuryApi.calculate })
  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    calculate.mutate({ ...readTerms(form), asOf: String(form.get('asOf')) || undefined })
  }
  return <section className="card">
    <h3>Bond calculator</h3>
    <p className="muted">Estimate a bond without saving a holding or selecting an account.</p>
    <form aria-label="Bond calculator" className="grid gap-3" onSubmit={submit} onChange={() => calculate.reset()}>
      <BondFields />
      <label>Valuation date (defaults to today)<input type="date" name="asOf" /></label>
      <button disabled={calculate.isPending}>{calculate.isPending ? 'Calculating…' : 'Calculate'}</button>
    </form>
    {calculate.error && <p className="error" role="alert">{calculate.error.message}</p>}
    {calculate.data && <Valuation value={calculate.data} />}
  </section>
}

function HoldingForm({ accounts, initial, close }: { accounts: Account[]; initial?: BondHolding; close: () => void }) {
  const qc = useQueryClient()
  const save = useMutation({
    mutationFn: (input: HoldingInput) => initial ? treasuryApi.update(initial.id, input) : treasuryApi.create(input),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: holdingsKey }); close() },
  })
  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    save.mutate({ ...readTerms(form), accountId: Number(form.get('accountId')) })
  }
  return <form className="card" aria-label="Holding details" onSubmit={submit}>
    <h4>{initial ? 'Edit holding' : 'Add holding'}</h4>
    <label>Account<select required name="accountId" defaultValue={initial?.accountId ?? ''}>
      <option value="" disabled>Select an account</option>
      {accounts.map(a => <option key={a.id} value={a.id}>{a.name} ({a.type})</option>)}
    </select></label>
    <BondFields initial={initial} />
    {save.error && <p className="error" role="alert">{save.error.message}</p>}
    <div className="flex gap-2">
      <button disabled={save.isPending}>Save holding</button>
      <button disabled={save.isPending} type="button" className="secondary" onClick={close}>Cancel</button>
    </div>
  </form>
}

function Holdings() {
  const qc = useQueryClient()
  const accounts = useQuery({ queryKey: ['accounts'], queryFn: api.accounts,
    select: data => data.filter(a => a.type === 'IKE' || a.type === 'IKZE') })
  const holdings = useQuery({ queryKey: holdingsKey, queryFn: treasuryApi.holdings })
  const [editor, setEditor] = useState<BondHolding | 'new' | null>(null)
  const remove = useMutation({
    mutationFn: treasuryApi.remove,
    onSuccess: () => qc.invalidateQueries({ queryKey: holdingsKey }),
  })
  return <section>
    <h3>My bond holdings</h3>
    <p>These manual IKE/IKZE holdings are a separate register. Purchases, coupons and redemptions are not booked to the transaction ledger and do not change portfolio balances or contribution totals.</p>
    {accounts.error && <p className="error" role="alert">Accounts: {accounts.error.message}</p>}
    {accounts.data?.length === 0 && <p className="muted">Create an IKE or IKZE account to save a holding.</p>}
    {editor && accounts.data && <HoldingForm key={editor === 'new' ? 'new' : editor.id} accounts={accounts.data}
      initial={editor === 'new' ? undefined : editor} close={() => setEditor(null)} />}
    {!editor && !!accounts.data?.length && <button onClick={() => setEditor('new')}>Add holding</button>}
    {holdings.isLoading && <p>Loading holdings…</p>}
    {holdings.error && <p className="error" role="alert">Holdings: {holdings.error.message}</p>}
    {remove.error && <p className="error" role="alert">{remove.error.message}</p>}
    {holdings.data?.length === 0 && <p>No bond holdings yet.</p>}
    {holdings.data?.map(h => <article className="card" key={h.id}>
      <h4>{h.series} · {accounts.data?.find(a => a.id === h.accountId)?.name ?? `Account #${h.accountId}`}</h4>
      <span>{h.quantity} {h.quantity === 1 ? 'bond' : 'bonds'} · Purchased {h.purchaseDate}</span>
      <Valuation value={h.valuation} />
      <div className="flex gap-2">
        <button className="secondary" disabled={!!editor || !accounts.data?.length || remove.isPending} onClick={() => setEditor(h)}>Edit</button>
        <button className="secondary" disabled={!!editor || remove.isPending}
          onClick={() => confirm(`Delete this ${h.series} holding purchased on ${h.purchaseDate}?`) && remove.mutate(h.id)}>Delete</button>
      </div>
    </article>)}
  </section>
}

export default function TreasuryBonds() {
  return <>
    <h3>Treasury bonds</h3>
    <p>Enter annual rates as percentages (5 means 5%). For each reset period, the projection reuses your inflation or reference rate assumption and margin, not historical or forecast rates.</p>
    <p className="muted">Before maturity, OTS returns principal only. For other series, the estimated fee cannot exceed the interest still held in the bond, including capitalized interest. Coupons already paid are separate. Check the issue terms for actual payments and fees.</p>
    <Calculator />
    <Holdings />
  </>
}
