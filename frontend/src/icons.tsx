// The kit ships no icons; any inline SVG set works. These few are drawn on a 24 px grid
// with currentColor, and the glass components size them.
const base = {
  viewBox: '0 0 24 24',
  fill: 'none',
  stroke: 'currentColor',
  strokeWidth: 1.8,
  strokeLinecap: 'round' as const,
  strokeLinejoin: 'round' as const,
  'aria-hidden': true,
}

export const PlusIcon = () => <svg {...base}><path d="M12 5v14M5 12h14" /></svg>
export const MinusIcon = () => <svg {...base}><path d="M5 12h14" /></svg>
export const GiftIcon = () => (
  <svg {...base}><path d="M4 11h16v9H4zM3 7h18v4H3zM12 7v13M12 7c-1.5-3-5-3-5-1s3 1 5 1zM12 7c1.5-3 5-3 5-1s-3 1-5 1z" /></svg>
)
export const ResetIcon = () => <svg {...base}><path d="M4 12a8 8 0 1 0 2.4-5.7M4 4v4h4" /></svg>
export const ShieldIcon = () => <svg {...base}><path d="M12 3l7 3v6c0 4.5-3 7.5-7 9-4-1.5-7-4.5-7-9V6z" /><path d="M9 12l2 2 4-4" /></svg>
