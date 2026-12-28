import { useEffect, useState, type FormEvent } from 'react'
import { api, type ChatSummary, type User } from './api'
import ChatPage from './ChatPage'

export default function Chats({ me }: { me: User }) {
  const [chats, setChats] = useState<ChatSummary[]>([])
  const [selected, setSelected] = useState<string | null>(null)
  const [name, setName] = useState('')
  const [naming, setNaming] = useState(false)
  const [error, setError] = useState('')
  const canCreate = me.canCreateChats || me.isAdmin

  const load = () => api<ChatSummary[]>('GET', '/api/chats').then(setChats, e => setError(e.message))
  useEffect(() => { load() }, [])

  async function create(event: FormEvent) {
    event.preventDefault()
    setError('')
    try {
      const chat = await api<ChatSummary>('POST', '/api/chats', { name })
      setName('')
      setNaming(false)
      await load()
      setSelected(chat.id)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <div className={selected ? 'chats has-selection' : 'chats'}>
      <aside className="sidebar">
        <div className="row">
          <h2>Your chats</h2>
          {canCreate && !naming && <button onClick={() => setNaming(true)}>New chat</button>}
        </div>
        {naming && (
          <form className="editor" onSubmit={create}>
            <label>Name of the chat<input autoFocus required maxLength={100} placeholder="For example, Contracts 2026" value={name} onChange={e => setName(e.target.value)} /></label>
            <div className="actions">
              <button type="button" onClick={() => setNaming(false)}>Cancel</button>
              <button className="primary">Create</button>
            </div>
          </form>
        )}
        {error && <p className="error" role="alert">{error}</p>}
        <ul className="chat-list">
          {chats.map(c => (
            <li key={c.id}>
              <button className="chat-item" aria-current={c.id === selected ? 'true' : undefined} onClick={() => setSelected(c.id)}>{c.name}</button>
            </li>
          ))}
        </ul>
        {chats.length === 0 && <p className="muted">{canCreate ? 'Create a chat, then add documents to it.' : 'No one has added you to a chat yet.'}</p>}
      </aside>

      {selected ? (
        <ChatPage
          key={selected}
          chatId={selected}
          me={me}
          onBack={() => setSelected(null)}
          onRenamed={load}
          onDeleted={() => { setSelected(null); load() }}
        />
      ) : (
        <section className="placeholder muted">Choose a chat on the left.</section>
      )}
    </div>
  )
}
