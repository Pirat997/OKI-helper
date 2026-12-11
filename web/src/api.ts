export type AccountType = 'IKE' | 'IKZE' | 'OKI' | 'Brokerage' | 'Cash'
export type Market = 'GPW' | 'US' | 'Other'
export type InstrumentType = 'Stock' | 'ETF' | 'Bond'

export interface Account { id: number; type: AccountType; name: string; provider?: string | null; openedOn?: string | null; currency: string }
export interface Instrument { id: number; symbol: string; name: string; isin?: string | null; market: Market; type: InstrumentType; currency: string; canEdit: boolean; providerSymbol: string }
export interface InstrumentInput { symbol: string; name: string; isin?: string | null; market: Market; type: InstrumentType; currency: string; providerSymbol?: string | null }
export interface PricePoint { date: string; close: number }
export interface History { symbol: string; name: string; currency: string; range: string; points: PricePoint[] }
export type HistoryRange = '1m' | '6m' | '1y' | '5y' | 'max'
export interface SearchResult { instrumentId: number | null; symbol: string; name: string; market: Market; type: InstrumentType; currency: string; providerSymbol: string; exchange?: string | null; inWatchlist: boolean }
export interface ImportInput { providerSymbol: string; symbol: string; name: string; market: Market; type: InstrumentType; currency?: string | null; watch: boolean }
export interface WatchlistItem { instrumentId: number; symbol: string; name: string; market: Market; type: InstrumentType; currency: string; providerSymbol: string; price: number | null; change: number | null; changePercent: number | null; time: string | null }
export interface MarketItem { symbol: string; name: string; market: string; type: InstrumentType; currency: string; price: number | null; change: number | null; changePercent: number | null; time: string | null }
export type TransactionType = 'Deposit' | 'Withdrawal' | 'Buy' | 'Sell' | 'Dividend' | 'Fee' | 'Interest' | 'Tax' | 'TransferIn' | 'TransferOut' | 'Split'
export interface Transaction { id: number; type: TransactionType; date: string; instrumentId?: number | null; symbol?: string | null; quantity?: number | null; price?: number | null; commission: number; amount: number; note?: string | null; currency: string; fxRate: number }
export interface TransactionInput { type: TransactionType; date: string; instrumentId?: number | null; quantity?: number | null; price?: number | null; commission?: number | null; amount?: number | null; note?: string | null; currency?: string | null; fxRate?: number | null }
export interface TransactionPage { items: Transaction[]; total: number; page: number; pageSize: number }
export interface TransactionFilters { page?: number; pageSize?: number; type?: TransactionType; instrumentId?: number; from?: string; to?: string }
export interface Position { instrumentId: number; symbol: string; name: string; currency: string; quantity: number; averageCost: number; costBasis: number }
export interface Summary { cash: number; totalDeposits: number; totalWithdrawals: number; dividends: number; fees: number; realizedPnl: number; interest: number; taxPaid: number; transferIn: number; transferOut: number; positions: Position[] }
export interface Auth { token: string; email: string; displayName?: string | null; roles?: string[] }
export type TaxScale = 'Progressive' | 'Linear'
export interface Profile { baseCurrency: string; locale: string; taxScale: TaxScale; grossSalary: number | null }

export interface Snapshot { date: string; value: number; cost: number; cash: number; currency: string }
export interface RefreshResult { priceBars: number; fxRates: number; snapshots: number }

export interface PositionValuation {
  instrumentId: number; symbol: string; name: string; currency: string; assetClass: InstrumentType; region: Market
  quantity: number; averageCost: number; costBasis: number; price: number | null; marketValue: number | null
  unrealizedPnl: number | null; unrealizedPnlPercent: number | null; changePercent: number | null
}
export interface AccountValuation {
  accountId: number; type: AccountType; name: string; currency: string; cash: number; costBasis: number
  marketValue: number | null; unrealizedPnl: number | null; realizedPnl: number; xirr: number | null
  positions: PositionValuation[]
}
export interface AllocationSlice { key: string; value: number }
export interface Dashboard {
  totalCash: number; totalCostBasis: number; totalMarketValue: number | null; totalUnrealizedPnl: number | null
  totalRealizedPnl: number; xirr: number | null; accounts: AccountValuation[]
  byAssetClass: AllocationSlice[]; byCurrency: AllocationSlice[]; byRegion: AllocationSlice[]; topMovers: PositionValuation[]
}

export type CompareEmploymentType = 'Employment' | 'SelfEmployedScale' | 'SelfEmployedLinear'
export interface RetirementCompareRequest {
  currentAge: number; retirementAge: number; monthlyGrossSalary: number; monthlyContribution: number
  expectedReturn: number; employmentType: CompareEmploymentType
  ikeYearlyCap?: number | null; ikzeYearlyCap?: number | null
}
export interface CompareAssumptions {
  taxYear: number; employmentType: CompareEmploymentType; yearlyTotal: number
  ikeYearlyCap: number; ikzeYearlyCap: number; ikeLimit: number; ikzeLimit: number; okiLimit: number; okiTaxRate: number
  pitAllowance: number; pitThreshold: number; pitLowerRate: number; pitUpperRate: number; pitLinearRate: number
  belkaRate: number; ikzeExitRate: number; notes: string[]
}
export interface CompareSplit { account: string; yearlyAmount: number }
export interface CompareComponent {
  account: string; yearlyAmount: number; contributions: number; taxBenefit: number; taxSavedVsBrokerage: number
  growth: number; taxes: number; finalNet: number; effectiveReturn: number | null
  qualified: boolean; qualifiesAtAge: number | null; exitTax: number; exitTaxIfQualified: number; earlyExitPenalty: number
}
export interface CompareStrategyHorizon {
  years: number; exitAge: number; contributions: number; taxBenefit: number; taxSavedVsBrokerage: number
  growth: number; taxes: number; finalNet: number; effectiveReturn: number | null; rank: number; components: CompareComponent[]
}
export interface ComparePoint { year: number; age: number; contributions: number; net: number }
export interface CompareStrategy {
  id: string; accounts: string[]; yearlySplit: CompareSplit[]; fillOrder: string | null
  horizons: CompareStrategyHorizon[]; series: ComparePoint[]
}
export interface CompareRankEntry { id: string; rank: number; finalNet: number }
export interface CompareDelta { versus: string; strategyId: string; difference: number; differencePercent: number | null }
export interface CompareExplanation {
  headline: string; yearlySplit: CompareSplit[]; deltas: CompareDelta[]; factors: string[]
  earlyWithdrawalNotes: string[]; lines: string[]
}
export interface CompareRanking {
  years: number; exitAge: number; bestId: string; bestSingleId: string; brokerageFinalNet: number
  ranking: CompareRankEntry[]; explanation: CompareExplanation
}
export interface CompareEarlyExit {
  account: string; years: number; exitAge: number; yearlyAmount: number; qualified: boolean; qualifiesAtAge: number | null
  exitTax: number; exitTaxIfQualified: number; earlyExitPenalty: number
}
export interface CompareSensitivity { rate: number; isRequested: boolean; winnerId: string; values: { id: string; finalNet: number }[] }
export interface RetirementCompareResult {
  engineVersion: string; assumptions: CompareAssumptions; horizons: number[]; recommendedId: string; bestSingleId: string
  strategies: CompareStrategy[]; rankings: CompareRanking[]; earlyExit: CompareEarlyExit[]; sensitivity: CompareSensitivity[]
}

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

export async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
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
  updateAccount: (id: number, a: Omit<Account, 'id'>) => request<Account>('PUT', `/api/accounts/${id}`, a),
  deleteAccount: (id: number) => request<void>('DELETE', `/api/accounts/${id}`),
  transactions: (accountId: number, f: TransactionFilters = {}) => {
    const params = new URLSearchParams()
    if (f.page) params.set('page', String(f.page))
    if (f.pageSize) params.set('pageSize', String(f.pageSize))
    if (f.type) params.set('type', f.type)
    if (f.instrumentId) params.set('instrumentId', String(f.instrumentId))
    if (f.from) params.set('from', f.from)
    if (f.to) params.set('to', f.to)
    const qs = params.toString()
    return request<TransactionPage>('GET', `/api/accounts/${accountId}/transactions${qs ? `?${qs}` : ''}`)
  },
  addTransaction: (accountId: number, t: TransactionInput) => request<{ id: number }>('POST', `/api/accounts/${accountId}/transactions`, t),
  updateTransaction: (accountId: number, id: number, t: TransactionInput) =>
    request<Transaction>('PUT', `/api/accounts/${accountId}/transactions/${id}`, t),
  deleteTransaction: (accountId: number, id: number) => request<void>('DELETE', `/api/accounts/${accountId}/transactions/${id}`),
  summary: (accountId: number) => request<Summary>('GET', `/api/accounts/${accountId}/summary`),
  accountValuation: (accountId: number) => request<AccountValuation>('GET', `/api/accounts/${accountId}/valuation`),
  dashboard: () => request<Dashboard>('GET', '/api/dashboard'),
  snapshots: (accountId: number, days = 365) => request<Snapshot[]>('GET', `/api/accounts/${accountId}/snapshots?days=${days}`),
  refreshMarketData: () => request<RefreshResult>('POST', '/api/market/refresh'),
  instruments: (q = '') => request<Instrument[]>('GET', `/api/instruments?q=${encodeURIComponent(q)}`),
  createInstrument: (i: InstrumentInput) => request<Instrument>('POST', '/api/instruments', i),
  deleteInstrument: (id: number) => request<void>('DELETE', `/api/instruments/${id}`),
  searchInstruments: (q = '') => request<SearchResult[]>('GET', `/api/instruments/search?q=${encodeURIComponent(q)}`),
  importInstrument: (r: ImportInput) => request<Instrument>('POST', '/api/instruments/import', r),
  watchlist: () => request<WatchlistItem[]>('GET', '/api/watchlist'),
  addToWatchlist: (instrumentId: number) => request<void>('POST', `/api/watchlist/${instrumentId}`),
  removeFromWatchlist: (instrumentId: number) => request<void>('DELETE', `/api/watchlist/${instrumentId}`),
  retirementCompare: (input: RetirementCompareRequest) =>
    request<RetirementCompareResult>('POST', '/api/public/retirement-compare', input),
}

