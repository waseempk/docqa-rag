import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'

type Props = {
  title: string
  action: string // what the button does, for example "Delete"
  danger?: boolean
  ready?: boolean // false: the button can't be pressed yet
  focusCancel?: boolean
  onSubmit: () => Promise<unknown>
  onClose: () => void
  children?: ReactNode
}

/** The frame of every dialog. Stays open and shows the reason if the action fails. */
export default function DialogForm({ title, action, danger, ready = true, focusCancel, onSubmit, onClose, children }: Props) {
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const box = useRef<HTMLDialogElement>(null)

  useEffect(() => { if (!box.current!.open) box.current!.showModal() }, [])

  // close() gives the focus back. The browser reports it closed a little later, too late for someone who
  // opens the next dialog at once, so tell the parent now.
  function close() {
    box.current?.close()
    onClose()
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (busy || !ready) return
    setBusy(true)
    setError('')
    try {
      await onSubmit()
      close()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  // The browser's own <dialog> keeps the focus inside and closes on Escape, which is what onClose is for.
  return (
    <dialog className="ask" aria-labelledby="dialog-title" ref={box} onClose={onClose}>
      <form onSubmit={submit}>
        <h2 id="dialog-title">{title}</h2>
        {children}
        {error && <p className="error" role="alert">{error}</p>}
        <div className="actions">
          <button type="button" autoFocus={focusCancel} onClick={close}>Cancel</button>
          <button className={danger ? 'primary destructive' : 'primary'} disabled={busy || !ready}>{action}</button>
        </div>
      </form>
    </dialog>
  )
}
