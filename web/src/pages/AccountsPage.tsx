import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api, type AccountType } from '../api'

const TYPES: AccountType[] = ['IKE', 'IKZE', 'OKI', 'Brokerage', 'Cash']

export default function AccountsPage() {
  const qc = useQueryClient()
  const { data = [], isLoading } = useQuery({ queryKey: ['accounts'], queryFn: api.accounts })
  const [type, setType] = useState<AccountType>('IKE')
  const [name, setName] = useState('')
  const [provider, setProvider] = useState('')
  const [openedOn, setOpenedOn] = useState('')
  const [currency, setCurrency] = useState('PLN')
  const [error, setError] = useState('')

  const create = useMutation({
    mutationFn: api.createAccount,
    onSuccess: () => { setName(''); setProvider(''); setOpenedOn(''); setCurrency('PLN'); setError(''); qc.invalidateQueries({ queryKey: ['accounts'] }) },
    onError: (e: Error) => setError(e.message),
  })
  const remove = useMutation({
    mutationFn: api.deleteAccount,
    onSuccess: () => qc.invalidateQueries({ queryKey: ['accounts'] }),
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    create.mutate({ type, name, provider: provider || null, openedOn: openedOn || null, currency })
  }

  return (
    <>
      <h2>My accounts</h2>
      {isLoading ? <p>Loading…</p> : (
        <table>
          <thead><tr><th>Type</th><th>Name</th><th>Currency</th><th>Provider</th><th>Opened</th><th /></tr></thead>
          <tbody>
            {data.map((a) => (
              <tr key={a.id}>
                <td>{a.type}</td><td><Link to={`/accounts/${a.id}`}>{a.name}</Link></td><td>{a.currency}</td><td>{a.provider}</td><td>{a.openedOn}</td>
                <td><button onClick={() => confirm(`Delete ${a.name}?`) && remove.mutate(a.id)}>Delete</button></td>
              </tr>
            ))}
            {data.length === 0 && <tr><td colSpan={6}>No accounts yet.</td></tr>}
          </tbody>
        </table>
      )}
      <form className="card" onSubmit={submit}>
        <h3>Add account</h3>
        <label>Type
          <select value={type} onChange={(e) => setType(e.target.value as AccountType)}>
            {TYPES.map((t) => <option key={t}>{t}</option>)}
          </select>
        </label>
        <label>Name<input required value={name} onChange={(e) => setName(e.target.value)} /></label>
        <label>Currency<input required maxLength={3} value={currency} onChange={(e) => setCurrency(e.target.value)} /></label>
        <label>Provider (broker)<input value={provider} onChange={(e) => setProvider(e.target.value)} /></label>
        <label>Opened on<input type="date" value={openedOn} onChange={(e) => setOpenedOn(e.target.value)} /></label>
        {error && <p className="error">{error}</p>}
        <button type="submit">Add</button>
      </form>
      <p className="muted">IKE, IKZE and OKI are capped at one account per user; Brokerage and Cash accounts allow several.</p>
    </>
  )
}

