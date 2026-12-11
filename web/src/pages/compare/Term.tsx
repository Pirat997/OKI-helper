import type { ReactNode } from 'react'
import type { CompareAssumptions } from '../../api'
import { glossary } from '../../content/retirementAccounts'
import { fillTokens } from './format'

// Inline glossary hint: the definition comes from the account guide content file.
export default function Term({ id, assumptions, children }: { id: string; assumptions: CompareAssumptions | null; children: ReactNode }) {
  const entry = glossary.find(g => g.id === id)
  if (!entry) return <>{children}</>
  return <abbr title={fillTokens(entry.definition, assumptions)} className="cursor-help underline decoration-dotted">{children}</abbr>
}
