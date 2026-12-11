import { useState, type FormEvent } from 'react'
import { useMutation } from '@tanstack/react-query'
import { projectRetirement, type PlannerWrapper, type ProjectionInput } from '../retirementPlannerApi'

const money = new Intl.NumberFormat('en-PL', { style: 'currency', currency: 'PLN' })

export default function RetirementPlanner() {
  const [wrapper, setWrapper] = useState<PlannerWrapper>('IKE')
  const [currentAge, setCurrentAge] = useState('35')
  const currentYear = new Date().getFullYear()
  const year = wrapper === 'OKI' ? Math.max(currentYear, 2027) : currentYear
  const projection = useMutation({
    mutationFn: (input: ProjectionInput) => projectRetirement(wrapper, input),
  })
  const result = projection.data?.result

  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    const number = (name: keyof ProjectionInput) => Number(form.get(name))
    projection.mutate({
      year: number('year'),
      currentAge: Number(currentAge),
      retirementAge: number('retirementAge'),
      annualContribution: number('annualContribution'),
      expectedReturn: number('expectedReturn') / 100,
      inflation: number('inflation') / 100,
      contributionGrowth: number('contributionGrowth') / 100,
      annualGrossSalary: number('annualGrossSalary'),
      selfEmployed: form.has('selfEmployed'),
      earlyPension: form.has('earlyPension'),
      priorContributionYears: number('priorContributionYears'),
      seed: form.get('seed') === '' ? null : number('seed'),
      volatility: number('volatility') / 100,
    })
  }

  return (
    <section>
      <h3>Retirement planner</h3>
      <form className="card" onSubmit={submit} onChange={() => projection.reset()}>
        <fieldset className="grid gap-3" disabled={projection.isPending}>
          <legend>Projection assumptions</legend>
          <label>Account wrapper
            <select value={wrapper} onChange={e => setWrapper(e.target.value as PlannerWrapper)}>
              <option>IKE</option><option>IKZE</option><option>OKI</option>
            </select>
          </label>
          <label>Starting tax year
            <input key={wrapper} name="year" type="number" required min={wrapper === 'OKI' ? 2027 : wrapper === 'IKE' ? 2004 : 2012} max="9999" defaultValue={year} />
          </label>
          <p>Start from zero savings. The selected year’s configured rules, salary and limits stay fixed. Contributions go in before each year’s return; brokerage invests the same accepted contributions.</p>
          {wrapper === 'IKE' && <p>The model treats IKE withdrawals as tax-free from age 60 (55 with pension entitlement), with contributions in at least five calendar years.</p>}
          {wrapper === 'IKZE' && <p>A qualified IKZE withdrawal requires age 65 and contributions in at least five calendar years. The model approximates progressive PIT using annual gross salary as taxable income and reinvests refunds separately.</p>}
          {wrapper === 'OKI' && <p>OKI rules are provisional and unverified until 2027. The model applies an annual asset tax to the balance above the threshold, not an annual contribution cap.</p>}
          <label>Current age
            <input type="number" required min={wrapper === 'OKI' ? 18 : 16} max="119" value={currentAge} onChange={e => setCurrentAge(e.target.value)} />
          </label>
          <label>Retirement age
            <input name="retirementAge" type="number" required min={Number(currentAge) + 1} max="120" defaultValue="65" />
          </label>
          <label>Annual contribution (PLN)
            <input name="annualContribution" type="number" required min="0" step="0.01" defaultValue="6000" />
          </label>
          <label>Expected annual return (%)
            <input name="expectedReturn" type="number" required step="any" defaultValue="5" />
          </label>
          <label>Annual inflation (%)
            <input name="inflation" type="number" required step="any" defaultValue="2.5" />
          </label>
          <label>Annual contribution growth (%)
            <input name="contributionGrowth" type="number" required step="any" defaultValue="2" />
          </label>
          {wrapper !== 'OKI' && <label>Prior contribution years
            <input name="priorContributionYears" type="number" required min="0" defaultValue="0" />
          </label>}
          {wrapper === 'IKE' && <label><input name="earlyPension" type="checkbox" /> Pension entitlement from age 55</label>}
          {(wrapper === 'IKZE' || (wrapper === 'IKE' && Number(currentAge) < 18)) &&
            <label>Annual gross salary (PLN)
              <input name="annualGrossSalary" type="number" required min="0" step="0.01" defaultValue="100000" />
            </label>}
          {wrapper === 'IKZE' &&
            <label><input name="selfEmployed" type="checkbox" /> Use the self-employed IKZE limit</label>
          }
          <label>Monte Carlo seed (optional)
            <input name="seed" type="number" min="-2147483648" max="2147483647" aria-describedby="planner-seed-help" />
          </label>
          <small id="planner-seed-help">Leave blank for a deterministic projection. Enter an integer to include a repeatable range of simulated outcomes.</small>
          <label>Annual volatility for simulation (%)
            <input name="volatility" type="number" required min="0" step="any" defaultValue="15" />
          </label>
          <button type="submit">{projection.isPending ? 'Calculating…' : 'Calculate projection'}</button>
        </fieldset>
      </form>
      {projection.isError && <p role="alert" className="error">{projection.error.message}</p>}
      <div aria-live="polite">
        {result && <section className="card">
          <h4>{wrapper} projection at retirement</h4>
          <dl>
            <dt>Net value</dt><dd>{money.format(result.net)}</dd>
            <dt>Net value in today’s money</dt><dd>{money.format(result.realNet)}</dd>
            <dt>Net value in a brokerage account</dt><dd>{money.format(result.brokerageNet)}</dd>
            {wrapper === 'IKZE' && <><dt>First-year tax refund</dt><dd>{money.format(result.firstYearRefund)}</dd></>}
          </dl>
          {result.band && <>
            <h4>Monte Carlo percentiles</h4>
            <dl>
              <dt>10th percentile</dt><dd>{money.format(result.band.p10)}</dd>
              <dt>Median (50th percentile)</dt><dd>{money.format(result.band.p50)}</dd>
              <dt>90th percentile</dt><dd>{money.format(result.band.p90)}</dd>
            </dl>
          </>}
          <details>
            <summary>Year-by-year projection</summary>
            <div className="overflow-x-auto">
              <table>
                <thead><tr>
                  <th>Year</th><th>Age at exit</th><th>Contribution</th>
                  {wrapper === 'IKZE' && <><th>Refund</th><th>Reinvested refund balance</th></>}
                  {wrapper === 'OKI' ? <th>Asset tax</th> : <th>Qualified exit</th>}
                  <th>Net if withdrawn</th><th>Brokerage net</th>
                </tr></thead>
                <tbody>{result.years.map(y => <tr key={y.year}>
                  <td>{y.year}</td><td>{y.age}</td><td>{money.format(y.contribution)}</td>
                  {wrapper === 'IKZE' && <><td>{money.format(y.refund)}</td><td>{money.format(y.refundBalance)}</td></>}
                  <td>{wrapper === 'OKI' ? money.format(y.assetTax) : y.qualifiedExit ? 'Yes' : 'No'}</td>
                  <td>{money.format(y.net)}</td><td>{money.format(y.brokerageNet)}</td>
                </tr>)}</tbody>
              </table>
            </div>
          </details>
        </section>}
      </div>
      <p className="muted">These estimates are not financial or tax advice. Actual returns and future tax rules may differ.</p>
    </section>
  )
}
