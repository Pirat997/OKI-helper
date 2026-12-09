export type AccountType = 'IKE' | 'IKZE' | 'OKI'
export type Market = 'GPW' | 'US' | 'Other'
export type InstrumentType = 'Stock' | 'ETF' | 'Bond'

export interface Account { id: number; type: AccountType; name: string; provider?: string | null; openedOn?: string | null }
export interface Instrument { id: number; symbol: string; name: string; isin?: string | null; market: Market; type: InstrumentType; currency: string; canEdit: boolean }
export interface PricePoint { date: string; close: number }
export interface History { symbol: string; name: string; currency: string; range: string; points: PricePoint[] }
export type HistoryRange = '1m' | '6m' | '1y' | '5y' | 'max'
export interface MarketItem { symbol: string; name: string; market: string; type: InstrumentType; currency: string; price: number | null; change: number | null; changePercent: number | null; time: string | null }
export type TransactionType = 'Deposit' | 'Withdrawal' | 'Buy' | 'Sell' | 'Dividend' | 'Fee'
export interface Transaction { id: number; type: TransactionType; date: string; instrumentId?: number | null; symbol?: string | null; quantity?: number | null; price?: number | null; commission: number; amount: number; note?: string | null }
export interface TransactionInput { type: TransactionType; date: string; instrumentId?: number | null; quantity?: number | null; price?: number | null; commission?: number | null; amount?: number | null; note?: string | null }
export interface Position { instrumentId: number; symbol: string; name: string; currency: string; quantity: number; averageCost: number; costBasis: number }
export interface Summary { cash: number; totalDeposits: number; totalWithdrawals: number; dividends: number; fees: number; realizedPnl: number; positions: Position[] }
export interface Auth { token: string; email: string; displayName?: string | null; roles?: string[] }
export type TaxScale = 'Progressive' | 'Linear'
export interface Profile { baseCurrency: string; locale: string; taxScale: TaxScale; grossSalary: number | null }

const TOKEN_KEY = 'oki.auth'

export const getAuth = (): Auth | null => {
  const raw = localStorage.getItem(TOKEN_KEY)
  return raw ? (JSON.parse(raw) as Auth) : null
}
export const setAuth = (a: Auth | null) =>
  a ? localStorage.setItem(TOKEN_KEY, JSON.stringify(a)) : localStorage.removeItem(TOKEN_KEY)

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const auth = getAuth()
  const res = await fetch(url, {
    method,
    headers: {
      ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
      ...(auth ? { Authorization: `Bearer ${auth.token}` } : {}),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  })
  if (res.status === 401 && auth && !url.startsWith('/api/auth/')) {
    setAuth(null)
    window.location.href = '/login'
  }
  if (!res.ok) {
    let msg = res.statusText
    try {
      const data = await res.json()
      msg = data.error ?? (data.errors ? Object.values<string[]>(data.errors).flat().join(' ') : msg)
    } catch { /* no body */ }
    throw new ApiError(res.status, msg)
  }
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T)
}

export const api = {
  login: (email: string, password: string) => request<Auth>('POST', '/api/auth/login', { email, password }),
  register: (email: string, password: string, displayName: string) =>
    request<Auth>('POST', '/api/auth/register', { email, password, displayName }),
  profile: () => request<Profile>('GET', '/api/profile'),
  updateProfile: (p: Profile) => request<Profile>('PUT', '/api/profile', p),
  marketOverview: () => request<MarketItem[]>('GET', '/api/market/overview'),
  marketHistory: (symbol: string, range: HistoryRange) =>
    request<History>('GET', `/api/market/history/${encodeURIComponent(symbol)}?range=${range}`),
  accounts: () => request<Account[]>('GET', '/api/accounts'),
  createAccount: (a: Omit<Account, 'id'>) => request<Account>('POST', '/api/accounts', a),
  deleteAccount: (id: number) => request<void>('DELETE', `/api/accounts/${id}`),
  transactions: (accountId: number) => request<Transaction[]>('GET', `/api/accounts/${accountId}/transactions`),
  addTransaction: (accountId: number, t: TransactionInput) => request<{ id: number }>('POST', `/api/accounts/${accountId}/transactions`, t),
  deleteTransaction: (accountId: number, id: number) => request<void>('DELETE', `/api/accounts/${accountId}/transactions/${id}`),
  summary: (accountId: number) => request<Summary>('GET', `/api/accounts/${accountId}/summary`),
  instruments: (q = '') => request<Instrument[]>('GET', `/api/instruments?q=${encodeURIComponent(q)}`),
  createInstrument: (i: Omit<Instrument, 'id' | 'canEdit'>) => request<Instrument>('POST', '/api/instruments', i),
  deleteInstrument: (id: number) => request<void>('DELETE', `/api/instruments/${id}`),
}



