import type { CompareAssumptions, CompareEarlyExit } from '../../api'
import { horizonLabel } from './model'
import { pln, WRAPPERS } from './format'
import Term from './Term'

function qualifyText(rows: CompareEarlyExit[]) {
  const age = rows.map(r => r.qualifiesAtAge).find((a): a is number => a != null)
  if (age != null) return `Qualifies from age ${age}`
  return rows.every(r => r.qualified) ? 'Qualified at every horizon' : 'Does not qualify before the retirement horizon'
}

export default function EarlyWithdrawalPanel({ earlyExit, assumptions }: { earlyExit: CompareEarlyExit[]; assumptions: CompareAssumptions }) {
  const lastYears = Math.max(...earlyExit.map(e => e.years))
  return (
    <section className="card" aria-labelledby="early-title">
      <h4 id="early-title">What happens if I withdraw early?</h4>
      <p className="muted">
        Each account is shown on its own with the yearly amount the comparison puts into it. The <Term id="qualified" assumptions={assumptions}>qualified withdrawal</Term> rules
        decide the exit tax; the early exit penalty is the extra tax compared with a qualified withdrawal of the same balance.
      </p>
      <div className="grid gap-4 lg:grid-cols-3">
        {WRAPPERS.map(account => {
          const rows = earlyExit.filter(e => e.account === account).sort((a, b) => a.years - b.years)
          if (rows.length === 0) return null
          return (
            <div key={account} aria-label={`${account} early withdrawal`}>
              <h5>{account} — {qualifyText(rows)}</h5>
              <div className="overflow-x-auto">
                <table>
                  <thead>
                    <tr><th>Exit</th><th>Status</th><th>Exit tax</th><th>If qualified</th><th>Early exit penalty</th></tr>
                  </thead>
                  <tbody>
                    {rows.map(r => (
                      <tr key={r.years}>
                        <td>{horizonLabel(r.years, r.exitAge, r.years === lastYears)}</td>
                        <td>{r.qualified ? 'Qualified' : <strong className="text-red-400">Early – taxed</strong>}</td>
                        <td>{pln(r.exitTax)}</td>
                        <td>{pln(r.exitTaxIfQualified)}</td>
                        <td>{r.earlyExitPenalty > 0 ? <strong>{pln(r.earlyExitPenalty)}</strong> : pln(0)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )
        })}
      </div>
    </section>
  )
}
