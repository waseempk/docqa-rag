import { useEffect, useState, type FormEvent } from 'react'
import { api, type ChatSummary, type Conversation, type User } from './api'
import ChatPage from './ChatPage'
import Menu from './Menu'

export default function Chats({ me }: { me: User }) {
  const [chats, setChats] = useState<ChatSummary[]>([])
  const [selected, setSelected] = useState<string | null>(null)
  const [conversations, setConversations] = useState<Conversation[]>([]) // mine, in the selected chat
  const [current, setCurrent] = useState<Conversation | null>(null) // null: a new, empty one
  const [threadKey, setThreadKey] = useState(0)
  const [version, setVersion] = useState(0) // a new number loads the conversations again
  const [listOpen, setListOpen] = useState(true) // only matters on a phone, where the list and the chat take turns
  const [name, setName] = useState('')
  const [naming, setNaming] = useState(false)
  const [error, setError] = useState('')
  const canCreate = me.canCreateChats || me.isAdmin

  const load = () => api<ChatSummary[]>('GET', '/api/chats').then(setChats, e => setError(e.message))
  useEffect(() => { load() }, [])

  useEffect(() => {
    if (!selected) return
    let wanted = true // a slow reply must not fill the list of the chat opened after it
    api<Conversation[]>('GET', `/api/chats/${selected}/conversations`).then(c => { if (wanted) setConversations(c) }, e => { if (wanted) setError(e.message) })
    return () => { wanted = false }
  }, [selected, version])

  function open(chatId: string, conversation: Conversation | null) {
    if (chatId !== selected) setConversations([])
    setError('')
    setSelected(chatId)
    setCurrent(conversation)
    setThreadKey(k => k + 1)
    setListOpen(false)
  }

  function saved(conversation: Conversation, stillOpen: boolean) {
    if (stillOpen) setCurrent(conversation)
    setVersion(v => v + 1)
  }

  async function change(action: () => Promise<unknown>) {
    setError('')
    try {
      await action()
    } catch (e) {
      setError((e as Error).message)
    }
    setVersion(v => v + 1)
  }

  function renameConversation(c: Conversation) {
    const newName = window.prompt('New name for this conversation', c.name)?.trim()
    if (newName) change(async () => {
      await api('PUT', `/api/chats/${selected}/conversations/${c.id}`, { name: newName })
      setCurrent(now => now?.id === c.id ? { ...now, name: newName } : now)
    })
  }

  function deleteConversation(c: Conversation) {
    if (!window.confirm(`Delete the conversation "${c.name}"? This can't be undone.`)) return
    change(async () => {
      await api('DELETE', `/api/chats/${selected}/conversations/${c.id}`)
      if (current?.id === c.id) { setCurrent(null); setThreadKey(k => k + 1) }
    })
  }

  async function create(event: FormEvent) {
    event.preventDefault()
    setError('')
    try {
      const chat = await api<ChatSummary>('POST', '/api/chats', { name })
      setName('')
      setNaming(false)
      await load()
      open(chat.id, null)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <div className={selected && !listOpen ? 'chats has-selection' : 'chats'}>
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
              <button className="chat-item" aria-current={c.id === selected ? 'true' : undefined} onClick={() => open(c.id, null)}>{c.name}</button>
              {c.id === selected && (
                <ul className="conversations" aria-label={`Your conversations in ${c.name}`}>
                  <li>
                    <button className="chat-item" aria-current={current === null ? 'true' : undefined} onClick={() => open(c.id, null)}>+ New conversation</button>
                  </li>
                  {conversations.map(v => (
                    <li key={v.id}>
                      <button className="chat-item" title={v.name} aria-current={v.id === current?.id ? 'true' : undefined} onClick={() => open(c.id, v)}>{v.name}</button>
                      <Menu
                        plain
                        label={`Options for ${v.name}`}
                        button="⋯"
                        items={[
                          { label: 'Rename', onSelect: () => renameConversation(v) },
                          { label: 'Delete', onSelect: () => deleteConversation(v), danger: true },
                        ]}
                      />
                    </li>
                  ))}
                </ul>
              )}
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
          conversation={current}
          threadKey={threadKey}
          onSaved={saved}
          onBack={() => setListOpen(true)}
          onRenamed={load}
          onDeleted={() => { setSelected(null); setListOpen(true); load() }}
        />
      ) : (
        <section className="placeholder muted">Choose a chat on the left.</section>
      )}
    </div>
  )
}
