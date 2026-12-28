import { useCallback, useEffect, useState, type ChangeEvent, type DragEvent, type FormEvent } from 'react'
import { api, type ChatDetails, type Member } from './api'
import ChatThread from './ChatThread'

type Props = { chatId: string; onBack: () => void; onDeleted: () => void; onRenamed: () => void }

export default function ChatPage({ chatId, onBack, onDeleted, onRenamed }: Props) {
  const [chat, setChat] = useState<ChatDetails | null>(null)
  const [email, setEmail] = useState('')
  const [view, setView] = useState<'chat' | 'files'>('chat')
  const [error, setError] = useState('')
  const url = `/api/chats/${chatId}`

  const load = useCallback(() => api<ChatDetails>('GET', url).then(setChat, e => setError(e.message)), [url])
  useEffect(() => { load() }, [load])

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
    run(() => api('PUT', `${url}/owner`, { userId: member.id }))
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

  return (
    <section className="panel">
      <button className="link back" onClick={onBack}>← All chats</button>
      {error && <p className="error" role="alert">{error}</p>}
      {chat && (
        <>
          <div className="row panel-head">
            <h1>{chat.name}</h1>
            <button onClick={() => setView(view === 'chat' ? 'files' : 'chat')}>
              {view === 'chat' ? `Documents (${chat.documents.length})${chat.canManage ? ' and members' : ''}` : 'Back to chat'}
            </button>
          </div>

          {view === 'chat' ? (
            <ChatThread chatId={chat.id} ready={chat.documents.some(d => d.status === 'Ready')} />
          ) : (
          <div className="manage">
          <h2>Documents</h2>
          {chat.canManage && (
            <label className="drop" onDragOver={e => e.preventDefault()} onDrop={drop}>
              <span>Drop files here or choose them</span>
              <span className="muted">PDF, DOCX, TXT or MD, up to 10 MB</span>
              <input type="file" multiple accept=".pdf,.docx,.txt,.md" onChange={choose} />
            </label>
          )}
          <ul className="users">
            {chat.documents.map(d => (
              <li key={d.id}>
                <div className="name">{d.fileName}<span className="muted">{Math.max(1, Math.round(d.size / 1024))} KB</span></div>
                <span className={d.status === 'Failed' ? 'tag off' : 'tag'}>
                  {d.status === 'Ready' ? `Ready · ${d.chunkCount} ${d.chunkCount === 1 ? 'chunk' : 'chunks'}` : d.status === 'Pending' ? 'Embedding…' : `Failed: ${d.error}`}
                </span>
                {chat.canManage && <button onClick={() => run(() => api('DELETE', `${url}/documents/${d.id}`))}>Delete</button>}
              </li>
            ))}
          </ul>
          {chat.documents.length === 0 && <p className="muted">No documents yet.</p>}

          {chat.canManage && (
            <>
              <h2>Members</h2>
              <form className="inline" onSubmit={addMember}>
                <input type="email" aria-label="Member email" placeholder="Member's email" required value={email} onChange={e => setEmail(e.target.value)} />
                <button>Add</button>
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
              <p className="actions"><button onClick={rename}>Rename chat</button><button onClick={remove}>Delete chat</button></p>
            </>
          )}
          </div>
          )}
        </>
      )}
    </section>
  )
}
