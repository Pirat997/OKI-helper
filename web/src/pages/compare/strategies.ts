import type { CompareRefundMode, ComparisonOption, ComparisonResult } from '../../api'
import { OPTION_NAMES, sameMoney } from './format'

export function combinedAlias(combined: ComparisonOption, options: ComparisonOption[]) {
  if (combined.id !== 'Both') return undefined
  const { ike, ikze, brokerage } = combined.yearlySplit
  // The budget split excludes refunds, so check the refund cash flows separately.
  return options.find(option => option.id !== 'Both' && option.refundMode === combined.refundMode &&
    option.yearlySplit.ike === ike && option.yearlySplit.ikze === ikze && option.yearlySplit.brokerage === brokerage &&
    option.years.length === combined.years.length && option.years.every((year, i) => {
      const other = combined.years[i]
      return year.age === other.age && year.refund === other.refund && year.refundToIke === other.refundToIke &&
        year.refundToIkze === other.refundToIkze &&
        year.refundToBrokerage === other.refundToBrokerage && year.refundReceivable === other.refundReceivable
    }))
}

export function distinctOptions(result: ComparisonResult, refundMode: CompareRefundMode) {
  return result.options.filter(option => option.refundMode === refundMode && !combinedAlias(option, result.options))
}

export function usesIkeForRefunds(option: ComparisonOption) {
  return option.id === 'IKZE' && option.years.some(year => year.refundToIke > 0)
}

export function strategyLabel(option: ComparisonOption) {
  return usesIkeForRefunds(option) ? 'IKZE (IKE for refunds only)' : OPTION_NAMES[option.id]
}

const materiallyBeats = (net: number, baseline: number) => net > baseline && !sameMoney(net, baseline)

export function compareDecision(result: ComparisonResult, refundMode: CompareRefundMode) {
  const options = distinctOptions(result, refundMode)
  const ike = options.find(option => option.id === 'IKE')
  const ikze = options.find(option => option.id === 'IKZE')
  if (!ike || !ikze) return undefined

  const funded = ike.yearlySplit.ike > 0 || ikze.yearlySplit.ikze > 0
  const single = ikze.yearlySplit.ikze > 0 &&
    (ike.yearlySplit.ike === 0 || materiallyBeats(ikze.net, ike.net)) ? ikze : ike
  const other = single === ike ? ikze : ike
  const combined = options.find(option => option.id === 'Both' &&
    option.yearlySplit.ike > 0 && option.yearlySplit.ikze > 0 &&
    materiallyBeats(option.net, Math.max(ike.net, ikze.net, result.brokerageNet)))

  return { single, other, combined, funded,
    noPlanBeatsBrokerage: options.every(option => !materiallyBeats(option.net, result.brokerageNet)),
    brokerage: sameMoney(single.net, result.brokerageNet) ? 'tie' as const
      : result.brokerageNet > single.net ? 'ahead' as const : 'behind' as const }
}
