import { useEffect, useRef, useState, type ReactNode } from 'react'

type Item = { label: string; onSelect: () => void; danger?: boolean }

/** A button that opens a short list of actions. Closes on Escape, on a click elsewhere and after a choice. */
export default function Menu({ button, label, header, items, plain }: { button: ReactNode; label: string; plain?: boolean; header?: ReactNode; items: Item[] }) {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (!open) return
    const outside = (e: PointerEvent) => { if (!root.current?.contains(e.target as Node)) setOpen(false) }
    const escape = (e: KeyboardEvent) => { if (e.key === 'Escape') { setOpen(false); trigger.current?.focus() } }
    document.addEventListener('pointerdown', outside)
    document.addEventListener('keydown', escape)
    return () => {
      document.removeEventListener('pointerdown', outside)
      document.removeEventListener('keydown', escape)
    }
  }, [open])

  return (
    <div className="menu" ref={root}>
      <button ref={trigger} className="quiet" aria-expanded={open} aria-label={label} onClick={() => setOpen(!open)}>
        {button}{!plain && <span className="caret" aria-hidden="true" />}
      </button>
      {open && (
        <div className="menu-list">
          {header && <div className="menu-header">{header}</div>}
          {items.map(item => (
            <button key={item.label} className={item.danger ? 'danger' : ''} onClick={() => { setOpen(false); trigger.current?.focus(); item.onSelect() }}>{item.label}</button>
          ))}
        </div>
      )}
    </div>
  )
}
