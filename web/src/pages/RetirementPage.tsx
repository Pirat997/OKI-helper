import { Navigate, NavLink, Route, Routes } from 'react-router-dom'
import RetirementLimits from './RetirementLimits'
import RetirementPlanner from './RetirementPlanner'
import TreasuryBonds from './TreasuryBonds'

export default function RetirementPage() {
  return (
    <>
      <h2>Retirement</h2>
      <p className="muted">Track contributions and compare retirement scenarios in PLN. Estimates are not financial or tax advice.</p>
      <nav aria-label="Retirement" className="mb-4 flex flex-wrap gap-4">
        <NavLink end to="/retirement">Contribution limits</NavLink>
        <NavLink to="/retirement/planners">Compare planners</NavLink>
        <NavLink to="/retirement/bonds">Treasury bonds</NavLink>
      </nav>
      <Routes>
        <Route index element={<RetirementLimits />} />
        <Route path="planners" element={<RetirementPlanner />} />
        <Route path="bonds" element={<TreasuryBonds />} />
        <Route path="*" element={<Navigate to="/retirement" replace />} />
      </Routes>
    </>
  )
}
