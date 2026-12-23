import { useState } from 'react'
import type { CompareOptionId, CompareRefundMode, ComparisonRecommendation, ComparisonResult } from '../../api'
import { REFUND_LABELS, pln, signedPln, sameMoney } from './format'
import { combinedAlias, distinctOptions, strategyLabel } from './strategies'

type Strategy = CompareOptionId | 'Brokerage'

export default function HorizonExplorer({ result, refundMode, modelRecommendation, currentAge, retirementAge }: {
  result: ComparisonResult; refundMode: CompareRefundMode; modelRecommendation?: ComparisonRecommendation
  currentAge: number; retirementAge: number
}) {
  const [choice, setChoice] = useState<Strategy>()
  const options = distinctOptions(result, refundMode)
  const preferred = choice ?? (modelRecommendation && modelRecommendation.net > result.brokerageNet &&
    !sameMoney(modelRecommendation.net, result.brokerageNet) ? modelRecommendation.id : 'Brokerage')
  const requested = result.options.find(option => option.id === preferred && option.refundMode === refundMode)
  const selected = requested && (combinedAlias(requested, options) ?? requested)
  const strategy = selected?.id ?? 'Brokerage'
  const series = selected?.years ?? options[0]?.years
  const retirementYears = retirementAge - currentAge
  const horizons = [...new Set([5, 10, 15, retirementYears])].sort((a, b) => a - b)

  return (
    <section className="card" aria-labelledby="horizon-title">
      <h3 id="horizon-title">Explore withdrawal outcomes</h3>
      <label className="compare-inline no-print">
        Strategy to explore
        <select value={strategy} onChange={event => {
          const value = event.target.value
          setChoice(options.find(option => option.id === value)?.id ?? 'Brokerage')
        }}>
          {options.map(option => <option key={option.id} value={option.id}>{strategyLabel(option)}</option>)}
          <option value="Brokerage">Taxable brokerage</option>
        </select>
      </label>
      <p className="muted">
        {selected ? `${strategyLabel(selected)} · ${REFUND_LABELS[refundMode]}. The retirement plan’s split stays the same at each horizon, including any brokerage overflow.`
          : 'Taxable brokerage · Same budget, no IKZE refund.'}
      </p>
      <div className="compare-table-wrap">
        <table aria-labelledby="horizon-title">
          <thead><tr>
            <th scope="col">Withdrawal horizon</th>
            <th scope="col" className="num">After-tax value</th>
            <th scope="col" className="num">Your own deposits</th>
            <th scope="col" className="num">Gain / loss vs deposits</th>
          </tr></thead>
          <tbody>{horizons.map(years => {
            const age = currentAge + years
            const row = years <= retirementYears ? series?.find(year => year.age === age) : undefined
            const label = `${years} ${years === 1 ? 'year' : 'years'}${years > retirementYears ? '' : ` (age ${age})`}`
            const net = row && (selected ? row.net : row.brokerageNet)
            const delta = row && net !== undefined ? net - row.contributions : 0
            const gain = Math.abs(delta) < 0.005 ? 0 : delta
            return <tr key={years}>
              <th scope="row">{years === retirementYears ? `Retirement · ${label}` : label}</th>
              {row && net !== undefined ? <>
                <td className="num compare-number">{pln(net)}</td>
                <td className="num compare-number">{pln(row.contributions)}</td>
                <td className={`num compare-number compare-delta-${gain > 0 ? 'positive' : gain < 0 ? 'negative' : 'neutral'}`}>
                  {signedPln(gain)}
                </td>
              </> : <td colSpan={3}>{years > retirementYears ? 'Unavailable — beyond your selected retirement age' : 'Unavailable'}</td>}
            </tr>
          })}</tbody>
        </table>
      </div>
      <p className="muted">
        Gain or loss is the after-tax value minus what you paid in. Retained IKZE refunds count toward that gain, including any refund still due, so it is not just investment earnings.
        Spent IKZE refunds are excluded from both the withdrawal value and the gain or loss.
      </p>
    </section>
  )
}
