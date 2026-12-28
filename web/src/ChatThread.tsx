import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import Answer from './Answer'
import { api, ask, type Conversation, type Message } from './api'
import Evidence from './Evidence'

const suggestions = ['Summarise these documents', 'What are the key points?', 'Show me the charts and figures']

type Props = {
  chatId: string
  conversationId: string | null // null: a new conversation, saved with the first answer
  onSaved: (conversation: Conversation, stillOpen: boolean) => void
  me: string
  ready: boolean
  onAddDocuments?: () => void
}

export default function ChatThread({ chatId, conversationId, onSaved, me, ready, onAddDocuments }: Props) {
  const [messages, setMessages] = useState<Message[]>([])
  const [question, setQuestion] = useState('')
  const [streaming, setStreaming] = useState<string | null>(null) // the answer arriving now
  const [error, setError] = useState('')
  const end = useRef<HTMLDivElement>(null)
  const open = useRef(true) // false once the user has moved to another conversation
  const busy = streaming !== null

  // Only once: the parent makes a new thread for every conversation that is opened.
  useEffect(() => {
    open.current = true
    if (conversationId) api<Message[]>('GET', `/api/chats/${chatId}/conversations/${conversationId}/messages`).then(setMessages, e => setError(e.message))
    return () => { open.current = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  useEffect(() => { end.current?.scrollIntoView({ block: 'nearest' }) }, [messages, streaming])

  async function send(text: string) {
    if (!text || busy) return

    setError('')
    setQuestion('')
    setStreaming('')
    setMessages(current => [...current, { fromUser: true, text, citations: [] }])
    try {
      const { answer, conversation } = await ask(chatId, conversationId, text, delta => setStreaming(current => current + delta))
      setMessages(current => [...current, answer])
      onSaved(conversation, open.current)
    } catch (e) {
      // The server saved nothing, so take the question back into the box.
      setMessages(current => current.slice(0, -1))
      setQuestion(text)
      setError((e as Error).message)
    } finally {
      setStreaming(null)
    }
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    send(question.trim())
  }

  return (
    <>
      <div className="thread" aria-live="polite">
        {messages.length === 0 && !busy && (
          ready ? (
            <div className="empty">
              <h2>What do you want to know?</h2>
              <p className="muted">Ask in your own words, or start with one of these.</p>
              <div className="suggestions">
                {suggestions.map(s => <button key={s} onClick={() => send(s)}>{s}</button>)}
              </div>
            </div>
          ) : (
            <div className="empty">
              <h2>No documents are ready yet</h2>
              <p className="muted">{onAddDocuments ? 'Add a file and you can ask about it in a few seconds.' : 'The owner of this chat has to add documents first.'}</p>
              {onAddDocuments && <button className="primary" onClick={onAddDocuments}>Add documents</button>}
            </div>
          )
        )}
        {messages.map((m, i) => m.fromUser
          ? <Turn key={i} mine name="You" initial={me}><p>{m.text}</p></Turn>
          : <Reply key={i} chatId={chatId} message={m} />)}
        {busy && (
          <Turn name="DocQa AI" initial="D">
            {streaming ? <Answer text={streaming} /> : <p className="muted">Reading the documents…</p>}
          </Turn>
        )}
        <div ref={end} />
      </div>

      <div className="composer">
        {error && <p className="error" role="alert">{error}</p>}
        <form onSubmit={submit}>
          <input aria-label="Your question" placeholder="Ask about these documents" maxLength={1000} value={question} onChange={e => setQuestion(e.target.value)} />
          <button className="primary" disabled={busy || !question.trim()}>Ask</button>
        </form>
        <p className="muted">Answers use only this chat's documents. Your questions are private to you.</p>
      </div>
    </>
  )
}

function Turn({ name, initial, mine, children }: { name: string; initial: string; mine?: boolean; children: ReactNode }) {
  return (
    <article className={mine ? 'turn mine' : 'turn'}>
      <span className={mine ? 'avatar' : 'logo'} aria-hidden="true">{initial}</span>
      <div className="body">
        <h2>{name}</h2>
        <div className="bubble">{children}</div>
      </div>
    </article>
  )
}

function Reply({ chatId, message }: { chatId: string; message: Message }) {
  const [active, setActive] = useState<number | null>(null)
  const root = useRef<HTMLDivElement>(null)

  function cite(n: number) {
    setActive(n)
    // After the highlight is drawn: a cited figure if there is one, otherwise the line in the list.
    requestAnimationFrame(() => root.current?.querySelector('figure.active, li.active')?.scrollIntoView({ block: 'nearest', behavior: 'smooth' }))
  }

  return (
    <Turn name="DocQa AI" initial="D">
      <div ref={root}>
        <Answer text={message.text} onCite={cite} />
        {message.citations.length > 0 && <Evidence chatId={chatId} citations={message.citations} active={active} />}
      </div>
    </Turn>
  )
}
