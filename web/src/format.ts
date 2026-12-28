export const count = (n: number) => n.toLocaleString('en-US')

/** 12,900 becomes 12.9K. For axes and large figures. */
export const compact = (n: number) =>
  n < 10_000 ? count(n) : n.toLocaleString('en-US', { notation: 'compact', maximumFractionDigits: 1 })

/** One question often costs a small part of a cent, so small amounts keep two figures that mean something. */
export function usd(n: number) {
  if (n === 0) return '$0'
  const digits = n >= 1 ? 2 : Math.min(8, Math.max(2, 1 - Math.floor(Math.log10(n))))
  return '$' + n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: digits })
}
