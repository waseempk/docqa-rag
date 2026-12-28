import { useEffect, useState, type FormEvent } from 'react'
import { api, type ChatSummary, type User } from './api'
import ChatPage from './ChatPage'

export default function Chats({ me }: { me: User }) {
  const [chats, setChats] = useState<ChatSummary[]>([])
  const [selected, setSelected] = useState<string | null>(null)
  const [name, setName] = useState('')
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
      await load()
      setSelected(chat.id)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <div className={selected ? 'chats has-selection' : 'chats'}>
      <aside className="sidebar">
        {canCreate && (
          <form onSubmit={create}>
            <input aria-label="New chat name" placeholder="New chat name" required maxLength={100} value={name} onChange={e => setName(e.target.value)} />
            <button className="primary">+ New chat</button>
          </form>
        )}
        {error && <p className="error" role="alert">{error}</p>}
        <ul className="chat-list">
          {chats.map(c => (
            <li key={c.id}>
              <button className={c.id === selected ? 'chat-item active' : 'chat-item'} onClick={() => setSelected(c.id)}>{c.name}</button>
            </li>
          ))}
        </ul>
        {chats.length === 0 && <p className="muted">{canCreate ? 'Create your first chat.' : 'No one has added you to a chat yet.'}</p>}
      </aside>

      {selected ? (
        <ChatPage
          key={selected}
          chatId={selected}
          onBack={() => setSelected(null)}
          onRenamed={load}
          onDeleted={() => { setSelected(null); load() }}
        />
      ) : (
        <section className="placeholder muted">Choose a chat to start.</section>
      )}
    </div>
  )
}
