/**
 * The shell's three layouts (UX §3.2), chosen by the width available to it. The breakpoints and dock sizes are the
 * UX bible's proposed starting values, to be tested at zoom and with long labels.
 */

export type LayoutMode = 'wide' | 'intermediate' | 'compact'

/** From this width the explorer, the editor and the inspector are all docked side by side. */
export const WIDE_FROM = 1280

/** From this width (up to wide) side panels open over the editor, and one of them can be pinned. */
export const INTERMEDIATE_FROM = 900

/** The docks' starting sizes in pixels (UX §3.1). */
export const DOCK_SIZES = { explorer: 260, inspector: 340, problems: 180 } as const

/** The layout for a width. A width that can't be measured counts as wide. */
export function layoutFor(width: number): LayoutMode {
  if (!Number.isFinite(width) || width >= WIDE_FROM) return 'wide'
  if (width >= INTERMEDIATE_FROM) return 'intermediate'
  return 'compact'
}
