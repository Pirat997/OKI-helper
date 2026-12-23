import type { CompareRefundMode, ComparisonEarlyExit, ComparisonOption } from '../../api'
import { OPTION_IDS, REFUND_LABELS, pln } from './format'

export function EarlyWithdrawalPreview({ rows, strategy, strategyName, exitAge }: {
  rows: ComparisonEarlyExit[]; strategy: ComparisonOption; strategyName: string; exitAge: number
}) {
  const nearest = rows
    .filter(row => row.age < exitAge && row.refundMode === strategy.refundMode &&
      row.id === strategy.id && row.fillOrder === strategy.fillOrder)
    .sort((a, b) => a.years - b.years)
    .slice(0, 2)

  return (
    <section className="compare-withdrawal-preview" aria-labelledby="withdrawal-preview-title">
      <h4 id="withdrawal-preview-title">Early withdrawal preview</h4>
      {nearest.length > 0 ? (
        <>
          <p className="muted">
            {REFUND_LABELS[strategy.refundMode]} · {strategyName}. After tax, keeping the same deposit plan:
          </p>
          <ul className="list-disc pl-5">
            {nearest.map(row => <li key={row.years}>
              After {row.years} years (age {row.age}): <strong>{pln(row.net)}</strong> · Taxable brokerage: {pln(row.brokerageNet)}
            </li>)}
          </ul>
          <a className="no-print" href="#early-withdrawal-title">See all withdrawal estimates and taxes</a>
        </>
      ) : <p className="muted">No modeled withdrawal horizon before age {exitAge} is available for this strategy and refund mode.</p>}
    </section>
  )
}

export default function EarlyWithdrawalPanel({ rows, refundMode }: { rows: ComparisonEarlyExit[]; refundMode: CompareRefundMode }) {
  const relevant = rows.filter(row => row.refundMode === refundMode)
  const horizons = [...new Set(relevant.map(row => row.years))].sort((a, b) => a - b)
  return (
    <section className="card" aria-labelledby="early-withdrawal-title">
      <h3 id="early-withdrawal-title">What if you withdraw sooner?</h3>
      <p>
        This model uses age 60 for IKE and 65 for IKZE, plus five contribution years for each. An unqualified IKE exit pays
        Belka tax on gains; an unqualified IKZE exit is taxed on the PIT scale.
      </p>
      <p className="muted">{REFUND_LABELS[refundMode]}. Net after full liquidation, keeping each retirement deposit plan unchanged.
        IKE and IKZE exit taxes are shown separately when due.</p>
      {horizons.length === 0 ? <p className="muted">No 5-, 10- or 15-year horizon fits your projection.</p> : (
        <div className="compare-table-wrap">
          <table aria-labelledby="early-withdrawal-title">
            <thead><tr><th scope="col">Withdraw after</th>{OPTION_IDS.map(id => <th key={id} scope="col">{id}</th>)}<th scope="col">Brokerage</th></tr></thead>
            <tbody>{horizons.map(years => {
              const matching = relevant.filter(row => row.years === years)
              return (
                <tr key={years}>
                  <th scope="row">{years} years (age {matching[0].age})</th>
                  {OPTION_IDS.map(id => {
                    const row = matching.find(item => item.id === id)
                    if (!row) return <td key={id}>—</td>
                    return (
                      <td key={id}>
                        <strong>{pln(row.net)}</strong>
                        {row.ikeExitTax > 0 && <div className="muted">IKE tax: {pln(row.ikeExitTax)}</div>}
                        {row.ikzeExitTax > 0 && <div className="muted">IKZE tax: {pln(row.ikzeExitTax)}</div>}
                      </td>
                    )
                  })}
                  <td>{pln(matching[0].brokerageNet)}</td>
                </tr>
              )
            })}</tbody>
          </table>
        </div>
      )}
    </section>
  )
}
