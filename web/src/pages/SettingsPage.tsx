import { useEffect, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type Profile, type TaxScale } from '../api'

export default function SettingsPage() {
  const qc = useQueryClient()
  const { data, isLoading } = useQuery({ queryKey: ['profile'], queryFn: api.profile })
  const [form, setForm] = useState<Profile | null>(null)
  const [message, setMessage] = useState('')

  useEffect(() => { if (data) setForm(data) }, [data])

  const save = useMutation({
    mutationFn: api.updateProfile,
    onSuccess: (p) => { setMessage('Saved.'); qc.setQueryData(['profile'], p) },
    onError: (e: Error) => setMessage(e.message),
  })

  if (isLoading || !form) return <p>Loading…</p>

  const submit = (e: FormEvent) => {
    e.preventDefault()
    setMessage('')
    save.mutate(form)
  }

  return (
    <>
      <h2>Settings</h2>
      <form className="card narrow" style={{ margin: 0 }} onSubmit={submit}>
        <label>Base currency
          <input required maxLength={3} value={form.baseCurrency} onChange={(e) => setForm({ ...form, baseCurrency: e.target.value })} />
        </label>
        <label>Locale
          <select value={form.locale} onChange={(e) => setForm({ ...form, locale: e.target.value })}>
            <option value="pl">Polski</option><option value="en">English</option>
          </select>
        </label>
        <label>Tax scale
          <select value={form.taxScale} onChange={(e) => setForm({ ...form, taxScale: e.target.value as TaxScale })}>
            <option value="Progressive">Progressive (12% / 32%)</option><option value="Linear">Linear (19%)</option>
          </select>
        </label>
        <label>Gross yearly salary (stored encrypted)
          <input type="number" min={0} step="0.01" value={form.grossSalary ?? ''}
            onChange={(e) => setForm({ ...form, grossSalary: e.target.value === '' ? null : Number(e.target.value) })} />
        </label>
        {message && <p className={message === 'Saved.' ? 'muted' : 'error'}>{message}</p>}
        <button type="submit">Save</button>
      </form>
    </>
  )
}
