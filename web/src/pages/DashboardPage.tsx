import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { Cell, Legend, Pie, PieChart, ResponsiveContainer, Tooltip } from 'recharts'
import { api, type AllocationSlice } from '../api'

const fmt = (n: number, d = 2) => n.toLocaleString('pl-PL', { minimumFractionDigits: d, maximumFractionDigits: d })
const COLORS = ['#4c6ef5', '#8ea2ff', '#63e6be', '#ffd43b', '#ff8787', '#da77f2', '#74c0fc']

function AllocationChart({ title, data }: { title: string; data: AllocationSlice[] }) {
  if (data.length === 0) return null
  return (
    <div className="card">
      <h3>{title}</h3>
      <ResponsiveContainer width="100%" height={220}>
        <PieChart>
          <Pie data={data} dataKey="value" nameKey="key" innerRadius={50} outerRadius={80} paddingAngle={2}>
            {data.map((_, i) => <Cell key={i} fill={COLORS[i % COLORS.length]} />)}
          </Pie>
          <Tooltip contentStyle={{ background: '#171b24', border: '1px solid #272d3a' }} formatter={(v) => fmt(Number(v))} />
          <Legend />
        </PieChart>
      </ResponsiveContainer>
    </div>
  )
}

export default function DashboardPage() {
  const { data, isLoading, isError } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard })

  if (isLoading) return <p>Loading dashboard…</p>
  if (isError || !data) return <p className="error">Could not load the dashboard.</p>

  return (
    <>
      <h2>Dashboard</h2>
      <div className="stats">
        <div><span className="muted">Cash</span><strong>{fmt(data.totalCash)}</strong></div>
        <div><span className="muted">Market value</span><strong>{data.totalMarketValue != null ? fmt(data.totalMarketValue) : '—'}</strong></div>
        <div><span className="muted">Unrealized P/L</span>
          <strong className={(data.totalUnrealizedPnl ?? 0) >= 0 ? 'up' : 'down'}>
            {data.totalUnrealizedPnl != null ? fmt(data.totalUnrealizedPnl) : '—'}
          </strong>
        </div>
        <div><span className="muted">Realized P/L</span><strong className={data.totalRealizedPnl >= 0 ? 'up' : 'down'}>{fmt(data.totalRealizedPnl)}</strong></div>
        {data.xirr != null && (
          <div><span className="muted">XIRR (all accounts)</span><strong className={data.xirr >= 0 ? 'up' : 'down'}>{(data.xirr * 100).toFixed(1)}%</strong></div>
        )}
      </div>
      <p className="muted">
        Totals are shown at face value across currencies (no FX conversion yet) and XIRR is a money-weighted return
        from deposits/withdrawals/transfers to today's value — not financial advice.
      </p>

      <h3>Accounts</h3>
      <table>
        <thead><tr><th>Type</th><th>Name</th><th className="num">Cash</th><th className="num">Market value</th><th className="num">Unrealized P/L</th><th className="num">XIRR</th></tr></thead>
        <tbody>
          {data.accounts.map((a) => (
            <tr key={a.accountId}>
              <td>{a.type}</td><td><Link to={`/accounts/${a.accountId}`}>{a.name}</Link></td>
              <td className="num">{fmt(a.cash)}</td>
              <td className="num">{a.marketValue != null ? fmt(a.marketValue) : '—'}</td>
              <td className={`num ${(a.unrealizedPnl ?? 0) >= 0 ? 'up' : 'down'}`}>{a.unrealizedPnl != null ? fmt(a.unrealizedPnl) : '—'}</td>
              <td className="num">{a.xirr != null ? `${(a.xirr * 100).toFixed(1)}%` : '—'}</td>
            </tr>
          ))}
          {data.accounts.length === 0 && <tr><td colSpan={6}>No accounts yet.</td></tr>}
        </tbody>
      </table>

      <div className="grid">
        <AllocationChart title="Allocation by asset class" data={data.byAssetClass} />
        <AllocationChart title="Allocation by currency" data={data.byCurrency} />
        <AllocationChart title="Allocation by region" data={data.byRegion} />
      </div>

      {data.topMovers.length > 0 && (
        <>
          <h3>Top movers today</h3>
          <table>
            <thead><tr><th>Symbol</th><th>Name</th><th className="num">Price</th><th className="num">Change %</th></tr></thead>
            <tbody>
              {data.topMovers.map((p) => (
                <tr key={p.instrumentId}>
                  <td><strong>{p.symbol}</strong></td><td>{p.name}</td>
                  <td className="num">{p.price != null ? fmt(p.price) : '—'} <span className="muted">{p.currency}</span></td>
                  <td className={`num ${(p.changePercent ?? 0) >= 0 ? 'up' : 'down'}`}>
                    {p.changePercent != null ? `${p.changePercent >= 0 ? '+' : ''}${fmt(p.changePercent)}%` : '—'}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </>
  )
}
