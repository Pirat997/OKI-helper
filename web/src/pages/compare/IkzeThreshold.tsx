import type { ComparisonIncomeBand, ComparisonSalarySensitivity } from '../../api'

const incomeAmount = new Intl.NumberFormat('pl-PL', { maximumSignificantDigits: 16 })
const incomePln = (income: number) => `${incomeAmount.format(income)} PLN`

function bandLabel({ fromIncome, toIncome, fromInclusive, toInclusive }: ComparisonIncomeBand) {
  if (fromIncome === toIncome) return `At ${incomePln(fromIncome)} only`
  return `${fromInclusive ? 'From' : 'Above'} ${incomePln(fromIncome)} ${toInclusive ? 'through' : 'to below'} ${incomePln(toIncome)}`
}

export default function IkzeThreshold({ sensitivity, bands }: {
  sensitivity: ComparisonSalarySensitivity; bands?: ComparisonIncomeBand[]
}) {
  const { minIncome, maxIncome, incomeKind } = sensitivity
  const incomeLabel = incomeKind === 'MonthlyGrossSalary' ? 'monthly gross salary' : 'yearly taxable income'
  const sorted = bands?.slice().sort((a, b) => a.fromIncome - b.fromIncome || Number(b.fromInclusive) - Number(a.fromInclusive))
  const first = sorted?.[0]
  return (
    <div className="compare-ikze-income">
      <h4>When does the model’s overall ranking favor a plan that funds IKZE?</h4>
      <p className="muted">This is not a threshold for the headline account choice or for showing the optional panel.
        The model ranks all account scenarios, including combined plans, and checks whether the winner beats brokerage.</p>
      {first ? (
        <p>The first band starts {first.fromInclusive ? 'at' : 'above'} <strong>{incomePln(first.fromIncome)}</strong> {incomeLabel}.</p>
      ) : <p>{sorted ? 'No IKZE recommendation threshold in this tested range.'
        : 'IKZE recommendation bands are unavailable for this result.'}</p>}
      {sorted && <details>
        <summary>Tested income range and bands</summary>
        <p>Tested {incomeLabel}: {incomePln(minIncome)} to {incomePln(maxIncome)}, holding your other inputs fixed.</p>
        {first && <ul className="list-disc pl-5" aria-label="Tested IKZE recommendation bands">
          {sorted.map(band => <li key={bandLabel(band)}>{bandLabel(band)}</li>)}
        </ul>}
        <p className="muted">These bands include combined strategies and brokerage, unlike the IKE vs IKZE break-even above.</p>
      </details>}
    </div>
  )
}
