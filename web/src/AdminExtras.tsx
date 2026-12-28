import { useEffect, useState } from 'react'
import { api, type AuditEntry, type StrandedChat } from './api'

/** Chats nobody can manage, and the list of recent admin changes. Reloads when `version` changes. */
export default function AdminExtras({ version }: { version: number }) {
  const [chats, setChats] = useState<StrandedChat[]>([])
  const [audit, setAudit] = useState<AuditEntry[]>([])
  const [error, setError] = useState('')

  const load = () =>
    Promise.all([api<StrandedChat[]>('GET', '/api/admin/stranded-chats'), api<AuditEntry[]>('GET', '/api/admin/audit')])
      .then(([c, a]) => { setChats(c); setAudit(a) }, e => setError(e.message))
  useEffect(() => { load() }, [version])

  async function give(chatId: string, userId: string) {
    setError('')
    try {
      await api('PUT', `/api/admin/stranded-chats/${chatId}/owner`, { userId })
      await load()
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <>
      {error && <p className="error" role="alert">{error}</p>}
      {chats.length > 0 && (
        <section className="card">
          <h1>Chats without an active owner</h1>
          <p className="muted">Give each one to a member who can create chats. You can't see what is inside.</p>
          <ul className="users">
            {chats.map(c => {
              const able = c.members.filter(m => m.canOwn)
              return (
                <li key={c.id}>
                  <div className="name"><strong>{c.name}</strong><span className="muted">Was {c.owner}</span></div>
                  {able.map(m => <button key={m.id} onClick={() => give(c.id, m.id)}>Give to {m.displayName}</button>)}
                  {able.length === 0 && <span className="muted">No member can take it. Let one of them create chats first.</span>}
                </li>
              )
            })}
          </ul>
        </section>
      )}
      <details className="card">
        <summary>Recent admin changes</summary>
        <ul className="users">
          {audit.map((a, i) => (
            <li key={i}>
              <div className="name">{a.target}<span className="muted">{a.action}</span></div>
              <span className="muted">{a.actor}, {new Date(a.at).toLocaleString()}</span>
            </li>
          ))}
        </ul>
        {audit.length === 0 && <p className="muted">Nothing yet.</p>}
      </details>
    </>
  )
}
