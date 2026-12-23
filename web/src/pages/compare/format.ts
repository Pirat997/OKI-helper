import type { CompareEmploymentType, CompareOptionId, CompareRefundMode, ComparisonAssumptions, ComparisonSplit } from '../../api'

export const EMPLOYMENT_LABELS: Record<CompareEmploymentType, string> = {
  Employment: 'Employment contract',
  SelfEmployedScale: 'Self-employed — PIT scale',
  SelfEmployedLinear: 'Self-employed — linear PIT',
}
export const OPTION_IDS: CompareOptionId[] = ['IKE', 'IKZE', 'Both']
export const OPTION_NAMES: Record<CompareOptionId, string> = { IKE: 'IKE', IKZE: 'IKZE', Both: 'IKE + IKZE' }
export const REFUND_MODES: CompareRefundMode[] = ['Brokerage', 'IKE', 'IKZE', 'Spent']
export const REFUND_LABELS: Record<CompareRefundMode, string> = {
  Brokerage: 'Refund to brokerage',
  IKE: 'Refund to IKE',
  IKZE: 'Refund to IKZE',
  Spent: 'Refund spent',
}

const money = new Intl.NumberFormat('pl-PL', { maximumFractionDigits: 2 })
const compact = new Intl.NumberFormat('pl-PL', { notation: 'compact', maximumFractionDigits: 1 })
const ratio = new Intl.NumberFormat('pl-PL', { style: 'percent', maximumFractionDigits: 2 })
export const pln = (n: number) => `${money.format(n)} PLN`
export const plnCompact = (n: number) => compact.format(n)
export const percent = (n: number | null) => n == null ? '—' : ratio.format(n)
export const signedPln = (n: number) => `${n > 0 ? '+' : ''}${pln(n)}`
// API comparison deltas are percentages (e.g. 8.3), whereas returns and rates are ratios.
export const percentDelta = (n: number | null) => percent(n == null ? null : n / 100)
export const signedPercent = (n: number | null) => `${n != null && n > 0 ? '+' : ''}${percentDelta(n)}`
export const sameMoney = (a: number, b: number) => Math.max(a, b) < Math.min(a, b) + 0.01

export function splitLabel(split: ComparisonSplit) {
  return ([[split.ikze, 'IKZE'], [split.ike, 'IKE'], [split.brokerage, 'brokerage']] as const)
    .filter(([amount]) => amount > 0)
    .map(([amount, account]) => `${account} ${pln(amount)}/yr`)
    .join(' + ')
}

export function fillTokens(text: string, a: ComparisonAssumptions | null) {
  const tokens: Record<string, string> = a ? {
    taxYear: String(a.taxYear),
    ikeLimit: pln(a.ikeLimit), ikzeLimit: pln(a.ikzeLimit),
    pitAllowance: pln(a.pitAllowance), pitThreshold: pln(a.pitThreshold),
    pitLowerRate: percent(a.pitLowerRate), pitUpperRate: percent(a.pitUpperRate), pitLinearRate: percent(a.pitLinearRate),
    belkaRate: percent(a.belkaRate), ikzeExitRate: percent(a.ikzeExitRate),
  } : {
    taxYear: 'the configured tax year',
    ikeLimit: 'see comparison assumptions', ikzeLimit: 'see comparison assumptions',
    pitAllowance: 'the tax-free allowance', pitThreshold: 'the upper-bracket threshold',
    pitLowerRate: 'the lower rate', pitUpperRate: 'the upper rate', pitLinearRate: 'the configured linear rate',
    belkaRate: 'applicable', ikzeExitRate: 'configured',
  }
  return text.replace(/\{(\w+)\}/g, (original, key: string) => tokens[key] ?? original)
}
