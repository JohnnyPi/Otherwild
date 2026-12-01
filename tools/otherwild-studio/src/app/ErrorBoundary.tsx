import { Component } from 'react'
import type { ErrorInfo, ReactNode } from 'react'

export interface ErrorBoundaryProps {
  /** What stopped working, as the user knows it ("The explorer", "This editor"). */
  readonly region: string
  /** When this changes (another subject, another project), a failed region tries again by itself. */
  readonly resetKey?: string | null
  readonly children: ReactNode
}

interface ErrorBoundaryState {
  readonly error: Error | null
  readonly resetKey: string | null | undefined
}

/**
 * Catches a render error in one region (VA.1-D), so the rest of the Studio keeps working: the region shows what went
 * wrong and Try again. React itself reports the error to the console (nothing is sent anywhere). Editing doesn't exist
 * yet, so there is never unsaved work in a region to lose; VA.5 revisits this with real saving.
 */
export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { error: null, resetKey: this.props.resetKey }

  static getDerivedStateFromError(error: unknown): Partial<ErrorBoundaryState> {
    return { error: error instanceof Error ? error : new Error(String(error)) }
  }

  static getDerivedStateFromProps(
    props: ErrorBoundaryProps,
    state: ErrorBoundaryState,
  ): Partial<ErrorBoundaryState> | null {
    // a new subject or project clears a failure, rather than leaving the region stuck on the old one
    if (props.resetKey === state.resetKey) return null
    return { resetKey: props.resetKey, error: null }
  }

  componentDidCatch(error: unknown, info: ErrorInfo): void {
    // React logs the error itself; this adds which region it was, for whoever reads the console
    console.error(`[Otherwild Studio] ${this.props.region} stopped working.`, error, info.componentStack)
  }

  private readonly tryAgain = () => this.setState({ error: null })

  render(): ReactNode {
    const { error } = this.state
    if (error === null) return this.props.children
    return (
      <div className="error-fallback" role="alert">
        <p className="error-title">{this.props.region} stopped working.</p>
        <p className="error-message">
          <code>{error.message || error.name}</code>
        </p>
        <p className="empty-note">
          The rest of the Studio still works. Nothing can be edited yet, so nothing unsaved was lost. The details are in
          the browser&apos;s console.
        </p>
        <button type="button" onClick={this.tryAgain}>
          Try again
        </button>
      </div>
    )
  }
}
