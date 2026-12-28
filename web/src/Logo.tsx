/** A book with a magnifying glass. Decoration only: the name always stands next to it. */
export default function Logo({ big }: { big?: boolean }) {
  return (
    <span className={big ? 'logo big' : 'logo'} aria-hidden="true">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
        <path d="M9.5 21.5h-3A2.5 2.5 0 0 1 4 19V4.5A2.5 2.5 0 0 1 6.5 2H19v6" />
        <path d="M4 19a2.5 2.5 0 0 1 2.5-2.5H9" />
        <path d="M8.5 6.5H14" />
        <circle cx="15.5" cy="15" r="3.75" />
        <path d="m18.3 17.8 3.2 3.2" />
      </svg>
    </span>
  )
}
