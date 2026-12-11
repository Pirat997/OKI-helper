import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { getAuth } from '../api'
import {
  contributionKey, contributionsQuery, saveTaxYear, taxYearsQuery,
  type ContributionYear, type TaxYearConfig,
} from '../retirementLimitsApi'

const money = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'PLN', currencyDisplay: 'code' })
const fields = {
  ikeLimit: 'IKE limit', ikzeLimit: 'IKZE limit', ikzeSelfEmployedLimit: 'Self-employed IKZE limit',
  okiLimit: 'OKI asset exemption', pitAllowance: 'PIT allowance', pitThreshold: 'PIT threshold',
  pitLowerRate: 'Lower PIT rate', pitUpperRate: 'Upper PIT rate', belkaRate: 'Belka rate',
  ikzeExitRate: 'IKZE exit rate', okiTaxRate: 'OKI tax rate',
} satisfies Record<Exclude<keyof TaxYearConfig, 'year'>, string>
const fieldKeys = Object.keys(fields) as (keyof typeof fields)[]
const yearLabel = (year: number) => year === 2027 ? '2027 (provisional)' : String(year)

function ContributionProgress({ row }: { row: ContributionYear }) {
  const { contributed, limit } = row
  if (limit === null) return <>Limit unavailable for this account or year</>
  if (row.accountType === 'OKI') return <>{row.year < 2027 ? 'OKI starts in 2027.' : 'Asset exemption, not an annual deposit limit.'}</>
  const over = contributed > limit
  return (
    <>
      {limit > 0 && <progress aria-label={`${row.accountName} ${row.year} contribution progress`}
        max={limit} value={Math.max(0, Math.min(contributed, limit))} />}
      {limit === 0 && 'Zero limit. '}
      <span className={over ? 'error' : 'muted'}>
        {over ? `${money.format(contributed - limit)} over limit` : `${money.format(limit - contributed)} remaining`}
      </span>
    </>
  )
}

function ContributionHistory({ rows }: { rows: ContributionYear[] }) {
  const accounts = new Map<ContributionYear['accountId'], ContributionYear[]>()
  for (const row of rows) {
    const years = accounts.get(row.accountId)
    if (years) years.push(row)
    else accounts.set(row.accountId, [row])
  }
  if (!rows.length) return <p>No contribution history yet.</p>
  return Array.from(accounts, ([id, years]) => (
    <div key={id} className="card overflow-x-auto">
      <table>
        <caption>{years[0].accountName} ({years[0].accountType})</caption>
        <thead><tr><th>Year</th><th>Contributed</th><th>{years[0].accountType === 'OKI' ? 'Asset exemption' : 'Annual limit'}</th><th>Progress</th></tr></thead>
        <tbody>{years.sort((a, b) => b.year - a.year).map(row => (
          <tr key={row.year}>
            <th scope="row">{yearLabel(row.year)}</th>
            <td>{money.format(row.contributed)}</td>
            <td>{row.limit === null ? '—' : money.format(row.limit)}</td>
            <td><ContributionProgress row={row} /></td>
          </tr>
        ))}</tbody>
      </table>
    </div>
  ))
}

function TaxYearEditor({ years }: { years: TaxYearConfig[] }) {
  const client = useQueryClient()
  const [selected, setSelected] = useState<number | 'new'>(years.length ? Math.max(...years.map(y => y.year)) : 'new')
  const config = years.find(y => y.year === selected)
  const [problem, setProblem] = useState('')
  const save = useMutation({
    mutationFn: saveTaxYear,
    onSuccess: async (_, saved) => {
      await Promise.all([
        client.invalidateQueries({ queryKey: taxYearsQuery.queryKey }),
        client.invalidateQueries({ queryKey: contributionKey }),
      ])
      setSelected(saved.year)
    },
  })

  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const data = new FormData(e.currentTarget)
    const year = Number(data.get('year'))
    if (selected === 'new' && years.some(y => y.year === year)) {
      setProblem('That year already exists. Select it to edit its configuration.')
      return
    }
    setProblem('')
    const values = { year } as TaxYearConfig
    for (const field of fieldKeys) values[field] = Number(data.get(field))
    save.mutate(values)
  }

  return (
    <div className="card">
      <label>Configuration to edit
        <select value={selected} disabled={save.isPending} onChange={e => {
          setSelected(e.target.value === 'new' ? 'new' : Number(e.target.value))
          setProblem('')
          save.reset()
        }}>
          {[...years].sort((a, b) => b.year - a.year).map(y =>
            <option key={y.year} value={y.year}>{yearLabel(y.year)}</option>)}
          <option value="new">Add tax year</option>
        </select>
      </label>
      <form key={selected} onSubmit={submit}>
        <fieldset disabled={save.isPending}>
          <legend>{selected === 'new' ? 'New tax year' : `Edit ${yearLabel(selected)}`}</legend>
          <label>Year
            <input name="year" type="number" step="1" min="1" max="9999" required readOnly={selected !== 'new'}
              defaultValue={config?.year} />
          </label>
          {fieldKeys.map(field => {
            const rate = field.endsWith('Rate')
            return <label key={field}>{fields[field]} ({rate ? 'fraction, 0–1' : 'PLN'})
              <input name={field} type="number" required min="0" max={rate ? 1 : undefined}
                step="any" defaultValue={config?.[field]} />
            </label>
          })}
          <button type="submit">{save.isPending ? 'Saving…' : 'Save tax year'}</button>
        </fieldset>
      </form>
      {(problem || save.isError) && <p role="alert" className="error">{problem || save.error?.message}</p>}
      {!problem && save.isSuccess && <p role="status">Saved tax year {save.variables.year}.</p>}
    </div>
  )
}

function AnnualLimits() {
  const years = useQuery(taxYearsQuery)
  return (
    <section>
      <h3>Annual limits (PLN)</h3>
      {years.isPending && <p>Loading configuration…</p>}
      {years.isError && <p role="alert">Could not load configuration: {years.error.message}</p>}
      {years.data && <>
        <div className="overflow-x-auto"><table aria-label="Configured annual limits">
          <thead><tr><th>Year</th><th>IKE</th><th>IKZE</th><th>IKZE (self-employed)</th><th>OKI asset exemption (scenario)</th></tr></thead>
          <tbody>{years.data.map(y => <tr key={y.year}><th scope="row">{yearLabel(y.year)}</th>
            {[y.ikeLimit, y.ikzeLimit, y.ikzeSelfEmployedLimit, y.okiLimit].map((n, i) =>
              <td key={i}>{money.format(n)}</td>)}</tr>)}</tbody>
        </table></div>
        {getAuth()?.roles?.includes('Admin') && <TaxYearEditor years={years.data} />}
      </>}
    </section>
  )
}

export default function RetirementLimits() {
  const [selfEmployed, setSelfEmployed] = useState(false)
  const history = useQuery(contributionsQuery(selfEmployed))
  return (
    <>
      <AnnualLimits />
      <section>
        <h3>Contribution history</h3>
        <label><input type="checkbox" checked={selfEmployed} onChange={e => setSelfEmployed(e.target.checked)} />
          Use self-employed IKZE limit</label>
        <p className="muted">Leave unchecked to use the standard IKZE limit. Deposits count at their recorded PLN exchange rate.
          Edit or delete an incorrect deposit; withdrawals and transfers do not restore quota.
          The 2027 values are planning assumptions, not confirmed rules.</p>
        {history.isPending && <p>Loading contributions…</p>}
        {history.isError && <p role="alert">Could not load contributions: {history.error.message}</p>}
        {history.data && <ContributionHistory rows={history.data} />}
      </section>
    </>
  )
}
