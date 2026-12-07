import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api, type HistoryRange } from '../api'

const RANGES: HistoryRange[] = ['1m', '6m', '1y', '5y', 'max']

export default function StockPage() {
  const { symbol = '' } = useParams()
  const [range, setRange] = useState<HistoryRange>('1y')
  const { data, isLoading, isError } = useQuery({
    queryKey: ['history', symbol, range],
    queryFn: () => api.marketHistory(symbol, range),
  })

  const first = data?.points[0]?.close
  const last = data?.points.at(-1)?.close
  const pct = first && last ? ((last - first) / first) * 100 : null

  return (
    <>
      <p><Link to="/">← Market</Link></p>
      <h2>{symbol.toUpperCase()} {data && <span className="muted">{data.name} · {data.currency}</span>}</h2>
      <div className="ranges">
        {RANGES.map((r) => (
          <button key={r} className={r === range ? '' : 'secondary'} onClick={() => setRange(r)}>{r.toUpperCase()}</button>
        ))}
        {pct !== null && <span className={pct >= 0 ? 'up' : 'down'}>{pct >= 0 ? '+' : ''}{pct.toFixed(2)}% in period</span>}
      </div>
      {isLoading && <p>Loading chart…</p>}
      {isError && <p className="error">Could not load price history.</p>}
      {data && (
        <div className="chart">
          <ResponsiveContainer width="100%" height={380}>
            <AreaChart data={data.points}>
              <defs>
                <linearGradient id="g" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stopColor="#4c6ef5" stopOpacity={0.5} />
                  <stop offset="100%" stopColor="#4c6ef5" stopOpacity={0} />
                </linearGradient>
              </defs>
              <CartesianGrid stroke="#272d3a" vertical={false} />
              <XAxis dataKey="date" stroke="#8b93a5" minTickGap={50} />
              <YAxis stroke="#8b93a5" domain={['auto', 'auto']} width={60} />
              <Tooltip contentStyle={{ background: '#171b24', border: '1px solid #272d3a' }} formatter={(v) => [`${v} ${data.currency}`, 'Close']} />
              <Area type="monotone" dataKey="close" stroke="#8ea2ff" fill="url(#g)" dot={false} />
            </AreaChart>
          </ResponsiveContainer>
        </div>
      )}
    </>
  )
}
