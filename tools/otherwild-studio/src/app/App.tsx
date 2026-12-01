import { ErrorBoundary } from './ErrorBoundary'
import { Shell } from './Shell'

/**
 * The Studio: for now, its shell (VA.1), with tabs and the sample project. The outer error boundary catches what the
 * regions' own boundaries can't (a failure in the shell itself).
 */
export function App() {
  return (
    <ErrorBoundary region="Otherwild Studio">
      <Shell />
    </ErrorBoundary>
  )
}
