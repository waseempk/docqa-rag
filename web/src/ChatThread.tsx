import { useEffect, useRef, useState, type FormEvent } from 'react'
import { api, ask, type Message } from './api'

export default function ChatThread({ chatId, ready }: { chatId: string; ready: boolean }) {
  const [messages, setMessages] = useState<Message[]>([])
  const [question, setQuestion] = useState('')
  const [streaming, setStreaming] = useState<string | null>(null) // the answer arriving now
  const [error, setError] = useState('')
  const end = useRef<HTMLDivElement>(null)
  const url = `/api/chats/${chatId}/messages`
  const busy = streaming !== null

  useEffect(() => { api<Message[]>('GET', url).then(setMessages, e => setError(e.message)) }, [url])
  useEffect(() => { end.current?.scrollIntoView({ block: 'nearest' }) }, [messages, streaming])

  async function send(event: FormEvent) {
    event.preventDefault()
    const text = question.trim()
    if (!text || busy) return

    setError('')
    setQuestion('')
    setStreaming('')
    setMessages(current => [...current, { fromUser: true, text, citations: [] }])
    try {
      const answer = await ask(chatId, text, delta => setStreaming(current => current + delta))
      setMessages(current => [...current, answer])
    } catch (e) {
      // The server saved nothing, so take the question back into the box.
      setMessages(current => current.slice(0, -1))
      setQuestion(text)
      setError((e as Error).message)
    } finally {
      setStreaming(null)
    }
  }

  async function clear() {
    try {
      await api('DELETE', url)
      setMessages([])
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <>
      <div className="thread" aria-live="polite">
        {messages.length === 0 && !busy && (
          <p className="muted">{ready ? 'Ask a question about the documents.' : 'No documents are ready yet.'}</p>
        )}
        {messages.map((m, i) => (
          // Plain text on purpose: an answer can't load images or create links.
          <div key={i} className={m.fromUser ? 'msg mine' : 'msg'}>
            {m.text}
            {m.citations.length > 0 && (
              <div className="sources">
                {m.citations.map(c => <span key={c.n} className="tag">[{c.n}] {c.fileName}</span>)}
              </div>
            )}
          </div>
        ))}
        {busy && <div className="msg">{streaming || 'Thinking…'}</div>}
        <div ref={end} />
      </div>

      {error && <p className="error" role="alert">{error}</p>}

      <form className="inline" onSubmit={send}>
        <input aria-label="Your question" placeholder="Ask about these documents…" maxLength={1000} value={question} onChange={e => setQuestion(e.target.value)} />
        <button className="primary" disabled={busy}>Send</button>
      </form>
      {messages.length > 0 && <button className="link" onClick={clear} disabled={busy}>Clear my history</button>}
    </>
  )
}
