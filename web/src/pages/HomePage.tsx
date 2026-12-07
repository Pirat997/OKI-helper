import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api, getAuth, type MarketItem } from '../api'

const fmt = (n: number | null, d = 2) => (n === null ? '—' : n.toLocaleString('pl-PL', { minimumFractionDigits: d, maximumFractionDigits: d }))

function Table({ title, items }: { title: string; items: MarketItem[] }) {
  return (
    <section>
      <h3>{title}</h3>
      <table>
        <thead><tr><th>Symbol</th><th>Name</th><th className="num">Price</th><th className="num">Change</th></tr></thead>
        <tbody>
          {items.map((i) => {
            const cls = i.changePercent === null ? '' : i.changePercent >= 0 ? 'up' : 'down'
            return (
              <tr key={i.symbol}>
                <td><Link to={`/market/${i.symbol}`}><strong>{i.symbol}</strong></Link> <span className="muted">{i.type}</span></td>
                <td>{i.name}</td>
                <td className="num">{fmt(i.price)} {i.price !== null && <span className="muted">{i.currency}</span>}</td>
                <td className={`num ${cls}`}>{i.changePercent === null ? '—' : `${i.changePercent >= 0 ? '+' : ''}${fmt(i.changePercent)}%`}</td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </section>
  )
}

export default function HomePage() {
  const { data, isLoading, isError, dataUpdatedAt } = useQuery({
    queryKey: ['market-overview'],
    queryFn: api.marketOverview,
    refetchInterval: 60_000,
  })
  const loggedIn = !!getAuth()

  return (
    <>
      <div className="hero">
        <h1>Manage your IKE, IKZE and OKI</h1>
        <p className="muted">Track your retirement accounts and watch the market. Prices are delayed and for information only.</p>
        {!loggedIn && <Link to="/login" className="btn">Log in / Register</Link>}
      </div>
      {isLoading && <p>Loading quotes…</p>}
      {isError && <p className="error">Could not load quotes.</p>}
      {data && (
        <>
          <Table title="Warsaw (GPW) stocks" items={data.filter((i) => i.type === 'Stock' && i.market === 'GPW')} />
          <Table title="USA stocks" items={data.filter((i) => i.type === 'Stock' && i.market === 'US')} />
          <Table title="Popular ETFs" items={data.filter((i) => i.type === 'ETF')} />
          <p className="muted">Updated {new Date(dataUpdatedAt).toLocaleTimeString()} · refreshes every minute</p>
        </>
      )}
    </>
  )
}

