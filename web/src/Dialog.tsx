import { useState } from 'react'
import DialogForm from './DialogForm'

export type DialogRequest = {
  title: string
  text?: string
  list?: string[] // shown under the text, for example what is affected
  name?: string // set to ask for a name, starting with this one
  action: string
  danger?: boolean
  onConfirm: (name: string) => Promise<unknown>
}

/** Asks for a name or a confirmation. */
export default function Dialog({ request, onClose }: { request: DialogRequest; onClose: () => void }) {
  const [name, setName] = useState(request.name ?? '')
  const naming = request.name !== undefined

  return (
    <DialogForm title={request.title} action={request.action} danger={request.danger} ready={!naming || !!name.trim()}
      focusCancel={!naming} onSubmit={() => request.onConfirm(name.trim())} onClose={onClose}>
      {request.text && <p className="muted">{request.text}</p>}
      {request.list && <ul className="affected">{request.list.map((x, i) => <li key={i}>{x}</li>)}</ul>}
      {naming && <input autoFocus aria-label="Name" maxLength={100} value={name} onChange={e => setName(e.target.value)} onFocus={e => e.target.select()} />}
    </DialogForm>
  )
}
