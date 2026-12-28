import { useCallback, useEffect, useState, type ChangeEvent, type DragEvent, type FormEvent } from 'react'
import { api, type ChatDetails, type Conversation, type Member, type User } from './api'
import ChatThread from './ChatThread'
import Menu from './Menu'

type Props = {
  chatId: string
  me: User
  conversation: Conversation | null
  threadKey: number // changes when the user opens a conversation, also when it is another new one
  onSaved: (conversation: Conversation, stillOpen: boolean) => void
  onBack: () => void
  onDeleted: () => void
  onRenamed: () => void
}

export default function ChatPage({ chatId, me, conversation, threadKey, onSaved, onBack, onDeleted, onRenamed }: Props) {
  const [chat, setChat] = useState<ChatDetails | null>(null)
  const [email, setEmail] = useState('')
  const [view, setView] = useState<'chat' | 'documents' | 'members'>('chat')
  const [error, setError] = useState('')
  const url = `/api/chats/${chatId}`

  const load = useCallback(() => api<ChatDetails>('GET', url).then(setChat, e => setError(e.message)), [url])
  useEffect(() => { load() }, [load])

  useEffect(() => { setView('chat') }, [threadKey])

  // While something is being embedded, ask again every two seconds.
  const pending = chat?.documents.some(d => d.status === 'Pending')
  useEffect(() => {
    if (!pending) return
    const timer = setInterval(load, 2000)
    return () => clearInterval(timer)
  }, [pending, load])

  async function run(action: () => Promise<unknown>) {
    setError('')
    try {
      await action()
    } catch (e) {
      setError((e as Error).message)
    }
    await load()
  }

  const upload = (files: FileList | null) =>
    run(async () => {
      for (const file of Array.from(files ?? [])) {
        const form = new FormData()
        form.append('file', file)
        await api('POST', `${url}/documents`, form)
      }
    })

  function choose(event: ChangeEvent<HTMLInputElement>) {
    upload(event.target.files).finally(() => { event.target.value = '' })
  }

  function drop(event: DragEvent) {
    event.preventDefault()
    upload(event.dataTransfer.files)
  }

  function addMember(event: FormEvent) {
    event.preventDefault()
    run(async () => {
      await api('POST', `${url}/members`, { email })
      setEmail('')
    })
  }

  function rename() {
    const name = window.prompt('New name for this chat', chat!.name)?.trim()
    if (name) run(() => api('PUT', url, { name })).then(onRenamed)
  }

  function handOver(member: Member) {
    if (!window.confirm(`Make ${member.displayName} the owner of "${chat!.name}"? You stay a member but can't manage it any more.`)) return
    run(() => api('PUT', `${url}/owner`, { userId: member.id })).then(() => setView('chat'))
  }

  async function remove() {
    if (!window.confirm(`Delete "${chat!.name}" with all its documents? This can't be undone.`)) return
    try {
      await api('DELETE', url)
      onDeleted()
    } catch (e) {
      setError((e as Error).message)
    }
  }

  if (!chat) return <section className="panel">{error && <p className="error" role="alert">{error}</p>}</section>

  const tab = (name: typeof view, label: string, count?: number) => (
    <button className="tab" aria-current={view === name ? 'page' : undefined} onClick={() => setView(name)}>
      {label}{count !== undefined && <span className="count">{count}</span>}
    </button>
  )

  return (
    <section className="panel">
      <header className="panel-head">
        <button className="quiet back" onClick={onBack} aria-label="All chats">‹</button>
        <div className="title">
          <h1>{chat.name}</h1>
          <p className="muted">{conversation?.name ?? 'New conversation'}</p>
        </div>
        <nav aria-label="This chat">
          {tab('chat', 'Chat')}
          {tab('documents', 'Documents', chat.documents.length)}
          {chat.canManage && tab('members', 'Members', chat.members.length)}
        </nav>
        {chat.canManage && (
          <Menu
            label="Options for this chat"
            button="Options"
            items={[{ label: 'Rename chat', onSelect: rename }, { label: 'Delete chat', onSelect: remove, danger: true }]}
          />
        )}
      </header>
      {error && <p className="error" role="alert">{error}</p>}

      {/* Only hidden on the other tabs, so an answer that is still arriving isn't lost. */}
      <div className="conversation" hidden={view !== 'chat'}>
        <ChatThread
          key={threadKey}
          chatId={chat.id}
          conversationId={conversation?.id ?? null}
          onSaved={onSaved}
          me={me.displayName.charAt(0).toUpperCase()}
          ready={chat.documents.some(d => d.status === 'Ready')}
          onAddDocuments={chat.canManage ? () => setView('documents') : undefined}
        />
      </div>

      {view === 'documents' && (
        <div className="manage">
          {chat.canManage && (
            <label className="drop" onDragOver={e => e.preventDefault()} onDrop={drop}>
              <strong>Drop files here, or click to choose</strong>
              <span className="muted">PDF, Word, TXT or MD, up to 10 MB each. Pictures and charts in PDF and Word files are read too.</span>
              <input type="file" multiple accept=".pdf,.docx,.txt,.md" onChange={choose} />
            </label>
          )}
          <ul className="users">
            {chat.documents.map(d => (
              <li key={d.id}>
                <div className="name">{d.fileName}<span className="muted">{Math.max(1, Math.round(d.size / 1024))} KB{d.figureCount > 0 && `, ${d.figureCount} ${d.figureCount === 1 ? 'figure' : 'figures'}`}</span></div>
                <span className={d.status === 'Failed' ? 'tag off' : 'tag'}>
                  {d.status === 'Ready' ? 'Ready' : d.status === 'Pending' ? 'Reading the file…' : `Failed: ${d.error}`}
                </span>
                {chat.canManage && <button onClick={() => run(() => api('DELETE', `${url}/documents/${d.id}`))}>Delete</button>}
              </li>
            ))}
          </ul>
          {chat.documents.length === 0 && !chat.canManage && <p className="muted">The owner hasn't added any documents yet.</p>}
        </div>
      )}

      {view === 'members' && chat.canManage && (
        <div className="manage">
          <p className="muted">Members can ask questions about the documents. They can't see each other's questions.</p>
          <form className="inline" onSubmit={addMember}>
            <input type="email" aria-label="Member email" placeholder="Email of the person to add" required value={email} onChange={e => setEmail(e.target.value)} />
            <button className="primary">Add member</button>
          </form>
          <ul className="users">
            {chat.members.map(m => (
              <li key={m.id}>
                <div className="name">{m.displayName}<span className="muted">{m.email}</span></div>
                {m.isOwner
                  ? <span className="tag">Owner</span>
                  : <>
                      {m.canOwn && <button onClick={() => handOver(m)}>Make owner</button>}
                      <button onClick={() => run(() => api('DELETE', `${url}/members/${m.id}`))}>Remove</button>
                    </>}
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  )
}
