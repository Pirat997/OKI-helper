import type { CompareAssumptions, CompareSplit, CompareStrategy } from '../../api'

const plnFmt = new Intl.NumberFormat('pl-PL', { style: 'currency', currency: 'PLN', maximumFractionDigits: 0 })
const compactFmt = new Intl.NumberFormat('pl-PL', { notation: 'compact', maximumFractionDigits: 1 })
const pctFmt = new Intl.NumberFormat('pl-PL', { style: 'percent', minimumFractionDigits: 0, maximumFractionDigits: 2 })
const pct1Fmt = new Intl.NumberFormat('pl-PL', { style: 'percent', minimumFractionDigits: 1, maximumFractionDigits: 1 })

export const pln = (n: number | null | undefined) => (n == null ? '—' : plnFmt.format(n))
export const plnCompact = (n: number) => compactFmt.format(n)
export const pct = (n: number | null | undefined) => (n == null ? '—' : pctFmt.format(n))
export const pct1 = (n: number) => pct1Fmt.format(n)

// Colors are keyed by strategy id so every chart and table uses the same color for the same strategy.
const STRATEGY_COLORS: Record<string, string> = {
  IKE: '#38bdf8',
  IKZE: '#f59e0b',
  OKI: '#34d399',
  'IKE+OKI': '#818cf8',
  'IKZE+OKI': '#fb7185',
  'IKE+IKZE': '#a78bfa',
  'IKE+IKZE+OKI': '#f472b6',
  Brokerage: '#94a3b8',
}
export const strategyColor = (id: string) => STRATEGY_COLORS[id] ?? '#94a3b8'
export const STACK_COLORS = { contributions: '#64748b', taxBenefit: '#f59e0b', growth: '#22c55e' }

export const strategyLabel = (id: string) => id.split('+').join(' + ')
export const WRAPPERS = ['IKE', 'IKZE', 'OKI'] as const

export const EMPLOYMENT_LABELS = {
  Employment: 'Employment (PIT scale)',
  SelfEmployedScale: 'Self-employed, PIT scale',
  SelfEmployedLinear: 'Self-employed, linear tax',
} as const

export const splitText = (split: CompareSplit[]) =>
  split
    .filter(s => s.yearlyAmount > 0)
    .map(s => `${s.account === 'Brokerage' ? 'Brokerage (taxable)' : s.account} ${pln(s.yearlyAmount)}`)
    .join(' + ') + ' per year'

export const isSingle = (s: CompareStrategy) => s.accounts.length === 1 && (WRAPPERS as readonly string[]).includes(s.id)

const MONEY_TOKENS = new Set(['ikeLimit', 'ikzeLimit', 'okiLimit', 'pitAllowance', 'pitThreshold'])
const RATE_TOKENS = new Set(['okiTaxRate', 'pitLowerRate', 'pitUpperRate', 'pitLinearRate', 'belkaRate', 'ikzeExitRate'])
export const MISSING_VALUE = '[run a comparison to see this value]'
const ASSUMPTION_KEYS: Record<string, keyof CompareAssumptions> = {
  taxYear: 'taxYear',
  ikeLimit: 'ikeLimit',
  ikzeLimit: 'ikzeLimit',
  okiLimit: 'okiLimit',
  okiTaxRate: 'okiTaxRate',
  pitAllowance: 'pitAllowance',
  pitThreshold: 'pitThreshold',
  pitLowerRate: 'pitLowerRate',
  pitUpperRate: 'pitUpperRate',
  pitLinearRate: 'pitLinearRate',
  belkaRate: 'belkaRate',
  ikzeExitRate: 'ikzeExitRate',
}

// Replaces {token} placeholders with the values the API reports in `assumptions`.
export function fillTokens(text: string, a: CompareAssumptions | null | undefined): string {
  return text.replace(/\{(\w+)\}/g, (_, key: string) => {
    const field = ASSUMPTION_KEYS[key]
    const value = a && field ? a[field] : undefined
    if (typeof value !== 'number') return MISSING_VALUE
    if (MONEY_TOKENS.has(key)) return pln(value)
    if (RATE_TOKENS.has(key)) return pct(value)
    return String(value)
  })
}
