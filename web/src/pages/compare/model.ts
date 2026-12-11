import type { CompareStrategy, CompareStrategyHorizon, RetirementCompareResult } from '../../api'
import { isSingle, strategyLabel, WRAPPERS } from './format'

export const findStrategy = (r: RetirementCompareResult, id: string) => r.strategies.find(s => s.id === id)

// Three single accounts plus the recommended combination (when it is not itself a single account).
export function headlineStrategies(r: RetirementCompareResult): CompareStrategy[] {
  const singles = WRAPPERS.map(id => findStrategy(r, id)).filter((s): s is CompareStrategy => !!s)
  const rec = findStrategy(r, r.recommendedId)
  return rec && !isSingle(rec) ? [...singles, rec] : singles
}

export const retirementHorizon = (s: CompareStrategy): CompareStrategyHorizon => s.horizons[s.horizons.length - 1]

// A horizon is "early – taxed" when any tax wrapper in it misses its qualification rules.
export const isEarlyTaxed = (h: CompareStrategyHorizon) => h.components.some(c => c.account !== 'Brokerage' && !c.qualified)

export const horizonLabel = (years: number, exitAge: number, isRetirement: boolean) =>
  isRetirement ? `Retirement (age ${exitAge})` : `${years} years (age ${exitAge})`

export const displayName = (r: RetirementCompareResult, id: string) =>
  strategyLabel(id) + (id === r.recommendedId ? ' ★' : '')
