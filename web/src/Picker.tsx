import { useEffect, useState } from 'react'
import DialogForm from './DialogForm'

export type PickerItem = { id: string; title: string; detail: string }

type Props = {
  title: string
  search: string // what to type in the search box
  nothing: string // shown when there is nothing to choose
  load: () => Promise<PickerItem[]>
  onAdd: (ids: string[]) => Promise<unknown>
  onClose: () => void
}

/** Chooses one or more things from a list that can be searched. */
export default function Picker({ title, search, nothing, load, onAdd, onClose }: Props) {
  const [items, setItems] = useState<PickerItem[] | null>(null)
  const [query, setQuery] = useState('')
  const [chosen, setChosen] = useState<string[]>([])
  const [error, setError] = useState('')

  useEffect(() => {
    load().then(setItems, e => setError(e.message))
    // Only when it opens: the list must not change under someone who is choosing.
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  const toggle = (id: string) => setChosen(now => now.includes(id) ? now.filter(x => x !== id) : [...now, id])
  const shown = items?.filter(i => `${i.title} ${i.detail}`.toLowerCase().includes(query.trim().toLowerCase())) ?? []

  return (
    <DialogForm title={title} action={chosen.length === 0 ? 'Add' : `Add ${chosen.length}`} ready={chosen.length > 0}
      onSubmit={() => onAdd(chosen)} onClose={onClose}>
      {items && items.length > 0 && <input type="search" autoFocus aria-label={search} placeholder={search} value={query} onChange={e => setQuery(e.target.value)} />}
      {error && <p className="error" role="alert">{error}</p>}
      <ul className="options">
        {shown.map(i => (
          <li key={i.id}>
            <label className="check">
              <input type="checkbox" checked={chosen.includes(i.id)} onChange={() => toggle(i.id)} />
              <span className="name">{i.title}<span className="muted">{i.detail}</span></span>
            </label>
          </li>
        ))}
      </ul>
      {items && shown.length === 0 && <p className="muted">{items.length === 0 ? nothing : 'Nothing matches.'}</p>}
    </DialogForm>
  )
}
