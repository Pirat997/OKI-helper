import type { ComparisonAssumptions } from '../../api'
import { glossary, guideAccounts, guideIntro, guideTitle } from '../../content/retirementAccounts'
import { fillTokens } from './format'

export default function AccountGuide({ assumptions }: { assumptions: ComparisonAssumptions | null }) {
  const text = (value: string) => fillTokens(value, assumptions)
  return (
    <section id="guide" aria-labelledby="guide-title" className="card">
      <h3 id="guide-title">{guideTitle}</h3>
      <p className="muted">{guideIntro}</p>
      <div className="grid gap-3 md:grid-cols-2">
        {guideAccounts.map(account => (
          <article key={account.id} id={`guide-${account.id.toLowerCase()}`}>
            <h4>{account.name}</h4>
            <p>{text(account.definition)}</p>
            <ul className="list-disc pl-5">
              {[...account.qualification, ...account.earlyWithdrawal, account.limitations[0]].map(item => (
                <li key={item}>{text(item)}</li>
              ))}
            </ul>
          </article>
        ))}
      </div>
      <details className="no-print">
        <summary>Glossary</summary>
        <dl>{glossary.map(entry => (
          <div key={entry.id} className="mb-2"><dt className="font-semibold">{entry.term}</dt><dd>{text(entry.definition)}</dd></div>
        ))}</dl>
      </details>
    </section>
  )
}
