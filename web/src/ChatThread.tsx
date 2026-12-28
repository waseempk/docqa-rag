import { useEffect, useRef, useState, type FormEvent } from 'react'
import Answer from './Answer'
import { api, ask, type Citation, type Message } from './api'

const suggestions = ['Summarise these documents', 'What are the key points?', 'List any dates or deadlines']

/** One line per file and page, with the citation numbers that point there. */
function groupSources(citations: Citation[]) {
  const groups = new Map<string, { fileName: string; page?: number | null; numbers: number[] }>()
  for (const c of citations) {
    const key = `${c.fileName}|${c.page ?? ''}`
    const group = groups.get(key) ?? { fileName: c.fileName, page: c.page, numbers: [] }
    group.numbers.push(c.n)
    groups.set(key, group)
  }
  return [...groups.values()]
}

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

  async function send(text: string) {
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

  function submit(event: FormEvent) {
    event.preventDefault()
    send(question.trim())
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
          <div className="empty">
            <h2>{ready ? 'Ask about these documents' : 'No documents are ready yet'}</h2>
            {ready && (
              <div className="suggestions">
                {suggestions.map(s => <button key={s} onClick={() => send(s)}>{s}</button>)}
              </div>
            )}
          </div>
        )}
        {messages.map((m, i) =>
          m.fromUser ? (
            <div key={i} className="msg mine">{m.text}</div>
          ) : (
            <div key={i} className="reply">
              <span className="logo" aria-hidden="true">D</span>
              <div className="msg">
                <Answer text={m.text} />
                {m.citations.length > 0 && (
                  <div className="sources">
                    <span className="muted">Sources</span>
                    <ul>
                      {groupSources(m.citations).map(s => (
                        <li key={`${s.fileName}|${s.page}`}>
                          <span className="numbers">{s.numbers.map(n => `[${n}]`).join('')}</span>
                          <span className="file">{s.fileName}</span>
                          {s.page != null && <span className="page">Page {s.page}</span>}
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
              </div>
            </div>
          ),
        )}
        {busy && (
          <div className="reply">
            <span className="logo" aria-hidden="true">D</span>
            <div className="msg">{streaming ? <Answer text={streaming} /> : <span className="muted">Thinking…</span>}</div>
          </div>
        )}
        <div ref={end} />
      </div>

      <div className="composer">
        {error && <p className="error" role="alert">{error}</p>}
        <form onSubmit={submit}>
          <input aria-label="Your question" placeholder="Ask about these documents…" maxLength={1000} value={question} onChange={e => setQuestion(e.target.value)} />
          <button className="primary" disabled={busy}>Send</button>
        </form>
        {messages.length > 0 && <button className="link" onClick={clear} disabled={busy}>Clear my history</button>}
      </div>
    </>
  )
}
