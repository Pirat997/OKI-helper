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
export type CompareOptionId = 'IKE' | 'IKZE' | 'Both'
export type CompareRefundMode = 'Brokerage' | 'IKE' | 'IKZE' | 'Spent'
export interface ComparisonInput {
  currentAge: number; retirementAge: number; employmentType: CompareEmploymentType
  monthlyGrossSalary: number | null; yearlyTaxableIncome: number | null
  monthlyBudget: number; expectedReturn: number; youngRelief: boolean | null
}
export interface ComparisonAssumptions {
  taxYear: number; employmentType: CompareEmploymentType; youngRelief: boolean
  yearlyBudget: number; ikeLimit: number; ikzeLimit: number; firstYearTaxableIncome: number
  pitAllowance: number; pitThreshold: number; pitLowerRate: number; pitUpperRate: number; pitLinearRate: number
  belkaRate: number; ikzeExitRate: number; notes: string[]; verifyNotes: string[]
}
export interface ComparisonSplit { ike: number; ikze: number; brokerage: number }
export interface ComparisonYear {
  year: number; age: number; contributions: number; taxableIncome: number; refund: number
  refundToIke: number; refundToIkze: number; refundToBrokerage: number; ikzeContribution: number
  net: number; brokerageNet: number
  ikeQualified: boolean; ikzeQualified: boolean; ikeExitTax: number; ikzeExitTax: number; brokerageExitTax: number
  refundReceivable?: number
}
export interface ComparisonOption {
  id: CompareOptionId; refundMode: CompareRefundMode; fillOrder: string | null; label: string
  yearlySplit: ComparisonSplit; contributions: number; totalRefunds: number; net: number
  vsBrokerage: number; vsBrokeragePercent: number | null; effectiveReturn: number | null; years: ComparisonYear[]
}
export interface ComparisonRecommendation {
  refundMode: CompareRefundMode; id: CompareOptionId; yearlySplit: ComparisonSplit
  net: number; vsBrokerage: number; headline: string; factors: string[]
}
export interface ComparisonEarlyExit {
  years: number; age: number; id: CompareOptionId; refundMode: CompareRefundMode; fillOrder: string | null
  net: number; brokerageNet: number; ikeQualified: boolean; ikzeQualified: boolean; ikeExitTax: number; ikzeExitTax: number
}
export interface ComparisonReturnSensitivity {
  rate: number; isRequested: boolean; brokerageNet: number
  values: { id: CompareOptionId; refundMode: CompareRefundMode; net: number }[]
}
export interface ComparisonSalaryPoint {
  income: number; ikeNet: number; ikzeNet: number; advantage: number; advantagePercent: number | null
}
export interface ComparisonSalaryThreshold {
  kind: string; income: number; taxableIncome: number; fromAge: number; toAge: number
}
export interface ComparisonIncomeBand {
  fromIncome: number; toIncome: number; fromInclusive: boolean; toInclusive: boolean
}
export interface ComparisonBreakEven {
  income: number | null; reason: string
  tieBands: ComparisonIncomeBand[]
}
export interface ComparisonSalarySensitivity {
  incomeKind: string; minIncome: number; maxIncome: number; inputIncome: number
  thresholds: ComparisonSalaryThreshold[]
  modes: {
    refundMode: CompareRefundMode; points: ComparisonSalaryPoint[]; breakEven: ComparisonBreakEven
    ikzeRecommendationBands?: ComparisonIncomeBand[]
  }[]
}
export interface ComparisonResult {
  engineVersion: string; assumptions: ComparisonAssumptions; brokerageNet: number; brokerageEffectiveReturn: number | null
  options: ComparisonOption[]; recommendations: ComparisonRecommendation[]; recommendation: ComparisonRecommendation
  earlyExit: ComparisonEarlyExit[]; returnSensitivity: ComparisonReturnSensitivity[]; salarySensitivity: ComparisonSalarySensitivity
}

export type GemAsset = 'EquityUs' | 'EquityExUs' | 'Bonds'
export interface GemConfig {
  equityUsInstrumentId: number; equityUsSymbol: string; equityExUsInstrumentId: number; equityExUsSymbol: string
  bondsInstrumentId: number; bondsSymbol: string; lookbackMonths: number; skipMostRecentMonth: boolean; rebalanceDay: number
}
export interface GemConfigInput {
  equityUsInstrumentId: number; equityExUsInstrumentId: number; bondsInstrumentId: number
  lookbackMonths: number; skipMostRecentMonth: boolean; rebalanceDay: number
}
export interface GemSignal {
  date: string; equityUsReturn: number; equityExUsReturn: number; bondsReturn: number; signal: GemAsset; engineVersion: string
}
export interface GemHolding { instrumentId: number; symbol: string; quantity: number }
export interface GemRebalance {
  signal: GemAsset; signalInstrumentId: number; signalSymbol: string
  currentHoldings: GemHolding[]; alreadyAligned: boolean; note: string
}
export interface GemStatus { config: GemConfig; currentSignal: GemSignal | null; rebalance: GemRebalance | null }
export interface GemBacktestInput { months?: number | null; costBps: number }
export interface GemBacktestPoint { date: string; holding: GemAsset; strategyValue: number; benchmarkValue: number }
export interface GemBacktestStats { totalReturnPercent: number; cagrPercent: number; maxDrawdownPercent: number; volatilityPercent: number; sharpeRatio: number }
export interface GemBacktestResult { curve: GemBacktestPoint[]; strategy: GemBacktestStats; benchmark: GemBacktestStats }
export type PublicGemConfig = Pick<GemConfig, 'equityUsSymbol' | 'equityExUsSymbol' | 'bondsSymbol' | 'lookbackMonths' | 'skipMostRecentMonth'>
export interface PublicGemSignal { currentSignal: GemSignal; history: GemSignal[] }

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

interface RequestOptions {
  redirectOnUnauthorized?: boolean
  anonymous?: boolean
}

export async function request<T>(
  method: string, url: string, body?: unknown, { redirectOnUnauthorized = true, anonymous = false }: RequestOptions = {},
): Promise<T> {
  const auth = anonymous ? null : getAuth()
  const res = await fetch(url, {
    method,
    headers: {
      ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
      ...(auth ? { Authorization: `Bearer ${auth.token}` } : {}),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  })
  if (res.status === 401 && auth && redirectOnUnauthorized && !url.startsWith('/api/auth/')) {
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

function profile(): Promise<Profile>
function profile(options: RequestOptions): Promise<Profile>
function profile(options?: RequestOptions): Promise<Profile> {
  return request<Profile>('GET', '/api/profile', undefined, options)
}

export const api = {
  login: (email: string, password: string) => request<Auth>('POST', '/api/auth/login', { email, password }),
  register: (email: string, password: string, displayName: string) =>
    request<Auth>('POST', '/api/auth/register', { email, password, displayName }),
  profile,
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
  ikeIkzeCompare: (input: ComparisonInput) =>
    request<ComparisonResult>('POST', '/api/public/ike-ikze-compare', input),
  gemConfig: () => request<GemConfig>('GET', '/api/gem/config'),
  saveGemConfig: (c: GemConfigInput) => request<GemConfig>('PUT', '/api/gem/config', c),
  gemStatus: () => request<GemStatus>('GET', '/api/gem/status'),
  gemHistory: (take = 60) => request<GemSignal[]>('GET', `/api/gem/history?take=${take}`),
  gemBacktest: (r: GemBacktestInput) => request<GemBacktestResult>('POST', '/api/gem/backtest', r),
  searchPublicGemInstruments: (q: string) =>
    request<SearchResult[]>('GET', `/api/public/gem/instruments?q=${encodeURIComponent(q)}`, undefined, { anonymous: true }),
  publicGemSignal: (config: PublicGemConfig) =>
    request<PublicGemSignal>('POST', '/api/public/gem/signal', config, { anonymous: true }),
  publicGemBacktest: (input: PublicGemConfig & GemBacktestInput) =>
    request<GemBacktestResult>('POST', '/api/public/gem/backtest', input, { anonymous: true }),
}
