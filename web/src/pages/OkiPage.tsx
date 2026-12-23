import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { ApiError } from '../api'
import { firstOkiYear, okiIntro, okiModel, okiVerification } from '../content/okiAccount'
import { getPublicTaxYear } from '../publicTaxYearApi'

const money = new Intl.NumberFormat('pl-PL', { style: 'currency', currency: 'PLN' })
const percent = new Intl.NumberFormat('pl-PL', { style: 'percent', maximumFractionDigits: 2 })

export default function OkiPage() {
  const year = Math.max(new Date().getFullYear(), firstOkiYear)
  const tax = useQuery({
    queryKey: ['public-tax-year', year],
    queryFn: () => getPublicTaxYear(year),
    retry: false,
  })

  return (
    <article className="mx-auto grid max-w-3xl gap-3 p-4">
      <header>
        <h1>What is OKI?</h1>
        <p>{okiIntro}</p>
        <p role="note">Provisional rules. {okiVerification}</p>
      </header>
      <section className="card">
        <h2>{year} OKI model assumptions</h2>
        <p>{okiModel}</p>
        {tax.isPending && <p role="status">Loading tax settings…</p>}
        {tax.isError && <p role="alert">{tax.error instanceof ApiError && tax.error.status === 404
          ? `No tax configuration is available for ${year}.`
          : 'Could not load the OKI tax settings.'}</p>}
        {tax.data && (tax.data.okiLimit == null || tax.data.okiTaxRate == null
          ? <p>No OKI settings are available for this year.</p>
          : <dl>
            <dt>Asset exemption</dt><dd>{money.format(tax.data.okiLimit)}</dd>
            <dt>Annual levy above the exemption</dt><dd>{percent.format(tax.data.okiTaxRate)}</dd>
          </dl>)}
      </section>
      <section className="card">
        <h2>How does it differ from IKE and IKZE?</h2>
        <p>IKE can exempt investment gains from tax at a qualified withdrawal. IKZE can reduce income tax when you contribute, with a separate tax at withdrawal. Both have annual contribution limits and retirement withdrawal rules.</p>
        <p>OKI is not part of the retirement account comparison. <Link to="/compare">Compare IKE and IKZE for your income</Link>.</p>
      </section>
      <p className="muted">General information, not financial or tax advice.</p>
    </article>
  )
}
