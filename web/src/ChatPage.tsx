import { useCallback, useEffect, useState } from 'react'
import { api, type ChatDetails, type Conversation, type Doc, type LibraryDoc, type Member, type Person, type User } from './api'
import ChatThread from './ChatThread'
import Dialog, { type DialogRequest } from './Dialog'
import { DocumentItem, DropZone, sizeOf, uploadAll } from './DocumentParts'
import NewUser from './NewUser'
import Picker from './Picker'

type Props = {
  chatId: string
  name: string
  me: User
  conversation: Conversation | null
  threadKey: number // changes when the user opens a conversation, also when it is another new one
  onSaved: (conversation: Conversation, stillOpen: boolean) => void
  onBack: () => void
  onOwnerChanged: () => void
}

export default function ChatPage({ chatId, name, me, conversation, threadKey, onSaved, onBack, onOwnerChanged }: Props) {
  const [chat, setChat] = useState<ChatDetails | null>(null)
  const [view, setView] = useState<'chat' | 'documents' | 'members'>('chat')
  const [picking, setPicking] = useState<'documents' | 'members' | 'new user' | null>(null)
  const [dialog, setDialog] = useState<DialogRequest | null>(null)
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

  const upload = (files: File[]) => run(() => uploadAll(`${url}/documents`, files))

  const removeDocument = (d: Doc) => setDialog({
    title: `Remove "${d.fileName}" from this chat?`,
    text: `Answers in "${name}" no longer use it. It stays in the repository and in other chats, so you can add it again.`,
    action: 'Remove',
    danger: true,
    onConfirm: async () => {
      await api('DELETE', `${url}/documents/${d.id}`)
      await load()
    },
  })

  const removeMember = (m: Member) => setDialog({
    title: `Remove ${m.displayName} from this chat?`,
    text: `They can't open "${name}" any more. They stay in the list of users and in their other chats, so you can add them again.`,
    action: 'Remove',
    danger: true,
    onConfirm: async () => {
      await api('DELETE', `${url}/members/${m.id}`)
      await load()
    },
  })

  function handOver(member: Member) {
    setDialog({
      title: `Make ${member.displayName} the owner?`,
      text: `You stay a member of "${name}" but can't manage it any more.`,
      action: 'Make owner',
      onConfirm: async () => {
        await api('PUT', `${url}/owner`, { userId: member.id })
        setView('chat')
        onOwnerChanged()
        await load()
      },
    })
  }

  if (!chat) return <section className="panel">{error && <p className="error" role="alert">{error}</p>}</section>

  const tab = (target: typeof view, label: string, count?: number) => (
    <button className="tab" aria-current={view === target ? 'page' : undefined} onClick={() => setView(target)}>
      {label}{count !== undefined && <span className="count">{count}</span>}
    </button>
  )

  return (
    <section className="panel">
      <header className="panel-head">
        <button className="quiet back" onClick={onBack} aria-label="All chats">‹</button>
        <div className="title">
          <h1>{name}</h1>
          <p className="muted">{conversation?.name ?? 'New conversation'}</p>
        </div>
        <nav aria-label="This chat">
          {tab('chat', 'Chat')}
          {tab('documents', 'Documents', chat.documents.length)}
          {chat.canManage && tab('members', 'Members', chat.members.length)}
        </nav>
      </header>
      {error && <p className="error" role="alert">{error}</p>}
      {dialog && <Dialog request={dialog} onClose={() => setDialog(null)} />}
      {picking === 'documents' && (
        <Picker
          title="Choose documents"
          search="Search by file name"
          nothing="Every document in the repository is already in this chat."
          load={async () => (await api<LibraryDoc[]>('GET', '/api/documents'))
            .filter(d => d.status !== 'Failed' && !chat.documents.some(x => x.id === d.id))
            .map(d => ({ id: d.id, title: d.fileName, detail: `${sizeOf(d)}, uploaded by ${d.uploadedBy}` }))}
          onAdd={async documentIds => {
            await api('POST', `${url}/documents/from-repository`, { documentIds })
            await load()
          }}
          onClose={() => setPicking(null)}
        />
      )}
      {picking === 'members' && (
        <Picker
          title="Add members"
          search="Search by name or email"
          nothing="Everyone is already in this chat. Use New user to create someone."
          load={async () => (await api<Person[]>('GET', '/api/people'))
            .filter(p => !chat.members.some(m => m.id === p.id))
            .map(p => ({ id: p.id, title: p.displayName, detail: p.email }))}
          onAdd={async userIds => {
            await api('POST', `${url}/members`, { userIds })
            await load()
          }}
          onClose={() => setPicking(null)}
        />
      )}

      {picking === 'new user' && (
        <NewUser
          onCreate={async user => {
            await api('POST', `${url}/members/new`, user)
            await load()
          }}
          onClose={() => setPicking(null)}
        />
      )}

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
          {chat.canManage && <>
            <div className="row">
              <p className="muted">Files you add here also go to the repository, for use in other chats.</p>
              <button className="primary" onClick={() => setPicking('documents')}>Choose from repository</button>
            </div>
            <DropZone onFiles={upload} />
          </>}
          <ul className="users">
            {chat.documents.map(d => (
              <DocumentItem key={d.id} doc={d} detail={sizeOf(d)}>
                {chat.canManage && <button onClick={() => removeDocument(d)}>Remove</button>}
              </DocumentItem>
            ))}
          </ul>
          {chat.documents.length === 0 && !chat.canManage && <p className="muted">The owner hasn't added any documents yet.</p>}
        </div>
      )}

      {view === 'members' && chat.canManage && (
        <div className="manage">
          <div className="row">
            <p className="muted">Members can ask questions about the documents. They can't see each other's questions.</p>
            <div className="actions">
              <button onClick={() => setPicking('new user')}>New user</button>
              <button className="primary" onClick={() => setPicking('members')}>Add members</button>
            </div>
          </div>
          <ul className="users">
            {chat.members.map(m => (
              <li key={m.id}>
                <div className="name">{m.displayName}<span className="muted">{m.email}</span></div>
                {m.isOwner
                  ? <span className="tag">Owner</span>
                  : <>
                      {m.canOwn && <button onClick={() => handOver(m)}>Make owner</button>}
                      <button onClick={() => removeMember(m)}>Remove</button>
                    </>}
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  )
}
