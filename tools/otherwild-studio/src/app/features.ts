/**
 * Feature flags: what this build of the Studio offers. A feature that is off shows nothing at all, never an inert
 * control. Flags are fixed per build for now; tests pass their own set to the shell.
 */
export interface Features {
  /** The built-in sample project (fixture mode, VA.1-C): labelled as a fixture, read-only, and never saved. */
  readonly sampleProject: boolean
}

export const FEATURES: Features = { sampleProject: true }
