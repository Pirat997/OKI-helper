import type { CompareAssumptions } from '../../api'
import { glossary, guideAccounts, guideIntro, guideTitle, type GuideAccount } from '../../content/retirementAccounts'
import { fillTokens } from './format'

function List({ title, items, a }: { title: string; items: string[]; a: CompareAssumptions | null }) {
  return (
    <>
      <h5>{title}</h5>
      <ul className="list-disc pl-5">{items.map(t => <li key={t}>{fillTokens(t, a)}</li>)}</ul>
    </>
  )
}

function AccountSection({ account, a }: { account: GuideAccount; a: CompareAssumptions | null }) {
  const text = (t: string) => fillTokens(t, a)
  return (
    <article className="card" id={`guide-${account.id.toLowerCase()}`}>
      <h4>
        {account.name}
        {account.provisional && <span className="ml-2 rounded bg-amber-900/40 px-2 py-0.5 text-xs text-amber-300">provisional — verify</span>}
      </h4>
      <p>{text(account.definition)}</p>
      <List title="Main benefits" items={account.benefits} a={a} />
      <List title="Limitations" items={account.limitations} a={a} />
      <List title="Age and qualification rules" items={account.qualification} a={a} />
      <List title="Early withdrawal and taxes" items={account.earlyWithdrawal} a={a} />
      <h5>Partial withdrawals</h5>
      <p>{text(account.partialWithdrawals)}</p>
      <h5>Transfers</h5>
      <p>{text(account.transfers)}</p>
      <h5>Inheritance</h5>
      <p>{text(account.inheritance)}</p>
      <h5>Typical investor</h5>
      <p>{text(account.typicalInvestor)}</p>
    </article>
  )
}

export default function AccountGuide({ assumptions }: { assumptions: CompareAssumptions | null }) {
  return (
    <section id="guide" aria-labelledby="guide-title" className="grid grid-cols-[minmax(0,1fr)] gap-4">
      <h3 id="guide-title">{guideTitle}</h3>
      <p className="muted">{guideIntro}</p>
      {guideAccounts.map(acc => <AccountSection key={acc.id} account={acc} a={assumptions} />)}
      <section className="card" aria-labelledby="glossary-title">
        <h4 id="glossary-title">Glossary</h4>
        <dl>
          {glossary.map(g => (
            <div key={g.id} className="mb-2">
              <dt className="font-semibold">{g.term}</dt>
              <dd>{fillTokens(g.definition, assumptions)}</dd>
            </div>
          ))}
        </dl>
      </section>
    </section>
  )
}
